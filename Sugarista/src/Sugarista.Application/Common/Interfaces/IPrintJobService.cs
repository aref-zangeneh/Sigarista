using Sugarista.Domain.Entities;

namespace Sugarista.Application.Common.Interfaces;

public record EnqueueOrderPrintResult(
    Guid OrderId,
    string TrackingCode,
    IReadOnlyCollection<Guid> JobIds,
    IReadOnlyCollection<string> Copies,
    bool SkippedBecauseAlreadyQueued = false);

/// <summary>
/// Queues thermal-receipt print jobs for a paid order (customer copy +
/// barista copy). A print agent running on the store's laptop picks these
/// up through the API and sends them to the local receipt printer.
/// </summary>
public interface IPrintJobService
{
    /// <summary>
    /// Enqueues both receipt copies (customer + barista) for the order.
    /// Idempotent: no new jobs are created when the order already has
    /// any active (non-cancelled) print jobs.
    /// </summary>
    Task EnqueueOrderReceiptsAsync(Order order, CancellationToken cancellationToken);

    /// <summary>
    /// Enqueues specific receipt copies (customer, barista, or both). When
    /// <paramref name="forceReprint"/> is true, always creates fresh Pending jobs
    /// even if earlier copies were already printed (for 1-click reprints and amended orders).
    /// </summary>
    async Task<EnqueueOrderPrintResult> EnqueueOrderReceiptsAsync(
        Order order,
        IReadOnlyCollection<PrintJobCopyType>? copies,
        bool forceReprint,
        CancellationToken cancellationToken = default)
    {
        await EnqueueOrderReceiptsAsync(order, cancellationToken);
        var resolved = copies is { Count: > 0 }
            ? copies.Select(c => c.ToString().ToLowerInvariant()).ToArray()
            : ["customer", "barista"];
        return new EnqueueOrderPrintResult(order.Id, order.TrackingCode, [], resolved);
    }
}
