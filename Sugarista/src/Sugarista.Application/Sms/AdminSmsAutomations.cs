using MediatR;
using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Domain.Entities;

namespace Sugarista.Application.Sms;

public sealed record SmsAutomationParametersDto(
    int WinBackDays,
    int AbandonedCartHours,
    decimal AbandonedCartDiscountPercent,
    int WalletCashbackSmsDelayHours,
    decimal WalletCashbackSmsMinOrderAmount,
    bool WalletEnabled,
    string? ManagerPhone,
    string? ActiveProviderName,
    bool HasActiveProvider,
    bool InQuietHoursNow);

public sealed record SmsAutomationsOverviewDto(
    SmsAutomationPolicy Policy,
    SmsAutomationParametersDto Parameters,
    Dictionary<string, int> SentLast30DaysBySource,
    int TotalAutomaticSentLast30Days);

public record GetSmsAutomationsQuery : IRequest<SmsAutomationsOverviewDto>;

public sealed class GetSmsAutomationsQueryHandler(
    ISmsSettingsStore settingsStore,
    IApplicationDbContext dbContext) : IRequestHandler<GetSmsAutomationsQuery, SmsAutomationsOverviewDto>
{
    public async Task<SmsAutomationsOverviewDto> Handle(
        GetSmsAutomationsQuery request,
        CancellationToken cancellationToken)
    {
        var policy = settingsStore.Get().EffectiveAutomations;

        var site = await dbContext.SiteSettings
            .AsNoTracking()
            .OrderBy(s => s.Id)
            .FirstOrDefaultAsync(cancellationToken);

        var activeProvider = await dbContext.SmsProviders
            .AsNoTracking()
            .Where(p => p.IsEnabled)
            .OrderByDescending(p => p.IsDefault)
            .ThenBy(p => p.CreatedAt)
            .Select(p => new { p.Name })
            .FirstOrDefaultAsync(cancellationToken);

        var since = DateTimeOffset.UtcNow.AddDays(-30);
        var rawCounts = await dbContext.SmsMessages
            .AsNoTracking()
            .Where(m => m.RequestedAt >= since
                        && m.RequestedBy != null
                        && m.Status != SmsSendStatus.Failed
                        && m.Status != SmsSendStatus.Rejected)
            .GroupBy(m => m.RequestedBy!)
            .Select(g => new { Source = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var stats = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var totalAuto = 0;
        foreach (var row in rawCounts)
        {
            stats[row.Source] = row.Count;
            if (row.Source.StartsWith("auto:", StringComparison.OrdinalIgnoreCase)
                || string.Equals(row.Source, "content-calendar-worker", StringComparison.OrdinalIgnoreCase))
            {
                totalAuto += row.Count;
            }
        }

        var parameters = new SmsAutomationParametersDto(
            WinBackDays: site?.WinBackDays ?? 30,
            AbandonedCartHours: site?.AbandonedCartHours ?? 4,
            AbandonedCartDiscountPercent: site?.AbandonedCartDiscountPercent ?? 10m,
            WalletCashbackSmsDelayHours: site?.WalletCashbackSmsDelayHours ?? 24,
            WalletCashbackSmsMinOrderAmount: site?.WalletCashbackSmsMinOrderAmount ?? 0m,
            WalletEnabled: site?.WalletEnabled ?? true,
            ManagerPhone: site?.ContactPhone,
            ActiveProviderName: activeProvider?.Name,
            HasActiveProvider: activeProvider is not null,
            InQuietHoursNow: SmsAutomationGuard.IsInQuietHours(policy, DateTimeOffset.UtcNow));

        return new SmsAutomationsOverviewDto(policy, parameters, stats, totalAuto);
    }
}

public sealed record UpdateSmsAutomationsCommand(
    SmsAutomationPolicy Policy,
    int? WinBackDays = null,
    int? AbandonedCartHours = null,
    int? WalletCashbackSmsDelayHours = null,
    decimal? WalletCashbackSmsMinOrderAmount = null) : IRequest<SmsAutomationsOverviewDto>;

public sealed class UpdateSmsAutomationsCommandHandler(
    ISmsSettingsStore settingsStore,
    IApplicationDbContext dbContext,
    IAuditLog auditLog,
    IMediator mediator) : IRequestHandler<UpdateSmsAutomationsCommand, SmsAutomationsOverviewDto>
{
    public async Task<SmsAutomationsOverviewDto> Handle(
        UpdateSmsAutomationsCommand request,
        CancellationToken cancellationToken)
    {
        var normalizedPolicy = (request.Policy ?? SmsAutomationPolicy.AllOff).Normalize();
        var currentSettings = settingsStore.Get();
        var updatedSettings = currentSettings with { Automations = normalizedPolicy };
        settingsStore.Save(updatedSettings);

        var site = await dbContext.SiteSettings
            .OrderBy(s => s.Id)
            .FirstOrDefaultAsync(cancellationToken);

        var dbDirty = false;
        if (site is not null)
        {
            if (request.WinBackDays.HasValue)
            {
                site.WinBackDays = Math.Clamp(request.WinBackDays.Value, 1, 365);
                dbDirty = true;
            }

            if (request.AbandonedCartHours.HasValue)
            {
                site.AbandonedCartHours = Math.Clamp(request.AbandonedCartHours.Value, 1, 168);
                dbDirty = true;
            }

            if (request.WalletCashbackSmsDelayHours.HasValue)
            {
                site.WalletCashbackSmsDelayHours = Math.Clamp(request.WalletCashbackSmsDelayHours.Value, 1, 720);
                dbDirty = true;
            }

            if (request.WalletCashbackSmsMinOrderAmount.HasValue)
            {
                site.WalletCashbackSmsMinOrderAmount = Math.Max(0m, request.WalletCashbackSmsMinOrderAmount.Value);
                dbDirty = true;
            }

            // Keep legacy sub-module flags aligned so sub-pages stay visually consistent.
            var effectiveCashback = normalizedPolicy.MasterEnabled && normalizedPolicy.PostOrderCashbackEnabled;
            if (site.WalletCashbackSmsEnabled != effectiveCashback)
            {
                site.WalletCashbackSmsEnabled = effectiveCashback;
                dbDirty = true;
            }

            var effectiveCartSms = normalizedPolicy.MasterEnabled && normalizedPolicy.AbandonedCartEnabled;
            if (site.AbandonedCartSmsEnabled != effectiveCartSms)
            {
                site.AbandonedCartSmsEnabled = effectiveCartSms;
                dbDirty = true;
            }
        }

        var contentSetting = await dbContext.ContentModuleSettings.FirstOrDefaultAsync(cancellationToken);
        if (contentSetting is not null)
        {
            var effectiveContentSms = normalizedPolicy.MasterEnabled && normalizedPolicy.ContentCalendarRemindersEnabled;
            if (contentSetting.SmsRemindersEnabled != effectiveContentSms)
            {
                contentSetting.SmsRemindersEnabled = effectiveContentSms;
                dbDirty = true;
            }
        }

        if (dbDirty)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        auditLog.Write(
            "sms.automations.updated",
            $"master={normalizedPolicy.MasterEnabled}, enabledRules={normalizedPolicy.EnabledRuleCount()}, quietHours={normalizedPolicy.RespectQuietHours} ({normalizedPolicy.QuietHoursStart}-{normalizedPolicy.QuietHoursEnd}), optOuts={normalizedPolicy.RespectOptOuts}.");

        return await mediator.Send(new GetSmsAutomationsQuery(), cancellationToken);
    }
}

/// <summary>Emergency one-click kill switch: turns MasterEnabled and every individual automatic SMS OFF.</summary>
public record DisableAllSmsAutomationsCommand : IRequest<SmsAutomationsOverviewDto>;

public sealed class DisableAllSmsAutomationsCommandHandler(
    ISmsSettingsStore settingsStore,
    IMediator mediator) : IRequestHandler<DisableAllSmsAutomationsCommand, SmsAutomationsOverviewDto>
{
    public async Task<SmsAutomationsOverviewDto> Handle(
        DisableAllSmsAutomationsCommand request,
        CancellationToken cancellationToken)
    {
        var current = settingsStore.Get().EffectiveAutomations;
        var allOff = SmsAutomationPolicy.AllOff with
        {
            RespectQuietHours = current.RespectQuietHours,
            QuietHoursStart = current.QuietHoursStart,
            QuietHoursEnd = current.QuietHoursEnd,
            RespectOptOuts = current.RespectOptOuts
        };

        return await mediator.Send(new UpdateSmsAutomationsCommand(allOff), cancellationToken);
    }
}
