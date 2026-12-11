using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Sugarista.Application.Customers.Services;
using Sugarista.Infrastructure.Data.DbConnection;
using Sugarista.Infrastructure.MultiTenancy;

namespace Sugarista.Infrastructure.Services;

/// <summary>
/// Hourly background ticker that sends automatic win-back discount SMS codes across all active tenants.
/// </summary>
public class CustomerWinBackTickerService : BackgroundService
{
    private static readonly TimeSpan TickPeriod = TimeSpan.FromHours(1);
    private static readonly TimeSpan StartupDelay = TimeSpan.FromSeconds(20);

    private readonly ITenantJobRunner _tenantJobRunner;
    private readonly DbConnectionManager _connectionManager;
    private readonly ILogger<CustomerWinBackTickerService> _logger;

    public CustomerWinBackTickerService(
        ITenantJobRunner tenantJobRunner,
        DbConnectionManager connectionManager,
        ILogger<CustomerWinBackTickerService> logger)
    {
        _tenantJobRunner = tenantJobRunner;
        _connectionManager = connectionManager;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await BackgroundDatabaseGate.WaitUntilConfiguredAsync(_connectionManager, _logger, nameof(CustomerWinBackTickerService), stoppingToken);

        // Give the host a moment to settle before the first sweep.
        await Task.Delay(StartupDelay, stoppingToken);

        using var timer = new PeriodicTimer(TickPeriod);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await _tenantJobRunner.RunForAllActiveTenantsAsync(
                    nameof(CustomerWinBackTickerService),
                    async (sp, _, ct) =>
                    {
                        var dispatcher = sp.GetRequiredService<CustomerWinBackDispatcher>();
                        await dispatcher.DispatchDueWinBacksAsync(ct);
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
