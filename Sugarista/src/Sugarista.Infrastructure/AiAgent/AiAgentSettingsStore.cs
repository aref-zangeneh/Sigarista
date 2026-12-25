using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;
using Sugarista.Application.AiAgent;
using Sugarista.Infrastructure.Data.DbConnection;

namespace Sugarista.Infrastructure.AiAgent;

/// <summary>
/// Persists AI Agent settings & dynamic per-section permission policies in the
/// app-config volume (<c>ai-agent-settings.json</c>). Secrets (API key & proxy
/// password) are encrypted at rest with ASP.NET Core DataProtection.
/// </summary>
public sealed class AiAgentSettingsStore : IAiAgentSettingsStore
{
    private const string ProtectorPurpose = "Sugarista.AiAgent.Credentials.v1";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    private readonly string _filePath;
    private readonly IDataProtector _protector;
    private readonly ILogger<AiAgentSettingsStore> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public AiAgentSettingsStore(
        DbConfigStore dbConfigStore,
        IDataProtectionProvider dataProtectionProvider,
        ILogger<AiAgentSettingsStore> logger)
        : this(
            Path.Combine(Path.GetDirectoryName(dbConfigStore.FilePath) ?? ".", "ai-agent-settings.json"),
            dataProtectionProvider,
            logger)
    {
    }

    public AiAgentSettingsStore(
        string filePath,
        IDataProtectionProvider dataProtectionProvider,
        ILogger<AiAgentSettingsStore> logger)
    {
        _filePath = filePath;
        _protector = dataProtectionProvider.CreateProtector(ProtectorPurpose);
        _logger = logger;
    }

    public string FilePath => _filePath;

    public async Task<AiAgentRuntimeSettings> GetAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (!File.Exists(_filePath))
            {
                return CreateDefaultSettings();
            }

            var json = await File.ReadAllTextAsync(_filePath, cancellationToken);
            if (string.IsNullOrWhiteSpace(json))
            {
                return CreateDefaultSettings();
            }

            var stored = JsonSerializer.Deserialize<StoredAiAgentSettings>(json, JsonOptions);
            if (stored is null)
            {
                return CreateDefaultSettings();
            }

