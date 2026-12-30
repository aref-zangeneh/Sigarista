using Sugarista.Application.Common.Interfaces;

namespace Sugarista.Infrastructure.Printing;

public sealed class PrintAgentStatusTracker : IPrintAgentStatusTracker
{
    /// <summary>Agent is considered online if it polled within this window.</summary>
    private static readonly TimeSpan OnlineThreshold = TimeSpan.FromSeconds(20);

    private readonly object _gate = new();
    private DateTimeOffset? _lastSeenAt;
    private string? _printerName;

    public void RecordHeartbeat(string? printerName = null)
    {
        lock (_gate)
        {
            _lastSeenAt = DateTimeOffset.UtcNow;
            if (!string.IsNullOrWhiteSpace(printerName))
            {
                _printerName = printerName.Trim();
            }
        }
    }

    public PrintAgentStatusSnapshot GetSnapshot()
    {
        lock (_gate)
        {
            var isOnline = _lastSeenAt.HasValue && (DateTimeOffset.UtcNow - _lastSeenAt.Value) <= OnlineThreshold;
            return new PrintAgentStatusSnapshot(isOnline, _lastSeenAt, _printerName);
        }
    }
}
