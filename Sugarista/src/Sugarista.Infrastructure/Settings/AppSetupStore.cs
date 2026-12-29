using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Sugarista.Application.Sms;
using Sugarista.Infrastructure.Data.DbConnection;

namespace Sugarista.Infrastructure.Settings;

/// <summary>Server-side secrets the application creates for itself (WordPress-style).</summary>
public sealed class AppSetupSecrets
{
    /// <summary>JWT bearer signing key. Generated on first run when the environment does not provide a strong one.</summary>
    public string? JwtSigningKey { get; set; }

    /// <summary>Admin panel username chosen on the first-run setup page.</summary>
    public string? AdminUsername { get; set; }

    public string? AdminDisplayName { get; set; }

    /// <summary>Admin panel password chosen on the first-run setup page (used for seeding only).</summary>
    public string? AdminPassword { get; set; }

    /// <summary>
    /// Route control for special paths. null = default behaviour.
    /// <para>SetupPageEnabled: when the database is configured, the setup page
    /// is closed by default and can be re-opened from the admin panel.</para>
    /// <para>PublicHealthEnabled: the public /health endpoint; on by default.
    /// The container's internal healthcheck is never affected.</para>
    /// </summary>
    public bool? SetupPageEnabled { get; set; }

    public DateTimeOffset? SetupPageExpiresAtUtc { get; set; }

    public bool? PublicHealthEnabled { get; set; }

    /// <summary>Swagger/API docs (/swagger). Default closed in production,
    /// open in Development. Openable from the admin panel for maintenance.</summary>
    public bool? SwaggerEnabled { get; set; }

    public DateTimeOffset? SwaggerExpiresAtUtc { get; set; }

    public DateTimeOffset? DbAdminExpiresAtUtc { get; set; }

    /// <summary>Log minimum level changed from the admin panel at runtime
    /// (e.g. "Warning"). null = follow the appsettings default.</summary>
    public string? LoggingMinimumLevel { get; set; }

    /// <summary>Serialized SmsGlobalSettings (admin panel → /api/admin/sms/settings).</summary>
    public string? SmsSettingsJson { get; set; }

    [JsonIgnore]
    public bool HasBootstrapAdmin =>
        !string.IsNullOrWhiteSpace(AdminUsername) && !string.IsNullOrWhiteSpace(AdminPassword);
}

