using Microsoft.Extensions.Options;
using Sugarista.Application.Common.MultiTenancy;

namespace Sugarista.Api.Middleware;

/// <summary>
/// Enforces per-plan module feature flags on <c>/api/admin/*</c> endpoints for
/// <c>Standard</c> tenants.
///
/// Safety: <c>PlatformOwner</c> (Sugarista) and any <c>IsBillingExempt</c> tenant
/// ALWAYS bypass this middleware with zero DB queries.
/// </summary>
public sealed class TenantFeatureGateMiddleware
{
    private static readonly (string PathPrefix, string FeatureKey)[] RouteFeatureMap =
    [
        ("/api/admin/accounting", "accounting"),
        ("/api/admin/cash-shifts", "accounting"),
        ("/api/admin/cost-control", "costControl"),
        ("/api/admin/cost-dashboard", "costControl"),
        ("/api/admin/smart-packaging", "smartPackaging"),
        ("/api/admin/hr", "hr"),
        ("/api/admin/staff-tasks", "hr"),
        ("/api/admin/sms", "sms"),
        ("/api/admin/blog", "blog"),
        ("/api/admin/affiliates", "affiliates"),
        ("/api/admin/maintenance", "maintenance"),
        ("/api/admin/assets", "maintenance"),
        ("/api/admin/content-planning", "contentPlanning"),
        ("/api/admin/wallets", "loyalty"),
        ("/api/admin/wallet-packages", "loyalty"),
        ("/api/admin/badges", "loyalty"),
        ("/api/admin/membership-tiers", "loyalty"),
        ("/api/admin/customer-benefits", "loyalty"),
        ("/api/admin/inventory", "inventory"),
        ("/api/admin/warehouses", "inventory"),
        ("/api/admin/warehouse-vouchers", "inventory"),
        ("/api/admin/suppliers", "inventory"),
        ("/api/admin/supplier-order-list", "inventory"),
        ("/api/admin/ingredients", "inventory"),
        ("/api/admin/production", "inventory"),
    ];

    private readonly RequestDelegate _next;
    private readonly MultiTenancyOptions _options;

    public TenantFeatureGateMiddleware(
        RequestDelegate next,
        IOptions<MultiTenancyOptions> options)
    {
        _next = next;
        _options = options.Value;
    }

    public async Task InvokeAsync(
        HttpContext context,
        ITenantContext tenantContext,
        ITenantQuotaService quotaService)
    {
        if (!_options.Enabled || tenantContext.IsPlatformOwner || tenantContext.IsBillingExempt)
        {
            await _next(context);
            return;
        }

        var path = context.Request.Path.Value;
        var requiredFeature = ResolveRequiredFeatureKey(path);
        if (requiredFeature is null)
        {
            await _next(context);
            return;
        }

        var summary = await quotaService.GetCurrentSummaryAsync(context.RequestAborted);
        if (summary.IsPlatformOwner || summary.IsBillingExempt)
        {
            await _next(context);
            return;
        }

        if (summary.EnabledFeatures.TryGetValue(requiredFeature, out var isEnabled) && !isEnabled)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new
            {
                code = "FEATURE_NOT_IN_PLAN",
                feature = requiredFeature,
                message = "این ماژول در پلن اشتراک فعلی شما فعال نیست. برای فعال‌سازی از بخش «اشتراک و پلن» ارتقا دهید.",
            }, context.RequestAborted);
            return;
        }

        await _next(context);
    }

    public static string? ResolveRequiredFeatureKey(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        foreach (var (prefix, featureKey) in RouteFeatureMap)
        {
            if (path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return featureKey;
            }
        }

        return null;
    }
}
