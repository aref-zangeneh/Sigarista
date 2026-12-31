using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.MenuItems.OptionGroups;
using Sugarista.Application.Printing;
using Sugarista.Application.Printing.ReceiptLayout;
using Sugarista.Domain.Entities;
using Sugarista.Infrastructure.Data;

namespace Sugarista.Infrastructure.Printing;

/// <summary>
/// Builds the receipt payload (all text pre-formatted, Persian digits, cafe
/// local time) and enqueues two print jobs per paid order:
/// one full customer receipt and one barista/kitchen ticket.
/// </summary>
public class ReceiptPrintJobService : IPrintJobService
{
    private static readonly JsonSerializerOptions PayloadSerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly JsonSerializerOptions SnapshotJsonOptions =
        new(JsonSerializerDefaults.Web);

    private static readonly PersianCalendar PersianCalendar = new();

    private readonly ApplicationDbContext _dbContext;
    private readonly ILogger<ReceiptPrintJobService> _logger;

    public ReceiptPrintJobService(
        ApplicationDbContext dbContext,
        ILogger<ReceiptPrintJobService> logger)
    {
        _dbContext = dbContext;
        _logger = logger;
    }

    public Task EnqueueOrderReceiptsAsync(Order order, CancellationToken cancellationToken)
        => EnqueueOrderReceiptsAsync(order, copies: null, forceReprint: false, cancellationToken);

    public async Task<EnqueueOrderPrintResult> EnqueueOrderReceiptsAsync(
        Order order,
        IReadOnlyCollection<PrintJobCopyType>? copies,
        bool forceReprint,
        CancellationToken cancellationToken = default)
    {
        var requestedCopies = copies is { Count: > 0 }
            ? copies.Distinct().ToList()
            : [PrintJobCopyType.Customer, PrintJobCopyType.Barista];

        try
        {
            if (!forceReprint)
            {
                var hasActiveJobs = await _dbContext.PrintJobs
                    .AnyAsync(job =>
                        job.OrderId == order.Id
                        && (job.Status == PrintJobStatus.Pending
                            || job.Status == PrintJobStatus.Dispatched
                            || job.Status == PrintJobStatus.Printed),
                        cancellationToken);

                if (hasActiveJobs)
                {
                    _logger.LogInformation(
                        "Skipping receipt enqueue for order {OrderId}: active print jobs already exist.",
                        order.Id);
                    return new EnqueueOrderPrintResult(
                        order.Id,
                        order.TrackingCode,
                        [],
                        requestedCopies.Select(c => c.ToString().ToLowerInvariant()).ToArray(),
                        SkippedBecauseAlreadyQueued: true);
                }
            }

            var settings = await _dbContext.SiteSettings
                .AsNoTracking()
                .FirstOrDefaultAsync(cancellationToken);

            var layout = ReceiptLayoutJsonParser.Parse(settings?.ReceiptLayoutJson);

            string? tableLabel = null;
            if (order.SalonTableId.HasValue)
            {
                var salonTable = await _dbContext.SalonTables
                    .AsNoTracking()
                    .FirstOrDefaultAsync(t => t.Id == order.SalonTableId.Value, cancellationToken);
                tableLabel = salonTable?.Name;
            }

            string? deliveryLabel = null;
            decimal deliveryMethodBaseFee = 0m;
            if (order.DeliveryMethodId.HasValue)
            {
                var deliveryMethod = await _dbContext.DeliveryMethods
                    .AsNoTracking()
                    .FirstOrDefaultAsync(d => d.Id == order.DeliveryMethodId.Value, cancellationToken);
                deliveryLabel = deliveryMethod?.PersianName;
                deliveryMethodBaseFee = deliveryMethod?.DeliveryFee ?? 0m;
            }

            // Compute aggregated packaging fee for customer receipt — never itemize individual packagings.
            var smartPackagingFee = await _dbContext.OrderPackagings
                .AsNoTracking()
                .Where(p => p.OrderId == order.Id && p.Status != OrderPackagingStatus.Removed && p.IsChargeable)
                .SumAsync(p => (decimal?)p.TotalCustomerCharge, cancellationToken) ?? 0m;

            decimal packagingFee;
            decimal shippingDeliveryFee;
            if (smartPackagingFee > 0m)
            {
                packagingFee = Math.Min(order.DeliveryFee, Math.Round(smartPackagingFee, 0, MidpointRounding.AwayFromZero));
                shippingDeliveryFee = Math.Max(0m, order.DeliveryFee - packagingFee);
            }
            else if (order.ServiceType == PosServiceType.TakeAway && order.DeliveryFee > deliveryMethodBaseFee)
            {
                packagingFee = order.DeliveryFee - deliveryMethodBaseFee;
                shippingDeliveryFee = deliveryMethodBaseFee;
            }
            else
            {
                packagingFee = 0m;
                shippingDeliveryFee = order.DeliveryFee;
            }

            var resolvedCafeName = !string.IsNullOrWhiteSpace(layout.Customer.Header.CafeName)
                ? layout.Customer.Header.CafeName
                : (settings?.CafeName ?? "Sugarista Cafe");
            var resolvedAddress = !string.IsNullOrWhiteSpace(layout.Customer.Header.CustomAddress)
                ? layout.Customer.Header.CustomAddress
                : settings?.Address;
            var resolvedPhone = !string.IsNullOrWhiteSpace(layout.Customer.Header.CustomPhone)
                ? layout.Customer.Header.CustomPhone
                : settings?.ContactPhone;

            var header = new ReceiptHeaderPayload(
                resolvedCafeName,
                resolvedAddress,
                resolvedPhone);

            var basePayload = BuildReceiptPayload(
                order,
                settings,
                layout,
                tableLabel,
                deliveryLabel,
                header,
                packagingFee,
                shippingDeliveryFee);

            var createdJobs = new List<PrintJob>(requestedCopies.Count);
            foreach (var copyType in requestedCopies)
            {
                var copyPayload = basePayload with { CopyType = copyType };
                var job = PrintJob.Create(
                    order.Id,
                    order.TrackingCode,
                    copyType,
                    JsonSerializer.Serialize(copyPayload, PayloadSerializerOptions));
                _dbContext.PrintJobs.Add(job);
                createdJobs.Add(job);
            }

            await _dbContext.SaveChangesAsync(cancellationToken);

            _logger.LogInformation(
                "Queued {Copies} receipt(s) for order {OrderId} ({TrackingCode}, forceReprint={ForceReprint}).",
                string.Join("+", requestedCopies),
                order.Id,
                order.TrackingCode,
                forceReprint);

            return new EnqueueOrderPrintResult(
                order.Id,
                order.TrackingCode,
                createdJobs.Select(j => j.Id).ToArray(),
                requestedCopies.Select(c => c.ToString().ToLowerInvariant()).ToArray());
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Receipt printing must never break checkout — log and move on.
            _logger.LogError(ex, "Failed to enqueue receipt print jobs for order {OrderId}.", order.Id);
            if (forceReprint)
            {
                throw;
            }

            return new EnqueueOrderPrintResult(
                order.Id,
                order.TrackingCode,
                [],
                requestedCopies.Select(c => c.ToString().ToLowerInvariant()).ToArray());
        }
    }