/// <summary>
/// Stores <c>app-setup.json</c> next to <c>db-connection.json</c>. Values are merged
/// into the existing file so first-run writes never lose earlier secrets.
/// </summary>
public sealed class AppSetupStore
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private readonly string _filePath;
    private readonly ILogger<AppSetupStore> _logger;

    public AppSetupStore(DbConfigStore dbConfigStore, ILogger<AppSetupStore> logger)
    {
        var directory = Path.GetDirectoryName(dbConfigStore.FilePath);
        _filePath = string.IsNullOrEmpty(directory)
            ? "app-setup.json"
            : Path.Combine(directory, "app-setup.json");
        _logger = logger;
    }

    public string FilePath => _filePath;

    /// <summary>
    /// Marker file for the /db-admin (Adminer) special route. The nginx proxy
    /// mounts the same directory read-only and proxies /db-admin/ to Adminer
    /// only while this file exists — so the admin panel can open/close it at
    /// runtime without restarting anything. Absent file = closed (default).
    /// </summary>
    public static readonly TimeSpan DefaultSensitiveRouteTtl = TimeSpan.FromMinutes(30);

    private string DbAdminMarkerPath =>
        Path.Combine(Path.GetDirectoryName(_filePath) ?? ".", "route-flag-db-admin-open");

    public bool IsDbAdminOpen
    {
        get
        {
            EnforceDbAdminExpiration();
            return File.Exists(DbAdminMarkerPath);
        }
    }

    public void EnforceDbAdminExpiration()
    {
        if (!File.Exists(DbAdminMarkerPath))
        {
            return;
        }

        var secrets = Load();
        if (secrets.DbAdminExpiresAtUtc.HasValue && secrets.DbAdminExpiresAtUtc.Value <= DateTimeOffset.UtcNow)
        {
            SetDbAdminOpen(false);
            _logger.LogInformation("Auto-closed /db-admin route after TTL expiration.");
        }
    }

    public void SetDbAdminOpen(bool open, TimeSpan? ttl = null)
    {
        var directory = Path.GetDirectoryName(DbAdminMarkerPath);
        if (open)
        {
            var effectiveTtl = ttl ?? DefaultSensitiveRouteTtl;
            var expiresAt = DateTimeOffset.UtcNow.Add(effectiveTtl);
            Directory.CreateDirectory(directory!);
            File.WriteAllText(DbAdminMarkerPath, expiresAt.ToString("O"));
            Save(new AppSetupSecrets { DbAdminExpiresAtUtc = expiresAt });
            _logger.LogInformation("The /db-admin route is now OPEN until {ExpiresAt} (marker written to {Marker}).", expiresAt, DbAdminMarkerPath);
            return;
        }

        if (File.Exists(DbAdminMarkerPath))
        {
            File.Delete(DbAdminMarkerPath);
            _logger.LogInformation("The /db-admin route is now CLOSED (marker {Marker} removed).", DbAdminMarkerPath);
        }

        ClearExpiration(clearDbAdmin: true);
    }

    /// <summary>
    /// Marker file for the /affiliate/ portal route. Absent file = OPEN (default);
    /// writing the file closes the route immediately at the nginx layer.
    /// </summary>
    private string AffiliateClosedMarkerPath =>
        Path.Combine(Path.GetDirectoryName(_filePath) ?? ".", "route-flag-affiliate-closed");

    public bool IsAffiliatePortalOpen => !File.Exists(AffiliateClosedMarkerPath);

    /// <summary>
    /// Marker file for the landing page route. Absent file = landing ON at "/";
    /// writing the file makes nginx serve the digital menu at "/" instead.
    /// </summary>
    private string LandingDisabledMarkerPath =>
        Path.Combine(Path.GetDirectoryName(_filePath) ?? ".", "route-flag-landing-disabled");

    public bool IsLandingEnabled => !File.Exists(LandingDisabledMarkerPath);

    public void SetLandingEnabled(bool enabled)
    {
        var directory = Path.GetDirectoryName(LandingDisabledMarkerPath);
        if (!enabled)
        {
            Directory.CreateDirectory(directory!);
            File.WriteAllText(LandingDisabledMarkerPath, DateTimeOffset.UtcNow.ToString("O"));
            _logger.LogInformation("The landing page is now OFF — / serves the digital menu (marker {Marker}).", LandingDisabledMarkerPath);
            return;
        }

        if (File.Exists(LandingDisabledMarkerPath))
        {
            File.Delete(LandingDisabledMarkerPath);
            _logger.LogInformation("The landing page is now ON at / (marker {Marker} removed).", LandingDisabledMarkerPath);
        }
    }

    public void SetAffiliatePortalOpen(bool open)
    {
        var directory = Path.GetDirectoryName(AffiliateClosedMarkerPath);
        if (!open)
        {
            Directory.CreateDirectory(directory!);
            File.WriteAllText(AffiliateClosedMarkerPath, DateTimeOffset.UtcNow.ToString("O"));
            _logger.LogInformation("The /affiliate/ route is now CLOSED (marker written to {Marker}).", AffiliateClosedMarkerPath);
            return;
        }

        if (File.Exists(AffiliateClosedMarkerPath))
        {
            File.Delete(AffiliateClosedMarkerPath);
            _logger.LogInformation("The /affiliate/ route is now OPEN (marker {Marker} removed).", AffiliateClosedMarkerPath);
        }
    }

    public AppSetupSecrets Load()
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                return new AppSetupSecrets();
            }

            var json = File.ReadAllText(_filePath);
            if (string.IsNullOrWhiteSpace(json))
            {
                return new AppSetupSecrets();
            }

            var secrets = JsonSerializer.Deserialize<AppSetupSecrets>(json, JsonOptions);
            return secrets ?? new AppSetupSecrets();
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Could not read app setup secrets at {Path}; ignoring the file.", _filePath);
            return new AppSetupSecrets();
        }
    }

    /// <summary>Merges the given values into the existing file (null keeps the stored value).</summary>
    public void Save(AppSetupSecrets values)
    {
        var merged = Load();
        merged.JwtSigningKey = values.JwtSigningKey ?? merged.JwtSigningKey;
        merged.AdminUsername = values.AdminUsername ?? merged.AdminUsername;
        merged.AdminDisplayName = values.AdminDisplayName ?? merged.AdminDisplayName;
        merged.AdminPassword = values.AdminPassword ?? merged.AdminPassword;
        merged.SetupPageEnabled = values.SetupPageEnabled ?? merged.SetupPageEnabled;
        merged.SetupPageExpiresAtUtc = values.SetupPageExpiresAtUtc ?? merged.SetupPageExpiresAtUtc;
        merged.PublicHealthEnabled = values.PublicHealthEnabled ?? merged.PublicHealthEnabled;
        merged.SwaggerEnabled = values.SwaggerEnabled ?? merged.SwaggerEnabled;
        merged.SwaggerExpiresAtUtc = values.SwaggerExpiresAtUtc ?? merged.SwaggerExpiresAtUtc;
        merged.DbAdminExpiresAtUtc = values.DbAdminExpiresAtUtc ?? merged.DbAdminExpiresAtUtc;
        merged.LoggingMinimumLevel = values.LoggingMinimumLevel ?? merged.LoggingMinimumLevel;
        merged.SmsSettingsJson = values.SmsSettingsJson ?? merged.SmsSettingsJson;

        var directory = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(merged, JsonOptions);
        var tempFile = _filePath + ".tmp";

        // No BOM, atomic rename — same discipline as db-connection.json.
        File.WriteAllText(tempFile, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(tempFile, _filePath, overwrite: true);

        _logger.LogInformation("App setup secrets saved to {Path}.", _filePath);
    }

    /// <summary>Merges the given values into the existing file (null keeps the stored value).</summary>
    public void PatchAdmin(string? username, string? displayName, string? password)
    {
        Save(new AppSetupSecrets
        {
            AdminUsername = username,
            AdminDisplayName = displayName,
            AdminPassword = password
        });
    }

    /// <summary>Merges-only the JWT key into the file.</summary>
    public void PatchJwtSigningKey(string signingKey) =>
        Save(new AppSetupSecrets { JwtSigningKey = signingKey });

    /// <summary>Merges-only the special-route toggles (null keeps the stored value).</summary>
    public void PatchRouteFlags(bool? setupPageEnabled, bool? publicHealthEnabled, TimeSpan? setupTtl = null)
    {
        Save(new AppSetupSecrets
        {
            SetupPageEnabled = setupPageEnabled,
            SetupPageExpiresAtUtc = setupPageEnabled == true
                ? DateTimeOffset.UtcNow.Add(setupTtl ?? DefaultSensitiveRouteTtl)
                : null,
            PublicHealthEnabled = publicHealthEnabled
        });

        if (setupPageEnabled == false)
        {
            ClearExpiration(clearSetup: true);
        }
    }

    /// <summary>Merges-only the runtime log minimum level (null keeps the stored value).</summary>
    public void PatchLoggingMinimumLevel(string? minimumLevel) =>
        Save(new AppSetupSecrets { LoggingMinimumLevel = minimumLevel });

    /// <summary>Merges-only the Swagger toggle (null keeps the stored value).</summary>
    public void PatchSwaggerEnabled(bool? enabled, TimeSpan? ttl = null)
    {
        Save(new AppSetupSecrets
        {
            SwaggerEnabled = enabled,
            SwaggerExpiresAtUtc = enabled == true
                ? DateTimeOffset.UtcNow.Add(ttl ?? DefaultSensitiveRouteTtl)
                : null,
        });

        if (enabled == false)
        {
            ClearExpiration(clearSwagger: true);
        }
    }

    public bool IsSetupPageEffectiveOpen(AppSetupSecrets? secrets = null)
    {
        var current = secrets ?? Load();
        if (current.SetupPageEnabled != true)
        {
            return false;
        }

        if (current.SetupPageExpiresAtUtc.HasValue && current.SetupPageExpiresAtUtc.Value <= DateTimeOffset.UtcNow)
        {
            PatchRouteFlags(setupPageEnabled: false, publicHealthEnabled: null);
            return false;
        }

        return true;
    }

    public bool IsSwaggerEffectiveOpen(bool isDevelopment, AppSetupSecrets? secrets = null)
    {
        var current = secrets ?? Load();
        if (current.SwaggerEnabled is null)
        {
            return isDevelopment;
        }

        if (!current.SwaggerEnabled.Value)
        {
            return false;
        }

        if (current.SwaggerExpiresAtUtc.HasValue && current.SwaggerExpiresAtUtc.Value <= DateTimeOffset.UtcNow)
        {
            PatchSwaggerEnabled(false);
            return false;
        }

        return true;
    }

    private void ClearExpiration(bool clearSetup = false, bool clearSwagger = false, bool clearDbAdmin = false)
    {
        var merged = Load();
        var changed = false;
        if (clearSetup && merged.SetupPageExpiresAtUtc.HasValue)
        {
            merged.SetupPageExpiresAtUtc = null;
            changed = true;
        }

        if (clearSwagger && merged.SwaggerExpiresAtUtc.HasValue)
        {
            merged.SwaggerExpiresAtUtc = null;
            changed = true;
        }

        if (clearDbAdmin && merged.DbAdminExpiresAtUtc.HasValue)
        {
            merged.DbAdminExpiresAtUtc = null;
            changed = true;
        }

        if (!changed) return;

        var directory = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(merged, JsonOptions);
        var tempFile = _filePath + ".tmp";
        File.WriteAllText(tempFile, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(tempFile, _filePath, overwrite: true);
    }

    /// <summary>Reads the stored SMS policies; defaults when absent/corrupt.</summary>
    public SmsGlobalSettings GetSmsSettings()
    {
        var secrets = Load();
        if (string.IsNullOrWhiteSpace(secrets.SmsSettingsJson))
        {
            return SmsGlobalSettings.Defaults;
        }

        try
        {
            return JsonSerializer.Deserialize<SmsGlobalSettings>(secrets.SmsSettingsJson, JsonOptions)?.Clamp()
                   ?? SmsGlobalSettings.Defaults;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Could not read SMS settings; using defaults.");
            return SmsGlobalSettings.Defaults;
        }
    }

    /// <summary>Merges-only the SMS policy block.</summary>
    public void PatchSmsSettings(SmsGlobalSettings settings) =>
        Save(new AppSetupSecrets
        {
            SmsSettingsJson = JsonSerializer.Serialize(settings.Clamp(), JsonOptions)
        });

    /// <summary>128 bits of entropy, URL-safe, ~43 printable characters with no placeholder words.</summary>
    public static string GenerateSigningKey()
    {
        var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48))
            .TrimEnd('=')
            .Replace('+', 'A')
            .Replace('/', 'B');

        return key;
    }

    /// <summary>True when the signing key is acceptable for production use.</summary>
    public static bool IsSigningKeyUsable(string? signingKey)
    {
        if (string.IsNullOrWhiteSpace(signingKey) || signingKey.Length < 32)
        {
            return false;
        }

        return !signingKey.Contains("ChangeMe", StringComparison.OrdinalIgnoreCase)
               && !signingKey.Contains("ChangeInProduction", StringComparison.OrdinalIgnoreCase)
               && !signingKey.Contains("ReplaceWith", StringComparison.OrdinalIgnoreCase);
    }
}
