using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sugarista.Application.Common.MultiTenancy;
using Sugarista.Domain.MultiTenancy;
using Sugarista.Infrastructure.Data;

namespace Sugarista.Infrastructure.MultiTenancy;

/// <summary>
/// Executes a background job safely across all active tenants, creating an isolated
/// DI scope and setting <see cref="ITenantContext"/> for each tenant database.
/// When <c>MultiTenancy:Enabled</c> is false, executes once in single-tenant mode.
/// </summary>
public interface ITenantJobRunner
{
    Task RunForAllActiveTenantsAsync(
        string jobName,
        Func<IServiceProvider, TenantInfo, CancellationToken, Task> action,
        CancellationToken cancellationToken = default);
}

public sealed class TenantJobRunner : ITenantJobRunner
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly MultiTenancyOptions _options;
    private readonly ILogger<TenantJobRunner> _logger;

    public TenantJobRunner(
        IServiceScopeFactory scopeFactory,
        IOptions<MultiTenancyOptions> options,
        ILogger<TenantJobRunner> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    public async Task RunForAllActiveTenantsAsync(
        string jobName,
        Func<IServiceProvider, TenantInfo, CancellationToken, Task> action,
        CancellationToken cancellationToken = default)
    {
        if (!_options.Enabled)
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var tenantContext = scope.ServiceProvider.GetRequiredService<ITenantContext>();
            await action(scope.ServiceProvider, tenantContext.Current, cancellationToken);
            return;
        }

        List<TenantInfo> activeTenants;
        try
        {
            await using var masterScope = _scopeFactory.CreateAsyncScope();
            var masterDb = masterScope.ServiceProvider.GetRequiredService<MasterDbContext>();
            var entities = await masterDb.Tenants
                .AsNoTracking()
                .Where(t => t.Status == TenantStatus.Active || t.Status == TenantStatus.Trial || t.TenantType == TenantType.PlatformOwner)
                .OrderBy(t => t.TenantType)
                .ToListAsync(cancellationToken);

            activeTenants = entities.Select(TenantInfo.FromEntity).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Job '{JobName}' could not load tenants from Master DB; falling back to PlatformOwner.", jobName);
            activeTenants = [TenantInfo.CreatePlatformOwnerFallback(_options.OwnerSlug, _options.OwnerDisplayName)];
        }

        foreach (var tenant in activeTenants)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                await using var scope = _scopeFactory.CreateAsyncScope();
                var tenantContext = scope.ServiceProvider.GetRequiredService<ITenantContext>();
                tenantContext.SetTenant(tenant);
                await action(scope.ServiceProvider, tenant, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                // Per-tenant fault isolation: one tenant's failure never halts Sugarista or other cafes
                _logger.LogError(ex, "Background job '{JobName}' failed for tenant '{Slug}'.", jobName, tenant.Slug);
            }
        }
    }

    /// <summary>
    /// Safely applies pending EF Core migrations to all active Standard tenant databases
    /// on startup/deploy without touching Sugarista's PlatformOwner database (which is
    /// already migrated by <see cref="ApplicationDbContextSeeder"/>).
    /// </summary>
    public async Task MigrateStandardTenantsAsync(CancellationToken cancellationToken = default)
    {
        if (!_options.Enabled)
        {
            return;
        }

        await RunForAllActiveTenantsAsync(
            "TenantStartupMigration",
            async (sp, tenant, ct) =>
            {
                if (tenant.IsPlatformOwner)
                {
                    return; // Owner DB already migrated by ApplicationDbContextSeeder
                }

                var db = sp.GetRequiredService<ApplicationDbContext>();
                await db.Database.MigrateAsync(ct);
                _logger.LogInformation("Verified/applied EF Core migrations for tenant '{Slug}' (DB: {Db}).", tenant.Slug, tenant.DatabaseName);
            },
            cancellationToken);
    }
}
