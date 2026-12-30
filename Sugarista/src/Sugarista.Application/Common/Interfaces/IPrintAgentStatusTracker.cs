namespace Sugarista.Application.Common.Interfaces;

public record PrintAgentStatusSnapshot(
    bool IsOnline,
    DateTimeOffset? LastSeenAt,
    string? PrinterName);

/// <summary>
/// Tracks live heartbeat from the cafe's local thermal print agent whenever it
/// polls <c>/api/print-agent/pending</c>, allowing POS screens on any device to
/// display whether the thermal printer agent is online.
/// </summary>
public interface IPrintAgentStatusTracker
{
    void RecordHeartbeat(string? printerName = null);

    PrintAgentStatusSnapshot GetSnapshot();
}
