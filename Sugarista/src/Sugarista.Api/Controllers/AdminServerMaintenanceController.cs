using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Sugarista.Api.Authorization;
using Sugarista.Domain.Constants;

namespace Sugarista.Api.Controllers;

[Authorize]
[Route("api/admin/maintenance")]
public class AdminServerMaintenanceController : ApiControllerBase
{
    private const string RequestFileName = ".cleanup-request";
    private const string StatusFileName = ".cleanup-status.json";
    private static readonly TimeSpan OldLogThreshold = TimeSpan.FromDays(7);

    private static string ResolveLogsDirectory()
    {
        var configured = Path.Combine(AppContext.BaseDirectory, "logs");
        if (Directory.Exists("/app/logs"))
        {
            return "/app/logs";
        }

        if (Directory.Exists(configured))
        {
            return configured;
        }

        Directory.CreateDirectory(configured);
        return configured;
    }

    private static DiskUsageDto ReadDiskUsage(string targetPath)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(targetPath)) ?? "/";
            var drive = new DriveInfo(root);
            if (!drive.IsReady || drive.TotalSize <= 0)
            {
                return new DiskUsageDto(0, 0, 0, 0, false);
            }

            var total = drive.TotalSize;
            var free = drive.AvailableFreeSpace;
            var used = Math.Max(0, total - free);
            var pct = Math.Round((double)used / total * 100d, 1);
            return new DiskUsageDto(total, used, free, pct, true);
        }
        catch
        {
            return new DiskUsageDto(0, 0, 0, 0, false);
        }
    }

    private static (int FileCount, long TotalBytes, int OldFileCount, long OldBytes) InspectLogs(string logsDir)
    {
        if (!Directory.Exists(logsDir))
        {
            return (0, 0, 0, 0);
        }

        var cutoffUtc = DateTime.UtcNow - OldLogThreshold;
        var fileCount = 0;
        long totalBytes = 0;
        var oldCount = 0;
        long oldBytes = 0;

        foreach (var file in Directory.EnumerateFiles(logsDir, "*", SearchOption.AllDirectories))
        {
            var name = Path.GetFileName(file);
            if (name.StartsWith(".cleanup-", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                var info = new FileInfo(file);
                fileCount++;
                totalBytes += info.Length;

                var ext = info.Extension.ToLowerInvariant();
                if ((ext is ".log" or ".json" or ".txt") && info.LastWriteTimeUtc < cutoffUtc)
                {
                    oldCount++;
                    oldBytes += info.Length;
                }
            }
            catch
            {
                // Ignore files disappearing during rotation
            }
        }

        return (fileCount, totalBytes, oldCount, oldBytes);
    }

    private static HostCleanupStatusDto? ReadLastHostStatus(string logsDir)
    {
        var path = Path.Combine(logsDir, StatusFileName);
        if (!System.IO.File.Exists(path))
        {
            return null;
        }

        try
        {
            var raw = System.IO.File.ReadAllText(path);
            return JsonSerializer.Deserialize<HostCleanupStatusDto>(
                raw,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch
        {
            return null;
        }
    }

    [HttpGet("status")]
    [RequirePermission(AdminPermissions.SiteSettings.View)]
    public ActionResult<ServerMaintenanceStatusDto> GetStatus()
    {
        var logsDir = ResolveLogsDirectory();
        var disk = ReadDiskUsage(logsDir);
        var (fileCount, totalBytes, oldCount, oldBytes) = InspectLogs(logsDir);
        var requestPending = System.IO.File.Exists(Path.Combine(logsDir, RequestFileName));
        var lastHostStatus = ReadLastHostStatus(logsDir);

        return Ok(new ServerMaintenanceStatusDto(
            disk,
            fileCount,
            totalBytes,
            oldCount,
            oldBytes,
            requestPending,
            lastHostStatus));
    }

    [HttpPost("cleanup")]
    [RequirePermission(AdminPermissions.SiteSettings.Update)]
    public ActionResult<TriggerServerCleanupResultDto> TriggerCleanup()
    {
        var logsDir = ResolveLogsDirectory();
        Directory.CreateDirectory(logsDir);

        // 1. Safe immediate cleanup inside container: ONLY rotated log files older than 7 days.
        // Never touches uploads, config, database, or active logs.
        var cutoffUtc = DateTime.UtcNow - OldLogThreshold;
        var deletedCount = 0;
        long freedBytes = 0;

        foreach (var file in Directory.EnumerateFiles(logsDir, "*", SearchOption.AllDirectories))
        {
            var name = Path.GetFileName(file);
            if (name.StartsWith(".cleanup-", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                var info = new FileInfo(file);
                var ext = info.Extension.ToLowerInvariant();
                if ((ext is ".log" or ".json" or ".txt") && info.LastWriteTimeUtc < cutoffUtc)
                {
                    var len = info.Length;
                    System.IO.File.Delete(file);
                    deletedCount++;
                    freedBytes += len;
                }
            }
            catch
            {
                // Skip locked or already-removed files safely
            }
        }

        // 2. Queue host-side Docker build cache / image / journal cleanup via a flag file
        // on the shared api-logs volume (no Docker socket / root exposure inside the API container).
        var requestPath = Path.Combine(logsDir, RequestFileName);
        var payload = JsonSerializer.Serialize(new
        {
            requestedAt = DateTimeOffset.UtcNow,
            requestedBy = User?.Identity?.Name ?? "admin",
        });
        System.IO.File.WriteAllText(requestPath, payload);

        var updatedStatus = new ServerMaintenanceStatusDto(
            ReadDiskUsage(logsDir),
            InspectLogs(logsDir).FileCount,
            InspectLogs(logsDir).TotalBytes,
            InspectLogs(logsDir).OldFileCount,
            InspectLogs(logsDir).OldBytes,
            HostCleanupPending: true,
            ReadLastHostStatus(logsDir));

        return Ok(new TriggerServerCleanupResultDto(
            deletedCount,
            freedBytes,
            HostCleanupQueued: true,
            updatedStatus));
    }
}

public record DiskUsageDto(
    long TotalBytes,
    long UsedBytes,
    long FreeBytes,
    double UsedPercent,
    bool Available);

public record HostCleanupStatusDto(
    string? CompletedAt,
    string? Status,
    string? DiskBefore,
    string? DiskAfter,
    string? Message);

public record ServerMaintenanceStatusDto(
    DiskUsageDto Disk,
    int LogFileCount,
    long LogTotalBytes,
    int OldLogFileCount,
    long OldLogBytes,
    bool HostCleanupPending,
    HostCleanupStatusDto? LastHostCleanup);

public record TriggerServerCleanupResultDto(
    int DeletedLogFiles,
    long FreedLogBytes,
    bool HostCleanupQueued,
    ServerMaintenanceStatusDto Status);
