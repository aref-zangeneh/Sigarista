using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Sugarista.Application.Carts.Services;
using Sugarista.Infrastructure.Data.DbConnection;
using Sugarista.Infrastructure.MultiTenancy;

namespace Sugarista.Infrastructure.Services;

/// <summary>
/// Background ticker for the abandoned-cart reminder sweep. Runs every half
/// hour (after a short startup delay) across all active tenants.
/// </summary>
public class AbandonedCartTickerService : BackgroundService
{
    private static readonly TimeSpan TickPeriod = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan StartupDelay = TimeSpan.FromSeconds(30);

    private readonly ITenantJobRunner _tenantJobRunner;
    private readonly DbConnectionManager _connectionManager;
    private readonly ILogger<AbandonedCartTickerService> _logger;

    public AbandonedCartTickerService(
        ITenantJobRunner tenantJobRunner,
        DbConnectionManager connectionManager,
        ILogger<AbandonedCartTickerService> logger)
    {
        _tenantJobRunner = tenantJobRunner;
        _connectionManager = connectionManager;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await BackgroundDatabaseGate.WaitUntilConfiguredAsync(_connectionManager, _logger, nameof(AbandonedCartTickerService), stoppingToken);

        await Task.Delay(StartupDelay, stoppingToken);

        using var timer = new PeriodicTimer(TickPeriod);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await _tenantJobRunner.RunForAllActiveTenantsAsync(
                    nameof(AbandonedCartTickerService),
                    async (sp, _, ct) =>
                    {
                        var dispatcher = sp.GetRequiredService<AbandonedCartReminderDispatcher>();
                        await dispatcher.DispatchDueRemindersAsync(ct);
                    },
                    stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
            // Host shutting down — expected on graceful stop.
        }
    }
}
