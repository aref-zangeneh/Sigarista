using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Sugarista.Application.Common.MultiTenancy;
using Sugarista.Domain.MultiTenancy;

namespace Sugarista.Infrastructure.MultiTenancy;

/// <summary>
/// Tracks and enforces weekly/monthly order quotas with Soft Block behavior:
/// - <c>PlatformOwner</c> / <c>IsBillingExempt</c> tenants bypass immediately (0 DB queries).
/// - Online Menu orders are soft-blocked as soon as the quota is reached.
/// - POS orders remain operational during the plan's configurable grace window
///   (<c>SoftBlockGraceHours</c> and <c>SoftBlockGraceOrders</c>) so a busy café
///   never locks up mid-rush.
/// </summary>
public sealed class TenantQuotaService : ITenantQuotaService
{
    private static readonly TimeSpan IranOffset = TimeSpan.FromHours(3.5);

    private readonly MasterDbContext _masterDb;
    private readonly ITenantContext _tenantContext;
    private readonly MultiTenancyOptions _options;

    public TenantQuotaService(
        MasterDbContext masterDb,
        ITenantContext tenantContext,
        IOptions<MultiTenancyOptions> options)
    {
        _masterDb = masterDb;
        _tenantContext = tenantContext;
        _options = options.Value;
    }

    public async Task<TenantQuotaDecision> EvaluateOrderCreationAsync(
        OrderQuotaChannel channel,
        CancellationToken cancellationToken = default)
    {
        if (!_options.Enabled || _tenantContext.IsPlatformOwner || _tenantContext.IsBillingExempt)
        {
            return TenantQuotaDecision.Exempt();
        }

        var now = DateTime.UtcNow;
        var tenantId = _tenantContext.Current.Id;

        var activeSub = await GetActiveSubscriptionAsync(tenantId, now, cancellationToken);
        if (activeSub?.Plan is null)
        {
            return new TenantQuotaDecision(
                Allowed: false,
                IsSoftBlockGrace: false,
                IsBillingExempt: false,
                BlockCode: "NO_ACTIVE_SUBSCRIPTION",
                MessageFa: "اشتراک فعالی برای این مجموعه ثبت نشده است. لطفاً از بخش «اشتراک و ارتقای پلن» پلن خود را فعال کنید.",
                UsedOrders: 0,
                MaxOrders: 0,
                GraceOrdersRemaining: 0,
                GraceEndsAtUtc: null,
                PlanName: null);
        }

        var plan = activeSub.Plan;
        var effectiveMax = activeSub.CustomOrderLimitOverride ?? plan.MaxOrdersPerPeriod;

        // Unlimited plan
        if (!effectiveMax.HasValue)
        {
            return new TenantQuotaDecision(
                Allowed: true,
                IsSoftBlockGrace: false,
                IsBillingExempt: false,
                BlockCode: null,
                MessageFa: null,
                UsedOrders: 0,
                MaxOrders: null,
                GraceOrdersRemaining: 0,
                GraceEndsAtUtc: null,
                PlanName: plan.Name);
        }

        var (windowStartUtc, windowEndUtc) = CalculateQuotaWindowUtc(plan.QuotaPeriod, now);
        var usage = await _masterDb.TenantUsageWindows
            .AsNoTracking()
            .FirstOrDefaultAsync(
                u => u.TenantId == tenantId && u.WindowStartUtc == windowStartUtc,
                cancellationToken);

        var usedOrders = usage?.OrdersCount ?? 0;
        var graceOrdersUsed = usage?.GraceOrdersUsed ?? 0;
        var graceStartedAt = usage?.GraceStartedAtUtc;

        if (usedOrders < effectiveMax.Value)
        {
            return new TenantQuotaDecision(
                Allowed: true,
                IsSoftBlockGrace: false,
                IsBillingExempt: false,
                BlockCode: null,
                MessageFa: null,
                UsedOrders: usedOrders,
                MaxOrders: effectiveMax.Value,
                GraceOrdersRemaining: Math.Max(0, plan.SoftBlockGraceOrders - graceOrdersUsed),
                GraceEndsAtUtc: graceStartedAt?.AddHours(plan.SoftBlockGraceHours),
                PlanName: plan.Name);
        }

        // Quota exceeded -> Soft Block rules
        if (channel == OrderQuotaChannel.OnlineMenu)
        {
            return new TenantQuotaDecision(
                Allowed: false,
                IsSoftBlockGrace: true,
                IsBillingExempt: false,
                BlockCode: "QUOTA_EXCEEDED_ONLINE",
                MessageFa: "سفارش آنلاین این مجموعه موقتاً به سقف سهمیه دوره رسیده است. لطفاً سفارش خود را حضوری در صندوق ثبت کنید.",
                UsedOrders: usedOrders,
                MaxOrders: effectiveMax.Value,
                GraceOrdersRemaining: Math.Max(0, plan.SoftBlockGraceOrders - graceOrdersUsed),
                GraceEndsAtUtc: graceStartedAt?.AddHours(plan.SoftBlockGraceHours),
                PlanName: plan.Name);
        }

        // POS Channel -> allow inside Soft Block Grace Window
        var graceEndsAt = (graceStartedAt ?? now).AddHours(plan.SoftBlockGraceHours);
        var withinTimeGrace = plan.SoftBlockGraceHours > 0 && now <= graceEndsAt;
        var withinOrderGrace = plan.SoftBlockGraceOrders > 0 && graceOrdersUsed < plan.SoftBlockGraceOrders;

        if (withinTimeGrace && withinOrderGrace)
        {
            return new TenantQuotaDecision(
                Allowed: true,
                IsSoftBlockGrace: true,
                IsBillingExempt: false,
                BlockCode: "SOFT_BLOCK_GRACE_ACTIVE",
                MessageFa: $"سهمیه دوره تکمیل شده است (حالت مهلت اضطراری POS: {plan.SoftBlockGraceOrders - graceOrdersUsed} سفارش باقی‌مانده). لطفاً هرچه سریع‌تر پلن را ارتقا دهید.",
                UsedOrders: usedOrders,
                MaxOrders: effectiveMax.Value,
                GraceOrdersRemaining: Math.Max(0, plan.SoftBlockGraceOrders - graceOrdersUsed),
                GraceEndsAtUtc: graceEndsAt,
                PlanName: plan.Name);
        }

        return new TenantQuotaDecision(
            Allowed: false,
            IsSoftBlockGrace: false,
            IsBillingExempt: false,
            BlockCode: "QUOTA_GRACE_EXHAUSTED",
            MessageFa: $"سقف سهمیه سفارش و مهلت اضطراری پلن «{plan.Name}» به پایان رسیده است. لطفاً از بخش اشتراک، پلن خود را ارتقا دهید.",
            UsedOrders: usedOrders,
            MaxOrders: effectiveMax.Value,
            GraceOrdersRemaining: 0,
            GraceEndsAtUtc: graceEndsAt,
            PlanName: plan.Name);
    }

