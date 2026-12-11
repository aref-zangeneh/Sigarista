using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using Sugarista.Application.Common.MultiTenancy;
using Sugarista.Infrastructure.Data.DbConnection;

namespace Sugarista.Infrastructure.MultiTenancy;

/// <summary>
/// Manages pooled <see cref="NpgsqlDataSource"/> instances for the Master Control Plane DB
/// and each isolated tenant PostgreSQL database.
///
/// Key safety guarantee:
/// For the <c>PlatformOwner</c> tenant (Sugarista), this pool ALWAYS returns the exact
/// live <see cref="NpgsqlDataSource"/> from <see cref="DbConnectionManager"/> without
/// altering Sugarista's production connection or pool behavior.
/// </summary>
public sealed class TenantDataSourcePool : IDisposable
{
    private readonly DbConnectionManager _dbConnectionManager;
    private readonly MultiTenancyOptions _options;
    private readonly ILogger<TenantDataSourcePool> _logger;
    private readonly ConcurrentDictionary<string, NpgsqlDataSource> _tenantPools = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _masterSync = new();
    private NpgsqlDataSource? _masterDataSource;
    private string? _masterConnectionSignature;

    public TenantDataSourcePool(
        DbConnectionManager dbConnectionManager,
        IOptions<MultiTenancyOptions> options,
        ILogger<TenantDataSourcePool> logger)
    {
        _dbConnectionManager = dbConnectionManager;
        _options = options.Value;
        _logger = logger;
    }

    /// <summary>
    /// Returns the <see cref="NpgsqlDataSource"/> for the active tenant.
    /// For <c>PlatformOwner</c> or when multi-tenancy is disabled, delegates directly
    /// to <see cref="DbConnectionManager.GetDataSource"/>.
    /// </summary>
    public NpgsqlDataSource? GetTenantDataSource(TenantInfo tenant)
    {
        if (!_options.Enabled || tenant.IsPlatformOwner)
        {
            return _dbConnectionManager.GetDataSource();
        }

        var baseSettings = _dbConnectionManager.CurrentSettings;
        if (baseSettings is null)
        {
            return null;
        }

        // If a tenant explicitly points to the primary database name, reuse the primary pool.
        if (string.Equals(tenant.DatabaseName, baseSettings.Database, StringComparison.OrdinalIgnoreCase))
        {
            return _dbConnectionManager.GetDataSource();
        }

        var key = $"{baseSettings.Host}:{baseSettings.Port}/{tenant.DatabaseName}";
        return _tenantPools.GetOrAdd(key, _ =>
        {
            var connectionString = BuildDatabaseConnectionString(
                baseSettings,
                tenant.DatabaseName,
                maxPoolSize: Math.Clamp(_options.MaxPoolSizePerTenant, 2, 25),
                idleLifetimeSeconds: Math.Clamp(_options.ConnectionIdleLifetimeSeconds, 15, 300));

            _logger.LogInformation(
                "Created pooled NpgsqlDataSource for tenant '{Slug}' (database: {Database}, MaxPoolSize: {MaxPool}).",
                tenant.Slug,
                tenant.DatabaseName,
                _options.MaxPoolSizePerTenant);

            return new NpgsqlDataSourceBuilder(connectionString).Build();
        });
    }

    /// <summary>
    /// Returns the <see cref="NpgsqlDataSource"/> for the separate Master Control Plane DB
    /// (<c>sugarista_master</c>), or null while the primary DB is in first-run setup mode.
    /// </summary>
    public NpgsqlDataSource? GetMasterDataSource()
    {
        lock (_masterSync)
        {
            var connectionString = ResolveMasterConnectionString();
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                return null;
            }

            if (_masterDataSource is not null && string.Equals(_masterConnectionSignature, connectionString, StringComparison.Ordinal))
            {
                return _masterDataSource;
            }

            _masterDataSource?.Dispose();
            _masterDataSource = new NpgsqlDataSourceBuilder(connectionString).Build();
            _masterConnectionSignature = connectionString;
            return _masterDataSource;
        }
    }

    /// <summary>
    /// Builds a connection string targeting the PostgreSQL server's maintenance <c>postgres</c>
    /// database (used only when provisioning <c>sugarista_master</c> or a new tenant DB).
    /// </summary>
    public string? BuildAdminServerConnectionString()
    {
        var baseSettings = _dbConnectionManager.CurrentSettings;
        if (baseSettings is null)
        {
            return null;
        }

        return BuildDatabaseConnectionString(baseSettings, "postgres", maxPoolSize: 2, idleLifetimeSeconds: 30);
    }

    public void EvictDatabase(string databaseName)
    {
        foreach (var kvp in _tenantPools)
        {
            if (kvp.Key.EndsWith($"/{databaseName}", StringComparison.OrdinalIgnoreCase) &&
                _tenantPools.TryRemove(kvp.Key, out var removed))
            {
                removed.Dispose();
            }
        }
    }

    private string? ResolveMasterConnectionString()
    {
        if (!string.IsNullOrWhiteSpace(_options.MasterConnectionString))
        {
            return _options.MasterConnectionString.Trim();
        }

        var baseSettings = _dbConnectionManager.CurrentSettings;
        if (baseSettings is null)
        {
            return null;
        }

        var masterDb = string.IsNullOrWhiteSpace(_options.MasterDatabaseName)
            ? "sugarista_master"
            : _options.MasterDatabaseName.Trim();

        return BuildDatabaseConnectionString(baseSettings, masterDb, maxPoolSize: 8, idleLifetimeSeconds: 60);
    }

    private static string BuildDatabaseConnectionString(
        DbConnectionSettings baseSettings,
        string databaseName,
        int maxPoolSize,
        int idleLifetimeSeconds)
    {
        var builder = new NpgsqlConnectionStringBuilder(baseSettings.ToConnectionString())
        {
            Database = databaseName,
            MaxPoolSize = maxPoolSize,
            MinPoolSize = 0,
            ConnectionIdleLifetime = idleLifetimeSeconds,
        };

        return builder.ConnectionString;
    }

    public void Dispose()
    {
        lock (_masterSync)
        {
            _masterDataSource?.Dispose();
            _masterDataSource = null;
        }

        foreach (var pool in _tenantPools.Values)
        {
            pool.Dispose();
        }

        _tenantPools.Clear();
    }
}
