using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Sugarista.Api.Authorization;
using Sugarista.Api.Security;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Domain.Constants;

namespace Sugarista.Api.Controllers;

/// <summary>
/// Admin management of progressive rate-limit blocks (2m → 5m → 15m → 30m → 48h → Permanent).
/// Allows admins to inspect active/permanent blocks and unblock any IP or user in one click.
/// </summary>
[Authorize]
[Route("api/admin/security/rate-limit-blocks")]
public sealed class AdminRateLimitSecurityController : ApiControllerBase
{
    private readonly IApplicationDbContext _dbContext;
    private readonly ProgressiveRateLimitService _rateLimitService;
    private readonly IAuditLog _audit;

    public AdminRateLimitSecurityController(
        IApplicationDbContext dbContext,
        ProgressiveRateLimitService rateLimitService,
        IAuditLog audit)
    {
        _dbContext = dbContext;
        _rateLimitService = rateLimitService;
        _audit = audit;
    }

    [HttpGet]
    [RequireAnyPermission(AdminPermissions.Security.View, AdminPermissions.Discounts.View)]
    public async Task<ActionResult<IReadOnlyList<RateLimitBlockDto>>> List(
        [FromQuery] bool activeOnly = false,
        CancellationToken cancellationToken = default)
    {
        var nowUtc = DateTimeOffset.UtcNow;
        var query = _dbContext.RateLimitBlocks.AsNoTracking();

        if (activeOnly)
        {
            query = query.Where(b => b.IsPermanent || (b.BlockedUntilUtc.HasValue && b.BlockedUntilUtc > nowUtc));
        }

        var rows = await query
            .OrderByDescending(b => b.IsPermanent)
            .ThenByDescending(b => b.BlockedUntilUtc)
            .ThenByDescending(b => b.LastViolationAtUtc)
            .Take(200)
            .ToListAsync(cancellationToken);

        var result = rows.Select(b => new RateLimitBlockDto(
            b.Id,
            b.ClientKey,
            b.SubjectLabel ?? b.ClientKey,
            b.PolicyName,
            b.StrikeCount,
            b.IsPermanent,
            b.IsCurrentlyBlocked(nowUtc),
            b.BlockedUntilUtc,
            b.LastViolationAtUtc,
            b.LastPath,
            b.Reason)).ToList();

        return Ok(result);
    }

    [HttpPost("{id:guid}/unblock")]
    [RequireAnyPermission(AdminPermissions.Security.Manage, AdminPermissions.Discounts.Update)]
    public async Task<IActionResult> Unblock(Guid id, CancellationToken cancellationToken = default)
    {
        var block = await _dbContext.RateLimitBlocks
            .FirstOrDefaultAsync(b => b.Id == id, cancellationToken);
        if (block is null)
        {
            return NotFound(new { message = "رکورد مسدودیت پیدا نشد." });
        }

        block.Unblock();
        await _dbContext.SaveChangesAsync(cancellationToken);
        _rateLimitService.InvalidateClient(block.ClientKey);
        _audit.Write("rate_limit_unblocked", block.ClientKey);

        return Ok(new { unblocked = true, clientKey = block.ClientKey });
    }

    [HttpDelete("{id:guid}")]
    [RequireAnyPermission(AdminPermissions.Security.Manage, AdminPermissions.Discounts.Update)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken = default)
    {
        var block = await _dbContext.RateLimitBlocks
            .FirstOrDefaultAsync(b => b.Id == id, cancellationToken);
        if (block is null)
        {
            return NotFound(new { message = "رکورد مسدودیت پیدا نشد." });
        }

        var key = block.ClientKey;
        _dbContext.RateLimitBlocks.Remove(block);
        await _dbContext.SaveChangesAsync(cancellationToken);
        _rateLimitService.InvalidateClient(key);
        _audit.Write("rate_limit_deleted", key);

        return NoContent();
    }

    [HttpPost("unblock-all")]
    [RequirePermission(AdminPermissions.Security.Manage)]
    public async Task<IActionResult> UnblockAll(CancellationToken cancellationToken = default)
    {
        var active = await _dbContext.RateLimitBlocks
            .Where(b => b.IsPermanent || b.BlockedUntilUtc != null || b.StrikeCount > 0)
            .ToListAsync(cancellationToken);

        foreach (var block in active)
        {
            block.Unblock();
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        _rateLimitService.InvalidateAll();
        _audit.Write("rate_limit_unblocked_all", $"count={active.Count}");

        return Ok(new { unblockedCount = active.Count });
    }
}

public sealed record RateLimitBlockDto(
    Guid Id,
    string ClientKey,
    string SubjectLabel,
    string PolicyName,
    int StrikeCount,
    bool IsPermanent,
    bool IsCurrentlyBlocked,
    DateTimeOffset? BlockedUntilUtc,
    DateTimeOffset LastViolationAtUtc,
    string? LastPath,
    string? Reason);
