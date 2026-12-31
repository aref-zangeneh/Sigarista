using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Customers.Services;
using Sugarista.Application.Sms;
using Sugarista.Domain.Entities;

namespace Sugarista.Application.Wallets.Services;

public record PostOrderCashbackSmsDispatchResultDto(
    int SentCount,
    int EligibleCount,
    bool SkippedQuietHours,
    string Message);

/// <summary>
/// Sends an automatic follow-up SMS N hours after a qualifying paid order
/// letting the customer know how much cashback was credited to their wallet.
/// Each order receives at most one SMS (tracked via <see cref="Order.CashbackSmsSentAt"/>).
/// </summary>
public class PostOrderCashbackSmsDispatcher
{
    public const string DefaultTemplate =
        "سلام {name} عزیز، از خریدتان در کافه شوگریستا سپاسگزاریم! مبلغ {cashback} تومان کش‌بک به کیف پول شما اضافه شد (موجودی فعلی: {balance} تومان). منتظر دیدار دوباره شما هستیم.";

    private static readonly TimeSpan TehranOffset = TimeSpan.FromHours(3.5);
    private static readonly TimeSpan MaxOrderAgeLookback = TimeSpan.FromDays(14);

    private readonly IApplicationDbContext _dbContext;
    private readonly IMaintenanceSmsSender _smsSender;
    private readonly ISmsAutomationGuard _automationGuard;
    private readonly ILogger<PostOrderCashbackSmsDispatcher> _logger;

    public PostOrderCashbackSmsDispatcher(
        IApplicationDbContext dbContext,
        IMaintenanceSmsSender smsSender,
        ISmsAutomationGuard automationGuard,
        ILogger<PostOrderCashbackSmsDispatcher> logger)
    {
        _dbContext = dbContext;
        _smsSender = smsSender;
        _automationGuard = automationGuard;
        _logger = logger;
    }

    public async Task<PostOrderCashbackSmsDispatchResultDto> DispatchDueCashbackSmsAsync(
        bool ignoreQuietHours = false,
        CancellationToken cancellationToken = default)
    {
        var decision = _automationGuard.Evaluate(SmsAutomationKey.PostOrderCashback, ignoreQuietHours);
        if (!decision.Allowed)
        {
            return new PostOrderCashbackSmsDispatchResultDto(
                0,
                0,
                decision.BlockedByQuietHours,
                decision.Reason ?? "ارسال خودکار پیامک کش‌بک غیرفعال است.");
        }

        var settings = await _dbContext.SiteSettings
            .AsNoTracking()
            .OrderBy(s => s.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (settings is null || !settings.WalletEnabled)
        {
            return new PostOrderCashbackSmsDispatchResultDto(
                0,
                0,
                false,
                "کیف پول مشتریان غیرفعال است.");
        }

        var now = DateTimeOffset.UtcNow;

        var delayHours = Math.Clamp(settings.WalletCashbackSmsDelayHours, 1, 720);
        var minOrderAmount = Math.Max(0m, settings.WalletCashbackSmsMinOrderAmount);
        var dueBefore = now.AddHours(-delayHours);
        var earliestEligible = now.Subtract(MaxOrderAgeLookback);
        var template = string.IsNullOrWhiteSpace(settings.WalletCashbackSmsTemplate)
            ? DefaultTemplate
            : settings.WalletCashbackSmsTemplate.Trim();

        // Find qualifying paid standard orders that earned positive cashback and
        // haven't received their follow-up cashback SMS yet.
        var candidateOrders = await _dbContext.Orders
            .Where(o =>
                o.CashbackSmsSentAt == null &&
                o.CustomerId != null &&
                o.Status == OrderStatus.Paid &&
                o.OrderKind == OrderKind.Standard &&
                o.PaidAt != null &&
                o.PaidAt <= dueBefore &&
                o.PaidAt >= earliestEligible &&
                o.TotalAmount >= minOrderAmount)
            .OrderBy(o => o.PaidAt)
            .Take(50)
            .ToListAsync(cancellationToken);

        if (candidateOrders.Count == 0)
        {
            return new PostOrderCashbackSmsDispatchResultDto(
                0,
                0,
                false,
                "سفارش واجد شرایط و سررسیدشده‌ای برای ارسال پیامک وجود ندارد.");
        }

        var orderIds = candidateOrders.Select(o => o.Id).ToList();
        var customerIds = candidateOrders
            .Where(o => o.CustomerId.HasValue)
            .Select(o => o.CustomerId!.Value)
            .Distinct()
            .ToList();

        var cashbackByOrderId = await _dbContext.WalletTransactions
            .AsNoTracking()
            .Where(t =>
                t.OrderId != null &&
                orderIds.Contains(t.OrderId.Value) &&
                t.Type == WalletTransactionType.Cashback &&
                t.Amount > 0m)
            .GroupBy(t => t.OrderId!.Value)
            .Select(g => new { OrderId = g.Key, Total = g.Sum(x => x.Amount) })
            .ToDictionaryAsync(x => x.OrderId, x => x.Total, cancellationToken);

        var customersById = await _dbContext.Customers
            .AsNoTracking()
            .Where(c => customerIds.Contains(c.Id) && c.IsActive)
            .ToDictionaryAsync(c => c.Id, cancellationToken);

        var walletsByCustomerId = await _dbContext.CustomerWallets
            .AsNoTracking()
            .Where(w => customerIds.Contains(w.CustomerId))
            .ToDictionaryAsync(w => w.CustomerId, w => w.Balance, cancellationToken);

        var eligibleCount = 0;
        var sentCount = 0;

        foreach (var order in candidateOrders)
        {
            if (!order.CustomerId.HasValue ||
                !cashbackByOrderId.TryGetValue(order.Id, out var cashbackAmount) ||
                cashbackAmount <= 0m)
            {
                continue;
            }

            if (!customersById.TryGetValue(order.CustomerId.Value, out var customer))
            {
                continue;
            }

            var phone = CustomerDirectoryService.NormalizePhone(customer.PhoneNumber);
            if (phone.Length < 10)
            {
                continue;
            }

            eligibleCount++;

            var displayName = await ResolveCustomerDisplayNameAsync(customer, cancellationToken);
            walletsByCustomerId.TryGetValue(customer.Id, out var currentBalance);

            var message = RenderTemplate(
                template,
                displayName,
                cashbackAmount,
                currentBalance,
                order.TotalAmount,
                order.TrackingCode);

            try
            {
                await _smsSender.SendAsync(
                    phone,
                    message,
                    SmsAutomationSources.PostOrderCashback,
                    cancellationToken);
                order.MarkCashbackSmsSent();
                sentCount++;
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    exception,
                    "Failed to send post-order cashback SMS for order {OrderId} ({TrackingCode}) to {Phone}.",
                    order.Id,
                    order.TrackingCode,
                    phone);
            }
        }

        if (sentCount > 0)
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var summary = sentCount > 0
            ? $"{sentCount} پیامک اطلاع‌رسانی شارژ کیف پول با موفقیت ارسال شد."
            : eligibleCount == 0
                ? "سفارش دارای کش‌بکِ سررسیدشده‌ای برای ارسال یافت نشد."
                : "ارسال پیامک‌ها با خطای درگاه پیامک مواجه شد (در لاگ ثبت شد).";

        return new PostOrderCashbackSmsDispatchResultDto(sentCount, eligibleCount, false, summary);
    }

