using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Common.Options;
using Sugarista.Application.Sms;
using Microsoft.Extensions.Options;
using Sugarista.Infrastructure.Notifications;

namespace Sugarista.Infrastructure.Sms;

/// <summary>
/// Routes the two legacy notification channels (order-ready / pickup-change
/// and maintenance reminders) through the SMS Management Center whenever a
/// DB-configured provider exists, and falls back to the original
/// appsettings-driven services otherwise. Zero behaviour change for
/// deployments that never touch the new module.
/// </summary>
public sealed class SmsGatewayRouter(
    IApplicationDbContext dbContext,
    ISmsGateway smsGateway,
    IOptions<SmsOptions> smsOptions,
    KavenegarSmsService legacyKavenegarService,
    LoggingSmsService legacyLoggingService,
    KavenegarMaintenanceSmsService legacyKavenegarMaintenanceService,
    LoggingMaintenanceSmsService legacyLoggingMaintenanceService) : ISmsService, IMaintenanceSmsSender
{
    public async Task SendOrderReadyAsync(
        string phoneNumber,
        string trackingCode,
        string customerName,
        CancellationToken cancellationToken = default)
    {
        if (await UseGatewayAsync(cancellationToken))
        {
            var defaultBody = $"سلام {customerName} عزیز، سفارش شما با کد {trackingCode} آماده شد. نوشیدنی‌های شوگریستا در انتظار شماست.";
            var body = await ResolveTemplateBodyAsync(
                ["order-ready", "آماده شدن سفارش"],
                defaultBody,
                customerName,
                trackingCode,
                estimatedMinutes: null,
                cancellationToken);
            await smsGateway.SendSystemAsync(phoneNumber, body, "order-ready", cancellationToken);
            return;
        }

        if (UseLegacyKavenegar())
        {
            await legacyKavenegarService.SendOrderReadyAsync(phoneNumber, trackingCode, customerName, cancellationToken);
            return;
        }

        await legacyLoggingService.SendOrderReadyAsync(phoneNumber, trackingCode, customerName, cancellationToken);
    }

    public async Task SendOrderPreparingAsync(
        string phoneNumber,
        string trackingCode,
        string customerName,
        int estimatedMinutes,
        CancellationToken cancellationToken = default)
    {
        var defaultBody = $"سلام {customerName} عزیز، آماده‌سازی سفارش {trackingCode} شما در کافه شوگریستا شروع شد. زمان تقریبی آماده شدن: {estimatedMinutes} دقیقه.";
        var body = await ResolveTemplateBodyAsync(
            ["order-preparing", "شروع آماده‌سازی سفارش"],
            defaultBody,
            customerName,
            trackingCode,
            estimatedMinutes,
            cancellationToken);

        if (await UseGatewayAsync(cancellationToken))
        {
            await smsGateway.SendSystemAsync(phoneNumber, body, "order-preparing", cancellationToken);
            return;
        }

        if (UseLegacyKavenegar())
        {
            await legacyKavenegarMaintenanceService.SendAsync(phoneNumber, body, cancellationToken);
            return;
        }

        await legacyLoggingMaintenanceService.SendAsync(phoneNumber, body, cancellationToken);
    }

    private async Task<string> ResolveTemplateBodyAsync(
        string[] candidateNames,
        string fallbackBody,
        string customerName,
        string trackingCode,
        int? estimatedMinutes,
        CancellationToken cancellationToken)
    {
        var lowered = candidateNames.Select(n => n.ToLowerInvariant()).ToArray();
        var template = await dbContext.SmsTemplates
            .AsNoTracking()
            .Where(t => t.IsActive && lowered.Contains(t.Name.ToLower()))
            .OrderByDescending(t => t.IsDefault)
            .FirstOrDefaultAsync(cancellationToken);

        var body = string.IsNullOrWhiteSpace(template?.Body) ? fallbackBody : template.Body;
        var safeName = string.IsNullOrWhiteSpace(customerName) ? "مشتری گرامی" : customerName.Trim();
        body = body
            .Replace("{name}", safeName, StringComparison.OrdinalIgnoreCase)
            .Replace("{customerName}", safeName, StringComparison.OrdinalIgnoreCase)
            .Replace("{code}", trackingCode, StringComparison.OrdinalIgnoreCase)
            .Replace("{trackingCode}", trackingCode, StringComparison.OrdinalIgnoreCase);

        if (estimatedMinutes.HasValue)
        {
            var mins = estimatedMinutes.Value.ToString();
            body = body
                .Replace("{minutes}", mins, StringComparison.OrdinalIgnoreCase)
                .Replace("{estimatedMinutes}", mins, StringComparison.OrdinalIgnoreCase);
        }

        return body;
    }

    public async Task SendPickupScheduleChangedAsync(
        string phoneNumber,
        string trackingCode,
        string customerName,
        string deliveryTimeLabel,
        CancellationToken cancellationToken = default)
    {
        if (await UseGatewayAsync(cancellationToken))
        {
            var body = $"سلام {customerName} عزیز، زمان دریافت سفارش {trackingCode} به {deliveryTimeLabel} تغییر کرد.";
            await smsGateway.SendSystemAsync(phoneNumber, body, SmsAutomationSources.PickupReschedule, cancellationToken);
            return;
        }

        if (UseLegacyKavenegar())
        {
            await legacyKavenegarService.SendPickupScheduleChangedAsync(
                phoneNumber, trackingCode, customerName, deliveryTimeLabel, cancellationToken);
            return;
        }

        await legacyLoggingService.SendPickupScheduleChangedAsync(
            phoneNumber, trackingCode, customerName, deliveryTimeLabel, cancellationToken);
    }

    public Task SendAsync(string phoneNumber, string message, CancellationToken cancellationToken = default) =>
        SendAsync(phoneNumber, message, SmsAutomationSources.EquipmentMaintenance, cancellationToken);

    public async Task SendAsync(
        string phoneNumber,
        string message,
        string sourceAction,
        CancellationToken cancellationToken = default)
    {
        var action = string.IsNullOrWhiteSpace(sourceAction)
            ? SmsAutomationSources.EquipmentMaintenance
            : sourceAction.Trim();

        if (await UseGatewayAsync(cancellationToken))
        {
            await smsGateway.SendSystemAsync(phoneNumber, message, action, cancellationToken);
            return;
        }

        if (UseLegacyKavenegar())
        {
            await legacyKavenegarMaintenanceService.SendAsync(phoneNumber, message, cancellationToken);
            return;
        }

        await legacyLoggingMaintenanceService.SendAsync(phoneNumber, message, cancellationToken);
    }

    private async Task<bool> UseGatewayAsync(CancellationToken cancellationToken) =>
        await dbContext.SmsProviders.AsNoTracking().AnyAsync(provider => provider.IsEnabled, cancellationToken);

    private bool UseLegacyKavenegar() =>
        string.Equals(smsOptions.Value.Provider, "Kavenegar", StringComparison.OrdinalIgnoreCase)
        && !string.IsNullOrWhiteSpace(smsOptions.Value.ApiKey);
}
