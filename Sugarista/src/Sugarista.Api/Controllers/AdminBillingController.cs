using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Common.MultiTenancy;
using Sugarista.Domain.MultiTenancy;
using Sugarista.Infrastructure.MultiTenancy;

namespace Sugarista.Api.Controllers;

/// <summary>
/// Self-service subscription, quota usage, and online plan upgrade endpoints for
/// each café's admin panel (<c>/api/admin/billing/*</c>).
///
/// For PlatformOwner (Sugarista), returns <c>isPlatformOwner: true, isBillingExempt: true</c>
/// with zero billing obligations.
/// </summary>
[ApiController]
[Route("api/admin/billing")]
public sealed class AdminBillingController : ControllerBase
{
    private readonly MasterDbContext _masterDb;
    private readonly ITenantContext _tenantContext;
    private readonly ITenantQuotaService _quotaService;
    private readonly TenantBillingService _billingService;

    public AdminBillingController(
        MasterDbContext masterDb,
        ITenantContext tenantContext,
        ITenantQuotaService quotaService,
        TenantBillingService billingService)
    {
        _masterDb = masterDb;
        _tenantContext = tenantContext;
        _quotaService = quotaService;
        _billingService = billingService;
    }

    [HttpGet("summary")]
    [Authorize]
    public async Task<IActionResult> GetSummary(CancellationToken ct)
    {
        var summary = await _quotaService.GetCurrentSummaryAsync(ct);

        if (summary.IsPlatformOwner || summary.IsBillingExempt)
        {
            return Ok(new
            {
                summary,
                availablePlans = Array.Empty<object>(),
                invoices = Array.Empty<object>(),
                featureCatalog = SaasFeatureCatalog.All.Select(f => new { key = f.Key, label = f.LabelFa }),
            });
        }

        var plans = await _masterDb.SubscriptionPlans
            .AsNoTracking()
            .Where(p => p.IsActive)
            .OrderBy(p => p.DisplayOrder)
            .ThenBy(p => p.PriceToman)
            .ToListAsync(ct);

        var invoices = await _masterDb.SubscriptionInvoices
            .AsNoTracking()
            .Include(i => i.Plan)
            .Where(i => i.TenantId == _tenantContext.Current.Id)
            .OrderByDescending(i => i.CreatedAtUtc)
            .Take(20)
            .ToListAsync(ct);

        return Ok(new
        {
            summary,
            featureCatalog = SaasFeatureCatalog.All.Select(f => new { key = f.Key, label = f.LabelFa }),
            availablePlans = plans.Select(p => new
            {
                id = p.Id,
                code = p.Code,
                name = p.Name,
                description = p.Description,
                priceToman = p.PriceToman,
                billingCycle = p.BillingCycle,
                quotaPeriod = p.QuotaPeriod,
                maxOrdersPerPeriod = p.MaxOrdersPerPeriod,
                softBlockGraceHours = p.SoftBlockGraceHours,
                softBlockGraceOrders = p.SoftBlockGraceOrders,
                enabledFeatures = SaasFeatureCatalog.ParseFeatures(p.EnabledFeaturesJson),
                isDefaultFree = p.IsDefaultFree,
            }),
            invoices = invoices.Select(i => new
            {
                id = i.Id,
                planName = i.Plan?.Name,
                amountToman = i.AmountToman,
                status = i.Status.ToString(),
                gatewayName = i.GatewayName,
                refId = i.RefId,
                paidAtUtc = i.PaidAtUtc,
                createdAtUtc = i.CreatedAtUtc,
            }),
        });
    }

    [HttpPost("checkout")]
    [Authorize]
    public async Task<IActionResult> CheckoutPlan([FromBody] BillingCheckoutDto request, CancellationToken ct)
    {
        try
        {
            var scheme = Request.Headers["X-Forwarded-Proto"].FirstOrDefault() ?? Request.Scheme;
            var callbackUrl = $"{scheme}://{Request.Host}/api/admin/billing/callback";

            var result = await _billingService.InitiateUpgradeAsync(request.PlanId, callbackUrl, ct);
            return Ok(new
            {
                activatedImmediately = result.ActivatedImmediately,
                invoiceId = result.InvoiceId,
                paymentUrl = result.PaymentUrl,
                refId = result.RefId,
            });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("callback")]
    [AllowAnonymous]
    public async Task<IActionResult> PaymentCallback(
        [FromQuery(Name = "Authority")] string? authority,
        [FromQuery(Name = "Status")] string? status,
        CancellationToken ct)
    {
        var result = await _billingService.CompletePaymentCallbackAsync(authority ?? string.Empty, status, ct);

        if (result.Success)
        {
            return Redirect($"/admin/billing?payment=success&ref={Uri.EscapeDataString(result.RefId ?? string.Empty)}");
        }

        return Redirect($"/admin/billing?payment=failed&reason={Uri.EscapeDataString(result.ErrorMessage ?? "پرداخت ناموفق بود")}");
    }
}

public sealed record BillingCheckoutDto(Guid PlanId);
