using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Sugarista.Api.Authorization;
using Sugarista.Application.Affiliates.Services;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Pos;
using Sugarista.Application.Pos.Commands.AmendPaidPosOrder;
using Sugarista.Application.Pos.Commands.CancelPosOrder;
using Sugarista.Application.Pos.Commands.CopyPosOrder;
using Sugarista.Application.Pos.Commands.UpdatePosCustomerNote;
using Sugarista.Application.Pos.Commands.UpdatePosOrderManagerNote;
using Sugarista.Application.Pos.Commands.UpsertPosOrder;
using Sugarista.Application.Pos.Queries.GetPosBootstrap;
using Sugarista.Application.Pos.Queries.GetPosCustomerByPhone;
using Sugarista.Application.Pos.Queries.GetPosOrder;
using Sugarista.Application.Pos.Queries.PreviewPosAutoDiscounts;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Api.Controllers;

public sealed record UpdateManagerNoteBody(string? ManagerNote);

public sealed record UpdateCustomerNoteBody(string? Note);

public sealed record UpsertCustomerNoteByPhoneBody(string CustomerPhone, string? CustomerName, string? Note);

public sealed record PrintPosOrderReceiptsBody(IReadOnlyCollection<string>? Copies = null);

public sealed record PrintPosOrderReceiptsResponse(
    bool Ok,
    Guid OrderId,
    string TrackingCode,
    IReadOnlyCollection<string> Copies,
    IReadOnlyCollection<Guid> JobIds,
    bool AgentOnline,
    DateTimeOffset? AgentLastSeenAt,
    string? PrinterName);

public sealed record PosPrintStatusResponse(
    bool AgentOnline,
    DateTimeOffset? LastSeenAt,
    string? PrinterName,
    int PendingCount,
    int FailedCount);

public sealed record PosCustomerSearchItemDto(
    Guid Id,
    string PersianName,
    string PhoneNumber,
    decimal LoyaltyPoints,
    string? MembershipTierName);

[Authorize]
[Route("api/admin/pos")]
public class AdminPosController : ApiControllerBase
{
    private readonly IAffiliateTrackingService _affiliateTrackingService;
    private readonly IApplicationDbContext _dbContext;
    private readonly IPrintJobService _printJobService;
    private readonly IPrintAgentStatusTracker _printAgentStatusTracker;

    public AdminPosController(
        IAffiliateTrackingService affiliateTrackingService,
        IApplicationDbContext dbContext,
        IPrintJobService printJobService,
        IPrintAgentStatusTracker printAgentStatusTracker)
    {
        _affiliateTrackingService = affiliateTrackingService;
        _dbContext = dbContext;
        _printJobService = printJobService;
        _printAgentStatusTracker = printAgentStatusTracker;
    }

    [HttpGet("affiliate-coupon")]
    [RequirePermission(AdminPermissions.Pos.View)]
    public async Task<ActionResult<AffiliateCouponResolution>> PreviewAffiliateCoupon(
        [FromQuery] string? code,
        [FromQuery] decimal subtotal = 0m,
        [FromQuery] Guid? customerId = null,
        [FromQuery] string? customerPhone = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return BadRequest("کد معرف وارد نشده است.");
        }

