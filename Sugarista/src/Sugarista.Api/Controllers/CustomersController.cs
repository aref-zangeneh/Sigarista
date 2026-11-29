using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.ContentPlanning;
using Sugarista.Application.Customers.Auth.Queries.GetCustomerAuthState;
using Sugarista.Application.Customers.Commands.UpdateCustomerBirthday;
using Sugarista.Application.Customers.Queries.GetCustomerProfile;
using Sugarista.Application.Sms;
using Sugarista.Domain.Entities;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Api.Controllers;

/// <summary>
/// Public storefront customer endpoints. No login: the customer identifies
/// themselves by phone number (the QR menu flow) and reads their own
/// stamp-card progress, rewards and badges. Only aggregate data of the
/// identified profile is returned — not any other customer's data.
/// </summary>
[AllowAnonymous]
[EnableRateLimiting("checkout")]
[Route("api/customers")]
public class CustomersController : ApiControllerBase
{
    private readonly IApplicationDbContext _dbContext;

    public CustomersController(IApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    [HttpPost("profile")]
    public async Task<ActionResult<CustomerProfileDto?>> Profile(
        [FromBody] GetCustomerProfileQuery request,
        CancellationToken cancellationToken = default)
    {
        var result = await Mediator.Send(request, cancellationToken);
        return Ok(result);
    }

    /// <summary>
    /// Strictly session-authenticated, read-only order history for the signed-in
    /// customer (never exposes other customers' orders or internal manager notes).
    /// </summary>
    [HttpGet("my-orders")]
    public async Task<IActionResult> GetMyOrders(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 15,
        [FromQuery] string? status = "all",
        CancellationToken cancellationToken = default)
    {
        var token = Request.Cookies[CustomerAuthController.SessionCookieName];
        if (string.IsNullOrWhiteSpace(token))
        {
            return Unauthorized(new { message = "برای مشاهده تاریخچه سفارش‌ها، ابتدا با شماره موبایل خود وارد شوید." });
        }

        var auth = await Mediator.Send(new GetCustomerAuthStateQuery(token), cancellationToken);
        if (auth is null)
        {
            return Unauthorized(new { message = "نشست کاربری شما منقضی شده است. لطفاً مجدداً وارد شوید." });
        }

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 40);

        var phone = auth.PhoneNumber;
        var smsMobile = SmsTextUtilities.NormalizeMobile(phone);
        var altPlus = smsMobile is not null ? $"+{smsMobile}" : null;

        var baseQuery = _dbContext.Orders
            .AsNoTracking()
            .Where(o =>
                o.OrderKind != OrderKind.InternalUse &&
                o.Status != OrderStatus.Held &&
                (o.CustomerId == auth.CustomerId ||
                 o.CustomerPhone == phone ||
                 (smsMobile != null && (o.CustomerPhone == smsMobile || o.CustomerPhone == altPlus))));

        var totalPaidOrders = await baseQuery.CountAsync(o => o.Status == OrderStatus.Paid, cancellationToken);
        var totalSpent = await baseQuery
            .Where(o => o.Status == OrderStatus.Paid)
            .SumAsync(o => (decimal?)o.TotalAmount, cancellationToken) ?? 0m;

        var filtered = baseQuery;
        switch ((status ?? "all").Trim().ToLowerInvariant())
        {
            case "paid":
                filtered = filtered.Where(o => o.Status == OrderStatus.Paid);
                break;
            case "pending":
                filtered = filtered.Where(o => o.Status == OrderStatus.PendingPayment || o.Status == OrderStatus.PartiallyPaid);
                break;
            case "cancelled":
                filtered = filtered.Where(o => o.Status == OrderStatus.Cancelled || o.Status == OrderStatus.Failed);
                break;
        }

        var totalCount = await filtered.CountAsync(cancellationToken);
        var orders = await filtered
            .Include(o => o.Lines)
            .OrderByDescending(o => o.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var menuItemIds = orders.SelectMany(o => o.Lines).Select(l => l.MenuItemId).Distinct().ToList();
        var itemImages = menuItemIds.Count == 0
            ? new Dictionary<Guid, string?>()
            : await _dbContext.MenuItems
                .AsNoTracking()
                .Where(m => menuItemIds.Contains(m.Id))
                .ToDictionaryAsync(m => m.Id, m => m.ImageUrl, cancellationToken);

        var tz = ContentPlanningHelpers.ResolveTimeZone("Asia/Tehran");

        var resultOrders = orders.Select(o =>
        {
            var anchorUtc = o.PaidAt ?? o.CreatedAt;
            var local = TimeZoneInfo.ConvertTime(anchorUtc, tz);
            var jalaliDate = ContentPlanningHelpers.FormatJalaliDate(anchorUtc, tz);
            var timeLabel = $"{local.Hour:00}:{local.Minute:00}";

            var (statusLabel, statusTone) = o.Status switch
            {
                OrderStatus.Paid => ("پرداخت‌شده", "success"),
                OrderStatus.PendingPayment => ("در انتظار پرداخت", "warning"),
                OrderStatus.PartiallyPaid => ("پرداخت جزئی", "warning"),
                OrderStatus.Cancelled => ("لغوشده", "danger"),
                OrderStatus.Failed => ("ناموفق", "danger"),
                _ => ("در حال پردازش", "neutral")
            };

            var paymentLabel = o.PaymentMethod.HasValue
                ? Order.GetPaymentMethodLabel(o.PaymentMethod.Value)
                : (o.Channel == OrderChannel.Online ? "پرداخت آنلاین" : "پرداخت در کافه");

            return new
            {
                o.Id,
                o.TrackingCode,
                Status = o.Status.ToString(),
                StatusLabel = statusLabel,
                StatusTone = statusTone,
                Channel = o.Channel.ToString(),
                ChannelLabel = o.Channel == OrderChannel.Pos ? "حضوری در کافه" : "سفارش آنلاین",
                PaymentMethodLabel = paymentLabel,
                o.TotalAmount,
                o.DiscountTotal,
                SubtotalAmount = o.TotalAmount + o.DiscountTotal,
                ItemCount = o.Lines.Sum(l => l.Quantity),
                CreatedAt = anchorUtc,
                JalaliDate = jalaliDate,
                TimeLabel = timeLabel,
                Lines = o.Lines.Select(l => new
                {
                    l.Id,
                    l.MenuItemId,
                    l.PersianName,
                    l.SizeLabel,
                    l.Quantity,
                    l.UnitPrice,
                    l.LineTotal,
                    ModifierLabels = l.ModifierLabels,
                    OptionLabels = l.OptionLabels,
                    ImageUrl = itemImages.TryGetValue(l.MenuItemId, out var img) ? img : null
                }).ToList()
            };
        }).ToList();

        return Ok(new
        {
            totalCount,
            totalPaidOrders,
            totalSpent,
            page,
            pageSize,
            hasMore = page * pageSize < totalCount,
            orders = resultOrders
        });
    }

    /// <summary>
    /// Phone-only self-service birth date. The birthday benefit depends on
    /// this; admins can lock customer-side changes in site settings.
    /// </summary>
    [HttpPost("profile/birthday")]
    public async Task<ActionResult> UpdateBirthday(
        [FromBody] UpdateCustomerBirthdayCommand command,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await Mediator.Send(command, cancellationToken);
            return NoContent();
        }
        catch (DomainException exception)
        {
            return Problem(exception.Message);
        }
    }
}
