using System.Collections.Concurrent;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;

namespace Sugarista.Api.Security;

public sealed record RateLimitPolicySpec(string Name, int PermitLimit, TimeSpan Window);

public sealed record RateLimitDecision(
    bool Allowed,
    bool IsPermanentBlock,
    int StrikeCount,
    int RetryAfterSeconds,
    string PolicyName,
    string Message);

/// <summary>
/// Progressive escalating rate limiter &amp; persistent blocker tailored for a cafe/restaurant system.
/// Escalation ladder on repeated breaches (cooldown-aware so bursts during an active block don't
/// instantly skip stages):
///   Strike 1 → 2m | Strike 2 → 5m | Strike 3 → 15m | Strike 4 → 30m | Strike 5 → 48h | Strike 6+ → Permanent.
/// </summary>
public sealed class ProgressiveRateLimitService
{
    public static readonly RateLimitPolicySpec AuthPolicy = new("auth", 12, TimeSpan.FromMinutes(1));
    public static readonly RateLimitPolicySpec CheckoutPolicy = new("checkout", 40, TimeSpan.FromMinutes(1));
    public static readonly RateLimitPolicySpec UploadsPolicy = new("uploads", 60, TimeSpan.FromMinutes(1));
    public static readonly RateLimitPolicySpec HeavyAdminPolicy = new("heavy-admin", 20, TimeSpan.FromMinutes(1));
    public static readonly RateLimitPolicySpec AdminGeneralPolicy = new("admin-general", 300, TimeSpan.FromMinutes(1));
    public static readonly RateLimitPolicySpec PublicGeneralPolicy = new("public-general", 180, TimeSpan.FromMinutes(1));

    private sealed class WindowCounter
    {
        public long WindowStartTicks;
        public int Count;
    }

    private sealed record CachedBlockState(
        bool IsPermanent,
        DateTimeOffset? BlockedUntilUtc,
        int StrikeCount,
        string PolicyName,
        DateTimeOffset CachedAtUtc);

    private static readonly TimeSpan BlockCacheTtl = TimeSpan.FromSeconds(30);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ProgressiveRateLimitService> _logger;
    private readonly ConcurrentDictionary<string, WindowCounter> _counters = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, CachedBlockState> _blockCache = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _keyLocks = new(StringComparer.Ordinal);

