using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Common.Options;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Application.Orders;

/// <summary>
/// Central guard for the payment gateway configuration. The in-memory mock
/// gateway is only meant for development/demo environments unless the owner
/// explicitly enables a payment gateway (including the dedicated Sandbox gateway)
/// in Admin → Site Settings → روش‌های پرداخت.
/// </summary>
public static class PaymentAvailability
{
    public static bool IsMock(PaymentOptions options) =>
        string.Equals(options.Provider, "Mock", StringComparison.OrdinalIgnoreCase);

    public static bool IsOnlinePaymentConfigured(PaymentOptions options) =>
        !IsMock(options) || options.AllowMockInProduction;

    public static async Task<bool> IsOnlinePaymentConfiguredAsync(
        PaymentOptions options,
        IApplicationDbContext dbContext,
        CancellationToken cancellationToken = default)
    {
        if (IsOnlinePaymentConfigured(options))
        {
            return true;
        }

        return await dbContext.PaymentGatewayConfigs
            .AsNoTracking()
            .AnyAsync(g => g.IsEnabled, cancellationToken);
    }

    public static void EnsureOnlinePaymentIsConfigured(PaymentOptions options)
    {
        if (IsOnlinePaymentConfigured(options))
        {
            return;
        }

        throw new DomainException(
            "درگاه پرداخت آنلاین در این محیط فعال نیست؛ لطفاً سفارش را حضوری ثبت کنید.");
    }

    public static async Task EnsureOnlinePaymentIsConfiguredAsync(
        PaymentOptions options,
        IApplicationDbContext dbContext,
        CancellationToken cancellationToken = default)
    {
        if (await IsOnlinePaymentConfiguredAsync(options, dbContext, cancellationToken))
        {
            return;
        }

        throw new DomainException(
            "درگاه پرداخت آنلاین در این محیط فعال نیست؛ لطفاً از بخش «روش‌های پرداخت» درگاه سندباکس یا درگاه بانکی را فعال کنید.");
    }
}
