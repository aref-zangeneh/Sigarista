using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Sugarista.Application.Common.MultiTenancy;
using Sugarista.Domain.MultiTenancy;

namespace Sugarista.Infrastructure.MultiTenancy;

/// <summary>
/// Orchestrates self-service SaaS plan checkout and idempotent automatic activation
/// upon verified online payment.
/// </summary>
public sealed class TenantBillingService
{
    private readonly MasterDbContext _masterDb;
    private readonly ITenantContext _tenantContext;
    private readonly ITenantResolver _resolver;
    private readonly ISaasPaymentGateway _paymentGateway;
    private readonly ILogger<TenantBillingService> _logger;

    public TenantBillingService(
        MasterDbContext masterDb,
        ITenantContext tenantContext,
        ITenantResolver resolver,
        ISaasPaymentGateway paymentGateway,
        ILogger<TenantBillingService> logger)
    {
        _masterDb = masterDb;
        _tenantContext = tenantContext;
        _resolver = resolver;
        _paymentGateway = paymentGateway;
        _logger = logger;
    }

    public async Task<PlanCheckoutResult> InitiateUpgradeAsync(
        Guid planId,
        string callbackUrl,
        CancellationToken cancellationToken = default)
    {
        if (_tenantContext.IsPlatformOwner || _tenantContext.IsBillingExempt)
        {
            throw new InvalidOperationException("سیستم مالک پلتفرم معاف از اشتراک و پرداخت است.");
        }

        var tenantId = _tenantContext.Current.Id;
        var tenant = await _masterDb.Tenants
            .Include(t => t.Domains)
            .Include(t => t.Subscriptions)
            .FirstOrDefaultAsync(t => t.Id == tenantId, cancellationToken)
            ?? throw new InvalidOperationException("اطلاعات تننت یافت نشد.");

        var plan = await _masterDb.SubscriptionPlans
            .FirstOrDefaultAsync(p => p.Id == planId && p.IsActive, cancellationToken)
            ?? throw new InvalidOperationException("پلن انتخاب‌شده یافت نشد یا غیرفعال است.");

        var now = DateTime.UtcNow;

        // Free plan switches immediately without payment gateway
        if (plan.PriceToman == 0)
        {
            var sub = ActivateSubscriptionInternal(tenant, plan, now, "تغییر به پلن رایگان");
            await _masterDb.SaveChangesAsync(cancellationToken);
            InvalidateTenantCaches(tenant);

            return new PlanCheckoutResult(
                ActivatedImmediately: true,
                InvoiceId: null,
                PaymentUrl: null,
                RefId: "FREE-PLAN");
        }

        var init = await _paymentGateway.InitiatePaymentAsync(
            amountToman: plan.PriceToman,
            description: $"ارتقای اشتراک {tenant.DisplayName} به {plan.Name}",
            callbackUrl: callbackUrl,
            mobile: tenant.OwnerContactPhone,
            cancellationToken: cancellationToken);

        if (!init.Success || string.IsNullOrWhiteSpace(init.Authority) || string.IsNullOrWhiteSpace(init.PaymentUrl))
        {
            throw new InvalidOperationException(init.ErrorMessage ?? "خطا در ایجاد تراکنش پرداخت.");
        }

        var invoice = SubscriptionInvoice.CreatePending(
            tenant.Id,
            plan.Id,
            plan.PriceToman,
            init.GatewayName,
            init.Authority,
            now);

        _masterDb.SubscriptionInvoices.Add(invoice);
        await _masterDb.SaveChangesAsync(cancellationToken);

        return new PlanCheckoutResult(
            ActivatedImmediately: false,
            InvoiceId: invoice.Id,
            PaymentUrl: init.PaymentUrl,
            RefId: null);
    }

    /// <summary>
    /// Verifies payment with the gateway and automatically activates the tenant's subscription.
    /// Completely idempotent: calling multiple times with the same <paramref name="authority"/>
    /// never double-activates or corrupts billing dates.
    /// </summary>
    public async Task<PlanCallbackResult> CompletePaymentCallbackAsync(
        string authority,
        string? status,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(authority))
        {
            return new PlanCallbackResult(false, null, "شناسه تراکنش نامعتبر است.");
        }

