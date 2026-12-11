using Sugarista.Domain.MultiTenancy;

namespace Sugarista.Application.Common.MultiTenancy;

/// <summary>
/// Immutable snapshot of the resolved tenant for the active HTTP request or background job scope.
/// </summary>
public sealed record TenantInfo(
    Guid Id,
    string Slug,
    string DisplayName,
    string DatabaseName,
    TenantType TenantType,
    bool IsBillingExempt,
    TenantStatus Status,
    string PrintAgentApiKey)
{
    public static readonly Guid DefaultOwnerId = new("00000000-0000-0000-0000-000000000001");

    public bool IsPlatformOwner => TenantType == TenantType.PlatformOwner;
    public bool IsSuspended => Status == TenantStatus.Suspended && !IsPlatformOwner;

    /// <summary>
    /// Safe fallback used in single-tenant mode or before Master DB initialization.
    /// Guarantees Sugarista's production flow is always treated as billing-exempt PlatformOwner.
    /// </summary>
    public static TenantInfo CreatePlatformOwnerFallback(
        string slug = "sugarista",
        string displayName = "شوگاریستا",
        string databaseName = "sugarista",
        string printAgentApiKey = "")
        => new(
            DefaultOwnerId,
            slug,
            displayName,
            databaseName,
            TenantType.PlatformOwner,
            IsBillingExempt: true,
            TenantStatus.Active,
            printAgentApiKey);

    public static TenantInfo FromEntity(Tenant tenant)
        => new(
            tenant.Id,
            tenant.Slug,
            tenant.DisplayName,
            tenant.DatabaseName,
            tenant.TenantType,
            tenant.IsBillingExempt,
            tenant.Status,
            tenant.PrintAgentApiKey);
}

public static class TenantClaimTypes
{
    public const string TenantId = "tenant_id";
    public const string TenantSlug = "tenant_slug";
}