    public ProgressiveRateLimitService(
        IServiceScopeFactory scopeFactory,
        ILogger<ProgressiveRateLimitService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public static bool IsExemptPath(PathString path, ClaimsPrincipal? user)
    {
        if (!path.HasValue)
        {
            return true;
        }

        var value = path.Value ?? string.Empty;

        // Healthchecks, static public files, SSE streams, and service-key endpoints
        if (path.StartsWithSegments("/health") ||
            path.StartsWithSegments("/api/files") ||
            path.StartsWithSegments("/api/print-agent") ||
            path.StartsWithSegments("/api/pricing-sync") ||
            value.EndsWith("/stream", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // Static assets of admin/public UI (non-API)
        if (!path.StartsWithSegments("/api") &&
            !path.StartsWithSegments("/mag") &&
            !path.StartsWithSegments("/r"))
        {
            return true;
        }

        // Always allow SuperAdmin to reach the unblock endpoint as an emergency safety valve
        if (path.StartsWithSegments("/api/admin/security/rate-limit-blocks") &&
            string.Equals(
                user?.FindFirst(AdminPermissions.SuperAdminClaimType)?.Value,
                bool.TrueString,
                StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }

    public static RateLimitPolicySpec ResolvePolicy(PathString path, string method)
    {
        if (path.StartsWithSegments("/api/auth") ||
            path.StartsWithSegments("/api/customers/auth") ||
            path.StartsWithSegments("/api/setup"))
        {
            return AuthPolicy;
        }

        if (path.StartsWithSegments("/api/admin/uploads"))
        {
            return UploadsPolicy;
        }

        if (HttpMethods.IsPost(method) &&
            (path.StartsWithSegments("/api/admin/backups/run") ||
             path.StartsWithSegments("/api/admin/ai-agent/chat") ||
             path.StartsWithSegments("/api/admin/exports/jobs") ||
             path.StartsWithSegments("/api/admin/maintenance/cleanup")))
        {
            return HeavyAdminPolicy;
        }

        if (path.StartsWithSegments("/api/admin"))
        {
            return AdminGeneralPolicy;
        }

        if (path.StartsWithSegments("/api/orders") ||
            path.StartsWithSegments("/api/payments") ||
            path.StartsWithSegments("/api/discounts"))
        {
            return CheckoutPolicy;
        }

        return PublicGeneralPolicy;
    }

    public static (string ClientKey, string SubjectLabel) ResolveClientIdentity(HttpContext context)
    {
        var ip = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        if (context.User?.Identity?.IsAuthenticated == true)
        {
            var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
            var username = context.User.FindFirstValue(ClaimTypes.Name) ?? userId ?? ip;
            if (!string.IsNullOrWhiteSpace(userId))
            {
                return ($"user:{userId.Trim().ToLowerInvariant()}", $"{username} ({ip})");
            }
        }

        return ($"ip:{ip.Trim().ToLowerInvariant()}", ip);
    }

    public async Task<RateLimitDecision> EvaluateAsync(
        string clientKey,
        string subjectLabel,
        RateLimitPolicySpec policy,
        string? requestPath,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken = default)
    {
        // 1. Check active / permanent block (cached + DB-backed)
        var existingBlock = await GetCachedOrDbBlockAsync(clientKey, nowUtc, cancellationToken);
        if (existingBlock is not null)
        {
            if (existingBlock.IsPermanent)
            {
                return new RateLimitDecision(
                    Allowed: false,
                    IsPermanentBlock: true,
                    StrikeCount: existingBlock.StrikeCount,
                    RetryAfterSeconds: 0,
                    PolicyName: existingBlock.PolicyName,
                    Message: "دسترسی شما به دلیل تخطی مکرر از محدودیت نرخ درخواست به‌صورت دائمی مسدود شده است. برای رفع مسدودیت با پشتیبانی تماس بگیرید.");
            }

            if (existingBlock.BlockedUntilUtc.HasValue && existingBlock.BlockedUntilUtc.Value > nowUtc)
            {
                var remainingSec = Math.Max(1, (int)Math.Ceiling((existingBlock.BlockedUntilUtc.Value - nowUtc).TotalSeconds));
                return new RateLimitDecision(
                    Allowed: false,
                    IsPermanentBlock: false,
                    StrikeCount: existingBlock.StrikeCount,
                    RetryAfterSeconds: remainingSec,
                    PolicyName: existingBlock.PolicyName,
                    Message: BuildTemporaryBlockMessage(existingBlock.StrikeCount, TimeSpan.FromSeconds(remainingSec)));
            }
        }

        // 2. Evaluate fixed-window counter for this (clientKey, policy)
        var counterKey = $"{clientKey}|{policy.Name}";
        var counter = _counters.GetOrAdd(counterKey, _ => new WindowCounter
        {
            WindowStartTicks = nowUtc.UtcTicks,
            Count = 0,
        });

        int currentCount;
        lock (counter)
        {
            if (nowUtc.UtcTicks - counter.WindowStartTicks >= policy.Window.Ticks)
            {
                counter.WindowStartTicks = nowUtc.UtcTicks;
                counter.Count = 0;
            }

            counter.Count++;
            currentCount = counter.Count;
        }

        if (currentCount <= policy.PermitLimit)
        {
            return new RateLimitDecision(true, false, 0, 0, policy.Name, string.Empty);
        }

        // 3. Limit exceeded → serialize per clientKey and escalate one stage in DB!
        var keyLock = _keyLocks.GetOrAdd(clientKey, _ => new SemaphoreSlim(1, 1));
        await keyLock.WaitAsync(cancellationToken);
        try
        {
            // Re-check cache after acquiring lock so concurrent burst requests don't double-strike
            if (_blockCache.TryGetValue(clientKey, out var refreshed) &&
                (refreshed.IsPermanent || (refreshed.BlockedUntilUtc.HasValue && refreshed.BlockedUntilUtc.Value > nowUtc)))
            {
                var rem = refreshed.IsPermanent
                    ? 0
                    : Math.Max(1, (int)Math.Ceiling((refreshed.BlockedUntilUtc!.Value - nowUtc).TotalSeconds));
                return new RateLimitDecision(
                    Allowed: false,
                    IsPermanentBlock: refreshed.IsPermanent,
                    StrikeCount: refreshed.StrikeCount,
                    RetryAfterSeconds: rem,
                    PolicyName: refreshed.PolicyName,
                    Message: refreshed.IsPermanent
                        ? "دسترسی شما به دلیل تخطی مکرر از محدودیت نرخ درخواست به‌صورت دائمی مسدود شده است."
                        : BuildTemporaryBlockMessage(refreshed.StrikeCount, TimeSpan.FromSeconds(rem)));
            }

            var block = await RecordViolationInDbAsync(clientKey, subjectLabel, policy.Name, requestPath, nowUtc, cancellationToken);

            // Reset window counter so once the temporary block expires, the user gets a fresh window
            lock (counter)
            {
                counter.WindowStartTicks = nowUtc.UtcTicks;
                counter.Count = 0;
            }

            _blockCache[clientKey] = new CachedBlockState(
                block.IsPermanent,
                block.BlockedUntilUtc,
                block.StrikeCount,
                block.PolicyName,
                nowUtc);

            _logger.LogWarning(
                "Progressive rate limit triggered for {ClientKey} ({Subject}) on {Path} [Policy={Policy}, Strike={Strike}, Permanent={Permanent}, Until={Until}]",
                clientKey,
                subjectLabel,
                requestPath,
                policy.Name,
                block.StrikeCount,
                block.IsPermanent,
                block.BlockedUntilUtc);

            if (block.IsPermanent)
            {
                return new RateLimitDecision(
                    Allowed: false,
                    IsPermanentBlock: true,
                    StrikeCount: block.StrikeCount,
                    RetryAfterSeconds: 0,
                    PolicyName: policy.Name,
                    Message: "دسترسی شما به دلیل تخطی مکرر از محدودیت نرخ درخواست به‌صورت دائمی مسدود شده است. برای رفع مسدودیت با پشتیبانی تماس بگیرید.");
            }

            var remaining = block.GetRemainingDuration(nowUtc) ?? TimeSpan.FromMinutes(2);
            var retrySeconds = Math.Max(1, (int)Math.Ceiling(remaining.TotalSeconds));
            return new RateLimitDecision(
                Allowed: false,
                IsPermanentBlock: false,
                StrikeCount: block.StrikeCount,
                RetryAfterSeconds: retrySeconds,
                PolicyName: policy.Name,
                Message: BuildTemporaryBlockMessage(block.StrikeCount, remaining));
        }
        finally
        {
            keyLock.Release();
        }
    }

    public void InvalidateClient(string clientKey)
    {
        var normalized = clientKey.Trim().ToLowerInvariant();
        _blockCache.TryRemove(normalized, out _);
        foreach (var key in _counters.Keys)
        {
            if (key.StartsWith(normalized + "|", StringComparison.Ordinal))
            {
                _counters.TryRemove(key, out _);
            }
        }
    }

    public void InvalidateAll()
    {
        _blockCache.Clear();
        _counters.Clear();
    }

    private async Task<CachedBlockState?> GetCachedOrDbBlockAsync(
        string clientKey,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken)
    {
        if (_blockCache.TryGetValue(clientKey, out var cached))
        {
            if (cached.IsPermanent ||
                (cached.BlockedUntilUtc.HasValue && cached.BlockedUntilUtc.Value > nowUtc) ||
                (nowUtc - cached.CachedAtUtc) < BlockCacheTtl)
            {
                return cached;
            }
        }

        try
        {
            using var scope = _scopeFactory.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            var row = await dbContext.RateLimitBlocks
                .AsNoTracking()
                .Where(b => b.ClientKey == clientKey)
                .Select(b => new { b.IsPermanent, b.BlockedUntilUtc, b.StrikeCount, b.PolicyName })
                .FirstOrDefaultAsync(cancellationToken);

            var state = row is null
                ? new CachedBlockState(false, null, 0, string.Empty, nowUtc)
                : new CachedBlockState(row.IsPermanent, row.BlockedUntilUtc, row.StrikeCount, row.PolicyName, nowUtc);

            _blockCache[clientKey] = state;
            return state;
        }
        catch (Exception ex)
        {
            // Never take the site down if DB is temporarily starting up (first-run / setup mode)
            _logger.LogDebug(ex, "Skipped DB lookup for progressive rate-limit state of {ClientKey}.", clientKey);
            return null;
        }
    }

    private async Task<RateLimitBlock> RecordViolationInDbAsync(
        string clientKey,
        string subjectLabel,
        string policyName,
        string? requestPath,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            var block = await dbContext.RateLimitBlocks
                .FirstOrDefaultAsync(b => b.ClientKey == clientKey, cancellationToken);

            if (block is null)
            {
                block = new RateLimitBlock(clientKey, subjectLabel);
                dbContext.RateLimitBlocks.Add(block);
            }

            block.RecordViolation(policyName, requestPath, subjectLabel, nowUtc);
            await dbContext.SaveChangesAsync(cancellationToken);
            return block;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to persist rate-limit violation for {ClientKey}; applying in-memory block.", clientKey);
            var fallback = new RateLimitBlock(clientKey, subjectLabel);
            fallback.RecordViolation(policyName, requestPath, subjectLabel, nowUtc);
            return fallback;
        }
    }

    private static string BuildTemporaryBlockMessage(int strike, TimeSpan remaining)
    {
        if (remaining.TotalHours >= 1)
        {
            var hours = Math.Max(1, (int)Math.Ceiling(remaining.TotalHours));
            return $"تعداد درخواست‌های شما بیش از حد مجاز بوده است (مرحله {strike}). دسترسی شما به مدت {hours} ساعت مسدود شده است.";
        }

        var minutes = Math.Max(1, (int)Math.Ceiling(remaining.TotalMinutes));
        return $"تعداد درخواست‌های شما بیش از حد مجاز بوده است (مرحله {strike}). لطفاً {minutes} دقیقهٔ دیگر دوباره تلاش کنید.";
    }
}