            return new AiAgentRuntimeSettings
            {
                Enabled = stored.Enabled,
                Provider = AiAgentProviders.Normalize(stored.Provider),
                Model = string.IsNullOrWhiteSpace(stored.Model)
                    ? DefaultModelFor(stored.Provider)
                    : stored.Model.Trim(),
                ApiKey = UnprotectSafe(stored.EncryptedApiKey, "API key"),
                CustomBaseUrl = (stored.CustomBaseUrl ?? string.Empty).Trim(),
                ProxyEnabled = stored.ProxyEnabled,
                ProxyUrl = (stored.ProxyUrl ?? string.Empty).Trim(),
                ProxyUsername = (stored.ProxyUsername ?? string.Empty).Trim(),
                ProxyPassword = UnprotectSafe(stored.EncryptedProxyPassword, "proxy password"),
                MaxToolSteps = Math.Clamp(stored.MaxToolSteps <= 0 ? 6 : stored.MaxToolSteps, 1, 12),
                RequestTimeoutSeconds = Math.Clamp(stored.RequestTimeoutSeconds <= 0 ? 45 : stored.RequestTimeoutSeconds, 10, 120),
                EnabledScopes = AiAgentScopeCatalog.MergeWithDefaults(stored.EnabledScopes),
                UpdatedAtUtc = stored.UpdatedAtUtc,
                UpdatedBy = stored.UpdatedBy,
            };
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            _logger.LogWarning(ex, "Could not read AI Agent settings from {Path}; falling back to safe defaults.", _filePath);
            return CreateDefaultSettings();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<AiAgentRuntimeSettings> SaveAsync(
        AiAgentRuntimeSettings settings,
        CancellationToken cancellationToken = default)
    {
        var normalized = settings with
        {
            Provider = AiAgentProviders.Normalize(settings.Provider),
            Model = string.IsNullOrWhiteSpace(settings.Model)
                ? DefaultModelFor(settings.Provider)
                : settings.Model.Trim(),
            ApiKey = (settings.ApiKey ?? string.Empty).Trim(),
            CustomBaseUrl = (settings.CustomBaseUrl ?? string.Empty).Trim(),
            ProxyUrl = (settings.ProxyUrl ?? string.Empty).Trim(),
            ProxyUsername = (settings.ProxyUsername ?? string.Empty).Trim(),
            ProxyPassword = (settings.ProxyPassword ?? string.Empty).Trim(),
            MaxToolSteps = Math.Clamp(settings.MaxToolSteps <= 0 ? 6 : settings.MaxToolSteps, 1, 12),
            RequestTimeoutSeconds = Math.Clamp(settings.RequestTimeoutSeconds <= 0 ? 45 : settings.RequestTimeoutSeconds, 10, 120),
            EnabledScopes = AiAgentScopeCatalog.MergeWithDefaults(settings.EnabledScopes),
            UpdatedAtUtc = settings.UpdatedAtUtc ?? DateTimeOffset.UtcNow,
        };

        var stored = new StoredAiAgentSettings
        {
            Enabled = normalized.Enabled,
            Provider = normalized.Provider,
            Model = normalized.Model,
            EncryptedApiKey = ProtectSafe(normalized.ApiKey),
            CustomBaseUrl = normalized.CustomBaseUrl,
            ProxyEnabled = normalized.ProxyEnabled,
            ProxyUrl = normalized.ProxyUrl,
            ProxyUsername = normalized.ProxyUsername,
            EncryptedProxyPassword = ProtectSafe(normalized.ProxyPassword),
            MaxToolSteps = normalized.MaxToolSteps,
            RequestTimeoutSeconds = normalized.RequestTimeoutSeconds,
            EnabledScopes = normalized.EnabledScopes,
            UpdatedAtUtc = normalized.UpdatedAtUtc,
            UpdatedBy = normalized.UpdatedBy,
        };

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var dir = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var tempPath = $"{_filePath}.{Guid.NewGuid():N}.tmp";
            var json = JsonSerializer.Serialize(stored, JsonOptions);
            await File.WriteAllTextAsync(tempPath, json, cancellationToken);
            File.Move(tempPath, _filePath, overwrite: true);
        }
        finally
        {
            _gate.Release();
        }

        return normalized;
    }

    private static AiAgentRuntimeSettings CreateDefaultSettings() => new()
    {
        Enabled = true,
        Provider = AiAgentProviders.Gemini,
        Model = AiAgentProviders.DefaultGeminiModel,
        EnabledScopes = AiAgentScopeCatalog.CreateDefaultMap(),
    };

    private static string DefaultModelFor(string? provider) =>
        AiAgentProviders.Normalize(provider) == AiAgentProviders.OpenAiCompatible
            ? AiAgentProviders.DefaultOpenAiModel
            : AiAgentProviders.DefaultGeminiModel;

    private string? ProtectSafe(string? plaintext)
    {
        if (string.IsNullOrWhiteSpace(plaintext))
        {
            return null;
        }

        return _protector.Protect(plaintext.Trim());
    }

    private string UnprotectSafe(string? ciphertext, string label)
    {
        if (string.IsNullOrWhiteSpace(ciphertext))
        {
            return string.Empty;
        }

        try
        {
            return _protector.Unprotect(ciphertext);
        }
        catch (CryptographicException ex)
        {
            _logger.LogError(ex, "Stored AI Agent {Label} could not be decrypted; user must re-enter it.", label);
            return string.Empty;
        }
    }

    private sealed class StoredAiAgentSettings
    {
        public bool Enabled { get; set; } = true;
        public string Provider { get; set; } = AiAgentProviders.Gemini;
        public string Model { get; set; } = AiAgentProviders.DefaultGeminiModel;
        public string? EncryptedApiKey { get; set; }
        public string CustomBaseUrl { get; set; } = string.Empty;
        public bool ProxyEnabled { get; set; }
        public string ProxyUrl { get; set; } = string.Empty;
        public string ProxyUsername { get; set; } = string.Empty;
        public string? EncryptedProxyPassword { get; set; }
        public int MaxToolSteps { get; set; } = 6;
        public int RequestTimeoutSeconds { get; set; } = 45;
        public Dictionary<string, bool>? EnabledScopes { get; set; }
        public DateTimeOffset? UpdatedAtUtc { get; set; }
        public string? UpdatedBy { get; set; }
    }
}
