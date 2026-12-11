namespace Sugarista.Application.Common.MultiTenancy;

/// <summary>
/// Configuration for Multi-Tenant SaaS mode (<c>MultiTenancy</c> section).
/// Defaults to <see cref="Enabled"/> = <c>false</c> so existing single-tenant
/// production deployments continue running untouched until explicitly enabled.
/// </summary>
public sealed class MultiTenancyOptions
{
    public const string SectionName = "MultiTenancy";

    /// <summary>
    /// Enables multi-tenant host resolution, Master Control Plane DB, and per-tenant
    /// PostgreSQL data sources. When false, the application runs identically to
    /// single-tenant mode with Sugarista as the PlatformOwner.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Base domain for automatic wildcard subdomains (e.g. <c>sugarista.ir</c> →
    /// <c>cafex.sugarista.ir</c>). Custom domains are matched explicitly via <c>TenantDomains</c>.
    /// </summary>
    public string BaseDomain { get; set; } = "sugarista.ir";

    /// <summary>
    /// Separate PostgreSQL database name for the SaaS Control Plane
    /// (Tenants, Domains, Plans, Subscriptions, UsageWindows, Invoices, SuperAdmins).
    /// </summary>
    public string MasterDatabaseName { get; set; } = "sugarista_master";

    /// <summary>
    /// Optional explicit connection string for the Master Control Plane DB.
    /// If omitted, derived automatically from the primary PostgreSQL server credentials
    /// with <see cref="MasterDatabaseName"/>.
    /// </summary>
    public string? MasterConnectionString { get; set; }

    public string OwnerSlug { get; set; } = "sugarista";
    public string OwnerDisplayName { get; set; } = "شوگاریستا";

    /// <summary>
    /// Maximum PostgreSQL connections pooled per standard tenant (tuned for ~20 cafes on 1 VPS).
    /// </summary>
    public int MaxPoolSizePerTenant { get; set; } = 6;

    /// <summary>
    /// Idle connection lifetime in seconds for tenant pools to keep VPS RAM lean.
    /// </summary>
    public int ConnectionIdleLifetimeSeconds { get; set; } = 60;

    /// <summary>
    /// Sliding cache TTL (seconds) for hostname-to-tenant lookups.
    /// </summary>
    public int CacheDurationSeconds { get; set; } = 30;
}