    public async Task RecordOrderCreatedAsync(bool isGraceOrder, CancellationToken cancellationToken = default)
    {
        if (!_options.Enabled || _tenantContext.IsPlatformOwner || _tenantContext.IsBillingExempt)
        {
            return;
        }

        var now = DateTime.UtcNow;
        var tenantId = _tenantContext.Current.Id;
        var activeSub = await GetActiveSubscriptionAsync(tenantId, now, cancellationToken);
        var quotaPeriod = activeSub?.Plan?.QuotaPeriod ?? SubscriptionQuotaPeriod.Weekly;

        var (windowStartUtc, windowEndUtc) = CalculateQuotaWindowUtc(quotaPeriod, now);

        var usage = await _masterDb.TenantUsageWindows
            .FirstOrDefaultAsync(
                u => u.TenantId == tenantId && u.WindowStartUtc == windowStartUtc,
                cancellationToken);

        if (usage is null)
        {
            usage = TenantUsageWindow.Create(tenantId, windowStartUtc, windowEndUtc, now);
            _masterDb.TenantUsageWindows.Add(usage);
        }

        usage.IncrementOrder(isGraceOrder, now);
        await _masterDb.SaveChangesAsync(cancellationToken);
    }

    public async Task<TenantSubscriptionSummary> GetCurrentSummaryAsync(CancellationToken cancellationToken = default)
    {
        var allFeaturesEnabled = SaasFeatureCatalog.All.ToDictionary(f => f.Key, _ => true, StringComparer.OrdinalIgnoreCase);

        if (!_options.Enabled || _tenantContext.IsPlatformOwner || _tenantContext.IsBillingExempt)
        {
            return new TenantSubscriptionSummary(
                IsPlatformOwner: _tenantContext.IsPlatformOwner,
                IsBillingExempt: true,
                PlanCode: "platform-owner",
                PlanName: "مالک پلتفرم (نامحدود و معاف از اشتراک)",
                PriceToman: 0,
                QuotaPeriod: null,
                MaxOrdersPerPeriod: null,
                UsedOrdersInPeriod: 0,
                SoftBlockGraceHours: 0,
                SoftBlockGraceOrders: 0,
                GraceOrdersUsed: 0,
                GraceStartedAtUtc: null,
                WindowStartUtc: null,
                WindowEndUtc: null,
                SubscriptionEndsAtUtc: null,
                IsSoftBlocked: false,
                IsHardBlocked: false,
                EnabledFeatures: allFeaturesEnabled);
        }

        var now = DateTime.UtcNow;
        var tenantId = _tenantContext.Current.Id;
        var activeSub = await GetActiveSubscriptionAsync(tenantId, now, cancellationToken);
        var plan = activeSub?.Plan;

        if (activeSub is null || plan is null)
        {
            return new TenantSubscriptionSummary(
                IsPlatformOwner: false,
                IsBillingExempt: false,
                PlanCode: null,
                PlanName: null,
                PriceToman: 0,
                QuotaPeriod: null,
                MaxOrdersPerPeriod: 0,
                UsedOrdersInPeriod: 0,
                SoftBlockGraceHours: 0,
                SoftBlockGraceOrders: 0,
                GraceOrdersUsed: 0,
                GraceStartedAtUtc: null,
                WindowStartUtc: null,
                WindowEndUtc: null,
                SubscriptionEndsAtUtc: null,
                IsSoftBlocked: true,
                IsHardBlocked: true,
                EnabledFeatures: SaasFeatureCatalog.ParseFeatures(null));
        }

        var effectiveMax = activeSub.CustomOrderLimitOverride ?? plan.MaxOrdersPerPeriod;
        var (windowStartUtc, windowEndUtc) = CalculateQuotaWindowUtc(plan.QuotaPeriod, now);
        var usage = await _masterDb.TenantUsageWindows
            .AsNoTracking()
            .FirstOrDefaultAsync(
                u => u.TenantId == tenantId && u.WindowStartUtc == windowStartUtc,
                cancellationToken);

        var used = usage?.OrdersCount ?? 0;
        var graceUsed = usage?.GraceOrdersUsed ?? 0;
        var graceStart = usage?.GraceStartedAtUtc;

        var quotaReached = effectiveMax.HasValue && used >= effectiveMax.Value;
        var graceExhausted = quotaReached &&
            (plan.SoftBlockGraceOrders <= 0 ||
             graceUsed >= plan.SoftBlockGraceOrders ||
             (graceStart.HasValue && now > graceStart.Value.AddHours(plan.SoftBlockGraceHours)));

        return new TenantSubscriptionSummary(
            IsPlatformOwner: false,
            IsBillingExempt: false,
            PlanCode: plan.Code,
            PlanName: plan.Name,
            PriceToman: plan.PriceToman,
            QuotaPeriod: plan.QuotaPeriod.ToString(),
            MaxOrdersPerPeriod: effectiveMax,
            UsedOrdersInPeriod: used,
            SoftBlockGraceHours: plan.SoftBlockGraceHours,
            SoftBlockGraceOrders: plan.SoftBlockGraceOrders,
            GraceOrdersUsed: graceUsed,
            GraceStartedAtUtc: graceStart,
            WindowStartUtc: windowStartUtc,
            WindowEndUtc: windowEndUtc,
            SubscriptionEndsAtUtc: activeSub.EndsAtUtc,
            IsSoftBlocked: quotaReached && !graceExhausted,
            IsHardBlocked: graceExhausted,
            EnabledFeatures: SaasFeatureCatalog.ParseFeatures(plan.EnabledFeaturesJson));
    }

