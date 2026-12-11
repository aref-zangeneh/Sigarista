using Sugarista.Domain.Common;

namespace Sugarista.Domain.MultiTenancy;

/// <summary>
/// SuperAdmin-configurable SaaS subscription plan. Every pricing, quota,
/// soft-block grace setting, and enabled module flag is editable at runtime.
/// </summary>
public sealed class SubscriptionPlan : BaseEntity
{
    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public long PriceToman { get; private set; }
    public SubscriptionBillingCycle BillingCycle { get; private set; } = SubscriptionBillingCycle.Monthly;

    /// <summary>
    /// Maximum orders allowed in each <see cref="QuotaPeriod"/>. Null means unlimited.
    /// </summary>
    public int? MaxOrdersPerPeriod { get; private set; }
    public SubscriptionQuotaPeriod QuotaPeriod { get; private set; } = SubscriptionQuotaPeriod.Weekly;

    /// <summary>
    /// Soft-block grace window (hours) during which POS stays operational after quota is reached.
    /// </summary>
    public int SoftBlockGraceHours { get; private set; } = 24;

    /// <summary>
    /// Soft-block extra POS orders allowed during the grace period.
    /// </summary>
    public int SoftBlockGraceOrders { get; private set; } = 10;

    /// <summary>
    /// JSON object of module feature flags (e.g. {"accounting":true,"hr":false,"sms":true}).
    /// </summary>
    public string EnabledFeaturesJson { get; private set; } = "{}";

    public bool IsDefaultFree { get; private set; }
    public bool IsActive { get; private set; } = true;
    public int DisplayOrder { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    private SubscriptionPlan()
    {
    }

    public static SubscriptionPlan Create(
        string code,
        string name,
        string? description,
        long priceToman,
        SubscriptionBillingCycle billingCycle,
        int? maxOrdersPerPeriod,
        SubscriptionQuotaPeriod quotaPeriod,
        int softBlockGraceHours,
        int softBlockGraceOrders,
        string enabledFeaturesJson,
        bool isDefaultFree,
        int displayOrder,
        DateTime utcNow)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (priceToman < 0) throw new ArgumentOutOfRangeException(nameof(priceToman));
        if (maxOrdersPerPeriod is < 0) throw new ArgumentOutOfRangeException(nameof(maxOrdersPerPeriod));
        if (softBlockGraceHours < 0) throw new ArgumentOutOfRangeException(nameof(softBlockGraceHours));
        if (softBlockGraceOrders < 0) throw new ArgumentOutOfRangeException(nameof(softBlockGraceOrders));

        return new SubscriptionPlan
        {
            Code = code.Trim().ToLowerInvariant(),
            Name = name.Trim(),
            Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
            PriceToman = priceToman,
            BillingCycle = billingCycle,
            MaxOrdersPerPeriod = maxOrdersPerPeriod,
            QuotaPeriod = quotaPeriod,
            SoftBlockGraceHours = softBlockGraceHours,
            SoftBlockGraceOrders = softBlockGraceOrders,
            EnabledFeaturesJson = string.IsNullOrWhiteSpace(enabledFeaturesJson) ? "{}" : enabledFeaturesJson.Trim(),
            IsDefaultFree = isDefaultFree,
            IsActive = true,
            DisplayOrder = displayOrder,
            CreatedAtUtc = utcNow,
            UpdatedAtUtc = utcNow,
        };
    }

    public void Update(
        string name,
        string? description,
        long priceToman,
        SubscriptionBillingCycle billingCycle,
        int? maxOrdersPerPeriod,
        SubscriptionQuotaPeriod quotaPeriod,
        int softBlockGraceHours,
        int softBlockGraceOrders,
        string enabledFeaturesJson,
        bool isDefaultFree,
        bool isActive,
        int displayOrder,
        DateTime utcNow)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (priceToman < 0) throw new ArgumentOutOfRangeException(nameof(priceToman));
        if (maxOrdersPerPeriod is < 0) throw new ArgumentOutOfRangeException(nameof(maxOrdersPerPeriod));
        if (softBlockGraceHours < 0) throw new ArgumentOutOfRangeException(nameof(softBlockGraceHours));
        if (softBlockGraceOrders < 0) throw new ArgumentOutOfRangeException(nameof(softBlockGraceOrders));

        Name = name.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        PriceToman = priceToman;
        BillingCycle = billingCycle;
        MaxOrdersPerPeriod = maxOrdersPerPeriod;
        QuotaPeriod = quotaPeriod;
        SoftBlockGraceHours = softBlockGraceHours;
        SoftBlockGraceOrders = softBlockGraceOrders;
        EnabledFeaturesJson = string.IsNullOrWhiteSpace(enabledFeaturesJson) ? "{}" : enabledFeaturesJson.Trim();
        IsDefaultFree = isDefaultFree;
        IsActive = isActive;
        DisplayOrder = displayOrder;
        UpdatedAtUtc = utcNow;
    }
}
