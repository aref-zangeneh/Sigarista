using System.Data.Common;
using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using Sugarista.Domain.Entities;
using Sugarista.Infrastructure.Data;

namespace Sugarista.Infrastructure.Backups;

/// <summary>
/// Executes real, verifiable ZIP backups of PostgreSQL database + uploads + config,
/// computes SHA-256 checksums, uploads to configured S3/Cloud targets, and enforces retention.
/// </summary>
public sealed class BackupExecutionService
{
    private static readonly SemaphoreSlim ExecutionLock = new(1, 1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly S3V4CloudUploader _cloudUploader;
    private readonly IHostEnvironment _env;
    private readonly ILogger<BackupExecutionService> _logger;

    public BackupExecutionService(
        IServiceScopeFactory scopeFactory,
        S3V4CloudUploader cloudUploader,
        IHostEnvironment env,
        ILogger<BackupExecutionService> logger)
    {
        _scopeFactory = scopeFactory;
        _cloudUploader = cloudUploader;
        _env = env;
        _logger = logger;
    }

    public string BackupRootDirectory
    {
        get
        {
            var dir = Path.Combine(_env.ContentRootPath, "App_Data", "backups");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public string? ResolveSafeFilePath(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return null;
        var safeName = Path.GetFileName(fileName);
        if (!string.Equals(safeName, fileName, StringComparison.Ordinal)) return null;
        var full = Path.GetFullPath(Path.Combine(BackupRootDirectory, safeName));
        if (!full.StartsWith(Path.GetFullPath(BackupRootDirectory), StringComparison.Ordinal)) return null;
        return full;
    }

    public async Task<BackupRecord> RunBackupAsync(
        BackupScope scope,
        string triggerType,
        Guid? jobId = null,
        string? jobName = null,
        Guid? cloudTargetId = null,
        int? retentionCount = null,
        string? createdByName = null,
        CancellationToken cancellationToken = default)
    {
        await ExecutionLock.WaitAsync(cancellationToken);
        try
        {
            var sw = Stopwatch.StartNew();
            var nowUtc = DateTimeOffset.UtcNow;
            var code = $"BKP-{nowUtc.UtcDateTime:yyyyMMdd-HHmmss}";
            var fileName = $"{code}_{scope.ToString().ToLowerInvariant()}.zip";
            var zipPath = Path.Combine(BackupRootDirectory, fileName);

            using var diScope = _scopeFactory.CreateScope();
            var db = diScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            BackupCloudTarget? cloudTarget = null;
            if (cloudTargetId.HasValue)
            {
                cloudTarget = await db.BackupCloudTargets
                    .FirstOrDefaultAsync(t => t.Id == cloudTargetId.Value && t.IsEnabled, cancellationToken);
            }

            var record = new BackupRecord(
                backupCode: code,
                scope: scope,
                triggerType: triggerType,
                jobId: jobId,
                jobName: jobName,
                cloudTargetId: cloudTarget?.Id,
                cloudTargetName: cloudTarget?.Name,
                createdByName: createdByName);

            db.BackupRecords.Add(record);
            await db.SaveChangesAsync(cancellationToken);

            try
            {
                var dbEngineUsed = "None";
                var tablesBackedUp = 0;
                var filesBackedUp = 0;

                if (File.Exists(zipPath)) File.Delete(zipPath);

                using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
                {
                    // 1. Database backup
                    if (scope is BackupScope.DatabaseOnly or BackupScope.FullSystem)
                    {
                        var (engine, tables) = await AddDatabaseDumpToZipAsync(db, archive, cancellationToken);
                        dbEngineUsed = engine;
                        tablesBackedUp = tables;
                    }

                    // 2. Uploads & critical app config
                    if (scope is BackupScope.UploadsOnly or BackupScope.FullSystem)
                    {
                        filesBackedUp = AddUploadsAndConfigToZip(archive);
                    }

                    // 3. Manifest
                    var manifest = JsonSerializer.Serialize(new
                    {
                        backupCode = code,
                        scope = scope.ToString(),
                        createdAtUtc = nowUtc,
                        databaseEngine = dbEngineUsed,
                        tablesBackedUp,
                        filesBackedUp,
                        machineName = Environment.MachineName,
                    }, new JsonSerializerOptions { WriteIndented = true });

                    var manifestEntry = archive.CreateEntry("manifest.json", CompressionLevel.Optimal);
                    await using var writer = new StreamWriter(manifestEntry.Open(), Encoding.UTF8);
                    await writer.WriteAsync(manifest);
                }

                var fileInfo = new FileInfo(zipPath);
                var sha256 = await ComputeFileSha256Async(zipPath, cancellationToken);

                sw.Stop();
                record.MarkCompleted(fileName, fileInfo.Length, sha256, dbEngineUsed, sw.ElapsedMilliseconds);
                await db.SaveChangesAsync(cancellationToken);

                // 4. Optional Cloud Upload
                if (cloudTarget is not null)
                {
                    await UploadRecordToCloudInternalAsync(db, record, cloudTarget, zipPath, cancellationToken);
                }

                // 5. Retention Policy Enforcement
                if (jobId.HasValue && retentionCount is > 0)
                {
                    await EnforceRetentionAsync(db, jobId.Value, retentionCount.Value, cancellationToken);
                }

                return record;
            }
            catch (Exception ex)
            {
                sw.Stop();
                _logger.LogError(ex, "Backup {BackupCode} failed", code);
                if (File.Exists(zipPath))
                {
                    try { File.Delete(zipPath); } catch { }
                }

                record.MarkFailed(ex.Message, sw.ElapsedMilliseconds);
                await db.SaveChangesAsync(cancellationToken);
                return record;
            }
        }
        finally
        {
            ExecutionLock.Release();
        }
    }

    public async Task<(bool Success, string Message)> UploadExistingBackupToCloudAsync(
        Guid backupId,
        Guid cloudTargetId,
        CancellationToken cancellationToken = default)
    {
        using var diScope = _scopeFactory.CreateScope();
        var db = diScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var record = await db.BackupRecords.FirstOrDefaultAsync(r => r.Id == backupId, cancellationToken);
        if (record is null || record.Status != BackupStatus.Completed)
            return (false, "فایل بکاپ کامل‌شده‌ای با این شناسه پیدا نشد.");

        var target = await db.BackupCloudTargets.FirstOrDefaultAsync(t => t.Id == cloudTargetId, cancellationToken);
        if (target is null)
            return (false, "مقصد ابری موردنظر پیدا نشد.");

        var localPath = ResolveSafeFilePath(record.FileName);
        if (localPath is null || !File.Exists(localPath))
            return (false, "فایل فیزیکی بکاپ روی دیسک یافت نشد.");

        return await UploadRecordToCloudInternalAsync(db, record, target, localPath, cancellationToken);
    }

    public async Task<(bool Valid, string Message)> VerifyBackupIntegrityAsync(
        Guid backupId,
        CancellationToken cancellationToken = default)
    {
        using var diScope = _scopeFactory.CreateScope();
        var db = diScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var record = await db.BackupRecords.AsNoTracking().FirstOrDefaultAsync(r => r.Id == backupId, cancellationToken);
        if (record is null) return (false, "رکورد بکاپ پیدا نشد.");

        var path = ResolveSafeFilePath(record.FileName);
        if (path is null || !File.Exists(path))
            return (false, "فایل بکاپ روی دیسک سرور موجود نیست.");

        var currentHash = await ComputeFileSha256Async(path, cancellationToken);
        if (string.Equals(currentHash, record.Sha256Checksum, StringComparison.OrdinalIgnoreCase))
        {
            return (true, $"فایل کاملاً سالم و دست‌نخورده است (SHA-256 تایید شد: {currentHash[..12]}...).");
        }

        return (false, "هشدار: امضای SHA-256 فایل با مقدار ثبت‌شده مطابقت ندارد!");
    }

    private async Task<(bool Success, string Message)> UploadRecordToCloudInternalAsync(
        ApplicationDbContext db,
        BackupRecord record,
        BackupCloudTarget target,
        string localPath,
        CancellationToken cancellationToken)
    {
        record.MarkCloudUploading(target.Id, target.Name);
        await db.SaveChangesAsync(cancellationToken);

        var hash = record.Sha256Checksum ?? await ComputeFileSha256Async(localPath, cancellationToken);
        var (ok, key, msg) = await _cloudUploader.UploadFileAsync(target, localPath, record.FileName, hash, cancellationToken);
        if (ok)
        {
            record.MarkCloudUploaded(key);
        }
        else
        {
            record.MarkCloudFailed(msg);
        }

        await db.SaveChangesAsync(cancellationToken);
        return (ok, msg);
    }

    private async Task<(string Engine, int TableCount)> AddDatabaseDumpToZipAsync(
        ApplicationDbContext db,
        ZipArchive archive,
        CancellationToken cancellationToken)
    {
        var connString = db.Database.GetConnectionString();
        if (!string.IsNullOrWhiteSpace(connString))
        {
            var pgDumpResult = await TryPgDumpAsync(connString, cancellationToken);
            if (pgDumpResult is not null)
            {
                var sqlEntry = archive.CreateEntry("database/pg_dump.sql", CompressionLevel.Optimal);
                await using var stream = sqlEntry.Open();
                await stream.WriteAsync(pgDumpResult, cancellationToken);
                return ("PostgreSQL pg_dump", 0);
            }
        }

        // Fallback: Universal SQL table-by-table JSON snapshot (works even without pg_dump binary)
        var tableCount = 0;
        var conn = db.Database.GetDbConnection();
        var shouldClose = conn.State != System.Data.ConnectionState.Open;
        if (shouldClose) await conn.OpenAsync(cancellationToken);

        try
        {
            var tableNames = await ReadPublicTableNamesAsync(conn, cancellationToken);
            foreach (var table in tableNames)
            {
                var rows = await ReadTableRowsAsync(conn, table, cancellationToken);
                var entry = archive.CreateEntry($"database/tables/{table}.json", CompressionLevel.Optimal);
                await using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
                await writer.WriteAsync(JsonSerializer.Serialize(rows));
                tableCount++;
            }
        }
        finally
        {
            if (shouldClose) await conn.CloseAsync();
        }

        return ("SQL JSON Snapshot", tableCount);
    }

    private static async Task<byte[]?> TryPgDumpAsync(string connectionString, CancellationToken cancellationToken)
    {
        try
        {
            var builder = new NpgsqlConnectionStringBuilder(connectionString);
            var psi = new ProcessStartInfo
            {
                FileName = "pg_dump",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            psi.ArgumentList.Add("-h");
            psi.ArgumentList.Add(builder.Host ?? "localhost");
            psi.ArgumentList.Add("-p");
            psi.ArgumentList.Add((builder.Port > 0 ? builder.Port : 5432).ToString());
            psi.ArgumentList.Add("-U");
            psi.ArgumentList.Add(builder.Username ?? "postgres");
            psi.ArgumentList.Add("-d");
            psi.ArgumentList.Add(builder.Database ?? "sugarista");
            psi.ArgumentList.Add("--no-owner");
            psi.ArgumentList.Add("--no-acl");

            if (!string.IsNullOrEmpty(builder.Password))
            {
                psi.Environment["PGPASSWORD"] = builder.Password;
            }

            using var proc = Process.Start(psi);
            if (proc is null) return null;

            using var ms = new MemoryStream();
            var copyTask = proc.StandardOutput.BaseStream.CopyToAsync(ms, cancellationToken);
            await proc.WaitForExitAsync(cancellationToken);
            await copyTask;

            return proc.ExitCode == 0 && ms.Length > 0 ? ms.ToArray() : null;
        }
        catch
        {
            // pg_dump binary not installed — seamlessly fall back to SQL JSON snapshot
            return null;
        }
    }

    private static async Task<List<string>> ReadPublicTableNamesAsync(DbConnection conn, CancellationToken cancellationToken)
    {
        var tables = new List<string>();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT table_name FROM information_schema.tables WHERE table_schema = 'public' AND table_type = 'BASE TABLE' ORDER BY table_name";
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            tables.Add(reader.GetString(0));
        }
        return tables;
    }

    private static async Task<List<Dictionary<string, object?>>> ReadTableRowsAsync(
        DbConnection conn,
        string tableName,
        CancellationToken cancellationToken)
    {
        var rows = new List<Dictionary<string, object?>>();
        var safeIdent = tableName.Replace("\"", "\"\"");
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT * FROM \"{safeIdent}\"";
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var dict = new Dictionary<string, object?>(reader.FieldCount);
            for (var i = 0; i < reader.FieldCount; i++)
            {
                dict[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
            }
            rows.Add(dict);
        }
        return rows;
    }

    private int AddUploadsAndConfigToZip(ZipArchive archive)
    {
        var count = 0;
        var candidateFolders = new[]
        {
            Path.Combine(_env.ContentRootPath, "wwwroot", "uploads"),
            Path.Combine(_env.ContentRootPath, "uploads"),
        };

        foreach (var folder in candidateFolders)
        {
            if (!Directory.Exists(folder)) continue;
            foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(folder, file).Replace('\\', '/');
                archive.CreateEntryFromFile(file, $"uploads/{rel}", CompressionLevel.Fastest);
                count++;
            }
        }

        var setupFile = Path.Combine(_env.ContentRootPath, "App_Data", "app-setup.json");
        if (File.Exists(setupFile))
        {
            archive.CreateEntryFromFile(setupFile, "config/app-setup.json", CompressionLevel.Optimal);
            count++;
        }

        return count;
    }

    private async Task EnforceRetentionAsync(
        ApplicationDbContext db,
        Guid jobId,
        int retentionCount,
        CancellationToken cancellationToken)
    {
        var oldRecords = await db.BackupRecords
            .Where(r => r.JobId == jobId && r.Status == BackupStatus.Completed)
            .OrderByDescending(r => r.StartedAt)
            .Skip(retentionCount)
            .ToListAsync(cancellationToken);

        foreach (var old in oldRecords)
        {
            var path = ResolveSafeFilePath(old.FileName);
            if (path is not null && File.Exists(path))
            {
                try { File.Delete(path); } catch { }
            }
            db.BackupRecords.Remove(old);
        }

        if (oldRecords.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private static async Task<string> ComputeFileSha256Async(string filePath, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(filePath);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