        var invoice = await _masterDb.SubscriptionInvoices
            .Include(i => i.Tenant)
                .ThenInclude(t => t.Domains)
            .Include(i => i.Tenant)
                .ThenInclude(t => t.Subscriptions)
            .Include(i => i.Plan)
            .FirstOrDefaultAsync(i => i.Authority == authority.Trim(), cancellationToken);

        if (invoice is null)
        {
            return new PlanCallbackResult(false, null, "فاکتور اشتراک یافت نشد.");
        }

        // Idempotent guard
        if (invoice.Status == SubscriptionInvoiceStatus.Paid)
        {
            return new PlanCallbackResult(true, invoice.RefId, null);
        }

        if (!string.Equals(status, "OK", StringComparison.OrdinalIgnoreCase))
        {
            invoice.MarkFailed();
            await _masterDb.SaveChangesAsync(cancellationToken);
            return new PlanCallbackResult(false, null, "پرداخت توسط کاربر لغو شد.");
        }

        var verify = await _paymentGateway.VerifyPaymentAsync(
            invoice.Authority,
            invoice.AmountToman,
            cancellationToken);

        if (!verify.Verified || string.IsNullOrWhiteSpace(verify.RefId))
        {
            invoice.MarkFailed();
            await _masterDb.SaveChangesAsync(cancellationToken);
            return new PlanCallbackResult(false, null, verify.ErrorMessage ?? "تایید پرداخت ناموفق بود.");
        }

        var now = DateTime.UtcNow;
        var sub = ActivateSubscriptionInternal(
            invoice.Tenant,
            invoice.Plan,
            now,
            $"فعال‌سازی خودکار پس از پرداخت ({invoice.GatewayName} • Ref: {verify.RefId})");

        invoice.MarkPaid(verify.RefId, sub.Id, now);

        if (invoice.Tenant.Status != TenantStatus.Active && invoice.Tenant.TenantType != TenantType.PlatformOwner)
        {
            invoice.Tenant.Activate(now);
        }

        await _masterDb.SaveChangesAsync(cancellationToken);
        InvalidateTenantCaches(invoice.Tenant);

        _logger.LogInformation(
            "Auto-activated plan '{Plan}' for tenant '{Slug}' after verified payment (RefId: {RefId}).",
            invoice.Plan.Code,
            invoice.Tenant.Slug,
            verify.RefId);

        return new PlanCallbackResult(true, verify.RefId, null);
    }

    private TenantSubscription ActivateSubscriptionInternal(
        Tenant tenant,
        SubscriptionPlan plan,
        DateTime now,
        string notes)
    {
        foreach (var prev in tenant.Subscriptions.Where(s => s.Status == TenantSubscriptionStatus.Active))
        {
            prev.MarkStatus(TenantSubscriptionStatus.Canceled, now);
        }

        DateTime? endsAt = plan.PriceToman == 0
            ? null
            : plan.BillingCycle switch
            {
                SubscriptionBillingCycle.Weekly => now.AddDays(7),
                SubscriptionBillingCycle.Monthly => now.AddMonths(1),
                SubscriptionBillingCycle.Yearly => now.AddYears(1),
                _ => now.AddMonths(1),
            };

        var sub = TenantSubscription.Create(
            tenant.Id,
            plan.Id,
            startsAtUtc: now,
            endsAtUtc: endsAt,
            customOrderLimitOverride: null,
            notes: notes,
            utcNow: now);

        _masterDb.TenantSubscriptions.Add(sub);
        return sub;
    }

    private void InvalidateTenantCaches(Tenant tenant)
    {
        _resolver.InvalidateCache(tenantId: tenant.Id);
        foreach (var domain in tenant.Domains)
        {
            _resolver.InvalidateCache(domain.Hostname, tenant.Id);
        }
    }
}

public sealed record PlanCheckoutResult(
    bool ActivatedImmediately,
    Guid? InvoiceId,
    string? PaymentUrl,
    string? RefId);

public sealed record PlanCallbackResult(
    bool Success,
    string? RefId,
    string? ErrorMessage);