    private static ReceiptPayload BuildReceiptPayload(
        Order order,
        SiteSettings? settings,
        ResolvedReceiptLayout layout,
        string? tableLabel,
        string? deliveryLabel,
        ReceiptHeaderPayload header,
        decimal packagingFee,
        decimal shippingDeliveryFee)
    {
        var timeZone = ResolveTimeZone(settings?.TimeZoneId);
        var createdAtLabel = FormatCafeLocal(order.CreatedAt, timeZone);

        var showOptionPrices = layout.Customer.Items.ShowOptionPrices;
        var items = order.Lines
            .OrderBy(line => line.PersianName)
            .Select(line =>
            {
                var compQty = line.EffectiveComplimentaryQuantity;
                var billableQty = line.BillableQuantity;
                var isComp = compQty > 0;
                var isFullComp = isComp && compQty >= line.Quantity;
                var baseUnitPrice = line.OriginalUnitPrice ?? line.UnitPrice;
                var compAmount = isComp ? baseUnitPrice * compQty : 0m;

                return new ReceiptItemPayload(
                    line.PersianName,
                    line.SizeLabel,
                    line.Quantity,
                    ToPersianNumber(line.Quantity),
                    line.ModifierLabels?.ToList(),
                    isFullComp ? "۰" : Money(baseUnitPrice),
                    isFullComp ? "رایگان (۰)" : Money(line.LineTotal),
                    string.IsNullOrWhiteSpace(line.PayerLabel) ? null : line.PayerLabel,
                    line.BaristaNote,
                    BuildOptionLines(line, showOptionPrices),
                    BuildOptionTotalLabel(line),
                    line.CustomDrinkSummary?.ToList(),
                    isComp,
                    isComp ? line.ComplimentaryReason : null,
                    isComp ? Money(baseUnitPrice) : null,
                    isComp ? Money(baseUnitPrice * line.Quantity) : null,
                    compQty,
                    billableQty,
                    isComp ? Money(compAmount) : null);
            })
            .ToList();

        var channelLabel = order.Channel == OrderChannel.Pos
            ? "سفارش حضوری (صندوق)"
            : "سفارش آنلاین";

        var serviceLabel = order.ServiceType switch
        {
            PosServiceType.DineIn => "سرو در سالن",
            PosServiceType.TakeAway => "سفارش بیرون‌بر",
            _ => deliveryLabel is null ? null : $"ارسال با {deliveryLabel}"
        };

        if (serviceLabel is null && deliveryLabel is not null)
        {
            serviceLabel = $"ارسال با {deliveryLabel}";
        }

        var paymentLabel = BuildPaymentLabel(order);

        var effectiveNote = order.IsNonRevenue && !string.IsNullOrWhiteSpace(order.ComplimentaryReason)
            ? string.IsNullOrWhiteSpace(order.Note)
                ? $"بابت: {order.ComplimentaryReason}"
                : $"{order.Note} — بابت: {order.ComplimentaryReason}"
            : order.Note;

        var shippingSnap = Sugarista.Application.Locations.OrderAddressSnapshot.FromJson(order.ShippingAddressSnapshotJson);
        if (shippingSnap is not null)
        {
            var addressLine = $"آدرس ارسال: {shippingSnap.ToShortDisplayString()}";
            if (!string.IsNullOrWhiteSpace(shippingSnap.Notes))
            {
                addressLine += $" ({shippingSnap.Notes})";
            }
            effectiveNote = string.IsNullOrWhiteSpace(effectiveNote)
                ? addressLine
                : $"{addressLine} | {effectiveNote}";
        }

        var reference = order.Payments
            .Where(payment => payment.ReferenceId is not null)
            .OrderByDescending(payment => payment.PaidAt)
            .FirstOrDefault()?.ReferenceId;

        var paidAtLabel = order.PaidAt.HasValue
            ? FormatCafeLocal(order.PaidAt.Value, timeZone)
            : createdAtLabel;

        var pickupAtLabel = order.DeliveryAt.HasValue
            ? FormatCafeLocal(order.DeliveryAt.Value, timeZone)
            : null;

        var customerPhoneLabel =
            string.IsNullOrWhiteSpace(order.CustomerPhone)
            || string.Equals(order.CustomerPhone, "POS", StringComparison.OrdinalIgnoreCase)
                ? null
                : order.CustomerPhone;

        var discountTitle = BuildDiscountTitle(order);
        var discountLabel = order.DiscountTotal > 0 ? Money(order.DiscountTotal) : null;
        var discountNote = order.ManualDiscountAmount > 0 && !string.IsNullOrWhiteSpace(order.ManualDiscountReason)
            ? order.ManualDiscountReason
            : null;

        return new ReceiptPayload(
            CopyType: PrintJobCopyType.Customer,
            Header: header,
            Order: new ReceiptOrderPayload(
                Code: order.TrackingCode,
                ChannelLabel: channelLabel,
                ServiceLabel: serviceLabel,
                TableLabel: tableLabel,
                CustomerName: string.IsNullOrWhiteSpace(order.CustomerName) ? null : order.CustomerName,
                CustomerPhone: customerPhoneLabel,
                Note: effectiveNote,
                CreatedAtLabel: createdAtLabel,
                PaidAtLabel: paidAtLabel,
                PaymentLabel: paymentLabel,
                Reference: reference,
                PickupAtLabel: pickupAtLabel),
            Items: items,
            Totals: new ReceiptTotalsPayload(
                SubtotalLabel: Money(order.Lines.Sum(line => line.LineTotal)),
                DeliveryFeeLabel: shippingDeliveryFee > 0 ? Money(shippingDeliveryFee) : null,
                TaxLabel: order.TaxTotal > 0 ? Money(order.TaxTotal) : null,
                TotalLabel: Money(order.TotalAmount),
                AmountPaidLabel: order.AmountPaid > 0 ? Money(order.AmountPaid) : null,
                DiscountLabel: discountLabel,
                DiscountTitle: discountTitle,
                DiscountNote: discountNote,
                PackagingFeeLabel: packagingFee > 0 ? Money(packagingFee) : null),
            FooterText: settings?.FooterText,
            TimeZoneId: settings?.TimeZoneId ?? "Asia/Tehran",
            Layout: layout);
    }

