using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Sugarista.Application.Wallets.Services;
using Sugarista.Infrastructure.Data.DbConnection;
using Sugarista.Infrastructure.MultiTenancy;

namespace Sugarista.Infrastructure.Services;

/// <summary>
/// Periodic background ticker (every 30 minutes) that dispatches automatic
/// post-order cashback reminder SMS notifications across all active tenants.
/// </summary>
public class PostOrderCashbackSmsTickerService : BackgroundService
{
    private static readonly TimeSpan TickPeriod = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan StartupDelay = TimeSpan.FromSeconds(35);

    private readonly ITenantJobRunner _tenantJobRunner;
    private readonly DbConnectionManager _connectionManager;
    private readonly ILogger<PostOrderCashbackSmsTickerService> _logger;

    public PostOrderCashbackSmsTickerService(
        ITenantJobRunner tenantJobRunner,
        DbConnectionManager connectionManager,
        ILogger<PostOrderCashbackSmsTickerService> logger)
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
            nameof(PostOrderCashbackSmsTickerService),
            stoppingToken);

        await Task.Delay(StartupDelay, stoppingToken);

        using var timer = new PeriodicTimer(TickPeriod);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await _tenantJobRunner.RunForAllActiveTenantsAsync(
                    nameof(PostOrderCashbackSmsTickerService),
                    async (sp, _, ct) =>
                    {
                        var dispatcher = sp.GetRequiredService<PostOrderCashbackSmsDispatcher>();
                        await dispatcher.DispatchDueCashbackSmsAsync(ignoreQuietHours: false, ct);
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
