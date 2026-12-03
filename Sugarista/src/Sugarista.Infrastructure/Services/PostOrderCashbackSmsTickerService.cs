using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Sugarista.Application.Wallets.Services;
using Sugarista.Infrastructure.Data.DbConnection;

namespace Sugarista.Infrastructure.Services;

/// <summary>
/// Periodic background ticker (every 30 minutes) that dispatches automatic
/// post-order cashback reminder SMS notifications configured in Wallet Settings.
/// </summary>
public class PostOrderCashbackSmsTickerService : BackgroundService
{
    private static readonly TimeSpan TickPeriod = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan StartupDelay = TimeSpan.FromSeconds(35);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly DbConnectionManager _connectionManager;
    private readonly ILogger<PostOrderCashbackSmsTickerService> _logger;

    public PostOrderCashbackSmsTickerService(
        IServiceScopeFactory scopeFactory,
        DbConnectionManager connectionManager,
        ILogger<PostOrderCashbackSmsTickerService> logger)
    {
        _scopeFactory = scopeFactory;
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
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var dispatcher = scope.ServiceProvider.GetRequiredService<PostOrderCashbackSmsDispatcher>();
                    await dispatcher.DispatchDueCashbackSmsAsync(ignoreQuietHours: false, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    _logger.LogError(exception, "Post-order cashback SMS dispatch tick failed.");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Host shutting down — expected on graceful stop.
        }
    }
}
