using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Sugarista.Api.Authorization;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Api.Controllers;

/// <summary>
/// Cash Register Shift / Z-Report controller (گزارش بستن شیفت صندوق):
/// allows cashiers/managers to open a shift with opening cash float, inspect live
/// tender totals (Cash, Card, CardToCard, Wallet), and close the shift with counted
/// cash & variance calculation.
/// </summary>
[Authorize]
[Route("api/admin/cash-shifts")]
public class AdminCashShiftsController : ApiControllerBase
{
    private readonly IApplicationDbContext _dbContext;

    public AdminCashShiftsController(IApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    [HttpGet]
    [RequireAnyPermission(AdminPermissions.Pos.View, AdminPermissions.Accounting.View)]
    public async Task<ActionResult<CashShiftBoardDto>> GetBoard(CancellationToken cancellationToken = default)
    {
        var openShift = await _dbContext.CashShifts
            .AsNoTracking()
            .Where(s => !s.IsClosed)
            .OrderByDescending(s => s.OpenedAt)
            .FirstOrDefaultAsync(cancellationToken);

        CashShiftLiveSummaryDto? liveSummary = null;
        if (openShift is not null)
        {
            var totals = await ComputeShiftSalesAsync(openShift.OpenedAt, DateTimeOffset.UtcNow, cancellationToken);
            var expectedCash = Math.Round(openShift.OpeningCashAmount + totals.CashTotal, 2, MidpointRounding.AwayFromZero);
            liveSummary = new CashShiftLiveSummaryDto(
                Shift: MapDto(openShift),
                CashSalesTotal: totals.CashTotal,
                CardSalesTotal: totals.CardTotal,
                CardToCardSalesTotal: totals.CardToCardTotal,
                WalletSalesTotal: totals.WalletTotal,
                TotalSalesAmount: totals.TotalSales,
                TotalOrderCount: totals.OrderCount,
                ExpectedCashAmount: expectedCash);
        }

        var recentClosed = await _dbContext.CashShifts
            .AsNoTracking()
            .Where(s => s.IsClosed)
            .OrderByDescending(s => s.ClosedAt)
            .Take(20)
            .ToListAsync(cancellationToken);

        return Ok(new CashShiftBoardDto(
            ActiveShift: liveSummary,
            RecentShifts: recentClosed.Select(MapDto).ToList()));
    }

    [HttpPost("open")]
    [RequireAnyPermission(AdminPermissions.Pos.Create, AdminPermissions.Pos.Pay, AdminPermissions.Accounting.Create)]
    public async Task<ActionResult<CashShiftDto>> OpenShift(
        [FromBody] OpenCashShiftRequest request,
        CancellationToken cancellationToken = default)
    {
        var existingOpen = await _dbContext.CashShifts
            .AnyAsync(s => !s.IsClosed, cancellationToken);
        if (existingOpen)
        {
            return BadRequest(new { message = "یک شیفت باز هم‌اکنون فعال است؛ ابتدا شیفت فعلی را ببندید." });
        }

        try
        {
            var nowUtc = DateTimeOffset.UtcNow;
            var tehranNow = nowUtc.ToOffset(TimeSpan.FromHours(3.5));
            var prefix = $"SHF-{tehranNow:yyyyMMdd}-";
            var countToday = await _dbContext.CashShifts
                .AsNoTracking()
                .CountAsync(s => s.ShiftCode.StartsWith(prefix), cancellationToken);
            var shiftCode = $"{prefix}{countToday + 1:D2}";

            var shift = new CashShift(
                shiftCode: shiftCode,
                openedByName: ResolveCurrentAdminName() ?? "صندوق‌دار",
                openingCashAmount: request.OpeningCashAmount,
                openedAt: nowUtc,
                notes: request.Notes);

            _dbContext.CashShifts.Add(shift);
            await _dbContext.SaveChangesAsync(cancellationToken);
            return Ok(MapDto(shift));
        }
        catch (DomainException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("{id:guid}/close")]
    [RequireAnyPermission(AdminPermissions.Pos.Pay, AdminPermissions.Accounting.Create)]
    public async Task<ActionResult<CashShiftDto>> CloseShift(
        Guid id,
        [FromBody] CloseCashShiftRequest request,
        CancellationToken cancellationToken = default)
    {
        var shift = await _dbContext.CashShifts
            .FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

        if (shift is null)
        {
            return NotFound(new { message = "شیفت موردنظر پیدا نشد." });
        }

        if (shift.IsClosed)
        {
            return BadRequest(new { message = "این شیفت قبلاً بسته شده است." });
        }

        try
        {
            var closedAt = DateTimeOffset.UtcNow;
            var totals = await ComputeShiftSalesAsync(shift.OpenedAt, closedAt, cancellationToken);

            shift.Close(
                countedCashAmount: request.CountedCashAmount,
                cashSalesTotal: totals.CashTotal,
                cardSalesTotal: totals.CardTotal,
                cardToCardSalesTotal: totals.CardToCardTotal,
                walletSalesTotal: totals.WalletTotal,
                totalSalesAmount: totals.TotalSales,
                totalOrderCount: totals.OrderCount,
                closedAt: closedAt,
                closedByName: ResolveCurrentAdminName(),
                notes: request.Notes);

            await _dbContext.SaveChangesAsync(cancellationToken);
            return Ok(MapDto(shift));
        }
        catch (DomainException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    private async Task<ShiftSalesTotals> ComputeShiftSalesAsync(
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc,
        CancellationToken cancellationToken)
    {
        var paidOrders = await _dbContext.Orders
            .AsNoTracking()
            .Include(o => o.Payments)
            .Where(o => o.Status == OrderStatus.Paid &&
                        o.OrderKind == OrderKind.Standard &&
                        !o.IsExcludedFromAccounting &&
                        (o.PaidAt ?? o.CreatedAt) >= fromUtc &&
                        (o.PaidAt ?? o.CreatedAt) <= toUtc)
            .ToListAsync(cancellationToken);

        decimal cash = 0m, card = 0m, cardToCard = 0m, wallet = 0m, totalSales = 0m;

        foreach (var order in paidOrders)
        {
            totalSales += order.TotalAmount;
            var paidLegs = order.Payments
                .Where(p => p.Status == OrderPaymentStatus.Paid && p.PaymentMethod.HasValue && p.Amount > 0m)
                .ToList();

            if (paidLegs.Count > 0)
            {
                foreach (var leg in paidLegs)
                {
                    switch (leg.PaymentMethod!.Value)
                    {
                        case PosPaymentMethod.Cash: cash += leg.Amount; break;
                        case PosPaymentMethod.CardToCard: cardToCard += leg.Amount; break;
                        case PosPaymentMethod.Wallet: wallet += leg.Amount; break;
                        default: card += leg.Amount; break;
                    }
                }
            }
            else
            {
                switch (order.PaymentMethod)
                {
                    case PosPaymentMethod.Cash: cash += order.TotalAmount; break;
                    case PosPaymentMethod.CardToCard: cardToCard += order.TotalAmount; break;
                    case PosPaymentMethod.Wallet: wallet += order.TotalAmount; break;
                    default: card += order.TotalAmount; break;
                }
            }
        }

        return new ShiftSalesTotals(cash, card, cardToCard, wallet, totalSales, paidOrders.Count);
    }

    private string? ResolveCurrentAdminName() =>
        User.FindFirstValue("display_name") ?? User.FindFirstValue(ClaimTypes.Name) ?? User.Identity?.Name;

    private static CashShiftDto MapDto(CashShift s) => new(
        Id: s.Id,
        ShiftCode: s.ShiftCode,
        OpenedByName: s.OpenedByName,
        ClosedByName: s.ClosedByName,
        OpenedAt: s.OpenedAt,
        ClosedAt: s.ClosedAt,
        OpeningCashAmount: s.OpeningCashAmount,
        ExpectedCashAmount: s.ExpectedCashAmount,
        CountedCashAmount: s.CountedCashAmount,
        CashVariance: s.CashVariance,
        CashSalesTotal: s.CashSalesTotal,
        CardSalesTotal: s.CardSalesTotal,
        CardToCardSalesTotal: s.CardToCardSalesTotal,
        WalletSalesTotal: s.WalletSalesTotal,
        TotalSalesAmount: s.TotalSalesAmount,
        TotalOrderCount: s.TotalOrderCount,
        Notes: s.Notes,
        IsClosed: s.IsClosed);

    private sealed record ShiftSalesTotals(
        decimal CashTotal,
        decimal CardTotal,
        decimal CardToCardTotal,
        decimal WalletTotal,
        decimal TotalSales,
        int OrderCount);
}

public record CashShiftBoardDto(
    CashShiftLiveSummaryDto? ActiveShift,
    IReadOnlyList<CashShiftDto> RecentShifts);

public record CashShiftLiveSummaryDto(
    CashShiftDto Shift,
    decimal CashSalesTotal,
    decimal CardSalesTotal,
    decimal CardToCardSalesTotal,
    decimal WalletSalesTotal,
    decimal TotalSalesAmount,
    int TotalOrderCount,
    decimal ExpectedCashAmount);

public record CashShiftDto(
    Guid Id,
    string ShiftCode,
    string OpenedByName,
    string? ClosedByName,
    DateTimeOffset OpenedAt,
    DateTimeOffset? ClosedAt,
    decimal OpeningCashAmount,
    decimal ExpectedCashAmount,
    decimal? CountedCashAmount,
    decimal? CashVariance,
    decimal CashSalesTotal,
    decimal CardSalesTotal,
    decimal CardToCardSalesTotal,
    decimal WalletSalesTotal,
    decimal TotalSalesAmount,
    int TotalOrderCount,
    string? Notes,
    bool IsClosed);

public record OpenCashShiftRequest(decimal OpeningCashAmount = 0m, string? Notes = null);

public record CloseCashShiftRequest(decimal CountedCashAmount, string? Notes = null);
