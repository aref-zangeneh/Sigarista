using Microsoft.EntityFrameworkCore;
using Sugarista.Application.MenuItems.Bundles;
using Sugarista.Application.Pickup;

namespace Sugarista.Application.Orders.Queries.GetOrderByTrackingCode;

public record GetOrderByTrackingCodeQuery(string TrackingCode) : IRequest<OrderStatusDto?>;

public record OrderStatusDto(
    string TrackingCode,
    string Status,
    string FulfillmentStatus,
    string FulfillmentStatusLabel,
    decimal TotalAmount,
    DateTimeOffset CreatedAt,
    DateTimeOffset? PaidAt,
    DateTimeOffset? ReadyAt,
    IReadOnlyCollection<OrderStatusLineDto> Lines,
    Guid Id = default,
    DateTimeOffset? DeliveryAt = null,
    DateTimeOffset? EstimatedReadyAt = null,
    bool PickupScheduled = false,
    bool CanCancel = false,
    bool CanReschedule = false,
    string? ChangeBlockedReason = null,
    string? RefundPolicyNote = null,
    int CancelCutoffMinutes = 0,
    decimal AmountPaid = 0,
    string RefundMode = "Wallet",
    string RefundMethodLabel = "",
    int RescheduleCount = 0,
    int MaxReschedules = 0,
    int ReschedulesRemaining = 0,
    string? RescheduleBlockedReason = null,
    DateTimeOffset? FulfillmentUpdatedAt = null,
    string? CustomerFirstName = null,
    string? ServiceTypeLabel = null,
    decimal PackagingFee = 0,
    decimal DeliveryFee = 0,
    decimal DiscountTotal = 0,
    string? CafeName = null,
    string? ContactPhone = null);

public record OrderStatusLineDto(
    string PersianName,
    string EnglishName,
    string? SizeLabel,
    int Quantity,
    decimal LineTotal,
    IReadOnlyCollection<string> ModifierLabels,
    IReadOnlyCollection<string> OptionLabels,
    OrderLineBundleSnapshot? Bundle = null);

public class GetOrderByTrackingCodeQueryHandler : IRequestHandler<GetOrderByTrackingCodeQuery, OrderStatusDto?>
{
    private readonly IApplicationDbContext _dbContext;
    private readonly IDateTime _clock;

    public GetOrderByTrackingCodeQueryHandler(IApplicationDbContext dbContext, IDateTime clock)
    {
        _dbContext = dbContext;
        _clock = clock;
    }

    public async Task<OrderStatusDto?> Handle(GetOrderByTrackingCodeQuery request, CancellationToken cancellationToken)
    {
        var trackingCode = request.TrackingCode.Trim();
        if (string.IsNullOrWhiteSpace(trackingCode))
        {
            return null;
        }

        var order = await _dbContext.Orders
            .AsNoTracking()
            .Include(o => o.Lines)
            .FirstOrDefaultAsync(o => o.TrackingCode == trackingCode, cancellationToken);

        if (order is null)
        {
            return null;
        }

        var fulfillmentStatus = order.FulfillmentStatus.ToString();

        var siteSettings = await _dbContext.SiteSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(cancellationToken);
        var pickupSettings = PickupSettingsSnapshot.From(siteSettings);
        var now = _clock.UtcNow;
        var canChange = PickupScheduleCalculator.IsWithinChangeWindow(order, pickupSettings, now);
        var canReschedule = PickupScheduleCalculator.CanReschedule(order, pickupSettings, now);
        var blockedReason = PickupScheduleCalculator.BuildChangeBlockedReason(order, pickupSettings, now);
        var rescheduleBlockedReason = PickupScheduleCalculator.BuildRescheduleBlockedReason(order, pickupSettings, now);
        var reschedulesRemaining = pickupSettings.HasRescheduleLimit
            ? Math.Max(0, pickupSettings.MaxReschedules - order.RescheduleCount)
            : -1;
        var estimatedReadyAt = order.ReadyAt
            ?? order.DeliveryAt
            ?? order.CreatedAt.AddMinutes(pickupSettings.MinLeadMinutes);
        var refundMethodLabel = pickupSettings.RefundsToWallet
            ? "کیف پول"
            : "کارت‌به‌کارت توسط کافه";

        // Customer-facing packaging total (strictly aggregated — never exposes internal items/costs)
        var packagingFee = await _dbContext.OrderPackagings
            .AsNoTracking()
            .Where(p => p.OrderId == order.Id &&
                        p.IsChargeable &&
                        p.Status != Sugarista.Domain.Entities.OrderPackagingStatus.Removed &&
                        p.Status != Sugarista.Domain.Entities.OrderPackagingStatus.Rejected)
            .SumAsync(p => (decimal?)p.TotalCustomerCharge, cancellationToken) ?? 0m;

        var firstName = string.IsNullOrWhiteSpace(order.CustomerName)
            ? null
            : order.CustomerName.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();

        var serviceTypeLabel = order.DeliveryFee > 0
            ? "ارسال با پیک"
            : order.ServiceType switch
            {
                Sugarista.Domain.Entities.PosServiceType.DineIn => "سرو داخل سالن",
                Sugarista.Domain.Entities.PosServiceType.TakeAway => "بیرون‌بر",
                _ => "تحویل در کافه (پیکاپ)",
            };

        return new OrderStatusDto(
            order.TrackingCode,
            order.Status.ToString(),
            fulfillmentStatus,
            FulfillmentStatusLabels.ToPersian(fulfillmentStatus, order.Status.ToString()),
            order.TotalAmount,
            order.CreatedAt,
            order.PaidAt,
            order.ReadyAt,
            order.Lines
                .Select(line => new OrderStatusLineDto(
                    line.PersianName,
                    line.EnglishName,
                    line.SizeLabel,
                    line.Quantity,
                    line.LineTotal,
                    line.ModifierLabels,
                    line.OptionLabels,
                    BundlePricingService.DeserializeSnapshot(line.BundleSnapshotJson)))
                .ToArray(),
            order.Id,
            order.DeliveryAt,
            estimatedReadyAt,
            order.DeliveryAt is not null,
            canChange,
            canReschedule,
            blockedReason,
            pickupSettings.RefundPolicyNote,
            pickupSettings.CancelCutoffMinutes,
            order.AmountPaid,
            pickupSettings.RefundMode,
            refundMethodLabel,
            order.RescheduleCount,
            pickupSettings.MaxReschedules,
            reschedulesRemaining,
            rescheduleBlockedReason,
            order.FulfillmentUpdatedAt,
            firstName,
            serviceTypeLabel,
            packagingFee,
            order.DeliveryFee,
            order.DiscountTotal + order.ManualDiscountAmount,
            siteSettings?.CafeName,
            siteSettings?.ContactPhone);
    }
}

public static class FulfillmentStatusLabels
{
    public static string ToPersian(string fulfillmentStatus, string paymentStatus)
    {
        if (paymentStatus is not ("Paid" or "PartiallyPaid"))
        {
            return paymentStatus switch
            {
                "PendingPayment" => "در انتظار پرداخت",
                "Failed" => "پرداخت ناموفق",
                "Cancelled" => "لغو شده",
                _ => paymentStatus,
            };
        }

        return fulfillmentStatus switch
        {
            "Registered" => "سفارش ثبت شده",
            "Preparing" => "در حال آماده‌سازی",
            "Ready" => "سفارش آماده — می‌توانید تحویل بگیرید",
            "Completed" => "تحویل داده شد",
            _ => "در حال پردازش",
        };
    }
}
