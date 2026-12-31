using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Sugarista.Api.Authorization;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Sms;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Api.Controllers;

/// <summary>
/// Cafe Operational Incident Log (ثبت و مدیریت حوادث):
/// records power/water/internet outages, equipment breakdowns, safety & customer incidents
/// with exact occurrence & resolution timestamps, downtime tracking, and financial impact.
/// </summary>
[Authorize]
[Route("api/admin/incidents")]
public class AdminIncidentsController : ApiControllerBase
{
    private readonly IApplicationDbContext _dbContext;
    private readonly IMaintenanceSmsSender? _smsSender;
    private readonly ISmsAutomationGuard? _automationGuard;

    public AdminIncidentsController(
        IApplicationDbContext dbContext,
        IMaintenanceSmsSender? smsSender = null,
        ISmsAutomationGuard? automationGuard = null)
    {
        _dbContext = dbContext;
        _smsSender = smsSender;
        _automationGuard = automationGuard;
    }

    [HttpGet]
    [RequirePermission(AdminPermissions.Incidents.View)]
    public async Task<ActionResult<IncidentBoardResponseDto>> GetAll(
        [FromQuery] IncidentStatus? status = null,
        [FromQuery] IncidentCategory? category = null,
        [FromQuery] IncidentSeverity? severity = null,
        [FromQuery] string? search = null,
        [FromQuery] DateTimeOffset? fromDate = null,
        [FromQuery] DateTimeOffset? toDate = null,
        CancellationToken cancellationToken = default)
    {
        var query = _dbContext.CafeIncidents.AsNoTracking();
        if (fromDate.HasValue)
        {
            query = query.Where(x => x.OccurredAt >= fromDate.Value);
        }
        if (toDate.HasValue)
        {
            query = query.Where(x => x.OccurredAt <= toDate.Value);
        }

        var all = await query
            .OrderByDescending(x => x.OccurredAt)
            .ThenByDescending(x => x.CreatedAt)
            .ToListAsync(cancellationToken);

        var nowUtc = DateTimeOffset.UtcNow;
        var thirtyDaysAgo = nowUtc.AddDays(-30);
        var openCount = all.Count(x => x.Status is IncidentStatus.Open or IncidentStatus.Investigating);
        var criticalOpenCount = all.Count(x =>
            x.Status is IncidentStatus.Open or IncidentStatus.Investigating &&
            x.Severity == IncidentSeverity.Critical);
        var last30DaysCount = all.Count(x => x.OccurredAt >= thirtyDaysAgo);
        var totalDowntimeMinutes = all.Sum(x => ResolveDurationMinutes(x, nowUtc) ?? 0);
        var totalEstimatedLoss = all.Sum(x => x.EstimatedLossAmount ?? 0m);

        IEnumerable<CafeIncident> filtered = all;

        if (status.HasValue)
        {
            filtered = filtered.Where(x => x.Status == status.Value);
        }

        if (category.HasValue)
        {
            filtered = filtered.Where(x => x.Category == category.Value);
        }

        if (severity.HasValue)
        {
            filtered = filtered.Where(x => x.Severity == severity.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            filtered = filtered.Where(x =>
                x.Title.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                x.IncidentCode.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (x.Location != null && x.Location.Contains(term, StringComparison.OrdinalIgnoreCase)) ||
                (x.Description != null && x.Description.Contains(term, StringComparison.OrdinalIgnoreCase)) ||
                (x.ImpactSummary != null && x.ImpactSummary.Contains(term, StringComparison.OrdinalIgnoreCase)) ||
                (x.ResolutionNotes != null && x.ResolutionNotes.Contains(term, StringComparison.OrdinalIgnoreCase)) ||
                (x.ReportedByName != null && x.ReportedByName.Contains(term, StringComparison.OrdinalIgnoreCase)));
        }

        var items = filtered.Select(MapDto).ToList();

        return Ok(new IncidentBoardResponseDto(
            TotalCount: all.Count,
            OpenCount: openCount,
            CriticalOpenCount: criticalOpenCount,
            Last30DaysCount: last30DaysCount,
            TotalDowntimeMinutes: totalDowntimeMinutes,
            TotalEstimatedLoss: totalEstimatedLoss,
            Items: items));
    }

    [HttpPost]
    [RequirePermission(AdminPermissions.Incidents.Create)]
    public async Task<ActionResult<CafeIncidentDto>> Create(
        [FromBody] UpsertCafeIncidentRequest request,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var nowUtc = DateTimeOffset.UtcNow;
            var occurredAt = request.OccurredAt ?? nowUtc;
            var code = await GenerateUniqueCodeAsync(occurredAt, cancellationToken);
            var reporter = !string.IsNullOrWhiteSpace(request.ReportedByName)
                ? request.ReportedByName.Trim()
                : ResolveCurrentAdminName();

            var resolvedStatus = request.ResolvedAt.HasValue && request.Status == IncidentStatus.Open
                ? IncidentStatus.Resolved
                : request.Status;

            var entity = new CafeIncident(
                incidentCode: code,
                title: request.Title ?? string.Empty,
                category: request.Category,
                severity: request.Severity,
                occurredAt: occurredAt,
                resolvedAt: request.ResolvedAt,
                status: resolvedStatus,
                location: request.Location,
                description: request.Description,
                impactSummary: request.ImpactSummary,
                estimatedLossAmount: request.EstimatedLossAmount,
                resolutionNotes: request.ResolutionNotes,
                reportedByName: reporter,
                resolvedByName: request.ResolvedByName ?? (request.ResolvedAt.HasValue ? reporter : null),
                photoUrl: request.PhotoUrl,
                assetId: request.AssetId);

            _dbContext.CafeIncidents.Add(entity);
            await _dbContext.SaveChangesAsync(cancellationToken);

            // Alert manager immediately via SMS for critical/high open incidents (only when enabled in SMS Automations).
            if (_smsSender is not null &&
                _automationGuard?.IsAllowed(SmsAutomationKey.IncidentCriticalAlert) == true &&
                entity.Status is IncidentStatus.Open or IncidentStatus.Investigating &&
                entity.Severity is IncidentSeverity.Critical or IncidentSeverity.High)
            {
                var managerPhone = await _dbContext.SiteSettings
                    .AsNoTracking()
                    .Select(s => s.ContactPhone)
                    .FirstOrDefaultAsync(cancellationToken);
                if (!string.IsNullOrWhiteSpace(managerPhone))
                {
                    try
                    {
                        var sevLabel = entity.Severity == IncidentSeverity.Critical ? "بحرانی" : "مهم";
                        await _smsSender.SendAsync(
                            managerPhone,
                            $"⚠️ هشدار حادثه {sevLabel} ({entity.IncidentCode}): {entity.Title}",
                            SmsAutomationSources.IncidentCriticalAlert,
                            cancellationToken);
                    }
                    catch
                    {
                        // Never block incident creation on SMS gateway failure.
                    }
                }
            }

            return CreatedAtAction(nameof(GetAll), new { id = entity.Id }, MapDto(entity));
        }
        catch (DomainException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPut("{id:guid}")]
    [RequirePermission(AdminPermissions.Incidents.Update)]
    public async Task<ActionResult<CafeIncidentDto>> Update(
        Guid id,
        [FromBody] UpsertCafeIncidentRequest request,
        CancellationToken cancellationToken = default)
    {
        var entity = await _dbContext.CafeIncidents
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

        if (entity is null)
        {
            return NotFound(new { message = "حادثه موردنظر پیدا نشد." });
        }

        try
        {
            var syncedStatus = request.ResolvedAt.HasValue && request.Status == IncidentStatus.Open
                ? IncidentStatus.Resolved
                : request.Status;
            DateTimeOffset? syncedResolvedAt = syncedStatus is IncidentStatus.Open or IncidentStatus.Investigating
                ? null
                : (request.ResolvedAt ?? entity.ResolvedAt ?? DateTimeOffset.UtcNow);

            entity.Update(
                title: request.Title ?? entity.Title,
                category: request.Category,
                severity: request.Severity,
                status: syncedStatus,
                occurredAt: request.OccurredAt ?? entity.OccurredAt,
                resolvedAt: syncedResolvedAt,
                location: request.Location,
                description: request.Description,
                impactSummary: request.ImpactSummary,
                estimatedLossAmount: request.EstimatedLossAmount,
                resolutionNotes: request.ResolutionNotes,
                reportedByName: request.ReportedByName ?? entity.ReportedByName,
                resolvedByName: request.ResolvedByName ?? entity.ResolvedByName,
                photoUrl: request.PhotoUrl,
                assetId: request.AssetId ?? entity.AssetId);

            await _dbContext.SaveChangesAsync(cancellationToken);
            return Ok(MapDto(entity));
        }
        catch (DomainException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("{id:guid}/resolve")]
    [RequirePermission(AdminPermissions.Incidents.Update)]
    public async Task<ActionResult<CafeIncidentDto>> Resolve(
        Guid id,
        [FromBody] ResolveCafeIncidentRequest request,
        CancellationToken cancellationToken = default)
    {
        var entity = await _dbContext.CafeIncidents
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

        if (entity is null)
        {
            return NotFound(new { message = "حادثه موردنظر پیدا نشد." });
        }

        try
        {
            var resolvedAt = request.ResolvedAt ?? DateTimeOffset.UtcNow;
            var resolver = !string.IsNullOrWhiteSpace(request.ResolvedByName)
                ? request.ResolvedByName.Trim()
                : ResolveCurrentAdminName();

            entity.MarkResolved(resolvedAt, request.ResolutionNotes, resolver);
            if (request.EstimatedLossAmount.HasValue)
            {
                entity.Update(
                    title: entity.Title,
                    category: entity.Category,
                    severity: entity.Severity,
                    status: entity.Status,
                    occurredAt: entity.OccurredAt,
                    resolvedAt: entity.ResolvedAt,
                    location: entity.Location,
                    description: entity.Description,
                    impactSummary: entity.ImpactSummary,
                    estimatedLossAmount: request.EstimatedLossAmount,
                    resolutionNotes: entity.ResolutionNotes,
                    reportedByName: entity.ReportedByName,
                    resolvedByName: entity.ResolvedByName,
                    photoUrl: entity.PhotoUrl);
            }
            await _dbContext.SaveChangesAsync(cancellationToken);

            return Ok(MapDto(entity));
        }
        catch (DomainException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpDelete("{id:guid}")]
    [RequirePermission(AdminPermissions.Incidents.Delete)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken = default)
    {
        var entity = await _dbContext.CafeIncidents
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

        if (entity is null)
        {
            return NotFound(new { message = "حادثه موردنظر پیدا نشد." });
        }

        _dbContext.CafeIncidents.Remove(entity);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    private async Task<string> GenerateUniqueCodeAsync(DateTimeOffset occurredAt, CancellationToken cancellationToken)
    {
        var tehranTime = occurredAt.ToOffset(TimeSpan.FromHours(3.5));
        var prefix = $"INC-{tehranTime:yyyyMMdd}-";
        var countToday = await _dbContext.CafeIncidents
            .AsNoTracking()
            .CountAsync(x => x.IncidentCode.StartsWith(prefix), cancellationToken);

        for (var seq = countToday + 1; seq < countToday + 100; seq++)
        {
            var candidate = $"{prefix}{seq:D2}";
            var exists = await _dbContext.CafeIncidents
                .AsNoTracking()
                .AnyAsync(x => x.IncidentCode == candidate, cancellationToken);
            if (!exists)
            {
                return candidate;
            }
        }

        return $"{prefix}{Guid.NewGuid().ToString("N")[..4].ToUpperInvariant()}";
    }

    private string? ResolveCurrentAdminName()
    {
        return User.FindFirstValue("display_name")
            ?? User.FindFirstValue(ClaimTypes.Name)
            ?? User.Identity?.Name;
    }

    private static int? ResolveDurationMinutes(CafeIncident x, DateTimeOffset nowUtc)
    {
        if (x.DurationMinutes.HasValue)
        {
            return x.DurationMinutes;
        }

        if (x.Status is IncidentStatus.Open or IncidentStatus.Investigating)
        {
            return (int)Math.Max(0, Math.Round((nowUtc - x.OccurredAt).TotalMinutes));
        }

        return null;
    }

    private static CafeIncidentDto MapDto(CafeIncident x) => new(
        Id: x.Id,
        IncidentCode: x.IncidentCode,
        Title: x.Title,
        Category: x.Category.ToString(),
        Severity: x.Severity.ToString(),
        Status: x.Status.ToString(),
        OccurredAt: x.OccurredAt,
        ResolvedAt: x.ResolvedAt,
        DurationMinutes: ResolveDurationMinutes(x, DateTimeOffset.UtcNow),
        Location: x.Location ?? string.Empty,
        Description: x.Description ?? string.Empty,
        ImpactSummary: x.ImpactSummary ?? string.Empty,
        EstimatedLossAmount: x.EstimatedLossAmount,
        ResolutionNotes: x.ResolutionNotes ?? string.Empty,
        ReportedByName: x.ReportedByName ?? string.Empty,
        ResolvedByName: x.ResolvedByName ?? string.Empty,
        PhotoUrl: x.PhotoUrl ?? string.Empty,
        CreatedAt: x.CreatedAt,
        AssetId: x.AssetId);
}

public record IncidentBoardResponseDto(
    int TotalCount,
    int OpenCount,
    int CriticalOpenCount,
    int Last30DaysCount,
    int TotalDowntimeMinutes,
    decimal TotalEstimatedLoss,
    IReadOnlyList<CafeIncidentDto> Items);

public record CafeIncidentDto(
    Guid Id,
    string IncidentCode,
    string Title,
    string Category,
    string Severity,
    string Status,
    DateTimeOffset OccurredAt,
    DateTimeOffset? ResolvedAt,
    int? DurationMinutes,
    string Location,
    string Description,
    string ImpactSummary,
    decimal? EstimatedLossAmount,
    string ResolutionNotes,
    string ReportedByName,
    string ResolvedByName,
    string PhotoUrl,
    DateTimeOffset CreatedAt,
    Guid? AssetId = null);

public record UpsertCafeIncidentRequest(
    string? Title,
    IncidentCategory Category = IncidentCategory.Other,
    IncidentSeverity Severity = IncidentSeverity.Medium,
    IncidentStatus Status = IncidentStatus.Open,
    DateTimeOffset? OccurredAt = null,
    DateTimeOffset? ResolvedAt = null,
    string? Location = null,
    string? Description = null,
    string? ImpactSummary = null,
    decimal? EstimatedLossAmount = null,
    string? ResolutionNotes = null,
    string? ReportedByName = null,
    string? ResolvedByName = null,
    string? PhotoUrl = null,
    Guid? AssetId = null);

public record ResolveCafeIncidentRequest(
    DateTimeOffset? ResolvedAt = null,
    string? ResolutionNotes = null,
    string? ResolvedByName = null,
    decimal? EstimatedLossAmount = null);
