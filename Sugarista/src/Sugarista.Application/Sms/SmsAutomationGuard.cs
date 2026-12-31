namespace Sugarista.Application.Sms;

public enum SmsAutomationKey
{
    CustomerWinBack,
    AbandonedCart,
    ContentCalendarReminders,
    PostOrderCashback,
    EquipmentMaintenance,
    AffiliateAccountApproved,
    AffiliateOrderPending,
    AffiliateCommissionApproved,
    AffiliatePayoutCompleted,
    IncidentCriticalAlert,
    PickupReschedule,
    BaristaKpiAutoLate,
    BaristaKpiManualLog,
    BaristaKpiWasteEvaluation,
    BaristaKpiWeeklySummary
}

/// <summary>
/// Stable source tags recorded in <c>SmsMessage.RequestedBy</c> so the SMS History
/// tab can display and filter every automatic/system message by exact module.
/// </summary>
public static class SmsAutomationSources
{
    public const string CustomerWinBack = "auto:winback";
    public const string AbandonedCart = "auto:abandoned-cart";
    public const string ContentCalendarReminders = "auto:content-reminder";
    public const string PostOrderCashback = "auto:post-order-cashback";
    public const string EquipmentMaintenance = "auto:maintenance-reminder";
    public const string AffiliateAccountApproved = "auto:affiliate.account_approved";
    public const string AffiliateOrderPending = "auto:affiliate.order_pending";
    public const string AffiliateCommissionApproved = "auto:affiliate.commission_approved";
    public const string AffiliatePayoutCompleted = "auto:affiliate.payout_completed";
    public const string IncidentCriticalAlert = "auto:incident-alert";
    public const string PickupReschedule = "auto:pickup-reschedule";
    public const string BaristaKpiAutoLate = "auto:barista-kpi-late";
    public const string BaristaKpiManualLog = "auto:barista-kpi-log";
    public const string BaristaKpiWasteEvaluation = "auto:barista-kpi-waste";
    public const string BaristaKpiWeeklySummary = "auto:barista-kpi-weekly";
    public const string CustomerDemandNotify = "customer-demand";
    public const string OrderReady = "order-ready";
    public const string OrderPreparing = "order-preparing";
    public const string CustomerOtp = "customer-otp";
}

public sealed record SmsAutomationDecision(
    bool Allowed,
    bool BlockedByMaster,
    bool BlockedByQuietHours,
    string? Reason);

/// <summary>
/// Single source of truth consulted before EVERY automatic SMS send.
/// Enforces the master kill switch, per-automation toggle, and Tehran quiet hours.
/// </summary>
public interface ISmsAutomationGuard
{
    SmsAutomationPolicy GetPolicy();

    SmsAutomationDecision Evaluate(
        SmsAutomationKey key,
        bool ignoreQuietHours = false,
        DateTimeOffset? utcNow = null);

    bool IsAllowed(
        SmsAutomationKey key,
        bool ignoreQuietHours = false,
        DateTimeOffset? utcNow = null);
}

public sealed class SmsAutomationGuard(ISmsSettingsStore settingsStore) : ISmsAutomationGuard
{
    private static readonly TimeSpan TehranOffset = TimeSpan.FromHours(3.5);

    public SmsAutomationPolicy GetPolicy() => settingsStore.Get().EffectiveAutomations;

    public bool IsAllowed(
        SmsAutomationKey key,
        bool ignoreQuietHours = false,
        DateTimeOffset? utcNow = null) =>
        Evaluate(key, ignoreQuietHours, utcNow).Allowed;

    public SmsAutomationDecision Evaluate(
        SmsAutomationKey key,
        bool ignoreQuietHours = false,
        DateTimeOffset? utcNow = null)
    {
        var policy = GetPolicy();

        if (!policy.MasterEnabled)
        {
            return new SmsAutomationDecision(
                Allowed: false,
                BlockedByMaster: true,
                BlockedByQuietHours: false,
                Reason: "ارسال خودکار پیامک به‌صورت سراسری غیرفعال است.");
        }

        if (!IsRuleEnabled(policy, key))
        {
            return new SmsAutomationDecision(
                Allowed: false,
                BlockedByMaster: false,
                BlockedByQuietHours: false,
                Reason: "این سناریوی ارسال خودکار توسط مدیر غیرفعال شده است.");
        }

        if (!ignoreQuietHours && policy.RespectQuietHours && SubjectToQuietHours(key))
        {
            var now = utcNow ?? DateTimeOffset.UtcNow;
            if (IsInQuietHours(policy, now))
            {
                return new SmsAutomationDecision(
                    Allowed: false,
                    BlockedByMaster: false,
                    BlockedByQuietHours: true,
                    Reason: $"در بازهٔ سکوت شبانه ({policy.QuietHoursStart} تا {policy.QuietHoursEnd}) ارسال خودکار متوقف است.");
            }
        }

        return new SmsAutomationDecision(
            Allowed: true,
            BlockedByMaster: false,
            BlockedByQuietHours: false,
            Reason: null);
    }

