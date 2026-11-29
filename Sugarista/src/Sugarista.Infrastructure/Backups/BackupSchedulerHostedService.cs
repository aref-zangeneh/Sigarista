using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Sugarista.Domain.Entities;
using Sugarista.Infrastructure.Data;

namespace Sugarista.Infrastructure.Backups;

/// <summary>
/// Lightweight background scheduler that checks due BackupJobs every 60 seconds
/// and executes them sequentially with zero impact on request latency.
/// </summary>
public sealed class BackupSchedulerHostedService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly BackupExecutionService _executionService;
    private readonly ILogger<BackupSchedulerHostedService> _logger;

    public BackupSchedulerHostedService(
        IServiceScopeFactory scopeFactory,
        BackupExecutionService executionService,
        ILogger<BackupSchedulerHostedService> logger)
    {
        _scopeFactory = scopeFactory;
        _executionService = executionService;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Initial delay so startup migrations complete cleanly
        await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(60));
        while (!stoppingToken.IsCancellationRequested && await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await CheckAndRunDueJobsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Backup scheduler tick encountered an error.");
            }
        }
    }

    private async Task CheckAndRunDueJobsAsync(CancellationToken cancellationToken)
    {
        var nowUtc = DateTimeOffset.UtcNow;
        List<BackupJob> dueJobs;

        using (var scope = _scopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            dueJobs = await db.BackupJobs
                .AsNoTracking()
                .Where(j => j.IsEnabled && j.ScheduleType != BackupScheduleType.Manual && j.NextRunAt != null && j.NextRunAt <= nowUtc)
                .ToListAsync(cancellationToken);
        }

        foreach (var job in dueJobs)
        {
            var record = await _executionService.RunBackupAsync(
                scope: job.Scope,
                triggerType: "Scheduled",
                jobId: job.Id,
                jobName: job.Name,
                cloudTargetId: job.CloudTargetId,
                retentionCount: job.RetentionCount,
                createdByName: "زمان‌بند خودکار",
                cancellationToken: cancellationToken);

            using var updateScope = _scopeFactory.CreateScope();
            var db = updateScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var trackedJob = await db.BackupJobs.FirstOrDefaultAsync(j => j.Id == job.Id, cancellationToken);
            if (trackedJob is not null)
            {
                trackedJob.MarkExecuted(DateTimeOffset.UtcNow, record.Status == BackupStatus.Completed);
                await db.SaveChangesAsync(cancellationToken);
            }
        }
    }
}