        try
        {
            var resolution = await _affiliateTrackingService.TryResolveCouponAsync(
                code,
                Math.Max(0m, subtotal),
                customerId,
                throwOnInvalidCoupon: true,
                cancellationToken,
                customerPhone: customerPhone);

            if (resolution is null)
            {
                return NotFound("کد معرف با این مشخصات یافت نشد.");
            }

            return Ok(resolution);
        }
        catch (DomainException exception)
        {
            return Problem(exception.Message);
        }
    }
    [HttpGet("bootstrap")]
    [RequirePermission(AdminPermissions.Pos.View)]
    public async Task<ActionResult<PosBootstrapDto>> GetBootstrap(CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(new GetPosBootstrapQuery(), cancellationToken));
    }

    [HttpGet("customers/lookup")]
    [RequirePermission(AdminPermissions.Pos.View)]
    public async Task<ActionResult<PosCustomerLookupDto>> LookupCustomer(
        [FromQuery] string? phone,
        CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(new GetPosCustomerByPhoneQuery(phone), cancellationToken));
    }

    [HttpPost("discounts/preview-auto")]
    [RequirePermission(AdminPermissions.Pos.View)]
    public async Task<ActionResult<IReadOnlyList<PosAutoDiscountPreviewDto>>> PreviewAutoDiscounts(
        [FromBody] PreviewPosAutoDiscountsQuery query,
        CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(query, cancellationToken));
    }

    [HttpPut("customers/{customerId:guid}/note")]
    [RequireAnyPermission(
        AdminPermissions.Pos.Create,
        AdminPermissions.Pos.Update,
        AdminPermissions.Pos.Pay,
        AdminPermissions.Orders.Update,
        AdminPermissions.Customers.Update)]
    public async Task<ActionResult<object>> UpdateCustomerNote(
        Guid customerId,
        [FromBody] UpdateCustomerNoteBody body,
        CancellationToken cancellationToken)
    {
        var note = await Mediator.Send(
            new UpdatePosCustomerNoteCommand(customerId, body.Note),
            cancellationToken);
        return Ok(new { customerId, note });
    }

    [HttpPut("customers/note-by-phone")]
    [RequireAnyPermission(
        AdminPermissions.Pos.Create,
        AdminPermissions.Pos.Update,
        AdminPermissions.Pos.Pay,
        AdminPermissions.Orders.Update,
        AdminPermissions.Customers.Update)]
    public async Task<ActionResult<UpsertPosCustomerNoteByPhoneResultDto>> UpsertCustomerNoteByPhone(
        [FromBody] UpsertCustomerNoteByPhoneBody body,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await Mediator.Send(
                new UpsertPosCustomerNoteByPhoneCommand(body.CustomerPhone, body.CustomerName, body.Note),
                cancellationToken);
            return Ok(result);
        }
        catch (DomainException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    /// <summary>
    /// Fast autocomplete customer search for POS cashiers:
    /// - By phone prefix once at least 5 digits are entered (e.g. "09123" -> matching customers starting with 09123...)
    /// - By Persian name once at least 2 characters are entered.
    /// </summary>
    [HttpGet("customers/search")]
    [RequireAnyPermission(
        AdminPermissions.Pos.View,
        AdminPermissions.Orders.View,
        AdminPermissions.Orders.Update,
        AdminPermissions.CustomerDemands.View,
        AdminPermissions.CustomerDemands.Create,
        AdminPermissions.Customers.View)]
    public async Task<ActionResult<IReadOnlyList<PosCustomerSearchItemDto>>> SearchCustomers(
        [FromQuery] string? q,
        [FromQuery] string? mode = "auto",
        [FromQuery] int limit = 10,
        CancellationToken cancellationToken = default)
    {
        var raw = (q ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(raw))
        {
            return Ok(Array.Empty<PosCustomerSearchItemDto>());
        }

        var take = Math.Clamp(limit, 1, 20);
        var latinDigits = NormalizeDigitsOnly(raw);
        var isPhoneSearch = string.Equals(mode, "phone", StringComparison.OrdinalIgnoreCase)
            || (string.Equals(mode, "auto", StringComparison.OrdinalIgnoreCase) && latinDigits.Length >= 4 && latinDigits.Length >= raw.Replace(" ", "").Length - 2);

        if (isPhoneSearch)
        {
            if (latinDigits.Length < 4)
            {
                return Ok(Array.Empty<PosCustomerSearchItemDto>());
            }

            // Support both "09123..." and "9123..." prefixes smoothly.
            var altPrefix = latinDigits.StartsWith("98", StringComparison.Ordinal) && latinDigits.Length >= 6
                ? "0" + latinDigits[2..]
                : latinDigits;

            var matches = await _dbContext.Customers
                .AsNoTracking()
                .Include(c => c.MembershipTier)
                .Where(c => c.IsActive &&
                    (c.PhoneNumber.StartsWith(latinDigits) ||
                     c.PhoneNumber.StartsWith(altPrefix) ||
                     c.PhoneNumber.Contains(latinDigits)))
                .OrderByDescending(c => c.PhoneNumber.StartsWith(latinDigits) || c.PhoneNumber.StartsWith(altPrefix))
                .ThenBy(c => c.PhoneNumber)
                .Take(take)
                .Select(c => new PosCustomerSearchItemDto(
                    c.Id,
                    c.PersianName,
                    c.PhoneNumber,
                    c.LoyaltyPoints,
                    c.MembershipTier != null ? c.MembershipTier.Name : null))
                .ToListAsync(cancellationToken);

            return Ok(matches);
        }

        if (raw.Length < 2)
        {
            return Ok(Array.Empty<PosCustomerSearchItemDto>());
        }

        var lowered = raw.ToLowerInvariant();
        var nameMatches = await _dbContext.Customers
            .AsNoTracking()
            .Include(c => c.MembershipTier)
            .Where(c => c.IsActive &&
                (c.PersianName.ToLower().Contains(lowered) ||
                 (latinDigits.Length >= 5 && c.PhoneNumber.StartsWith(latinDigits))))
            .OrderByDescending(c => c.PersianName.ToLower().StartsWith(lowered))
            .ThenBy(c => c.PersianName)
            .Take(take)
            .Select(c => new PosCustomerSearchItemDto(
                c.Id,
                c.PersianName,
                c.PhoneNumber,
                c.LoyaltyPoints,
                c.MembershipTier != null ? c.MembershipTier.Name : null))
            .ToListAsync(cancellationToken);

        return Ok(nameMatches);
    }

    private static string NormalizeDigitsOnly(string input)
    {
        var chars = new List<char>(input.Length);
        foreach (var ch in input)
        {
            if (ch is >= '0' and <= '9') chars.Add(ch);
            else if (ch is >= '۰' and <= '۹') chars.Add((char)('0' + (ch - '۰')));
            else if (ch is >= '٠' and <= '٩') chars.Add((char)('0' + (ch - '٠')));
        }
        return new string(chars.ToArray());
    }

    [HttpGet("orders/{id:guid}")]
    [RequirePermission(AdminPermissions.Pos.View)]
    public async Task<ActionResult<PosOrderDetailDto>> GetOrder(Guid id, CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(new GetPosOrderQuery(id), cancellationToken));
    }

    [HttpPost("orders")]
    [RequireAnyPermission(AdminPermissions.Pos.Create, AdminPermissions.Pos.Pay, AdminPermissions.Orders.Update)]
    public async Task<ActionResult<UpsertPosOrderResultDto>> UpsertOrder(
        [FromBody] UpsertPosOrderCommand command,
        CancellationToken cancellationToken)
    {
        var adminUserId = ResolveAdminUserId();
        return Ok(await Mediator.Send(command with { ServedByAdminUserId = adminUserId }, cancellationToken));
    }

    [HttpPut("orders/{id:guid}")]
    [RequireAnyPermission(AdminPermissions.Pos.Update, AdminPermissions.Pos.Create, AdminPermissions.Pos.Pay, AdminPermissions.Orders.Update)]
    public async Task<ActionResult<UpsertPosOrderResultDto>> UpdateOrder(
        Guid id,
        [FromBody] UpsertPosOrderCommand command,
        CancellationToken cancellationToken)
    {
        var adminUserId = ResolveAdminUserId();
        return Ok(await Mediator.Send(
            command with { OrderId = id, ServedByAdminUserId = adminUserId },
            cancellationToken));
    }

    [HttpPost("orders/{id:guid}/amend")]
    [RequireAnyPermission(AdminPermissions.Pos.Update, AdminPermissions.Orders.Update)]
    public async Task<ActionResult<AmendPaidPosOrderResultDto>> AmendPaidOrder(
        Guid id,
        [FromBody] AmendPaidPosOrderCommand command,
        CancellationToken cancellationToken)
    {
        try
        {
            var adminUserId = ResolveAdminUserId();
            return Ok(await Mediator.Send(
                command with { OrderId = id, AmendedByAdminUserId = adminUserId },
                cancellationToken));
        }
        catch (DomainException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPatch("orders/{id:guid}/manager-note")]
    [RequirePermission(AdminPermissions.Pos.ManagerNote)]
    public async Task<ActionResult<object>> UpdateManagerNote(
        Guid id,
        [FromBody] UpdateManagerNoteBody body,
        CancellationToken cancellationToken)
    {
        var updated = await Mediator.Send(
            new UpdatePosOrderManagerNoteCommand(id, body.ManagerNote),
            cancellationToken);
        return Ok(new { orderId = id, managerNote = updated });
    }

    [HttpPost("orders/{id:guid}/print")]
    [RequireAnyPermission(
        AdminPermissions.Pos.View,
        AdminPermissions.Pos.Create,
        AdminPermissions.Pos.Update,
        AdminPermissions.Pos.Pay,
        AdminPermissions.Orders.View)]
    public async Task<ActionResult<PrintPosOrderReceiptsResponse>> PrintOrderReceipts(
        Guid id,
        [FromBody] PrintPosOrderReceiptsBody? body,
        CancellationToken cancellationToken)
    {
        var order = await _dbContext.Orders
            .AsNoTracking()
            .Include(o => o.Lines)
            .Include(o => o.Payments)
            .Include(o => o.Discounts)
            .FirstOrDefaultAsync(o => o.Id == id, cancellationToken);

        if (order is null)
        {
            return NotFound(new { message = "سفارش موردنظر یافت نشد." });
        }

        List<PrintJobCopyType>? parsedCopies = null;
        if (body?.Copies is { Count: > 0 })
        {
            parsedCopies = [];
            foreach (var raw in body.Copies)
            {
                if (Enum.TryParse<PrintJobCopyType>(raw, ignoreCase: true, out var copyType)
                    && !parsedCopies.Contains(copyType))
                {
                    parsedCopies.Add(copyType);
                }
            }

            if (parsedCopies.Count == 0)
            {
                return BadRequest(new { message = "حداقل یک نسخه معتبر (مشتری یا آشپزخانه) باید انتخاب شود." });
            }
        }

        var enqueued = await _printJobService.EnqueueOrderReceiptsAsync(
            order,
            parsedCopies,
            forceReprint: true,
            cancellationToken);
        var agentStatus = _printAgentStatusTracker.GetSnapshot();

        return Ok(new PrintPosOrderReceiptsResponse(
            Ok: true,
            OrderId: enqueued.OrderId,
            TrackingCode: enqueued.TrackingCode,
            Copies: enqueued.Copies,
            JobIds: enqueued.JobIds,
            AgentOnline: agentStatus.IsOnline,
            AgentLastSeenAt: agentStatus.LastSeenAt,
            PrinterName: agentStatus.PrinterName));
    }

    [HttpGet("print-status")]
    [RequireAnyPermission(
        AdminPermissions.Pos.View,
        AdminPermissions.Pos.Create,
        AdminPermissions.Pos.Update,
        AdminPermissions.Pos.Pay,
        AdminPermissions.Orders.View)]
    public async Task<ActionResult<PosPrintStatusResponse>> GetPrintStatus(CancellationToken cancellationToken)
    {
        var snapshot = _printAgentStatusTracker.GetSnapshot();
        var pendingCount = await _dbContext.PrintJobs
            .AsNoTracking()
            .CountAsync(j => j.Status == PrintJobStatus.Pending || j.Status == PrintJobStatus.Dispatched, cancellationToken);
        var failedCount = await _dbContext.PrintJobs
            .AsNoTracking()
            .CountAsync(j => j.Status == PrintJobStatus.Failed, cancellationToken);

        return Ok(new PosPrintStatusResponse(
            AgentOnline: snapshot.IsOnline,
            LastSeenAt: snapshot.LastSeenAt,
            PrinterName: snapshot.PrinterName,
            PendingCount: pendingCount,
            FailedCount: failedCount));
    }

    [HttpPost("orders/{id:guid}/copy")]
    [RequirePermission(AdminPermissions.Pos.Create)]
    public async Task<ActionResult<PosOrderDetailDto>> CopyOrder(Guid id, CancellationToken cancellationToken)
    {
        var adminUserId = ResolveAdminUserId();
        return Ok(await Mediator.Send(new CopyPosOrderCommand(id, adminUserId), cancellationToken));
    }

    [HttpDelete("orders/{id:guid}")]
    [RequirePermission(AdminPermissions.Pos.Delete)]
    public async Task<IActionResult> CancelOrder(Guid id, CancellationToken cancellationToken)
    {
        await Mediator.Send(new CancelPosOrderCommand(id), cancellationToken);
        return NoContent();
    }

    private Guid? ResolveAdminUserId()
    {
        var value = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(value, out var id) ? id : null;
    }
}