    public static bool IsRuleEnabled(SmsAutomationPolicy policy, SmsAutomationKey key) => key switch
    {
        SmsAutomationKey.CustomerWinBack => policy.CustomerWinBackEnabled,
        SmsAutomationKey.AbandonedCart => policy.AbandonedCartEnabled,
        SmsAutomationKey.ContentCalendarReminders => policy.ContentCalendarRemindersEnabled,
        SmsAutomationKey.PostOrderCashback => policy.PostOrderCashbackEnabled,
        SmsAutomationKey.EquipmentMaintenance => policy.EquipmentMaintenanceEnabled,
        SmsAutomationKey.AffiliateAccountApproved => policy.AffiliateAccountApprovedEnabled,
        SmsAutomationKey.AffiliateOrderPending => policy.AffiliateOrderPendingEnabled,
        SmsAutomationKey.AffiliateCommissionApproved => policy.AffiliateCommissionApprovedEnabled,
        SmsAutomationKey.AffiliatePayoutCompleted => policy.AffiliatePayoutCompletedEnabled,
        SmsAutomationKey.IncidentCriticalAlert => policy.IncidentCriticalAlertEnabled,
        SmsAutomationKey.PickupReschedule => policy.PickupRescheduleEnabled,
        SmsAutomationKey.BaristaKpiAutoLate => policy.BaristaKpiAutoLateEnabled,
        SmsAutomationKey.BaristaKpiManualLog => policy.BaristaKpiManualLogEnabled,
        SmsAutomationKey.BaristaKpiWasteEvaluation => policy.BaristaKpiWasteEvaluationEnabled,
        SmsAutomationKey.BaristaKpiWeeklySummary => policy.BaristaKpiWeeklySummaryEnabled,
        _ => false
    };

    /// <summary>
    /// Scheduled marketing/reminder batches obey quiet hours. Instant operational alerts
    /// (critical incidents & customer-initiated pickup reschedule confirmations) are exempt
    /// so urgent alerts are never silently delayed overnight once explicitly enabled.
    /// </summary>
    public static bool SubjectToQuietHours(SmsAutomationKey key) => key switch
    {
        SmsAutomationKey.IncidentCriticalAlert => false,
        SmsAutomationKey.PickupReschedule => false,
        _ => true
    };

    public static bool IsInQuietHours(SmsAutomationPolicy policy, DateTimeOffset utcNow)
    {
        if (!policy.RespectQuietHours)
        {
            return false;
        }

        var startMinutes = ParseMinutes(policy.QuietHoursStart, 22 * 60);
        var endMinutes = ParseMinutes(policy.QuietHoursEnd, 9 * 60);
        if (startMinutes == endMinutes)
        {
            return false;
        }

        var tehran = utcNow.ToOffset(TehranOffset);
        var currentMinutes = tehran.Hour * 60 + tehran.Minute;

        // Overnight range (e.g. 22:00 -> 09:00)
        if (startMinutes > endMinutes)
        {
            return currentMinutes >= startMinutes || currentMinutes < endMinutes;
        }

        // Same-day range (e.g. 14:00 -> 16:00)
        return currentMinutes >= startMinutes && currentMinutes < endMinutes;
    }

    private static int ParseMinutes(string? hhmm, int fallback)
    {
        var normalized = SmsAutomationPolicy.NormalizeHHmm(hhmm, string.Empty);
        if (string.IsNullOrEmpty(normalized))
        {
            return fallback;
        }

        var parts = normalized.Split(':');
        return int.Parse(parts[0]) * 60 + int.Parse(parts[1]);
    }
}
