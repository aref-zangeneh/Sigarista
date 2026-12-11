using Microsoft.Extensions.Options;
using Sugarista.Application.Common.MultiTenancy;

namespace Sugarista.Infrastructure.MultiTenancy;

/// <summary>
/// Scoped per-request tenant context. Safely defaults to the billing-exempt
/// <c>PlatformOwner</c> fallback when multi-tenancy is disabled or before resolution.
/// </summary>
public sealed class TenantContext : ITenantContext
{
    private TenantInfo _current;

    public TenantContext(IOptions<MultiTenancyOptions> options)
    {
        var opt = options.Value;
        _current = TenantInfo.CreatePlatformOwnerFallback(
            slug: opt.OwnerSlug,
            displayName: opt.OwnerDisplayName);
    }

    public TenantInfo Current => _current;
    public bool IsResolved { get; private set; }
    public bool IsPlatformOwner => _current.IsPlatformOwner;
    public bool IsBillingExempt => _current.IsBillingExempt || _current.IsPlatformOwner;

    public void SetTenant(TenantInfo tenant)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        _current = tenant;
        IsResolved = true;
    }
}
