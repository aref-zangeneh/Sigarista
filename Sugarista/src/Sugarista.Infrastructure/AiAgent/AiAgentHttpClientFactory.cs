using System.Net;
using Sugarista.Application.AiAgent;

namespace Sugarista.Infrastructure.AiAgent;

/// <summary>
/// Builds isolated <see cref="HttpClient"/> instances exclusively for AI Agent LLM calls.
/// Supports momentary per-request HTTP/HTTPS/SOCKS5 proxy without EVER modifying
/// <see cref="HttpClient.DefaultProxy"/> or touching any other Sugarista service
/// (payments, SMS, webhooks, etc.).
/// </summary>
public sealed class AiAgentHttpClientFactory : IDisposable
{
    private readonly object _lock = new();
    private string? _cachedSignature;
    private SocketsHttpHandler? _cachedHandler;
    private bool _disposed;

    public (HttpClient Client, bool ProxyUsed) CreateClient(AiAgentRuntimeSettings settings)
    {
        var proxyUsed = settings.ProxyEnabled && !string.IsNullOrWhiteSpace(settings.ProxyUrl);
        var proxyUrl = proxyUsed ? settings.ProxyUrl.Trim() : string.Empty;
        var proxyUser = proxyUsed ? (settings.ProxyUsername ?? string.Empty).Trim() : string.Empty;
        var proxyPass = proxyUsed ? (settings.ProxyPassword ?? string.Empty).Trim() : string.Empty;

        var signature = $"{proxyUsed}|{proxyUrl}|{proxyUser}|{proxyPass}";
        SocketsHttpHandler handler;

        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (_cachedHandler is not null && string.Equals(_cachedSignature, signature, StringComparison.Ordinal))
            {
                handler = _cachedHandler;
            }
            else
            {
                var nextHandler = BuildHandler(proxyUsed, proxyUrl, proxyUser, proxyPass);
                var old = _cachedHandler;
                _cachedHandler = nextHandler;
                _cachedSignature = signature;
                handler = nextHandler;

                // Defer disposal of old handler slightly? Safe to dispose only when unused,
                // or let GC reclaim after in-flight requests finish to avoid ObjectDisposedException.
                _ = old;
            }
        }

        var client = new HttpClient(handler, disposeHandler: false)
        {
            Timeout = TimeSpan.FromSeconds(Math.Clamp(settings.RequestTimeoutSeconds <= 0 ? 45 : settings.RequestTimeoutSeconds, 10, 120)),
        };

        return (client, proxyUsed);
    }

    private static SocketsHttpHandler BuildHandler(
        bool proxyUsed,
        string proxyUrl,
        string proxyUser,
        string proxyPass)
    {
        var handler = new SocketsHttpHandler
        {
            ConnectTimeout = TimeSpan.FromSeconds(15),
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
            UseProxy = proxyUsed,
        };

        if (proxyUsed)
        {
            var proxy = new WebProxy(proxyUrl);
            if (!string.IsNullOrWhiteSpace(proxyUser))
            {
                proxy.Credentials = new NetworkCredential(proxyUser, proxyPass);
            }

            handler.Proxy = proxy;
        }
        else
        {
            handler.Proxy = null;
        }

        return handler;
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _cachedHandler?.Dispose();
            _cachedHandler = null;
        }
    }
}