    private static string BuildPaymentLabel(Order order)
    {
        if (order.OrderKind == OrderKind.InternalUse)
        {
            return "مصرف داخلی پرسنل (رایگان)";
        }

        if (order.OrderKind == OrderKind.Complimentary)
        {
            return "مهمان مجموعه / آشنا (رایگان)";
        }

        var paidPosLegs = order.Payments
            .Where(p => p.Status == OrderPaymentStatus.Paid && p.PaymentMethod != null && p.Amount > 0m)
            .ToList();

        if (order.PaymentMethod == PosPaymentMethod.Split || paidPosLegs.Select(p => p.PaymentMethod).Distinct().Count() > 1)
        {
            if (paidPosLegs.Count > 0)
            {
                var breakdown = string.Join(" + ", paidPosLegs
                    .GroupBy(p => p.PaymentMethod!.Value)
                    .Select(g => $"{Money(g.Sum(x => x.Amount))} {Order.GetPaymentMethodLabel(g.Key)}"));
                return $"پرداخت ترکیبی ({breakdown})";
            }

            return "پرداخت ترکیبی";
        }

        return order.PaymentMethod switch
        {
            PosPaymentMethod.Cash => "پرداخت نقدی",
            PosPaymentMethod.Card => "کارت‌خوان (پوز)",
            PosPaymentMethod.CardToCard => "کارت به کارت",
            PosPaymentMethod.Split => "پرداخت ترکیبی",
            PosPaymentMethod.OnlineGateway => "درگاه پرداخت اینترنتی",
            PosPaymentMethod.Complimentary => "رایگان / بدون دریافت وجه",
            _ => order.Channel == OrderChannel.Pos ? "پرداخت صندوق" : "پرداخت اینترنتی"
        };
    }