    public static string RenderTemplate(
        string template,
        string customerName,
        decimal cashbackAmount,
        decimal walletBalance,
        decimal orderTotal,
        string trackingCode)
    {
        var safeName = string.IsNullOrWhiteSpace(customerName) ? "مشتری" : customerName.Trim();
        return template
            .Replace("{name}", safeName, StringComparison.OrdinalIgnoreCase)
            .Replace("{cashback}", FormatTomanPersian(cashbackAmount), StringComparison.OrdinalIgnoreCase)
            .Replace("{balance}", FormatTomanPersian(walletBalance), StringComparison.OrdinalIgnoreCase)
            .Replace("{orderTotal}", FormatTomanPersian(orderTotal), StringComparison.OrdinalIgnoreCase)
            .Replace("{code}", trackingCode ?? string.Empty, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<string> ResolveCustomerDisplayNameAsync(Customer customer, CancellationToken cancellationToken)
    {
        if (CustomerDirectoryService.IsMeaningfulCustomerName(customer.PersianName, customer.PhoneNumber))
        {
            return customer.PersianName.Trim();
        }

        var normalizedMobile = SmsTextUtilities.NormalizeMobile(customer.PhoneNumber);
        if (normalizedMobile is not null)
        {
            var contact = await _dbContext.SmsContacts
                .AsNoTracking()
                .Where(c => c.Mobile == normalizedMobile)
                .Select(c => new { c.FirstName, c.LastName })
                .FirstOrDefaultAsync(cancellationToken);

            if (contact is not null)
            {
                var combined = string.Join(' ', new[] { contact.FirstName, contact.LastName }
                    .Where(p => !string.IsNullOrWhiteSpace(p))
                    .Select(p => p!.Trim()));

                if (CustomerDirectoryService.IsMeaningfulCustomerName(combined, customer.PhoneNumber))
                {
                    return combined;
                }
            }
        }

        return "مشتری";
    }

    private static string FormatTomanPersian(decimal amount)
    {
        var rounded = Math.Round(Math.Max(0m, amount), 0, MidpointRounding.AwayFromZero);
        var formatted = rounded.ToString("N0", CultureInfo.InvariantCulture).Replace(",", "٬");
        const string persianDigits = "۰۱۲۳۴۵۶۷۸۹";
        var chars = formatted.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (chars[i] is >= '0' and <= '9')
            {
                chars[i] = persianDigits[chars[i] - '0'];
            }
        }

        return new string(chars);
    }
}
