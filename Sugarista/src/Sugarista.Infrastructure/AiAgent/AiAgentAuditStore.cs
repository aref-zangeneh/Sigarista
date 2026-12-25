using System.Text.Json;
using Microsoft.Extensions.Logging;
using Sugarista.Application.AiAgent;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Infrastructure.Data.DbConnection;

namespace Sugarista.Infrastructure.AiAgent;

/// <summary>
/// Persists recent AI Agent audit events to <c>app-config/ai-agent-audit.jsonl</c>
/// (bounded to the latest 500 entries) and mirrors every event into <see cref="IAuditLog"/>.
/// </summary>
public sealed class AiAgentAuditStore : IAiAgentAuditStore
{
    private const int MaxStoredEntries = 500;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    private readonly string _filePath;
    private readonly IAuditLog _auditLog;
    private readonly ILogger<AiAgentAuditStore> _logger;
    private readonly object _lock = new();

    public AiAgentAuditStore(
        DbConfigStore dbConfigStore,
        IAuditLog auditLog,
        ILogger<AiAgentAuditStore> logger)
        : this(
            Path.Combine(Path.GetDirectoryName(dbConfigStore.FilePath) ?? ".", "ai-agent-audit.jsonl"),
            auditLog,
            logger)
    {
    }

    public AiAgentAuditStore(
        string filePath,
        IAuditLog auditLog,
        ILogger<AiAgentAuditStore> logger)
    {
        _filePath = filePath;
        _auditLog = auditLog;
        _logger = logger;
    }

    public void Record(AiAgentAuditEntryDto entry)
    {
        try
        {
            _auditLog.Write(
                $"ai_agent.{entry.ActionType}",
                entry.Summary,
                new
                {
                    entry.ActorUserId,
                    entry.ActorName,
                    entry.ToolName,
                    entry.ScopeId,
                    entry.Outcome,
                    entry.ProxyUsed,
                });
        }
        catch
        {
            // Never break agent operations if audit sink fails
        }

        lock (_lock)
        {
            try
            {
                var dir = Path.GetDirectoryName(_filePath);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                var line = JsonSerializer.Serialize(entry, JsonOptions);
                File.AppendAllText(_filePath, line + Environment.NewLine);

                TrimIfNeededUnsafe();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to write AI Agent audit entry to {Path}.", _filePath);
            }
        }
    }

    public IReadOnlyList<AiAgentAuditEntryDto> ListRecent(int limit = 100)
    {
        var clamped = Math.Clamp(limit, 1, MaxStoredEntries);
        lock (_lock)
        {
            if (!File.Exists(_filePath))
            {
                return Array.Empty<AiAgentAuditEntryDto>();
            }

            try
            {
                var lines = File.ReadAllLines(_filePath);
                var results = new List<AiAgentAuditEntryDto>(Math.Min(lines.Length, clamped));

                for (var i = lines.Length - 1; i >= 0 && results.Count < clamped; i--)
                {
                    var line = lines[i];
                    if (string.IsNullOrWhiteSpace(line))
                    {
                        continue;
                    }

                    try
                    {
                        var item = JsonSerializer.Deserialize<AiAgentAuditEntryDto>(line, JsonOptions);
                        if (item is not null)
                        {
                            results.Add(item);
                        }
                    }
                    catch (JsonException)
                    {
                        // Skip malformed line
                    }
                }

                return results;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to read AI Agent audit log from {Path}.", _filePath);
                return Array.Empty<AiAgentAuditEntryDto>();
            }
        }
    }

    private void TrimIfNeededUnsafe()
    {
        if (!File.Exists(_filePath))
        {
            return;
        }

        var lines = File.ReadAllLines(_filePath);
        if (lines.Length <= MaxStoredEntries + 100)
        {
            return;
        }

        var keep = lines.Skip(lines.Length - MaxStoredEntries).ToArray();
        var tempPath = $"{_filePath}.{Guid.NewGuid():N}.tmp";
        File.WriteAllLines(tempPath, keep);
        File.Move(tempPath, _filePath, overwrite: true);
    }
}