    private static string? BuildDiscountTitle(Order order)
    {
        if (order.DiscountTotal <= 0m)
        {
            return null;
        }

        if (order.ManualDiscountAmount > 0m && order.ManualDiscountAmount == order.DiscountTotal)
        {
            if (order.ManualDiscountType == ManualDiscountType.Percent && order.ManualDiscountValue.HasValue)
            {
                var pct = ToPersianNumber(order.ManualDiscountValue.Value.ToString("0.##", CultureInfo.InvariantCulture));
                return $"تخفیف دلخواه ({pct}٪)";
            }

            return "تخفیف دلخواه";
        }

        return "تخفیف";
    }

    /// <summary>
    /// Selected per-item options of the line, from the immutable snapshot.
    /// <paramref name="showPrices"/> attaches the frozen price delta of each
    /// option (TASK-013), otherwise only the plain labels are returned.
    /// </summary>
    private static List<ReceiptOptionPayload>? BuildOptionLines(OrderLine line, bool showPrices)
    {
        if (string.IsNullOrWhiteSpace(line.OptionsJson))
        {
            return null;
        }

        try
        {
            var snapshot = JsonSerializer.Deserialize<MenuItemOptionSnapshot>(
                line.OptionsJson,
                SnapshotJsonOptions);
            var components = snapshot?.Components;
            if (components is null || components.Count == 0)
            {
                return null;
            }

            return components
                .Select(component => new ReceiptOptionPayload(
                    component.GroupName,
                    component.OptionName,
                    showPrices && component.PriceDelta > 0 ? Money(component.PriceDelta) : null))
                .ToList();
        }
        catch (JsonException)
        {
            // Extremely defensive: a corrupt snapshot must never block printing.
            return line.OptionLabels?.Select(label => new ReceiptOptionPayload(null, label, null)).ToList();
        }
    }

