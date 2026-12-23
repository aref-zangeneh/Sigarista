using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Sugarista.Api.Authorization;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Common.Models;
using Sugarista.Application.Customers.Commands.AdjustCustomerWallet;
using Sugarista.Application.Customers.Commands.UpdateCustomer;
using Sugarista.Application.Customers.Queries.GetAdminCustomerById;
using Sugarista.Application.Customers.Queries.GetAdminCustomerWallet;
using Sugarista.Application.Customers.Queries.GetAdminCustomers;
using Sugarista.Application.Customers.Services;
using Sugarista.Application.Sms;
using Sugarista.Domain.Common;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Api.Controllers;

[Authorize]
[Route("api/admin/customers")]
public class AdminCustomersController : ApiControllerBase
{
    private readonly IApplicationDbContext _dbContext;
    private readonly ICurrentUserService _currentUser;
    private readonly ILogger<AdminCustomersController> _logger;

    public AdminCustomersController(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUser,
        ILogger<AdminCustomersController> logger)
    {
        _dbContext = dbContext;
        _currentUser = currentUser;
        _logger = logger;
    }
    private bool CanViewCustomerPhone() =>
        _currentUser.IsSuperAdmin || _currentUser.HasPermission(AdminPermissions.Customers.ViewPhone);

    private AdminCustomerListItemDto MaskPhone(AdminCustomerListItemDto dto) =>
        CanViewCustomerPhone() ? dto : dto with { PhoneNumber = PhoneMaskingHelper.MaskMiddle(dto.PhoneNumber) };

    private AdminCustomerDetailDto MaskPhone(AdminCustomerDetailDto dto) =>
        CanViewCustomerPhone() ? dto : dto with { PhoneNumber = PhoneMaskingHelper.MaskMiddle(dto.PhoneNumber) };

    private AdminCustomerWalletDto? MaskPhone(AdminCustomerWalletDto? dto) =>
        dto is null || CanViewCustomerPhone()
            ? dto
            : dto with { PhoneNumber = PhoneMaskingHelper.MaskMiddle(dto.PhoneNumber) };

    private string MaskPhone(string phoneNumber) =>
        CanViewCustomerPhone() ? phoneNumber : PhoneMaskingHelper.MaskMiddle(phoneNumber);

    [HttpGet]
    [RequirePermission(AdminPermissions.Customers.View)]
    public async Task<ActionResult<PaginatedList<AdminCustomerListItemDto>>> Get(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        [FromQuery] string? search = null,
        [FromQuery] bool? hasDebt = null,
        CancellationToken cancellationToken = default)
    {
        var result = await Mediator.Send(new GetAdminCustomersQuery(page, pageSize, search, hasDebt), cancellationToken);
        if (CanViewCustomerPhone())
        {
            return Ok(result);
        }

        var masked = result.Items.Select(MaskPhone).ToList();
        return Ok(new PaginatedList<AdminCustomerListItemDto>(
            masked,
            result.TotalCount,
            result.Page,
            result.PageSize));
    }

    [HttpGet("{id:guid}")]
    [RequirePermission(AdminPermissions.Customers.View)]
    public async Task<ActionResult<AdminCustomerDetailDto>> GetById(Guid id, CancellationToken cancellationToken)
    {
        var customer = await Mediator.Send(new GetAdminCustomerByIdQuery(id), cancellationToken);
        if (customer is null)
        {
            return NotFound();
        }

        return Ok(MaskPhone(customer));
    }

    [HttpPut("{id:guid}")]
    [RequirePermission(AdminPermissions.Customers.Update)]
    public async Task<ActionResult> Update(
        Guid id,
        [FromBody] UpdateCustomerCommand command,
        CancellationToken cancellationToken)
    {
        if (command.Id != id)
        {
            return BadRequest("Route id does not match payload id.");
        }
        await Mediator.Send(command, cancellationToken);
        return NoContent();
    }

    /// <summary>Wallet balance + the full logged transaction history (last 50).</summary>
    [HttpGet("{id:guid}/wallet")]
    [RequirePermission(AdminPermissions.Customers.View)]
    public async Task<ActionResult<AdminCustomerWalletDto>> GetWallet(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var wallet = await Mediator.Send(new GetAdminCustomerWalletQuery(id), cancellationToken);
        if (wallet is null)
        {
            return NotFound();
        }

        return Ok(MaskPhone(wallet));
    }

