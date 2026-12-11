using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sugarista.Application.Common.MultiTenancy;
using Sugarista.Domain.MultiTenancy;
using Sugarista.Infrastructure.Data.DbConnection;

namespace Sugarista.Infrastructure.MultiTenancy;

/// <summary>
/// Resolves incoming HTTP hosts (both custom domains like <c>menu.cafex.ir</c> and
/// wildcard subdomains like <c>cafex.sugarista.ir</c>) to a cached <see cref="TenantInfo"/>.
/// </summary>
public sealed class TenantResolver : ITenantResolver
{
    private const string HostCachePrefix = "mt:host:";
    private const string IdCachePrefix = "mt:id:";
    private const string OwnerCacheKey = "mt:owner";

    private readonly MasterDbContext _masterDb;
    private readonly DbConnectionManager _dbConnectionManager;
    private readonly IMemoryCache _cache;
    private readonly MultiTenancyOptions _options;
    private readonly ILogger<TenantResolver> _logger;

    public TenantResolver(
        MasterDbContext masterDb,
        DbConnectionManager dbConnectionManager,
        IMemoryCache cache,
        IOptions<MultiTenancyOptions> options,
        ILogger<TenantResolver> logger)
    {
        _masterDb = masterDb;
        _dbConnectionManager = dbConnectionManager;
        _cache = cache;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<TenantInfo?> ResolveByHostAsync(string? host, CancellationToken cancellationToken = default)
    {
        if (!_options.Enabled)
        {
            return CreateFallbackOwner();
        }

        var normalizedHost = NormalizeHost(host);
        if (string.IsNullOrWhiteSpace(normalizedHost) || IsLocalOrPrimaryHost(normalizedHost))
        {
            return await GetPlatformOwnerAsync(cancellationToken);
        }

        var cacheKey = $"{HostCachePrefix}{normalizedHost}";
        if (_cache.TryGetValue(cacheKey, out TenantInfo? cached))
        {
            return cached;
        }

        TenantInfo? resolved = null;
        try
        {
            // 1. Exact domain match (covers both custom domains like menu.cafex.ir and explicit subdomains)
            var domainMatch = await _masterDb.TenantDomains
                .AsNoTracking()
                .Include(d => d.Tenant)
                .FirstOrDefaultAsync(d => d.Hostname == normalizedHost, cancellationToken);

            if (domainMatch?.Tenant is not null)
            {
                resolved = TenantInfo.FromEntity(domainMatch.Tenant);
            }
            else
            {
                // 2. Wildcard subdomain match ({slug}.{BaseDomain})
                var subdomainSlug = ExtractSubdomainSlug(normalizedHost, _options.BaseDomain);
                if (!string.IsNullOrWhiteSpace(subdomainSlug))
                {
                    var tenant = await _masterDb.Tenants
                        .AsNoTracking()
                        .FirstOrDefaultAsync(t => t.Slug == subdomainSlug, cancellationToken);

                    if (tenant is not null)
                    {
                        resolved = TenantInfo.FromEntity(tenant);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Master DB lookup failed while resolving host '{Host}'.", normalizedHost);
            return null;
        }

        var ttl = TimeSpan.FromSeconds(Math.Clamp(_options.CacheDurationSeconds, 5, 300));
        _cache.Set(cacheKey, resolved, ttl);
        if (resolved is not null)
        {
            _cache.Set($"{IdCachePrefix}{resolved.Id}", resolved, ttl);
        }

        return resolved;
    }

    public async Task<TenantInfo?> ResolveByIdAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        if (!_options.Enabled)
        {
            return CreateFallbackOwner();
        }

        var cacheKey = $"{IdCachePrefix}{tenantId}";
        if (_cache.TryGetValue(cacheKey, out TenantInfo? cached))
        {
            return cached;
        }

        var tenant = await _masterDb.Tenants
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == tenantId, cancellationToken);

        var info = tenant is null ? null : TenantInfo.FromEntity(tenant);
        var ttl = TimeSpan.FromSeconds(Math.Clamp(_options.CacheDurationSeconds, 5, 300));
        _cache.Set(cacheKey, info, ttl);
        return info;
    }

    public async Task<TenantInfo> GetPlatformOwnerAsync(CancellationToken cancellationToken = default)
    {
        if (!_options.Enabled)
        {
            return CreateFallbackOwner();
        }

        if (_cache.TryGetValue(OwnerCacheKey, out TenantInfo? cached) && cached is not null)
        {
            return cached;
        }

        try
        {
            var owner = await _masterDb.Tenants
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.TenantType == TenantType.PlatformOwner, cancellationToken);

            var info = owner is not null ? TenantInfo.FromEntity(owner) : CreateFallbackOwner();
            var ttl = TimeSpan.FromSeconds(Math.Clamp(_options.CacheDurationSeconds, 5, 300));
            _cache.Set(OwnerCacheKey, info, ttl);
            return info;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Falling back to built-in PlatformOwner tenant while Master DB is unavailable.");
            return CreateFallbackOwner();
        }
    }

    public void InvalidateCache(string? hostname = null, Guid? tenantId = null)
    {
        if (!string.IsNullOrWhiteSpace(hostname))
        {
            _cache.Remove($"{HostCachePrefix}{NormalizeHost(hostname)}");
        }

        if (tenantId.HasValue)
        {
            _cache.Remove($"{IdCachePrefix}{tenantId.Value}");
        }

        _cache.Remove(OwnerCacheKey);
    }

    public static string NormalizeHost(string? host)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return string.Empty;
        }

        var trimmed = host.Trim().ToLowerInvariant();
        var colon = trimmed.IndexOf(':');
        if (colon > 0)
        {
            trimmed = trimmed[..colon];
        }

        return trimmed.TrimEnd('.');
    }

    public static string? ExtractSubdomainSlug(string normalizedHost, string baseDomain)
    {
        if (string.IsNullOrWhiteSpace(normalizedHost) || string.IsNullOrWhiteSpace(baseDomain))
        {
            return null;
        }

        var normalizedBase = NormalizeHost(baseDomain);
        var suffix = "." + normalizedBase;
        if (!normalizedHost.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var sub = normalizedHost[..^suffix.Length];
        if (string.IsNullOrWhiteSpace(sub) || sub.Contains('.') || sub is "www" or "api")
        {
            return null;
        }

        return sub;
    }

    private bool IsLocalOrPrimaryHost(string normalizedHost)
    {
        if (normalizedHost is "localhost" or "127.0.0.1" or "::1")
        {
            return true;
        }

        var baseDomain = NormalizeHost(_options.BaseDomain);
        return !string.IsNullOrWhiteSpace(baseDomain) &&
               (normalizedHost == baseDomain || normalizedHost == $"www.{baseDomain}");
    }

    private TenantInfo CreateFallbackOwner()
    {
        var dbName = _dbConnectionManager.CurrentSettings?.Database ?? "sugarista";
        return TenantInfo.CreatePlatformOwnerFallback(
            slug: _options.OwnerSlug,
            displayName: _options.OwnerDisplayName,
            databaseName: dbName);
    }
}
