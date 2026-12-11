using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Sugarista.Application.Common.MultiTenancy;
using Sugarista.Domain.MultiTenancy;
using Sugarista.Infrastructure.MultiTenancy;

namespace Sugarista.Api.Controllers;

/// <summary>
/// Platform SuperAdmin Control Plane API (<c>/api/superadmin/*</c>).
/// Manages external café/restaurant tenants, subdomains + custom domains,
/// one-click isolated DB provisioning, and fully editable subscription plans.
/// </summary>
[ApiController]
[Route("api/superadmin")]
public sealed class SuperAdminController : ControllerBase
{
    private readonly MasterDbContext _masterDb;
    private readonly SuperAdminAuthService _authService;
    private readonly TenantProvisioningService _provisioningService;
    private readonly ITenantResolver _resolver;
    private readonly MultiTenancyOptions _options;

    public SuperAdminController(
        MasterDbContext masterDb,
        SuperAdminAuthService authService,
        TenantProvisioningService provisioningService,
        ITenantResolver resolver,
        IOptions<MultiTenancyOptions> options)
    {
        _masterDb = masterDb;
        _authService = authService;
        _provisioningService = provisioningService;
        _resolver = resolver;
        _options = options.Value;
    }

    // ── Auth ──────────────────────────────────────────────────────────────────

    [HttpPost("auth/login")]
    [AllowAnonymous]
    public async Task<IActionResult> Login([FromBody] SuperAdminLoginDto request, CancellationToken ct)
    {
        var result = await _authService.LoginAsync(request.Username, request.Password, ct);
        if (result is null)
        {
            return Unauthorized(new { message = "نام کاربری یا رمز عبور سوپرادمین اشتباه است." });
        }

        return Ok(new
        {
            token = result.Token,
            id = result.Id,
            username = result.Username,
            displayName = result.DisplayName,
            baseDomain = _options.BaseDomain,
            multiTenancyEnabled = _options.Enabled,
        });
    }

    [HttpGet("auth/me")]
    [Authorize]
    public IActionResult Me()
    {
        if (!IsPlatformSuperAdmin())
        {
            return Forbid();
        }

        return Ok(new
        {
            username = User.Identity?.Name,
            displayName = User.FindFirst("display_name")?.Value ?? User.Identity?.Name,
            baseDomain = _options.BaseDomain,
            multiTenancyEnabled = _options.Enabled,
        });
    }

    // ── Tenants ───────────────────────────────────────────────────────────────

    [HttpGet("tenants")]
    [Authorize]
    public async Task<IActionResult> ListTenants(CancellationToken ct)
    {
        if (!IsPlatformSuperAdmin()) return Forbid();

        var now = DateTime.UtcNow;
        var tenants = await _masterDb.Tenants
            .AsNoTracking()
            .Include(t => t.Domains)
            .Include(t => t.Subscriptions)
                .ThenInclude(s => s.Plan)
            .Include(t => t.UsageWindows)
            .OrderBy(t => t.TenantType)
            .ThenByDescending(t => t.CreatedAtUtc)
            .ToListAsync(ct);

        var items = tenants.Select(t =>
        {
            var activeSub = t.Subscriptions
                .OrderByDescending(s => s.CreatedAtUtc)
                .FirstOrDefault(s => s.Status == TenantSubscriptionStatus.Active)
                ?? t.Subscriptions.OrderByDescending(s => s.CreatedAtUtc).FirstOrDefault();

            var currentWindow = t.UsageWindows
                .OrderByDescending(w => w.WindowStartUtc)
                .FirstOrDefault(w => w.WindowStartUtc <= now && w.WindowEndUtc >= now)
                ?? t.UsageWindows.OrderByDescending(w => w.WindowStartUtc).FirstOrDefault();

            return new
            {
                id = t.Id,
                slug = t.Slug,
                displayName = t.DisplayName,
                databaseName = t.DatabaseName,
                tenantType = t.TenantType.ToString(),
                isPlatformOwner = t.TenantType == TenantType.PlatformOwner,
                isBillingExempt = t.IsBillingExempt,
                status = t.Status.ToString(),
                printAgentApiKey = t.PrintAgentApiKey,
                ownerContactPhone = t.OwnerContactPhone,
                notes = t.Notes,
                createdAtUtc = t.CreatedAtUtc,
                domains = t.Domains
                    .OrderByDescending(d => d.IsPrimary)
                    .ThenBy(d => d.Hostname)
                    .Select(d => new
                    {
                        id = d.Id,
                        hostname = d.Hostname,
                        isPrimary = d.IsPrimary,
                        isVerified = d.IsVerified,
                    }),
                subscription = activeSub is null ? null : new
                {
                    id = activeSub.Id,
                    planId = activeSub.PlanId,
                    planCode = activeSub.Plan?.Code,
                    planName = activeSub.Plan?.Name,
                    status = activeSub.Status.ToString(),
                    startsAtUtc = activeSub.StartsAtUtc,
                    endsAtUtc = activeSub.EndsAtUtc,
                    effectiveOrderLimit = activeSub.CustomOrderLimitOverride ?? activeSub.Plan?.MaxOrdersPerPeriod,
                    quotaPeriod = activeSub.Plan?.QuotaPeriod.ToString(),
                },
                currentUsage = currentWindow is null ? null : new
                {
                    ordersCount = currentWindow.OrdersCount,
                    graceOrdersUsed = currentWindow.GraceOrdersUsed,
                    graceStartedAtUtc = currentWindow.GraceStartedAtUtc,
                    windowStartUtc = currentWindow.WindowStartUtc,
                    windowEndUtc = currentWindow.WindowEndUtc,
                },
            };
        });

        return Ok(new
        {
            baseDomain = _options.BaseDomain,
            multiTenancyEnabled = _options.Enabled,
            tenants = items,
        });
    }