    /// <summary>
    /// Charges the wallet (positive amount, issued against cash brought to the
    /// counter) or applies a manual correction (negative). Balance can never
    /// go below zero; every action is logged as one wallet transaction.
    /// </summary>
    [HttpPost("{id:guid}/wallet")]
    [RequirePermission(AdminPermissions.Customers.Update)]
    public async Task<ActionResult<AdminCustomerWalletDto>> AdjustWallet(
        Guid id,
        [FromBody] AdjustCustomerWalletCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command.CustomerId != id)
        {
            return BadRequest("Route id does not match payload id.");
        }

        try
        {
            var wallet = await Mediator.Send(command, cancellationToken);
            return Ok(MaskPhone(wallet));
        }
        catch (DomainException exception)
        {
            return Problem(exception.Message);
        }
    }

    /// <summary>
    /// Secure admin impersonation: issues a short-lived (2-hour) HttpOnly customer session
    /// cookie for the specified customer so an authorized admin can view the storefront
    /// exactly as that customer sees it, without modifying admin JWT auth or RBAC.
    /// </summary>
    [HttpPost("{id:guid}/impersonate")]
    [RequirePermission(AdminPermissions.Customers.Update)]
    public async Task<ActionResult<ImpersonateCustomerResultDto>> ImpersonateById(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var customer = await _dbContext.Customers
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

        if (customer is null)
        {
            return NotFound(new { message = "مشتری موردنظر یافت نشد." });
        }

        if (!customer.IsActive)
        {
            return BadRequest(new { message = "حساب این مشتری غیرفعال است." });
        }

        return Ok(await IssueImpersonationSessionAsync(customer, cancellationToken));
    }

    /// <summary>
    /// Secure admin impersonation by phone number: resolves an existing active customer
    /// by normalized mobile number and issues a short-lived (2-hour) HttpOnly customer session cookie.
    /// </summary>
    [HttpPost("impersonate-by-phone")]
    [RequirePermission(AdminPermissions.Customers.Update)]
    public async Task<ActionResult<ImpersonateCustomerResultDto>> ImpersonateByPhone(
        [FromBody] ImpersonateCustomerByPhoneRequest request,
        CancellationToken cancellationToken = default)
    {
        var phone = CustomerDirectoryService.NormalizePhone(request?.PhoneNumber);
        if (phone.Length < 4)
        {
            return BadRequest(new { message = "لطفاً شماره موبایل معتبر وارد کنید." });
        }

        var smsMobile = SmsTextUtilities.NormalizeMobile(phone);
        var altPlusMobile = smsMobile is not null ? $"+{smsMobile}" : null;

        var customer = await _dbContext.Customers
            .FirstOrDefaultAsync(
                c => c.PhoneNumber == phone ||
                     (smsMobile != null && (c.PhoneNumber == smsMobile || c.PhoneNumber == altPlusMobile)),
                cancellationToken);

        if (customer is null)
        {
            return NotFound(new { message = "مشتری با این شماره موبایل در سیستم یافت نشد." });
        }

        if (!customer.IsActive)
        {
            return BadRequest(new { message = "حساب این مشتری غیرفعال است." });
        }

        return Ok(await IssueImpersonationSessionAsync(customer, cancellationToken));
    }

    private async Task<ImpersonateCustomerResultDto> IssueImpersonationSessionAsync(
        Customer customer,
        CancellationToken cancellationToken)
    {
        var nowUtc = DateTimeOffset.UtcNow;
        var rawToken = CustomerSession.NewToken();
        var session = new CustomerSession(customer.Id, rawToken, nowUtc, lifetimeDays: 1);

        _dbContext.CustomerSessions.Add(session);
        await _dbContext.SaveChangesAsync(cancellationToken);

        const int impersonationMinutes = 120;
        Response.Cookies.Append(
            CustomerAuthController.SessionCookieName,
            rawToken,
            new CookieOptions
            {
                HttpOnly = true,
                SameSite = SameSiteMode.Lax,
                Secure = Request.IsHttps,
                Path = "/",
                MaxAge = TimeSpan.FromMinutes(impersonationMinutes),
                IsEssential = true,
            });

        _logger.LogWarning(
            "Admin impersonation started: AdminUser={AdminUser} ({AdminName}) -> Customer={CustomerId} ({Phone})",
            _currentUser.UserId,
            User.Identity?.Name ?? "unknown",
            customer.Id,
            customer.PhoneNumber);

        return new ImpersonateCustomerResultDto(
            customer.Id,
            customer.PersianName,
            MaskPhone(customer.PhoneNumber),
            impersonationMinutes);
    }
}

public record ImpersonateCustomerByPhoneRequest(string? PhoneNumber);

public record ImpersonateCustomerResultDto(
    Guid CustomerId,
    string PersianName,
    string PhoneNumber,
    int ExpiresInMinutes);
