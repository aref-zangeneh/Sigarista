using System.Text.RegularExpressions;

namespace Sugarista.Application.Sms;

/// <summary>
/// Central policy controlling EVERY automatic SMS in the entire platform.
/// Safe-by-default: EVERY flag defaults to <c>false</c> so after deployment
/// no automatic SMS leaves the server until an admin explicitly opts in.
/// </summary>
public sealed partial record SmsAutomationPolicy(
    bool MasterEnabled = false,
    bool RespectQuietHours = true,
    string QuietHoursStart = "22:00",
    string QuietHoursEnd = "09:00",
    bool RespectOptOuts = true,

    // ── Background / scheduled automations ──
    bool CustomerWinBackEnabled = false,
    bool AbandonedCartEnabled = false,
    bool ContentCalendarRemindersEnabled = false,
    bool PostOrderCashbackEnabled = false,
    bool EquipmentMaintenanceEnabled = false,

    // ── Event-triggered automations ──
    bool AffiliateAccountApprovedEnabled = false,
    bool AffiliateOrderPendingEnabled = false,
    bool AffiliateCommissionApprovedEnabled = false,
    bool AffiliatePayoutCompletedEnabled = false,
    bool IncidentCriticalAlertEnabled = false,
    bool PickupRescheduleEnabled = false,
    bool BaristaKpiAutoLateEnabled = false,
    bool BaristaKpiManualLogEnabled = false,
    bool BaristaKpiWasteEvaluationEnabled = false,
    bool BaristaKpiWeeklySummaryEnabled = false)
{
    public static SmsAutomationPolicy AllOff { get; } = new();

    public SmsAutomationPolicy Normalize() => this with
    {
        QuietHoursStart = NormalizeHHmm(QuietHoursStart, "22:00"),
        QuietHoursEnd = NormalizeHHmm(QuietHoursEnd, "09:00")
    };

    public int EnabledRuleCount()
    {
        var count = 0;
        if (CustomerWinBackEnabled) count++;
        if (AbandonedCartEnabled) count++;
        if (ContentCalendarRemindersEnabled) count++;
        if (PostOrderCashbackEnabled) count++;
        if (EquipmentMaintenanceEnabled) count++;
        if (AffiliateAccountApprovedEnabled) count++;
        if (AffiliateOrderPendingEnabled) count++;
        if (AffiliateCommissionApprovedEnabled) count++;
        if (AffiliatePayoutCompletedEnabled) count++;
        if (IncidentCriticalAlertEnabled) count++;
        if (PickupRescheduleEnabled) count++;
        if (BaristaKpiAutoLateEnabled) count++;
        if (BaristaKpiManualLogEnabled) count++;
        if (BaristaKpiWasteEvaluationEnabled) count++;
        if (BaristaKpiWeeklySummaryEnabled) count++;
        return count;
    }

    public static string NormalizeHHmm(string? value, string fallback)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        var trimmed = value.Trim();
        var match = TimeRegex().Match(trimmed);
        if (!match.Success)
        {
            return fallback;
        }

        var hour = int.Parse(match.Groups[1].Value);
        var minute = int.Parse(match.Groups[2].Value);
        if (hour is < 0 or > 23 || minute is < 0 or > 59)
        {
            return fallback;
        }

        return $"{hour:D2}:{minute:D2}";
    }

    [GeneratedRegex(@"^(\d{1,2}):(\d{2})(?::\d{2})?$")]
    private static partial Regex TimeRegex();
}

/// <summary>
/// Global SMS policies, editable from the admin panel (persisted in
/// app-setup.json via AppSetupStore so nothing depends on appsettings).
/// </summary>
public sealed record SmsGlobalSettings(
    int MaxRecipientsPerSend,
    int BatchSize,
    int MaxRetries,
    int RetryDelaySeconds,
    int DailyMessageLimit,
    bool BulkEnabled,
    bool FailoverEnabled,
    Guid? FailoverProviderId,
    int HistoryRetentionDays,
    SmsAutomationPolicy? Automations = null)
{
    public static SmsGlobalSettings Defaults { get; } = new(
        MaxRecipientsPerSend: 5000,
        BatchSize: 50,
        MaxRetries: 2,
        RetryDelaySeconds: 15,
        DailyMessageLimit: 2000,
        BulkEnabled: true,
        FailoverEnabled: false,
        FailoverProviderId: null,
        HistoryRetentionDays: 90,
        Automations: SmsAutomationPolicy.AllOff);

    public SmsAutomationPolicy EffectiveAutomations =>
        (Automations ?? SmsAutomationPolicy.AllOff).Normalize();

    public SmsGlobalSettings Clamp() => this with
    {
        MaxRecipientsPerSend = Math.Clamp(MaxRecipientsPerSend, 1, 100_000),
        BatchSize = Math.Clamp(BatchSize, 1, 500),
        MaxRetries = Math.Clamp(MaxRetries, 0, 5),
        RetryDelaySeconds = Math.Clamp(RetryDelaySeconds, 1, 600),
        DailyMessageLimit = Math.Clamp(DailyMessageLimit, 1, 100_000),
        HistoryRetentionDays = Math.Clamp(HistoryRetentionDays, 7, 730),
        Automations = (Automations ?? SmsAutomationPolicy.AllOff).Normalize()
    };
}
