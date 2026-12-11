namespace Sugarista.Application.Common.MultiTenancy;

/// <summary>
/// Scoped holder for the active request's resolved tenant.
/// </summary>
public interface ITenantContext
{
    TenantInfo Current { get; }
    bool IsResolved { get; }
    bool IsPlatformOwner { get; }
    bool IsBillingExempt { get; }
    void SetTenant(TenantInfo tenant);
}

/// <summary>
/// Resolves an incoming HTTP <c>Host</c> header (subdomain or custom domain) or TenantId
/// into a cached <see cref="TenantInfo"/> from the Master Control Plane DB.
/// </summary>
public interface ITenantResolver
{
    Task<TenantInfo?> ResolveByHostAsync(string? host, CancellationToken cancellationToken = default);
    Task<TenantInfo?> ResolveByIdAsync(Guid tenantId, CancellationToken cancellationToken = default);
    Task<TenantInfo> GetPlatformOwnerAsync(CancellationToken cancellationToken = default);
    void InvalidateCache(string? hostname = null, Guid? tenantId = null);
}
