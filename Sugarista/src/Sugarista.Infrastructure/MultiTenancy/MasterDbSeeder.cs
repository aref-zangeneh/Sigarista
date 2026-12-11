using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using Sugarista.Application.Common.MultiTenancy;
using Sugarista.Domain.MultiTenancy;
using Sugarista.Infrastructure.Data.DbConnection;

namespace Sugarista.Infrastructure.MultiTenancy;

/// <summary>
/// Idempotently initializes the separate <c>sugarista_master</c> Control Plane database
/// when <c>MultiTenancy:Enabled</c> is true.
///
/// Safety guarantee: NEVER modifies or migrates Sugarista's existing production database.
/// It only creates/seeds the separate <c>sugarista_master</c> DB and registers Sugarista
/// as <c>PlatformOwner (IsBillingExempt = true)</c>.
/// </summary>
public sealed class MasterDbSeeder
{
    private readonly MasterDbContext _masterDb;
    private readonly TenantDataSourcePool _pool;
    private readonly DbConnectionManager _dbConnectionManager;
    private readonly SuperAdminAuthService _superAdminAuth;
    private readonly MultiTenancyOptions _options;
    private readonly IConfiguration _configuration;
    private readonly ILogger<MasterDbSeeder> _logger;

    public MasterDbSeeder(
        MasterDbContext masterDb,
        TenantDataSourcePool pool,
        DbConnectionManager dbConnectionManager,
        SuperAdminAuthService superAdminAuth,
        IOptions<MultiTenancyOptions> options,
        IConfiguration configuration,
        ILogger<MasterDbSeeder> logger)
    {
        _masterDb = masterDb;
        _pool = pool;
        _dbConnectionManager = dbConnectionManager;
        _superAdminAuth = superAdminAuth;
        _options = options.Value;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        if (!_options.Enabled)
        {
            return;
        }

        await EnsureMasterDatabaseExistsAsync(cancellationToken);
        await _masterDb.Database.EnsureCreatedAsync(cancellationToken);

        var utcNow = DateTime.UtcNow;

        // 1. Register existing Sugarista DB as PlatformOwner (always billing-exempt)
        var owner = await _masterDb.Tenants
            .Include(t => t.Domains)
            .FirstOrDefaultAsync(t => t.TenantType == TenantType.PlatformOwner, cancellationToken);

        if (owner is null)
        {
            var primaryDbName = _dbConnectionManager.CurrentSettings?.Database ?? "sugarista";
            var printKey = _configuration["PrintAgent:ApiKey"] ?? string.Empty;

            owner = Tenant.CreatePlatformOwner(
                slug: _options.OwnerSlug,
                displayName: _options.OwnerDisplayName,
                databaseName: primaryDbName,
                printAgentApiKey: printKey,
                utcNow: utcNow);

            _masterDb.Tenants.Add(owner);

            var baseDomain = TenantResolver.NormalizeHost(_options.BaseDomain);
            if (!string.IsNullOrWhiteSpace(baseDomain))
            {
                _masterDb.TenantDomains.Add(TenantDomain.Create(
                    owner.Id,
                    baseDomain,
                    isPrimary: true,
                    isVerified: true,
                    utcNow: utcNow));
            }

            await _masterDb.SaveChangesAsync(cancellationToken);
            _logger.LogInformation(
                "Registered PlatformOwner tenant '{Slug}' (DB: {Database}, IsBillingExempt: true) in Master DB.",
                owner.Slug,
                owner.DatabaseName);
        }

        // 2. Seed editable default Free plan (200 orders/week, Soft Block: 24h / 10 POS grace orders)
        var hasAnyPlan = await _masterDb.SubscriptionPlans.AnyAsync(cancellationToken);
        if (!hasAnyPlan)
        {
            var freePlan = SubscriptionPlan.Create(
                code: "free-200w",
                name: "پلن رایگان شروع (۲۰۰ سفارش در هفته)",
                description: "۲۰۰ سفارش اول هر هفته رایگان — پس از تکمیل سهمیه، بلاک نرم اعمال می‌شود.",
                priceToman: 0,
                billingCycle: SubscriptionBillingCycle.Weekly,
                maxOrdersPerPeriod: 200,
                quotaPeriod: SubscriptionQuotaPeriod.Weekly,
                softBlockGraceHours: 24,
                softBlockGraceOrders: 10,
                enabledFeaturesJson: "{\"pos\":true,\"menu\":true,\"inventory\":true,\"accounting\":false,\"hr\":false,\"sms\":false,\"blog\":false,\"affiliates\":false,\"smartPackaging\":false,\"costControl\":false}",
                isDefaultFree: true,
                displayOrder: 1,
                utcNow: utcNow);

            _masterDb.SubscriptionPlans.Add(freePlan);
            await _masterDb.SaveChangesAsync(cancellationToken);
            _logger.LogInformation("Seeded default free subscription plan 'free-200w' in Master DB.");
        }

        // 3. Seed bootstrap Platform SuperAdmin account if none exists
        var hasSuperAdmin = await _masterDb.SuperAdminUsers.AnyAsync(cancellationToken);
        if (!hasSuperAdmin)
        {
            var username = _configuration["SuperAdmin:Username"]
                ?? _configuration["AdminBootstrap:Username"]
                ?? "superadmin";
            var displayName = _configuration["SuperAdmin:DisplayName"]
                ?? "مدیر کل پلتفرم شوگاریستا";
            var password = _configuration["SuperAdmin:Password"]
                ?? _configuration["AdminBootstrap:Password"]
                ?? "ChangeMe123!";

            var bootstrap = SuperAdminUser.Create(username, displayName, "placeholder", utcNow);
            var hash = _superAdminAuth.HashPassword(bootstrap, password);
            var superAdmin = SuperAdminUser.Create(username, displayName, hash, utcNow);

            _masterDb.SuperAdminUsers.Add(superAdmin);
            await _masterDb.SaveChangesAsync(cancellationToken);
            _logger.LogInformation("Seeded bootstrap Platform SuperAdmin '{Username}' in Master DB.", superAdmin.Username);
        }
    }

    private async Task EnsureMasterDatabaseExistsAsync(CancellationToken cancellationToken)
    {
        var adminConnStr = _pool.BuildAdminServerConnectionString();
        if (string.IsNullOrWhiteSpace(adminConnStr))
        {
            return;
        }

        var masterDbName = string.IsNullOrWhiteSpace(_options.MasterDatabaseName)
            ? "sugarista_master"
            : _options.MasterDatabaseName.Trim();

        // Guard identifier against SQL injection
        if (!masterDbName.All(c => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_'))
        {
            throw new InvalidOperationException($"Invalid MasterDatabaseName '{masterDbName}'.");
        }

        await using var conn = new NpgsqlConnection(adminConnStr);
        await conn.OpenAsync(cancellationToken);

        await using var existsCmd = new NpgsqlCommand(
            "SELECT 1 FROM pg_database WHERE datname = @name",
            conn);
        existsCmd.Parameters.AddWithValue("name", masterDbName);

        var exists = await existsCmd.ExecuteScalarAsync(cancellationToken);
        if (exists is null)
        {
            await using var createCmd = new NpgsqlCommand($"CREATE DATABASE \"{masterDbName}\";", conn);
            await createCmd.ExecuteNonQueryAsync(cancellationToken);
            _logger.LogInformation("Created separate Master Control Plane database '{Database}'.", masterDbName);
        }
    }
}