    private static string? BuildOptionTotalLabel(OrderLine line)
    {
        if (string.IsNullOrWhiteSpace(line.OptionsJson))
        {
            return null;
        }

        try
        {
            var snapshot = JsonSerializer.Deserialize<MenuItemOptionSnapshot>(
                line.OptionsJson,
                SnapshotJsonOptions);
            return snapshot is { OptionsTotal: > 0 } ? Money(snapshot.OptionsTotal) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static TimeZoneInfo ResolveTimeZone(string? timeZoneId)    {
        if (string.IsNullOrWhiteSpace(timeZoneId))
        {
            return TimeZoneInfo.Local;
        }

        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        }
        catch (Exception)
        {
            return TimeZoneInfo.Local;
        }
    }

    private static string FormatCafeLocal(DateTimeOffset moment, TimeZoneInfo timeZone)
    {
        if (moment == default || moment.UtcDateTime < PersianCalendar.MinSupportedDateTime)
        {
            moment = DateTimeOffset.UtcNow;
        }
        var local = TimeZoneInfo.ConvertTime(moment, timeZone);
        var localDateTime = local.DateTime;
        var date = $"{ToPersianNumber(PersianCalendar.GetYear(localDateTime))}/{ToPersianNumber(PersianCalendar.GetMonth(localDateTime), "00")}/{ToPersianNumber(PersianCalendar.GetDayOfMonth(localDateTime), "00")}";
        var time = $"{ToPersianNumber(localDateTime.Hour, "00")}:{ToPersianNumber(localDateTime.Minute, "00")}";
        return $"{date} — {time}";
    }

    /// <summary>Formats an amount with thousand separators and Persian digits (۱۲۵٬۰۰۰).</summary>
    public static string Money(decimal amount)
        => ToPersianNumber(string.Create(CultureInfo.InvariantCulture, $"{amount:N0}"))
            .Replace(",", "٬", StringComparison.Ordinal);

    public static string ToPersianNumber(string value)
    {
        const string latin = "0123456789";
        const string persian = "۰۱۲۳۴۵۶۷۸۹";
        var builder = new System.Text.StringBuilder(value.Length);
        foreach (var character in value)
        {
            var index = latin.IndexOf(character);
            builder.Append(index >= 0 ? persian[index] : character);
        }

        return builder.ToString();
    }

    private static string ToPersianNumber(int value)
        => ToPersianNumber(value.ToString(CultureInfo.InvariantCulture));

    private static string ToPersianNumber(int value, string format)
        => ToPersianNumber(value.ToString(format, CultureInfo.InvariantCulture));
}

public record ReceiptHeaderPayload(
    string CafeName,
    string? Address,
    string? ContactPhone);

public record ReceiptItemPayload(
    string Name,
    string? SizeLabel,
    int Quantity,
    string QuantityLabel,
    List<string>? ModifierLabels,
    string UnitPriceLabel,
    string TotalLabel,
    string? PayerLabel,
    string? BaristaNote,
    /// <summary>Per-item options chosen at order time (TASK-013 snapshot).</summary>
    List<ReceiptOptionPayload>? Options,
    /// <summary>Sum of the option price deltas of the line (Toman, Persian digits).</summary>
    string? OptionTotalLabel,
    /// <summary>Custom drink builder summary lines (e.g. "۲ پیمانه سرکه مالت").</summary>
    List<string>? CustomDrinkSummary,
    bool IsComplimentary = false,
    string? ComplimentaryReason = null,
    string? OriginalUnitPriceLabel = null,
    string? OriginalTotalLabel = null,
    int ComplimentaryQuantity = 0,
    int BillableQuantity = 0,
    string? ComplimentaryAmountLabel = null);

public record ReceiptOptionPayload(
    string? GroupName,
    string OptionName,
    /// <summary>Frozen price delta when the layout asks for per-option prices.</summary>
    string? PriceDeltaLabel);

public record ReceiptOrderPayload(
    string Code,
    string ChannelLabel,
    string? ServiceLabel,
    string? TableLabel,
    string? CustomerName,
    string? CustomerPhone,
    string? Note,
    string CreatedAtLabel,
    string PaidAtLabel,
    string PaymentLabel,
    string? Reference,
    /// <summary>Scheduled pickup/delivery moment in cafe local time (pickup scheduling).</summary>
    string? PickupAtLabel);

public record ReceiptTotalsPayload(
    string SubtotalLabel,
    string? DeliveryFeeLabel,
    string? TaxLabel,
    string TotalLabel,
    string? AmountPaidLabel,
    string? DiscountLabel = null,
    string? DiscountTitle = null,
    string? DiscountNote = null,
    string? PackagingFeeLabel = null);

public record ReceiptPayload(
    PrintJobCopyType CopyType,
    ReceiptHeaderPayload Header,
    ReceiptOrderPayload Order,
    List<ReceiptItemPayload> Items,
    ReceiptTotalsPayload Totals,
    string? FooterText,
    string TimeZoneId,
    /// <summary>Receipt layout resolved at enqueue time — the agent renders from it.</summary>
    ResolvedReceiptLayout Layout);
