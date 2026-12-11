namespace Sugarista.Application.Common.MultiTenancy;

public enum OrderQuotaChannel
{
    OnlineMenu = 0,
    Pos = 1,
}

public sealed record TenantQuotaDecision(
    bool Allowed,
    bool IsSoftBlockGrace,
    bool IsBillingExempt,
    string? BlockCode,
    string? MessageFa,
    int UsedOrders,
    int? MaxOrders,
    int GraceOrdersRemaining,
    DateTime? GraceEndsAtUtc,
    string? PlanName)
{
    public static TenantQuotaDecision Exempt() => new(
        Allowed: true,
        IsSoftBlockGrace: false,
        IsBillingExempt: true,
        BlockCode: null,
        MessageFa: null,
        UsedOrders: 0,
        MaxOrders: null,
        GraceOrdersRemaining: 0,
        GraceEndsAtUtc: null,
        PlanName: null);
}

public sealed record TenantSubscriptionSummary(
    bool IsPlatformOwner,
    bool IsBillingExempt,
    string? PlanCode,
    string? PlanName,
    long PriceToman,
    string? QuotaPeriod,
    int? MaxOrdersPerPeriod,
    int UsedOrdersInPeriod,
    int SoftBlockGraceHours,
    int SoftBlockGraceOrders,
    int GraceOrdersUsed,
    DateTime? GraceStartedAtUtc,
    DateTime? WindowStartUtc,
    DateTime? WindowEndUtc,
    DateTime? SubscriptionEndsAtUtc,
    bool IsSoftBlocked,
    bool IsHardBlocked,
    Dictionary<string, bool> EnabledFeatures);

/// <summary>
/// Evaluates and tracks weekly/monthly order quotas with Soft Block support.
/// Always bypasses with zero DB overhead for <c>PlatformOwner</c> / billing-exempt tenants.
/// </summary>
public interface ITenantQuotaService
{
    Task<TenantQuotaDecision> EvaluateOrderCreationAsync(
        OrderQuotaChannel channel,
        CancellationToken cancellationToken = default);

    Task RecordOrderCreatedAsync(
        bool isGraceOrder,
        CancellationToken cancellationToken = default);

    Task<TenantSubscriptionSummary> GetCurrentSummaryAsync(
        CancellationToken cancellationToken = default);
}