    /// <summary>
    /// Computes the quota window in UTC.
    /// Weekly windows align to the Iranian week (Saturday 00:00 IRST → next Saturday 00:00 IRST).
    /// </summary>
    public static (DateTime WindowStartUtc, DateTime WindowEndUtc) CalculateQuotaWindowUtc(
        SubscriptionQuotaPeriod period,
        DateTime utcNow)
    {
        var iranNow = utcNow + IranOffset;
        if (period == SubscriptionQuotaPeriod.Monthly)
        {
            var monthStartIran = new DateTime(iranNow.Year, iranNow.Month, 1, 0, 0, 0, DateTimeKind.Unspecified);
            var monthEndIran = monthStartIran.AddMonths(1);
            return (
                DateTime.SpecifyKind(monthStartIran - IranOffset, DateTimeKind.Utc),
                DateTime.SpecifyKind(monthEndIran - IranOffset, DateTimeKind.Utc));
        }

        // Iranian week starts on Saturday (DayOfWeek.Saturday == 6)
        var daysSinceSaturday = ((int)iranNow.DayOfWeek - (int)DayOfWeek.Saturday + 7) % 7;
        var weekStartIran = iranNow.Date.AddDays(-daysSinceSaturday);
        var weekEndIran = weekStartIran.AddDays(7);
        return (
            DateTime.SpecifyKind(weekStartIran - IranOffset, DateTimeKind.Utc),
            DateTime.SpecifyKind(weekEndIran - IranOffset, DateTimeKind.Utc));
    }

    private async Task<TenantSubscription?> GetActiveSubscriptionAsync(
        Guid tenantId,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        return await _masterDb.TenantSubscriptions
            .AsNoTracking()
            .Include(s => s.Plan)
            .Where(s => s.TenantId == tenantId &&
                        s.Status == TenantSubscriptionStatus.Active &&
                        (!s.EndsAtUtc.HasValue || s.EndsAtUtc.Value >= utcNow))
            .OrderByDescending(s => s.CreatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);
    }
}
