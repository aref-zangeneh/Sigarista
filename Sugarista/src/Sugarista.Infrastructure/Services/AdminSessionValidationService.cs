using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Sugarista.Application.Common.Interfaces;

namespace Sugarista.Infrastructure.Services;

public sealed class AdminSessionValidationService : IAdminSessionValidationService
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(15);
    private sealed record CachedAdminState(bool IsActive, int TokenVersion);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IMemoryCache _cache;

    public AdminSessionValidationService(
        IServiceScopeFactory scopeFactory,
        IMemoryCache cache)
    {
        _scopeFactory = scopeFactory;
        _cache = cache;
    }

    public async Task<bool> IsSessionValidAsync(
        Guid userId,
        int? tokenVersion,
        CancellationToken cancellationToken = default)
    {
        var cacheKey = BuildCacheKey(userId);
        if (!_cache.TryGetValue(cacheKey, out CachedAdminState? state) || state is null)
        {
            using var scope = _scopeFactory.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            var row = await dbContext.AdminUsers
                .AsNoTracking()
                .Where(user => user.Id == userId)
                .Select(user => new { user.IsActive, user.TokenVersion })
                .FirstOrDefaultAsync(cancellationToken);

            state = row is null
                ? new CachedAdminState(false, 0)
                : new CachedAdminState(row.IsActive, Math.Max(1, row.TokenVersion));

            _cache.Set(cacheKey, state, CacheDuration);
        }

        if (!state.IsActive)
        {
            return false;
        }

        // Tokens issued before this security upgrade have no "ver" claim; allow them
        // only while TokenVersion is still 1 so existing production sessions are not
        // disrupted on deploy, while logout / password-reset / deactivation revokes them immediately.
        if (!tokenVersion.HasValue)
        {
            return state.TokenVersion == 1;
        }

        return tokenVersion.Value == state.TokenVersion;
    }

    public void Invalidate(Guid userId)
    {
        _cache.Remove(BuildCacheKey(userId));
    }

    private static string BuildCacheKey(Guid userId) => $"admin-session-state:{userId:N}";
}
