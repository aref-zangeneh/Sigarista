using System.Security.Cryptography;
using System.Text;

namespace Sugarista.Api.Auth;

public class PricingSyncOptions
{
    public const string SectionName = "PricingSync";

    /// <summary>
    /// Shared secret required in the <see cref="HeaderName"/> header.
    /// Must be at least 24 characters; if missing or shorter, the endpoint fails closed (HTTP 503).
    /// Set via environment variable <c>PricingSync__ApiKey</c> in production.
    /// </summary>
    public string ApiKey { get; set; } = string.Empty;
}

/// <summary>
/// Read-only service-to-service API key gate for <c>/api/pricing-sync/*</c>.
/// Enforces fail-closed configuration, constant-time comparison, and no-store cache headers.
/// </summary>
public class PricingSyncKeyMiddleware
{
    public const string HeaderName = "X-Pricing-Key";
    private const int MinKeyLength = 24;

    private readonly RequestDelegate _next;
    private readonly IConfiguration _configuration;
    private readonly ILogger<PricingSyncKeyMiddleware> _logger;

    public PricingSyncKeyMiddleware(
        RequestDelegate next,
        IConfiguration configuration,
        ILogger<PricingSyncKeyMiddleware> logger)
    {
        _next = next;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (!context.Request.Path.StartsWithSegments("/api/pricing-sync"))
        {
            await _next(context);
            return;
        }

        // Only read-only GET requests are allowed on pricing-sync routes.
        if (!HttpMethods.IsGet(context.Request.Method))
        {
            context.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
            await context.Response.WriteAsJsonAsync(new
            {
                title = "Only read-only GET requests are permitted on pricing-sync endpoints.",
                status = 405
            });
            return;
        }

        // Never cache internal cost / COGS payloads in browsers or shared proxies.
        context.Response.Headers.CacheControl = "no-store, no-cache, must-revalidate";
        context.Response.Headers.Pragma = "no-cache";

        var configuredKey = _configuration
            .GetSection(PricingSyncOptions.SectionName)[nameof(PricingSyncOptions.ApiKey)]
            ?.Trim();

        if (string.IsNullOrWhiteSpace(configuredKey) || configuredKey.Length < MinKeyLength)
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            await context.Response.WriteAsJsonAsync(new
            {
                title = "Pricing sync API is disabled until PricingSync:ApiKey (min 24 chars) is configured.",
                status = 503
            });
            return;
        }

        var providedKey = context.Request.Headers[HeaderName].FirstOrDefault()?.Trim();
        if (string.IsNullOrWhiteSpace(providedKey) || !FixedTimeEquals(configuredKey, providedKey))
        {
            _logger.LogWarning(
                "Unauthorized pricing-sync request from {RemoteIp} to {Path}",
                context.Connection.RemoteIpAddress,
                context.Request.Path);

            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new
            {
                title = "Valid pricing sync key required.",
                status = 401
            });
            return;
        }

        await _next(context);
    }

    private static bool FixedTimeEquals(string expected, string provided)
    {
        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        var providedBytes = Encoding.UTF8.GetBytes(provided);
        return CryptographicOperations.FixedTimeEquals(expectedBytes, providedBytes);
    }
}
