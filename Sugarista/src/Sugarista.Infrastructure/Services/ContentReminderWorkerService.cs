using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Sugarista.Application.ContentPlanning;
using Sugarista.Infrastructure.Data.DbConnection;
using Sugarista.Infrastructure.MultiTenancy;

namespace Sugarista.Infrastructure.Services;

/// <summary>
/// Persistent background worker for Content Planning &amp; Marketing Calendar SMS reminders
/// across all active tenants.
/// </summary>
public sealed class ContentReminderWorkerService : BackgroundService
{
    private static readonly TimeSpan TickPeriod = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan StartupDelay = TimeSpan.FromSeconds(25);

    private readonly ITenantJobRunner _tenantJobRunner;
    private readonly DbConnectionManager _connectionManager;
    private readonly ILogger<ContentReminderWorkerService> _logger;

    public ContentReminderWorkerService(
        ITenantJobRunner tenantJobRunner,
        DbConnectionManager connectionManager,
        ILogger<ContentReminderWorkerService> logger)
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
        await _tenantJobRunner.RunForAllActiveTenantsAsync(
            nameof(ContentReminderWorkerService),
            async (sp, tenant, innerCt) =>
            {
                var engine = sp.GetRequiredService<ContentReminderEngine>();
                var summary = await engine.RunTickAsync(innerCt);
                if (summary.MaterializedCount > 0 || summary.ProcessedCount > 0)
                {
                    _logger.LogInformation(
                        "ContentReminderWorker tick ({Tenant}): materialized={Materialized}, processed={Processed}, sent={Sent}, retry={Retry}, failed={Failed}, cancelled={Cancelled}",
                        tenant.Slug,
                        summary.MaterializedCount,
                        summary.ProcessedCount,
                        summary.SentCount,
                        summary.RetryScheduledCount,
                        summary.FailedCount,
                        summary.CancelledCount);
                }
            },
            ct);
    }
}
