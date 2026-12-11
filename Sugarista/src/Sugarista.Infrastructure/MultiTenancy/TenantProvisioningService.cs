using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using Sugarista.Application.Common.MultiTenancy;
using Sugarista.Domain.MultiTenancy;
using Sugarista.Infrastructure.Data;

namespace Sugarista.Infrastructure.MultiTenancy;

/// <summary>
/// Handles one-click provisioning of a new isolated café/restaurant tenant:
/// 1. Validates slug, database name, and domains in <see cref="MasterDbContext"/>.
/// 2. Creates a dedicated PostgreSQL database (<c>sugarista_tenant_{slug}</c>).
/// 3. Runs EF Core migrations &amp; clean initial seed (roles, chart of accounts,
///    site settings, initial admin user) inside an isolated tenant scope.
/// 4. Assigns the chosen (or default free) subscription plan and activates the tenant.
///
/// Safety: NEVER modifies Sugarista's existing production database.
/// </summary>
public sealed class TenantProvisioningService
{
    private readonly MasterDbContext _masterDb;
    private readonly TenantDataSourcePool _pool;
    private readonly ITenantResolver _resolver;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly MultiTenancyOptions _options;
    private readonly ILogger<TenantProvisioningService> _logger;

    public TenantProvisioningService(
        MasterDbContext masterDb,
        TenantDataSourcePool pool,
        ITenantResolver resolver,
        IServiceScopeFactory scopeFactory,
        IOptions<MultiTenancyOptions> options,
        ILogger<TenantProvisioningService> logger)
    {
        _masterDb = masterDb;
        _pool = pool;
        _resolver = resolver;
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<Tenant> ProvisionNewTenantAsync(
        ProvisionTenantRequest request,
        CancellationToken cancellationToken = default)
    {
        var normalizedSlug = Tenant.NormalizeSlug(request.Slug);
        if (string.IsNullOrWhiteSpace(request.DisplayName))
        {
            throw new InvalidOperationException("نام کافه یا رستوران الزامی است.");
        }

        if (string.IsNullOrWhiteSpace(request.InitialAdminUsername) ||
            string.IsNullOrWhiteSpace(request.InitialAdminPassword) ||
            request.InitialAdminPassword.Trim().Length < 6)
        {
            throw new InvalidOperationException("نام کاربری و رمز عبور حداقل ۶ کاراکتری برای مدیر اول الزامی است.");
        }

        var slugExists = await _masterDb.Tenants.AnyAsync(t => t.Slug == normalizedSlug, cancellationToken);
        if (slugExists)
        {
            throw new InvalidOperationException($"شناسه (Slug) «{normalizedSlug}» قبلاً ثبت شده است.");
        }

        var databaseName = BuildDatabaseName(normalizedSlug);
        var dbNameExists = await _masterDb.Tenants.AnyAsync(t => t.DatabaseName == databaseName, cancellationToken);
        if (dbNameExists)
        {
            throw new InvalidOperationException($"دیتابیس «{databaseName}» قبلاً برای تننت دیگری ثبت شده است.");
        }

        var utcNow = DateTime.UtcNow;
        var baseDomain = TenantResolver.NormalizeHost(_options.BaseDomain);
        var subdomainHost = string.IsNullOrWhiteSpace(baseDomain)
            ? $"{normalizedSlug}.local"
            : $"{normalizedSlug}.{baseDomain}";

        var domainsToRegister = new List<(string Host, bool IsPrimary, bool IsVerified)>
        {
            (subdomainHost, true, true),
        };

        if (!string.IsNullOrWhiteSpace(request.CustomDomain))
        {
            var customHost = TenantDomain.NormalizeHostname(request.CustomDomain);
            if (!string.Equals(customHost, subdomainHost, StringComparison.OrdinalIgnoreCase))
            {
                domainsToRegister.Add((customHost, false, false));
            }
        }

        foreach (var (host, _, _) in domainsToRegister)
        {
            var hostTaken = await _masterDb.TenantDomains.AnyAsync(d => d.Hostname == host, cancellationToken);
            if (hostTaken)
            {
                throw new InvalidOperationException($"دامنه «{host}» قبلاً به تننت دیگری متصل است.");
            }
        }

        // Resolve initial subscription plan (unless billing-exempt)
        SubscriptionPlan? plan = null;
        if (!request.IsBillingExempt)
        {
            plan = request.PlanId.HasValue
                ? await _masterDb.SubscriptionPlans.FirstOrDefaultAsync(p => p.Id == request.PlanId.Value, cancellationToken)
                : await _masterDb.SubscriptionPlans
                    .OrderByDescending(p => p.IsDefaultFree)
                    .ThenBy(p => p.DisplayOrder)
                    .FirstOrDefaultAsync(p => p.IsActive, cancellationToken);
        }

        // 1. Create Tenant record in Provisioning state
        var tenant = Tenant.CreateStandard(
            normalizedSlug,
            request.DisplayName,
            databaseName,
            request.OwnerContactPhone,
            utcNow);

        if (request.IsBillingExempt)
        {
            tenant.SetBillingExempt(true, utcNow);
        }

        _masterDb.Tenants.Add(tenant);
        foreach (var (host, isPrimary, isVerified) in domainsToRegister)
        {
            _masterDb.TenantDomains.Add(TenantDomain.Create(tenant.Id, host, isPrimary, isVerified, utcNow));
        }

        await _masterDb.SaveChangesAsync(cancellationToken);

        // 2. Create isolated PostgreSQL database and run migrations + clean seed
        try
        {
            await CreatePostgresDatabaseIfNotExistsAsync(databaseName, cancellationToken);

            var tenantInfo = TenantInfo.FromEntity(tenant);
            await using var scope = _scopeFactory.CreateAsyncScope();
            var tenantContext = scope.ServiceProvider.GetRequiredService<ITenantContext>();
            tenantContext.SetTenant(tenantInfo);

            var seeder = scope.ServiceProvider.GetRequiredService<ApplicationDbContextSeeder>();
            await seeder.SeedForNewTenantAsync(
                adminUsername: request.InitialAdminUsername.Trim(),
                adminDisplayName: string.IsNullOrWhiteSpace(request.InitialAdminDisplayName)
                    ? request.DisplayName.Trim()
                    : request.InitialAdminDisplayName.Trim(),
                adminPassword: request.InitialAdminPassword.Trim(),
                cafeDisplayName: request.DisplayName.Trim(),
                cancellationToken: cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Provisioning failed for tenant '{Slug}' (DB: {Database}).", normalizedSlug, databaseName);
            throw new InvalidOperationException($"خطا در راه‌اندازی دیتابیس تننت «{normalizedSlug}»: {ex.Message}", ex);
        }

        // 3. Assign initial subscription & activate tenant
        if (plan is not null && !tenant.IsBillingExempt)
        {
            DateTime? endsAt = plan.PriceToman == 0
                ? null
                : plan.BillingCycle switch
                {
                    SubscriptionBillingCycle.Weekly => utcNow.AddDays(7),
                    SubscriptionBillingCycle.Monthly => utcNow.AddMonths(1),
                    SubscriptionBillingCycle.Yearly => utcNow.AddYears(1),
                    _ => utcNow.AddMonths(1),
                };

            _masterDb.TenantSubscriptions.Add(TenantSubscription.Create(
                tenant.Id,
                plan.Id,
                startsAtUtc: utcNow,
                endsAtUtc: endsAt,
                customOrderLimitOverride: null,
                notes: "فعال‌سازی اولیه هنگام ساخت تننت",
                utcNow: utcNow));
        }

        tenant.Activate(DateTime.UtcNow);
        await _masterDb.SaveChangesAsync(cancellationToken);

        foreach (var (host, _, _) in domainsToRegister)
        {
            _resolver.InvalidateCache(host, tenant.Id);
        }

        _logger.LogInformation(
            "Provisioned new isolated tenant '{Slug}' (DB: {Database}, Subdomain: {Subdomain}).",
            tenant.Slug,
            tenant.DatabaseName,
            subdomainHost);

        return tenant;
    }

    public static string BuildDatabaseName(string normalizedSlug)
        => $"sugarista_tenant_{normalizedSlug.Replace('-', '_')}";

    private async Task CreatePostgresDatabaseIfNotExistsAsync(string databaseName, CancellationToken cancellationToken)
    {
        var adminConnStr = _pool.BuildAdminServerConnectionString()
            ?? throw new InvalidOperationException("اتصال اصلی PostgreSQL تنظیم نشده است.");

        if (!databaseName.All(c => (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_'))
        {
            throw new InvalidOperationException($"نام دیتابیس نامعتبر است: {databaseName}");
        }

        await using var conn = new NpgsqlConnection(adminConnStr);
        await conn.OpenAsync(cancellationToken);

        await using var existsCmd = new NpgsqlCommand(
            "SELECT 1 FROM pg_database WHERE datname = @name",
            conn);
        existsCmd.Parameters.AddWithValue("name", databaseName);

        if (await existsCmd.ExecuteScalarAsync(cancellationToken) is null)
        {
            await using var createCmd = new NpgsqlCommand($"CREATE DATABASE \"{databaseName}\";", conn);
            await createCmd.ExecuteNonQueryAsync(cancellationToken);
        }
    }
}

public sealed record ProvisionTenantRequest(
    string Slug,
    string DisplayName,
    string InitialAdminUsername,
    string? InitialAdminDisplayName,
    string InitialAdminPassword,
    string? OwnerContactPhone,
    string? CustomDomain,
    Guid? PlanId,
    bool IsBillingExempt = false);
