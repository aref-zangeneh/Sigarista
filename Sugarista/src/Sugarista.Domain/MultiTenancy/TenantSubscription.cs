using Sugarista.Domain.Common;

namespace Sugarista.Domain.MultiTenancy;

public sealed class TenantSubscription : BaseEntity
{
    public Guid TenantId { get; private set; }
    public Guid PlanId { get; private set; }
    public TenantSubscriptionStatus Status { get; private set; } = TenantSubscriptionStatus.Active;
    public DateTime StartsAtUtc { get; private set; }
    public DateTime? EndsAtUtc { get; private set; }
    public int? CustomOrderLimitOverride { get; private set; }
    public string? Notes { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    public Tenant Tenant { get; private set; } = null!;
    public SubscriptionPlan Plan { get; private set; } = null!;

    private TenantSubscription()
    {
    }

    public static TenantSubscription Create(
        Guid tenantId,
        Guid planId,
        DateTime startsAtUtc,
        DateTime? endsAtUtc,
        int? customOrderLimitOverride,
        string? notes,
        DateTime utcNow)
    {
        return new TenantSubscription
        {
            TenantId = tenantId,
            PlanId = planId,
            Status = TenantSubscriptionStatus.Active,
            StartsAtUtc = startsAtUtc,
            EndsAtUtc = endsAtUtc,
            CustomOrderLimitOverride = customOrderLimitOverride,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            CreatedAtUtc = utcNow,
            UpdatedAtUtc = utcNow,
        };
    }

    public void MarkStatus(TenantSubscriptionStatus status, DateTime utcNow)
    {
        Status = status;
        UpdatedAtUtc = utcNow;
    }

    public void Extend(DateTime newEndsAtUtc, DateTime utcNow)
    {
        EndsAtUtc = newEndsAtUtc;
        Status = TenantSubscriptionStatus.Active;
        UpdatedAtUtc = utcNow;
    }
}

public sealed class TenantUsageWindow : BaseEntity
{
    public Guid TenantId { get; private set; }
    public DateTime WindowStartUtc { get; private set; }
    public DateTime WindowEndUtc { get; private set; }
    public int OrdersCount { get; private set; }
    public DateTime? GraceStartedAtUtc { get; private set; }
    public int GraceOrdersUsed { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    public Tenant Tenant { get; private set; } = null!;

    private TenantUsageWindow()
    {
    }

    public static TenantUsageWindow Create(
        Guid tenantId,
        DateTime windowStartUtc,
        DateTime windowEndUtc,
        DateTime utcNow)
    {
        return new TenantUsageWindow
        {
            TenantId = tenantId,
            WindowStartUtc = windowStartUtc,
            WindowEndUtc = windowEndUtc,
            OrdersCount = 0,
            GraceOrdersUsed = 0,
            UpdatedAtUtc = utcNow,
        };
    }

    public void IncrementOrder(bool isGraceOrder, DateTime utcNow)
    {
        OrdersCount++;
        if (isGraceOrder)
        {
            GraceStartedAtUtc ??= utcNow;
            GraceOrdersUsed++;
        }

        UpdatedAtUtc = utcNow;
    }
}

public sealed class SubscriptionInvoice : BaseEntity
{
    public Guid TenantId { get; private set; }
    public Guid PlanId { get; private set; }
    public Guid? SubscriptionId { get; private set; }
    public long AmountToman { get; private set; }
    public SubscriptionInvoiceStatus Status { get; private set; } = SubscriptionInvoiceStatus.Pending;
    public string GatewayName { get; private set; } = "Mock";
    public string Authority { get; private set; } = string.Empty;
    public string? RefId { get; private set; }
    public DateTime? PaidAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    public Tenant Tenant { get; private set; } = null!;
    public SubscriptionPlan Plan { get; private set; } = null!;

    private SubscriptionInvoice()
    {
    }

    public static SubscriptionInvoice CreatePending(
        Guid tenantId,
        Guid planId,
        long amountToman,
        string gatewayName,
        string authority,
        DateTime utcNow)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(authority);
        return new SubscriptionInvoice
        {
            TenantId = tenantId,
            PlanId = planId,
            AmountToman = amountToman,
            Status = SubscriptionInvoiceStatus.Pending,
            GatewayName = string.IsNullOrWhiteSpace(gatewayName) ? "Mock" : gatewayName.Trim(),
            Authority = authority.Trim(),
            CreatedAtUtc = utcNow,
        };
    }

    public void MarkPaid(string refId, Guid subscriptionId, DateTime utcNow)
    {
        if (Status == SubscriptionInvoiceStatus.Paid)
        {
            return; // idempotent
        }

        Status = SubscriptionInvoiceStatus.Paid;
        RefId = refId.Trim();
        SubscriptionId = subscriptionId;
        PaidAtUtc = utcNow;
    }

    public void MarkFailed()
    {
        if (Status == SubscriptionInvoiceStatus.Pending)
        {
            Status = SubscriptionInvoiceStatus.Failed;
        }
    }
}

public sealed class SuperAdminUser : BaseEntity
{
    public string Username { get; private set; } = string.Empty;
    public string DisplayName { get; private set; } = string.Empty;
    public string PasswordHash { get; private set; } = string.Empty;
    public bool IsActive { get; private set; } = true;
    public DateTime? LastLoginAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    private SuperAdminUser()
    {
    }

    public static SuperAdminUser Create(
        string username,
        string displayName,
        string passwordHash,
        DateTime utcNow)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(username);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);

        return new SuperAdminUser
        {
            Username = username.Trim().ToLowerInvariant(),
            DisplayName = displayName.Trim(),
            PasswordHash = passwordHash,
            IsActive = true,
            CreatedAtUtc = utcNow,
        };
    }

    public void RecordLogin(DateTime utcNow) => LastLoginAtUtc = utcNow;
}
