using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Domain.Constants;

namespace Sugarista.Infrastructure.Services;

public sealed class AdminSessionValidationService : IAdminSessionValidationService
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(15);
    private sealed record CachedAdminState(
        bool IsActive,
        bool IsSuperAdmin,
        int TokenVersion,
        IReadOnlyList<string> Permissions);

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
        var result = await ValidateSessionAsync(userId, tokenVersion, cancellationToken);
        return result.IsValid;
    }

    public async Task<AdminSessionValidationResult> ValidateSessionAsync(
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
                .Select(user => new
                {
                    user.IsActive,
                    user.IsSuperAdmin,
                    user.TokenVersion,
                    user.Role,
                    DirectPermissions = user.Permissions.Select(p => p.PermissionKey).ToList(),
                })
                .FirstOrDefaultAsync(cancellationToken);

            if (row is null || !row.IsActive)
            {
                state = new CachedAdminState(false, false, 0, []);
            }
            else if (row.IsSuperAdmin)
            {
                state = new CachedAdminState(true, true, Math.Max(1, row.TokenVersion), []);
            }
            else
            {
                var rolePermissions = await dbContext.AdminRoles
                    .AsNoTracking()
                    .Where(entity => entity.Name == row.Role)
                    .SelectMany(entity => entity.Permissions)
                    .Select(permission => permission.PermissionKey)
                    .ToListAsync(cancellationToken);

                var effectivePermissions = row.DirectPermissions
                    .Concat(rolePermissions)
                    .Where(AdminPermissions.IsValid)
                    .Distinct(StringComparer.Ordinal)
                    .ToArray();

                state = new CachedAdminState(
                    true,
                    false,
                    Math.Max(1, row.TokenVersion),
                    effectivePermissions);
            }

            _cache.Set(cacheKey, state, CacheDuration);
        }

        if (!state.IsActive)
        {
            return AdminSessionValidationResult.Invalid;
        }

        // Tokens issued before this security upgrade have no "ver" claim; allow them
        // only while TokenVersion is still 1 so existing production sessions are not
        // disrupted on deploy, while logout / password-reset / deactivation revokes them immediately.
        var versionMatches = !tokenVersion.HasValue
            ? state.TokenVersion == 1
            : tokenVersion.Value == state.TokenVersion;

        if (!versionMatches)
        {
            return AdminSessionValidationResult.Invalid;
        }

        return new AdminSessionValidationResult(true, state.IsSuperAdmin, state.Permissions);
    }

    public void Invalidate(Guid userId)
    {
        _cache.Remove(BuildCacheKey(userId));
    }

    private static string BuildCacheKey(Guid userId) => $"admin-session-state:{userId:N}";
}