    [HttpPost("tenants")]
    [Authorize]
    public async Task<IActionResult> CreateTenant([FromBody] ProvisionTenantDto request, CancellationToken ct)
    {
        if (!IsPlatformSuperAdmin()) return Forbid();

        try
        {
            var tenant = await _provisioningService.ProvisionNewTenantAsync(
                new ProvisionTenantRequest(
                    Slug: request.Slug,
                    DisplayName: request.DisplayName,
                    InitialAdminUsername: request.InitialAdminUsername,
                    InitialAdminDisplayName: request.InitialAdminDisplayName,
                    InitialAdminPassword: request.InitialAdminPassword,
                    OwnerContactPhone: request.OwnerContactPhone,
                    CustomDomain: request.CustomDomain,
                    PlanId: request.PlanId,
                    IsBillingExempt: request.IsBillingExempt),
                ct);

            return Ok(new
            {
                id = tenant.Id,
                slug = tenant.Slug,
                displayName = tenant.DisplayName,
                databaseName = tenant.DatabaseName,
                printAgentApiKey = tenant.PrintAgentApiKey,
                status = tenant.Status.ToString(),
            });
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPut("tenants/{id:guid}")]
    [Authorize]
    public async Task<IActionResult> UpdateTenant(Guid id, [FromBody] UpdateTenantDto request, CancellationToken ct)
    {
        if (!IsPlatformSuperAdmin()) return Forbid();

        var tenant = await _masterDb.Tenants
            .Include(t => t.Domains)
            .FirstOrDefaultAsync(t => t.Id == id, ct);

        if (tenant is null) return NotFound(new { message = "تننت یافت نشد." });

        try
        {
            var now = DateTime.UtcNow;
            tenant.UpdateDetails(request.DisplayName, request.OwnerContactPhone, request.Notes, now);
            if (request.IsBillingExempt.HasValue)
            {
                tenant.SetBillingExempt(request.IsBillingExempt.Value, now);
            }

            await _masterDb.SaveChangesAsync(ct);
            InvalidateTenantCaches(tenant);

            return Ok(new { message = "اطلاعات تننت به‌روزرسانی شد." });
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("tenants/{id:guid}/status")]
    [Authorize]
    public async Task<IActionResult> SetTenantStatus(Guid id, [FromBody] SetTenantStatusDto request, CancellationToken ct)
    {
        if (!IsPlatformSuperAdmin()) return Forbid();

        var tenant = await _masterDb.Tenants
            .Include(t => t.Domains)
            .FirstOrDefaultAsync(t => t.Id == id, ct);

        if (tenant is null) return NotFound(new { message = "تننت یافت نشد." });

        try
        {
            var now = DateTime.UtcNow;
            if (request.Suspend)
            {
                tenant.Suspend(request.Reason, now);
            }
            else
            {
                tenant.Activate(now);
            }

            await _masterDb.SaveChangesAsync(ct);
            InvalidateTenantCaches(tenant);

            return Ok(new { status = tenant.Status.ToString() });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("tenants/{id:guid}/domains")]
    [Authorize]
    public async Task<IActionResult> AddDomain(Guid id, [FromBody] AddTenantDomainDto request, CancellationToken ct)
    {
        if (!IsPlatformSuperAdmin()) return Forbid();

        var tenant = await _masterDb.Tenants
            .Include(t => t.Domains)
            .FirstOrDefaultAsync(t => t.Id == id, ct);

        if (tenant is null) return NotFound(new { message = "تننت یافت نشد." });

        string hostname;
        try
        {
            hostname = TenantDomain.NormalizeHostname(request.Hostname);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }

        var exists = await _masterDb.TenantDomains.AnyAsync(d => d.Hostname == hostname, ct);
        if (exists)
        {
            return Conflict(new { message = $"دامنه «{hostname}» قبلاً ثبت شده است." });
        }

        if (request.IsPrimary)
        {
            foreach (var existing in tenant.Domains)
            {
                existing.SetPrimary(false);
            }
        }

        var domain = TenantDomain.Create(tenant.Id, hostname, request.IsPrimary, request.IsVerified, DateTime.UtcNow);
        _masterDb.TenantDomains.Add(domain);
        await _masterDb.SaveChangesAsync(ct);

        _resolver.InvalidateCache(hostname, tenant.Id);

        return Ok(new
        {
            id = domain.Id,
            hostname = domain.Hostname,
            isPrimary = domain.IsPrimary,
            isVerified = domain.IsVerified,
        });
    }

    [HttpDelete("tenants/{id:guid}/domains/{domainId:guid}")]
    [Authorize]
    public async Task<IActionResult> RemoveDomain(Guid id, Guid domainId, CancellationToken ct)
    {
        if (!IsPlatformSuperAdmin()) return Forbid();

        var domain = await _masterDb.TenantDomains
            .FirstOrDefaultAsync(d => d.Id == domainId && d.TenantId == id, ct);

        if (domain is null) return NotFound(new { message = "دامنه یافت نشد." });

        var count = await _masterDb.TenantDomains.CountAsync(d => d.TenantId == id, ct);
        if (count <= 1)
        {
            return BadRequest(new { message = "هر تننت باید حداقل یک دامنه فعال داشته باشد." });
        }

        var hostname = domain.Hostname;
        _masterDb.TenantDomains.Remove(domain);
        await _masterDb.SaveChangesAsync(ct);
        _resolver.InvalidateCache(hostname, id);

        return Ok(new { message = "دامنه حذف شد." });
    }

    [HttpPost("tenants/{id:guid}/subscription")]
    [Authorize]
    public async Task<IActionResult> AssignSubscription(Guid id, [FromBody] AssignTenantSubscriptionDto request, CancellationToken ct)
    {
        if (!IsPlatformSuperAdmin()) return Forbid();

        var tenant = await _masterDb.Tenants
            .Include(t => t.Subscriptions)
            .FirstOrDefaultAsync(t => t.Id == id, ct);

        if (tenant is null) return NotFound(new { message = "تننت یافت نشد." });
        if (tenant.TenantType == TenantType.PlatformOwner)
        {
            return BadRequest(new { message = "سیستم مالک پلتفرم (شوگاریستا) به‌صورت دائم از سیستم پلن و اشتراک جدا است." });
        }

        var plan = await _masterDb.SubscriptionPlans.FirstOrDefaultAsync(p => p.Id == request.PlanId, ct);
        if (plan is null) return NotFound(new { message = "پلن انتخاب‌شده یافت نشد." });

        var now = DateTime.UtcNow;
        foreach (var prev in tenant.Subscriptions.Where(s => s.Status == TenantSubscriptionStatus.Active))
        {
            prev.MarkStatus(TenantSubscriptionStatus.Canceled, now);
        }

        DateTime? endsAt = request.DurationDays.HasValue && request.DurationDays.Value > 0
            ? now.AddDays(request.DurationDays.Value)
            : plan.PriceToman == 0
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
            customOrderLimitOverride: request.CustomOrderLimitOverride,
            notes: request.Notes,
            utcNow: now);

        _masterDb.TenantSubscriptions.Add(sub);
        await _masterDb.SaveChangesAsync(ct);

        return Ok(new
        {
            subscriptionId = sub.Id,
            planName = plan.Name,
            endsAtUtc = sub.EndsAtUtc,
        });
    }

    [HttpPost("tenants/{id:guid}/rotate-print-key")]
    [Authorize]
    public async Task<IActionResult> RotatePrintKey(Guid id, CancellationToken ct)
    {
        if (!IsPlatformSuperAdmin()) return Forbid();

        var tenant = await _masterDb.Tenants
            .Include(t => t.Domains)
            .FirstOrDefaultAsync(t => t.Id == id, ct);

        if (tenant is null) return NotFound(new { message = "تننت یافت نشد." });

        tenant.RotatePrintAgentApiKey(DateTime.UtcNow);
        await _masterDb.SaveChangesAsync(ct);
        InvalidateTenantCaches(tenant);

        return Ok(new { printAgentApiKey = tenant.PrintAgentApiKey });
    }

    // ── Subscription Plans (Full CRUD + Editable Module Flags) ───────────────

    [HttpGet("plans")]
    [Authorize]
    public async Task<IActionResult> ListPlans(CancellationToken ct)
    {
        if (!IsPlatformSuperAdmin()) return Forbid();

        var plans = await _masterDb.SubscriptionPlans
            .AsNoTracking()
            .OrderBy(p => p.DisplayOrder)
            .ThenBy(p => p.PriceToman)
            .ToListAsync(ct);

        return Ok(new
        {
            featureCatalog = SaasFeatureCatalog.All.Select(f => new
            {
                key = f.Key,
                label = f.LabelFa,
                description = f.DescriptionFa,
                defaultInFree = f.DefaultInFree,
            }),
            plans = plans.Select(MapPlanDto),
        });
    }

    [HttpPost("plans")]
    [Authorize]
    public async Task<IActionResult> CreatePlan([FromBody] UpsertSubscriptionPlanDto request, CancellationToken ct)
    {
        if (!IsPlatformSuperAdmin()) return Forbid();

        try
        {
            var code = request.Code.Trim().ToLowerInvariant();
            if (await _masterDb.SubscriptionPlans.AnyAsync(p => p.Code == code, ct))
            {
                return Conflict(new { message = $"کد پلن «{code}» قبلاً ثبت شده است." });
            }

            var now = DateTime.UtcNow;
            if (request.IsDefaultFree)
            {
                await ClearExistingDefaultFreeAsync(null, now, ct);
            }

            var plan = SubscriptionPlan.Create(
                code: code,
                name: request.Name,
                description: request.Description,
                priceToman: request.PriceToman,
                billingCycle: request.BillingCycle,
                maxOrdersPerPeriod: request.MaxOrdersPerPeriod,
                quotaPeriod: request.QuotaPeriod,
                softBlockGraceHours: request.SoftBlockGraceHours,
                softBlockGraceOrders: request.SoftBlockGraceOrders,
                enabledFeaturesJson: SaasFeatureCatalog.SerializeFeatures(request.EnabledFeatures),
                isDefaultFree: request.IsDefaultFree,
                displayOrder: request.DisplayOrder,
                utcNow: now);

            _masterDb.SubscriptionPlans.Add(plan);
            await _masterDb.SaveChangesAsync(ct);

            return Ok(MapPlanDto(plan));
        }
        catch (Exception ex) when (ex is ArgumentException or ArgumentOutOfRangeException)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPut("plans/{id:guid}")]
    [Authorize]
    public async Task<IActionResult> UpdatePlan(Guid id, [FromBody] UpsertSubscriptionPlanDto request, CancellationToken ct)
    {
        if (!IsPlatformSuperAdmin()) return Forbid();

        var plan = await _masterDb.SubscriptionPlans.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (plan is null) return NotFound(new { message = "پلن یافت نشد." });

        try
        {
            var now = DateTime.UtcNow;
            if (request.IsDefaultFree && !plan.IsDefaultFree)
            {
                await ClearExistingDefaultFreeAsync(plan.Id, now, ct);
            }

            plan.Update(
                name: request.Name,
                description: request.Description,
                priceToman: request.PriceToman,
                billingCycle: request.BillingCycle,
                maxOrdersPerPeriod: request.MaxOrdersPerPeriod,
                quotaPeriod: request.QuotaPeriod,
                softBlockGraceHours: request.SoftBlockGraceHours,
                softBlockGraceOrders: request.SoftBlockGraceOrders,
                enabledFeaturesJson: SaasFeatureCatalog.SerializeFeatures(request.EnabledFeatures),
                isDefaultFree: request.IsDefaultFree,
                isActive: request.IsActive,
                displayOrder: request.DisplayOrder,
                utcNow: now);

            await _masterDb.SaveChangesAsync(ct);
            return Ok(MapPlanDto(plan));
        }
        catch (Exception ex) when (ex is ArgumentException or ArgumentOutOfRangeException)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpDelete("plans/{id:guid}")]
    [Authorize]
    public async Task<IActionResult> DeletePlan(Guid id, CancellationToken ct)
    {
        if (!IsPlatformSuperAdmin()) return Forbid();

        var plan = await _masterDb.SubscriptionPlans.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (plan is null) return NotFound(new { message = "پلن یافت نشد." });

        var inUse = await _masterDb.TenantSubscriptions.AnyAsync(s => s.PlanId == id, ct);
        if (inUse)
        {
            // Soft-deactivate so existing subscriptions stay intact
            plan.Update(
                plan.Name,
                plan.Description,
                plan.PriceToman,
                plan.BillingCycle,
                plan.MaxOrdersPerPeriod,
                plan.QuotaPeriod,
                plan.SoftBlockGraceHours,
                plan.SoftBlockGraceOrders,
                plan.EnabledFeaturesJson,
                isDefaultFree: false,
                isActive: false,
                plan.DisplayOrder,
                DateTime.UtcNow);
            await _masterDb.SaveChangesAsync(ct);
            return Ok(new { softDeactivated = true, message = "پلن به دلیل داشتن اشتراک فعال/تاریخی غیرفعال شد." });
        }

        _masterDb.SubscriptionPlans.Remove(plan);
        await _masterDb.SaveChangesAsync(ct);
        return Ok(new { softDeactivated = false, message = "پلن حذف شد." });
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private bool IsPlatformSuperAdmin()
        => string.Equals(User.FindFirst(SuperAdminAuthService.SuperAdminClaimType)?.Value, "true", StringComparison.OrdinalIgnoreCase);

    private void InvalidateTenantCaches(Tenant tenant)
    {
        _resolver.InvalidateCache(tenantId: tenant.Id);
        foreach (var domain in tenant.Domains)
        {
            _resolver.InvalidateCache(domain.Hostname, tenant.Id);
        }
    }

    private async Task ClearExistingDefaultFreeAsync(Guid? excludePlanId, DateTime now, CancellationToken ct)
    {
        var defaults = await _masterDb.SubscriptionPlans
            .Where(p => p.IsDefaultFree && (!excludePlanId.HasValue || p.Id != excludePlanId.Value))
            .ToListAsync(ct);

        foreach (var other in defaults)
        {
            other.Update(
                other.Name,
                other.Description,
                other.PriceToman,
                other.BillingCycle,
                other.MaxOrdersPerPeriod,
                other.QuotaPeriod,
                other.SoftBlockGraceHours,
                other.SoftBlockGraceOrders,
                other.EnabledFeaturesJson,
                isDefaultFree: false,
                other.IsActive,
                other.DisplayOrder,
                now);
        }
    }

    private static object MapPlanDto(SubscriptionPlan plan) => new
    {
        id = plan.Id,
        code = plan.Code,
        name = plan.Name,
        description = plan.Description,
        priceToman = plan.PriceToman,
        billingCycle = plan.BillingCycle,
        quotaPeriod = plan.QuotaPeriod,
        maxOrdersPerPeriod = plan.MaxOrdersPerPeriod,
        softBlockGraceHours = plan.SoftBlockGraceHours,
        softBlockGraceOrders = plan.SoftBlockGraceOrders,
        enabledFeatures = SaasFeatureCatalog.ParseFeatures(plan.EnabledFeaturesJson),
        isDefaultFree = plan.IsDefaultFree,
        isActive = plan.IsActive,
        displayOrder = plan.DisplayOrder,
        updatedAtUtc = plan.UpdatedAtUtc,
    };
}

// ── Request DTOs ──────────────────────────────────────────────────────────────

public sealed record SuperAdminLoginDto(string Username, string Password);

public sealed record ProvisionTenantDto(
    string Slug,
    string DisplayName,
    string InitialAdminUsername,
    string? InitialAdminDisplayName,
    string InitialAdminPassword,
    string? OwnerContactPhone,
    string? CustomDomain,
    Guid? PlanId,
    bool IsBillingExempt = false);

public sealed record UpdateTenantDto(
    string DisplayName,
    string? OwnerContactPhone,
    string? Notes,
    bool? IsBillingExempt);

public sealed record SetTenantStatusDto(bool Suspend, string? Reason);

public sealed record AddTenantDomainDto(string Hostname, bool IsPrimary = false, bool IsVerified = false);

public sealed record AssignTenantSubscriptionDto(
    Guid PlanId,
    int? DurationDays,
    int? CustomOrderLimitOverride,
    string? Notes);

public sealed record UpsertSubscriptionPlanDto(
    string Code,
    string Name,
    string? Description,
    long PriceToman,
    SubscriptionBillingCycle BillingCycle,
    int? MaxOrdersPerPeriod,
    SubscriptionQuotaPeriod QuotaPeriod,
    int SoftBlockGraceHours,
    int SoftBlockGraceOrders,
    Dictionary<string, bool>? EnabledFeatures,
    bool IsDefaultFree = false,
    bool IsActive = true,
    int DisplayOrder = 0);
