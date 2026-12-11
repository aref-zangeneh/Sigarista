using Sugarista.Domain.Common;

namespace Sugarista.Domain.MultiTenancy;

/// <summary>
/// Master Control Plane representation of a café/restaurant tenant.
/// Stored exclusively in the separate <c>sugarista_master</c> database.
/// </summary>
public sealed class Tenant : BaseEntity
{
    public string Slug { get; private set; } = string.Empty;
    public string DisplayName { get; private set; } = string.Empty;
    public string DatabaseName { get; private set; } = string.Empty;
    public TenantType TenantType { get; private set; } = TenantType.Standard;
    public bool IsBillingExempt { get; private set; }
    public TenantStatus Status { get; private set; } = TenantStatus.Provisioning;
    public string PrintAgentApiKey { get; private set; } = string.Empty;
    public string? OwnerContactPhone { get; private set; }
    public string? Notes { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    public ICollection<TenantDomain> Domains { get; private set; } = new List<TenantDomain>();
    public ICollection<TenantSubscription> Subscriptions { get; private set; } = new List<TenantSubscription>();
    public ICollection<TenantUsageWindow> UsageWindows { get; private set; } = new List<TenantUsageWindow>();
    public ICollection<SubscriptionInvoice> Invoices { get; private set; } = new List<SubscriptionInvoice>();

    private Tenant()
    {
    }

    public static Tenant CreatePlatformOwner(
        string slug,
        string displayName,
        string databaseName,
        string printAgentApiKey,
        DateTime utcNow)
    {
        var normalizedSlug = NormalizeSlug(slug);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);

        return new Tenant
        {
            Slug = normalizedSlug,
            DisplayName = displayName.Trim(),
            DatabaseName = databaseName.Trim(),
            TenantType = TenantType.PlatformOwner,
            IsBillingExempt = true,
            Status = TenantStatus.Active,
            PrintAgentApiKey = string.IsNullOrWhiteSpace(printAgentApiKey)
                ? GenerateApiKey()
                : printAgentApiKey.Trim(),
            CreatedAtUtc = utcNow,
            UpdatedAtUtc = utcNow,
        };
    }

    public static Tenant CreateStandard(
        string slug,
        string displayName,
        string databaseName,
        string? ownerContactPhone,
        DateTime utcNow)
    {
        var normalizedSlug = NormalizeSlug(slug);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);

        return new Tenant
        {
            Slug = normalizedSlug,
            DisplayName = displayName.Trim(),
            DatabaseName = databaseName.Trim(),
            TenantType = TenantType.Standard,
            IsBillingExempt = false,
            Status = TenantStatus.Provisioning,
            PrintAgentApiKey = GenerateApiKey(),
            OwnerContactPhone = string.IsNullOrWhiteSpace(ownerContactPhone) ? null : ownerContactPhone.Trim(),
            CreatedAtUtc = utcNow,
            UpdatedAtUtc = utcNow,
        };
    }

    public void Activate(DateTime utcNow)
    {
        Status = TenantStatus.Active;
        UpdatedAtUtc = utcNow;
    }

    public void Suspend(string? reason, DateTime utcNow)
    {
        if (TenantType == TenantType.PlatformOwner)
        {
            throw new InvalidOperationException("PlatformOwner tenant cannot be suspended.");
        }

        Status = TenantStatus.Suspended;
        if (!string.IsNullOrWhiteSpace(reason))
        {
            Notes = reason.Trim();
        }

        UpdatedAtUtc = utcNow;
    }

    public void SetBillingExempt(bool isExempt, DateTime utcNow)
    {
        if (TenantType == TenantType.PlatformOwner && !isExempt)
        {
            throw new InvalidOperationException("PlatformOwner tenant is always billing-exempt.");
        }

        IsBillingExempt = isExempt;
        UpdatedAtUtc = utcNow;
    }

    public void RotatePrintAgentApiKey(DateTime utcNow)
    {
        PrintAgentApiKey = GenerateApiKey();
        UpdatedAtUtc = utcNow;
    }

    public void UpdateDetails(string displayName, string? ownerContactPhone, string? notes, DateTime utcNow)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        DisplayName = displayName.Trim();
        OwnerContactPhone = string.IsNullOrWhiteSpace(ownerContactPhone) ? null : ownerContactPhone.Trim();
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        UpdatedAtUtc = utcNow;
    }

    public static string NormalizeSlug(string slug)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(slug);
        var normalized = slug.Trim().ToLowerInvariant();
        foreach (var ch in normalized)
        {
            if (!((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9') || ch == '-'))
            {
                throw new ArgumentException($"Invalid tenant slug '{slug}'. Only lowercase letters, digits, and '-' are allowed.", nameof(slug));
            }
        }

        if (normalized.StartsWith('-') || normalized.EndsWith('-'))
        {
            throw new ArgumentException($"Tenant slug '{slug}' cannot start or end with '-'.", nameof(slug));
        }

        return normalized;
    }

    private static string GenerateApiKey() => $"sg-pa-{Guid.NewGuid():N}";
}
