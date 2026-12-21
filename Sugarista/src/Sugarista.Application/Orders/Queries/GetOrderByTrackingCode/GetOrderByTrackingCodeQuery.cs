using Microsoft.EntityFrameworkCore;
using Sugarista.Application.MenuItems.Bundles;
using Sugarista.Application.Pickup;

namespace Sugarista.Application.Orders.Queries.GetOrderByTrackingCode;

public record GetOrderByTrackingCodeQuery(string TrackingCode) : IRequest<OrderStatusDto?>;

public record OrderTrackingStepDto(
    string Key,
    string Label,
    string Icon,
    string State,
    DateTimeOffset? Timestamp = null);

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
    string? ContactPhone = null,
    string TrackingFlow = "Pickup",
    string? PaymentMethodLabel = null,
    string? StatusDescription = null,
    IReadOnlyCollection<OrderTrackingStepDto>? TrackingSteps = null);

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
            .Include(o => o.DeliveryMethod)
            .Include(o => o.SalonTable)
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

        var deliveryMethodName = order.DeliveryMethod?.PersianName?.Trim();
        var deliveryMethodEn = order.DeliveryMethod?.EnglishName?.Trim() ?? string.Empty;
        var isCourierDelivery =
            order.DeliveryFee > 0 ||
            order.FulfillmentStatus == Sugarista.Domain.Entities.FulfillmentStatus.OutForDelivery ||
            (!string.IsNullOrWhiteSpace(deliveryMethodName) &&
                (deliveryMethodName.Contains("پیک", StringComparison.Ordinal) ||
                 deliveryMethodName.Contains("ارسال", StringComparison.Ordinal) ||
                 deliveryMethodName.Contains("اسنپ", StringComparison.Ordinal) ||
                 deliveryMethodName.Contains("تپسی", StringComparison.Ordinal))) ||
            deliveryMethodEn.Contains("delivery", StringComparison.OrdinalIgnoreCase) ||
            deliveryMethodEn.Contains("courier", StringComparison.OrdinalIgnoreCase);

        var isDineIn = !isCourierDelivery &&
            (order.ServiceType == Sugarista.Domain.Entities.PosServiceType.DineIn || order.SalonTableId is not null);

        var isTakeAway = !isCourierDelivery && !isDineIn &&
            (order.ServiceType == Sugarista.Domain.Entities.PosServiceType.TakeAway ||
             (!string.IsNullOrWhiteSpace(deliveryMethodName) && deliveryMethodName.Contains("بیرون", StringComparison.Ordinal)));

        var trackingFlow = isCourierDelivery
            ? "Delivery"
            : isDineIn
                ? "DineIn"
                : isTakeAway
                    ? "TakeAway"
                    : "Pickup";

        var tableName = order.SalonTable?.Name;
        var serviceTypeLabel = !string.IsNullOrWhiteSpace(deliveryMethodName)
            ? deliveryMethodName
            : trackingFlow switch
            {
                "Delivery" => "ارسال با پیک",
                "DineIn" => !string.IsNullOrWhiteSpace(tableName) ? $"سرو داخل سالن ({tableName})" : "سرو داخل سالن",
                "TakeAway" => "بیرون‌بر",
                _ => "تحویل حضوری (پیکاپ)",
            };

        var paymentMethodLabel = order.PaymentMethod switch
        {
            Sugarista.Domain.Entities.PosPaymentMethod.CardToCard => "کارت‌به‌کارت",
            Sugarista.Domain.Entities.PosPaymentMethod.Card => "کارتخوان (POS)",
            Sugarista.Domain.Entities.PosPaymentMethod.Cash => "نقدی",
            Sugarista.Domain.Entities.PosPaymentMethod.Wallet => "کیف پول",
            Sugarista.Domain.Entities.PosPaymentMethod.OnlineGateway => "درگاه آنلاین",
            _ => order.Channel == Sugarista.Domain.Entities.OrderChannel.Online ? "پرداخت آنلاین" : "حضوری",
        };

        var (statusLabel, statusDescription, trackingSteps) = FulfillmentStatusLabels.BuildTrackingFlow(
            trackingFlow,
            fulfillmentStatus,
            order.Status.ToString(),
            paymentMethodLabel,
            tableName,
            order.CreatedAt,
            order.PaidAt,
            order.FulfillmentUpdatedAt,
            order.ReadyAt,
            order.AmountPaid,
            refundMethodLabel);

        return new OrderStatusDto(
            order.TrackingCode,
            order.Status.ToString(),
            fulfillmentStatus,
            statusLabel,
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
            siteSettings?.ContactPhone,
            trackingFlow,
            paymentMethodLabel,
            statusDescription,
            trackingSteps);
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
            "OutForDelivery" => "تحویل پیک شد — در مسیر ارسال",
            "Completed" => "تحویل داده شد",
            _ => "در حال پردازش",
        };
    }

    public static (string Label, string Description, IReadOnlyCollection<OrderTrackingStepDto> Steps) BuildTrackingFlow(
        string flow,
        string fulfillmentStatus,
        string paymentStatus,
        string paymentMethodLabel,
        string? tableName,
        DateTimeOffset createdAt,
        DateTimeOffset? paidAt,
        DateTimeOffset? fulfillmentUpdatedAt,
        DateTimeOffset? readyAt,
        decimal amountPaid,
        string refundMethodLabel)
    {
        if (paymentStatus == "Cancelled")
        {
            var desc = amountPaid > 0
                ? $"این سفارش لغو شده است. بازپرداخت مبلغ از طریق {refundMethodLabel} انجام می‌شود."
                : "این سفارش لغو شده است.";
            return ("سفارش لغو شده", desc, Array.Empty<OrderTrackingStepDto>());
        }

        if (paymentStatus == "Failed")
        {
            return ("پرداخت ناموفق", "تراکنش پرداخت ناموفق بوده است؛ می‌توانید مجدداً از منو سفارش ثبت کنید.", Array.Empty<OrderTrackingStepDto>());
        }

        var isPendingPay = paymentStatus is not ("Paid" or "PartiallyPaid");

        // Define flow-specific steps
        (string Key, string Label, string Icon)[] stepDefs = flow switch
        {
            "Delivery" =>
            [
                ("Registered", "ثبت سفارش", "check"),
                ("Preparing", "در حال آماده‌سازی", "brew"),
                ("Ready", "آماده ارسال", "package"),
                ("OutForDelivery", "ارسال با پیک", "scooter"),
                ("Completed", "تحویل داده شد", "star"),
            ],
            "DineIn" =>
            [
                ("Registered", "ثبت سفارش", "check"),
                ("Preparing", "آماده‌سازی در بار", "brew"),
                ("Ready", string.IsNullOrWhiteSpace(tableName) ? "آماده سرو" : $"آماده سرو ({tableName})", "bell"),
                ("Completed", "سرو شد", "star"),
            ],
            "TakeAway" =>
            [
                ("Registered", "ثبت سفارش", "check"),
                ("Preparing", "آماده‌سازی و بسته‌بندی", "brew"),
                ("Ready", "آماده تحویل بیرون‌بر", "package"),
                ("Completed", "تحویل داده شد", "star"),
            ],
            _ =>
            [
                ("Registered", "ثبت سفارش", "check"),
                ("Preparing", "در حال آماده‌سازی", "brew"),
                ("Ready", "آماده تحویل در پیشخوان", "bell"),
                ("Completed", "تحویل داده شد", "star"),
            ],
        };

        if (isPendingPay)
        {
            var pendingSteps = new List<OrderTrackingStepDto>
            {
                new("PendingPayment", paymentMethodLabel == "کارت‌به‌کارت" ? "تأیید کارت‌به‌کارت" : "تأیید پرداخت", "card", "current", createdAt),
            };
            foreach (var def in stepDefs.Skip(1))
            {
                pendingSteps.Add(new OrderTrackingStepDto(def.Key, def.Label, def.Icon, "upcoming", null));
            }

            var pendingTitle = paymentMethodLabel == "کارت‌به‌کارت"
                ? "در انتظار تأیید پرداخت کارت‌به‌کارت"
                : "در انتظار تکمیل پرداخت";
            var pendingDesc = paymentMethodLabel == "کارت‌به‌کارت"
                ? "پس از تأیید واریز توسط صندوق کافه، سفارش شما بلافاصله وارد مرحله آماده‌سازی می‌شود."
                : "پرداخت این سفارش هنوز تکمیل نشده است.";
            return (pendingTitle, pendingDesc, pendingSteps);
        }

        int activeIdx = flow == "Delivery"
            ? fulfillmentStatus switch
            {
                "Completed" => 4,
                "OutForDelivery" => 3,
                "Ready" => 2,
                "Preparing" => 1,
                _ => 0,
            }
            : fulfillmentStatus switch
            {
                "Completed" => 3,
                "OutForDelivery" => 2,
                "Ready" => 2,
                "Preparing" => 1,
                _ => 0,
            };

        var steps = new List<OrderTrackingStepDto>(stepDefs.Length);
        for (int i = 0; i < stepDefs.Length; i++)
        {
            var def = stepDefs[i];
            var isLast = i == stepDefs.Length - 1;
            var state = i < activeIdx || (isLast && activeIdx == i)
                ? "done"
                : i == activeIdx
                    ? "current"
                    : "upcoming";

            DateTimeOffset? ts = def.Key switch
            {
                "Registered" => paidAt ?? createdAt,
                "Preparing" => activeIdx >= 1 ? fulfillmentUpdatedAt : null,
                "Ready" => readyAt,
                "OutForDelivery" => activeIdx >= 3 ? fulfillmentUpdatedAt : null,
                "Completed" => activeIdx == stepDefs.Length - 1 ? fulfillmentUpdatedAt : null,
                _ => null,
            };

            steps.Add(new OrderTrackingStepDto(def.Key, def.Label, def.Icon, state, ts));
        }

        var (headline, description) = (flow, fulfillmentStatus) switch
        {
            ("Delivery", "Registered") => ("سفارش شما ثبت شد", "سفارش آنلاین شما دریافت شد و در صف آماده‌سازی قرار گرفت."),
            ("Delivery", "Preparing") => ("در حال آماده‌سازی سفارش", "باریستا در حال آماده‌سازی و بسته‌بندی تازه سفارش شما برای ارسال است."),
            ("Delivery", "Ready") => ("سفارش آماده ارسال است", "سفارش بسته‌بندی شده و در انتظار تحویل به پیک می‌باشد."),
            ("Delivery", "OutForDelivery") => ("سفارش تحویل پیک شد و در راه است", "پیک در مسیر ارسال سفارش به آدرس شماست؛ به‌زودی به دستتان می‌رسد."),
            ("Delivery", "Completed") => ("سفارش تحویل داده شد", "نوش جان! ممنون که کافه شوگریستا را انتخاب کردید."),

            ("DineIn", "Registered") => ("سفارش ثبت شد", "سفارش شما دریافت شد و در صف بار قرار گرفت."),
            ("DineIn", "Preparing") => ("در حال آماده‌سازی در بار", "باریستا مشغول آماده‌سازی سفارش شماست."),
            ("DineIn", "Ready") => ("سفارش آماده سرو است", string.IsNullOrWhiteSpace(tableName) ? "سفارش شما آماده شد و هم‌اکنون سرو می‌شود." : $"سفارش شما آماده شد و هم‌اکنون برای {tableName} سرو می‌شود."),
            ("DineIn", "Completed") => ("سفارش سرو شد", "نوش جان! لحظات خوشی در کافه شوگریستا داشته باشید."),

            ("TakeAway", "Registered") => ("سفارش بیرون‌بر ثبت شد", "سفارش شما دریافت شد و در صف آماده‌سازی قرار گرفت."),
            ("TakeAway", "Preparing") => ("در حال آماده‌سازی و بسته‌بندی", "باریستا در حال آماده‌سازی و بسته‌بندی بیرون‌بر سفارش شماست."),
            ("TakeAway", "Ready") => ("سفارش بیرون‌بر آماده تحویل است", "لطفاً با ارائه کد پیگیری به پیشخوان مراجعه کنید."),
            ("TakeAway", "Completed") => ("تحویل داده شد", "نوش جان! ممنون از خرید شما."),

            (_, "Registered") => ("سفارش ثبت شد", "سفارش شما با موفقیت دریافت شد و در صف آماده‌سازی باریستا قرار گرفت."),
            (_, "Preparing") => ("در حال آماده‌سازی", "باریستا در حال آماده‌سازی تازه سفارش شما با عشق است."),
            (_, "Ready") => ("سفارش آماده تحویل در پیشخوان است", "لطفاً با ارائه کد پیگیری به پیشخوان مراجعه کنید."),
            (_, "Completed") => ("تحویل داده شد", "نوش جان! ممنون که کافه شوگریستا را انتخاب کردید."),
            _ => (ToPersian(fulfillmentStatus, paymentStatus), "وضعیت سفارش شما به‌صورت زنده بروزرسانی می‌شود."),
        };

        return (headline, description, steps);
    }
}
