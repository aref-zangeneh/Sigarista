namespace Sugarista.Domain.MultiTenancy;

public enum TenantType
{
    /// <summary>
    /// The platform owner's own café (Sugarista). Always billing-exempt and isolated
    /// from subscription plans, order quotas, and suspension gates.
    /// </summary>
    PlatformOwner = 0,

    /// <summary>
    /// External customer café/restaurant operating under a subscription plan.
    /// </summary>
    Standard = 1,
}

public enum TenantStatus
{
    Provisioning = 0,
    Active = 1,
    Trial = 2,
    Suspended = 3,
}

public enum SubscriptionBillingCycle
{
    Weekly = 0,
    Monthly = 1,
    Yearly = 2,
}

public enum SubscriptionQuotaPeriod
{
    Weekly = 0,
    Monthly = 1,
}

public enum TenantSubscriptionStatus
{
    Active = 0,
    PastDue = 1,
    Expired = 2,
    Canceled = 3,
}

public enum SubscriptionInvoiceStatus
{
    Pending = 0,
    Paid = 1,
    Failed = 2,
    Refunded = 3,
}
