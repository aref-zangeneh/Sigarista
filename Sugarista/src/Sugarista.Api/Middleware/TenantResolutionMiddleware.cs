using Microsoft.Extensions.Options;
using Sugarista.Application.Common.MultiTenancy;

namespace Sugarista.Api.Middleware;

/// <summary>
/// Resolves the active <see cref="TenantInfo"/> from the incoming HTTP <c>Host</c>
/// header (supports both wildcard subdomains and custom domains) and populates
/// the scoped <see cref="ITenantContext"/>.
///
/// When <c>MultiTenancy:Enabled</c> is false, immediately populates the billing-exempt
/// <c>PlatformOwner</c> fallback with zero database overhead.
/// </summary>
public sealed class TenantResolutionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly MultiTenancyOptions _options;

    public TenantResolutionMiddleware(
        RequestDelegate next,
        IOptions<MultiTenancyOptions> options)
    {
        _next = next;
        _options = options.Value;
    }

    public async Task InvokeAsync(
        HttpContext context,
        ITenantResolver resolver,
        ITenantContext tenantContext)
    {
        var path = context.Request.Path.Value ?? string.Empty;
        if (path.Equals("/health", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("/api/setup", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("/api/superadmin", StringComparison.OrdinalIgnoreCase))
        {
            await _next(context);
            return;
        }

        if (!_options.Enabled)
        {
            var owner = await resolver.GetPlatformOwnerAsync(context.RequestAborted);
            tenantContext.SetTenant(owner);
            await _next(context);
            return;
        }

        var host = context.Request.Host.Host;
        var tenant = await resolver.ResolveByHostAsync(host, context.RequestAborted);

        if (tenant is null)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            await context.Response.WriteAsJsonAsync(new
            {
                code = "TENANT_NOT_FOUND",
                message = "کافه یا دامنه مورد نظر در سیستم یافت نشد.",
            }, context.RequestAborted);
            return;
        }

        if (tenant.IsSuspended)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new
            {
                code = "TENANT_SUSPENDED",
                message = "حساب این مجموعه موقتاً غیرفعال شده است. لطفاً با پشتیبانی تماس بگیرید.",
            }, context.RequestAborted);
            return;
        }

        tenantContext.SetTenant(tenant);
        await _next(context);
    }
}
