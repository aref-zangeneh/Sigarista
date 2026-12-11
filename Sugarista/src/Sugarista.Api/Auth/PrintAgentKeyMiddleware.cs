using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Sugarista.Application.Common.MultiTenancy;

namespace Sugarista.Api.Auth;

public class PrintAgentOptions
{
    public const string SectionName = "PrintAgent";

    /// <summary>Shared secret the print agent sends in the <see cref="HeaderName"/> header.</summary>
    public string ApiKey { get; set; } = string.Empty;
}

/// <summary>
/// Tenant-aware API key gate for receipt print agent endpoints (<c>/api/print-agent/*</c>).
/// - When <c>MultiTenancy:Enabled</c> is true, validates <c>X-Agent-Key</c> against the
///   resolved tenant's dedicated <c>PrintAgentApiKey</c> so Cafe X can never print on
///   Sugarista's printer (or vice-versa).
/// - For <c>PlatformOwner</c> (Sugarista), also accepts the legacy <c>PrintAgent:ApiKey</c>
///   environment secret for 100% backward compatibility with existing print agents.
/// </summary>
public class PrintAgentKeyMiddleware
{
    public const string HeaderName = "X-Agent-Key";

    private readonly RequestDelegate _next;
    private readonly string? _legacyApiKey;
    private readonly MultiTenancyOptions _multiTenancyOptions;

    public PrintAgentKeyMiddleware(
        RequestDelegate next,
        IConfiguration configuration,
        IOptions<MultiTenancyOptions>? multiTenancyOptions = null)
    {
        _next = next;
        _legacyApiKey = configuration.GetSection(PrintAgentOptions.SectionName)[nameof(PrintAgentOptions.ApiKey)];
        _multiTenancyOptions = multiTenancyOptions?.Value ?? new MultiTenancyOptions();
    }

    public async Task InvokeAsync(
        HttpContext context,
        ITenantResolver? tenantResolver = null,
        ITenantContext? tenantContext = null)
    {
        if (!context.Request.Path.StartsWithSegments("/api/print-agent"))
        {
            await _next(context);
            return;
        }

        var provided = context.Request.Headers[HeaderName].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(provided))
        {
            await RejectAsync(context);
            return;
        }

        if (_multiTenancyOptions.Enabled && tenantResolver is not null)
        {
            var tenant = await tenantResolver.ResolveByHostAsync(context.Request.Host.Host, context.RequestAborted);
            if (tenant is null || tenant.IsSuspended)
            {
                await RejectAsync(context);
                return;
            }

            var matchesTenantKey = !string.IsNullOrWhiteSpace(tenant.PrintAgentApiKey) &&
                                   FixedTimeEquals(provided, tenant.PrintAgentApiKey);

            var matchesOwnerLegacyKey = tenant.IsPlatformOwner &&
                                        !string.IsNullOrWhiteSpace(_legacyApiKey) &&
                                        FixedTimeEquals(provided, _legacyApiKey);

            if (!matchesTenantKey && !matchesOwnerLegacyKey)
            {
                await RejectAsync(context);
                return;
            }

            tenantContext?.SetTenant(tenant);
            await _next(context);
            return;
        }

        if (string.IsNullOrWhiteSpace(_legacyApiKey) || !FixedTimeEquals(provided, _legacyApiKey))
        {
            await RejectAsync(context);
            return;
        }

        await _next(context);
    }

    private static bool FixedTimeEquals(string a, string b)
    {
        var bytesA = Encoding.UTF8.GetBytes(a);
        var bytesB = Encoding.UTF8.GetBytes(b);
        return bytesA.Length == bytesB.Length && CryptographicOperations.FixedTimeEquals(bytesA, bytesB);
    }

    private static async Task RejectAsync(HttpContext context)
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        await context.Response.WriteAsJsonAsync(new
        {
            title = "Print agent key required.",
            status = 401
        });
    }
}
