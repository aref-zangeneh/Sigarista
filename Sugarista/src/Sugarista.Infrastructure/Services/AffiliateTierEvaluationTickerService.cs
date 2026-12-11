using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Sugarista.Application.Affiliates.Services;
using Sugarista.Infrastructure.Data.DbConnection;
using Sugarista.Infrastructure.MultiTenancy;

namespace Sugarista.Infrastructure.Services;

/// <summary>
/// Periodic background worker that evaluates all active affiliates' rolling
/// 30-day approved sales across all active tenants.
/// </summary>
public sealed class AffiliateTierEvaluationTickerService : BackgroundService
{
    private static readonly TimeSpan TickPeriod = TimeSpan.FromHours(6);
    private static readonly TimeSpan StartupDelay = TimeSpan.FromSeconds(45);

    private readonly ITenantJobRunner _tenantJobRunner;
    private readonly DbConnectionManager _connectionManager;
    private readonly ILogger<AffiliateTierEvaluationTickerService> _logger;

    public AffiliateTierEvaluationTickerService(
        ITenantJobRunner tenantJobRunner,
        DbConnectionManager connectionManager,
        ILogger<AffiliateTierEvaluationTickerService> logger)
    {
        _tenantJobRunner = tenantJobRunner;
        _connectionManager = connectionManager;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await BackgroundDatabaseGate.WaitUntilConfiguredAsync(
            _connectionManager,
            _logger,
            nameof(AffiliateTierEvaluationTickerService),
            stoppingToken);

        await Task.Delay(StartupDelay, stoppingToken);

        using var timer = new PeriodicTimer(TickPeriod);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await _tenantJobRunner.RunForAllActiveTenantsAsync(
                    nameof(AffiliateTierEvaluationTickerService),
                    async (sp, tenant, ct) =>
                    {
                        var engine = sp.GetRequiredService<IAffiliateTierEngine>();
                        var result = await engine.EvaluateAllActiveAffiliatesAsync(cancellationToken: ct);

                        if (result.UpgradedCount > 0 || result.DowngradedCount > 0)
                        {
                            _logger.LogInformation(
                                "Affiliate tier sweep completed for '{Tenant}': {Evaluated} evaluated, {Upgraded} upgraded, {Downgraded} downgraded.",
                                tenant.Slug,
                                result.EvaluatedCount,
                                result.UpgradedCount,
                                result.DowngradedCount);
                        }
                    },
                    stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
            // Expected on graceful shutdown.
        }
    }
}
