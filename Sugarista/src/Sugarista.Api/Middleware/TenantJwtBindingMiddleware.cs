using Microsoft.Extensions.Options;
using Sugarista.Application.Common.MultiTenancy;

namespace Sugarista.Api.Middleware;

/// <summary>
/// Enforces strict cross-tenant JWT isolation right after <c>UseAuthentication()</c>.
/// A token issued for Tenant A (e.g. Cafe X) can NEVER be replayed on Tenant B or
/// on the PlatformOwner (Sugarista) domain.
///
/// Backward compatibility: legacy tokens minted before multi-tenancy (without a
/// <c>tenant_id</c> claim) remain accepted on <c>PlatformOwner</c> only, and are
/// rejected on all <c>Standard</c> tenants.
/// </summary>
public sealed class TenantJwtBindingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly MultiTenancyOptions _options;

    public TenantJwtBindingMiddleware(
        RequestDelegate next,
        IOptions<MultiTenancyOptions> options)
    {
        _next = next;
        _options = options.Value;
    }

    public async Task InvokeAsync(HttpContext context, ITenantContext tenantContext)
    {
        if (!_options.Enabled ||
            context.User?.Identity?.IsAuthenticated != true ||
            (context.Request.Path.Value?.StartsWith("/api/superadmin", StringComparison.OrdinalIgnoreCase) ?? false))
        {
            await _next(context);
            return;
        }

        var claimValue = context.User.FindFirst(TenantClaimTypes.TenantId)?.Value;

        if (string.IsNullOrWhiteSpace(claimValue))
        {
            // Legacy pre-multi-tenancy token: allow on PlatformOwner only.
            if (!tenantContext.IsPlatformOwner)
            {
                await RejectMismatchAsync(context);
                return;
            }

            await _next(context);
            return;
        }

        if (!Guid.TryParse(claimValue, out var tokenTenantId) ||
            tokenTenantId != tenantContext.Current.Id)
        {
            await RejectMismatchAsync(context);
            return;
        }

        await _next(context);
    }

    private static async Task RejectMismatchAsync(HttpContext context)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        await context.Response.WriteAsJsonAsync(new
        {
            code = "TENANT_TOKEN_MISMATCH",
            message = "نشست کاربری شما متعلق به این مجموعه نیست. لطفاً دوباره وارد شوید.",
        }, context.RequestAborted);
    }
}
