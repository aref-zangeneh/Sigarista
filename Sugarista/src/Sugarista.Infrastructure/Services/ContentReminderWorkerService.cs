using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Sugarista.Application.ContentPlanning;
using Sugarista.Infrastructure.Data.DbConnection;

namespace Sugarista.Infrastructure.Services;

/// <summary>
/// Persistent background worker for Content Planning &amp; Marketing Calendar SMS reminders.
/// Runs every 60 seconds, materializes upcoming reminders idempotently into PostgreSQL,
/// and dispatches due batches via the existing ISmsGateway without blocking HTTP requests.
/// Survives Ubuntu server restarts cleanly because all state lives in ContentScheduledReminders.
/// </summary>
public sealed class ContentReminderWorkerService : BackgroundService
{
    private static readonly TimeSpan TickPeriod = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan StartupDelay = TimeSpan.FromSeconds(25);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly DbConnectionManager _connectionManager;
    private readonly ILogger<ContentReminderWorkerService> _logger;

    public ContentReminderWorkerService(
        IServiceScopeFactory scopeFactory,
        DbConnectionManager connectionManager,
        ILogger<ContentReminderWorkerService> logger)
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
            nameof(ContentReminderWorkerService),
            stoppingToken);

        await Task.Delay(StartupDelay, stoppingToken);

        using var timer = new PeriodicTimer(TickPeriod);
        try
        {
            // Run one tick immediately on boot to recover any reminders due during downtime/restart
            await SafeTickAsync(stoppingToken);

            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await SafeTickAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
            // Graceful host shutdown
        }
    }

    private async Task SafeTickAsync(CancellationToken ct)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var engine = scope.ServiceProvider.GetRequiredService<ContentReminderEngine>();
            var summary = await engine.RunTickAsync(ct);
            if (summary.MaterializedCount > 0 || summary.ProcessedCount > 0)
            {
                _logger.LogInformation(
                    "ContentReminderWorker tick: materialized={Materialized}, processed={Processed}, sent={Sent}, retry={Retry}, failed={Failed}, cancelled={Cancelled}",
                    summary.MaterializedCount,
                    summary.ProcessedCount,
                    summary.SentCount,
                    summary.RetryScheduledCount,
                    summary.FailedCount,
                    summary.CancelledCount);
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "ContentReminderWorkerService tick failed.");
        }
    }
}
