using Sugarista.Domain.Common;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Domain.Entities;

/// <summary>
/// Cash register shift / Z-Report record (گزارش بستن شیفت صندوق):
/// tracks opening cash float, system-calculated tenders (cash/card/card-to-card/wallet),
/// cashier-counted physical cash, and exact cash variance upon shift close.
/// </summary>
public class CashShift : BaseAuditableEntity
{
    private CashShift()
    {
    }

    public CashShift(
        string shiftCode,
        string openedByName,
        decimal openingCashAmount,
        DateTimeOffset openedAt,
        string? notes = null)
    {
        if (string.IsNullOrWhiteSpace(shiftCode))
        {
            throw new DomainException("کد شیفت الزامی است.");
        }

        if (openingCashAmount < 0m)
        {
            throw new DomainException("موجودی اولیه صندوق نمی‌تواند منفی باشد.");
        }

        ShiftCode = shiftCode.Trim();
        OpenedByName = string.IsNullOrWhiteSpace(openedByName) ? "صندوق‌دار" : openedByName.Trim();
        OpeningCashAmount = Math.Round(openingCashAmount, 2, MidpointRounding.AwayFromZero);
        OpenedAt = openedAt;
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        IsClosed = false;
    }

    public string ShiftCode { get; private set; } = string.Empty;

    public string OpenedByName { get; private set; } = string.Empty;

    public string? ClosedByName { get; private set; }

    public DateTimeOffset OpenedAt { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    public decimal OpeningCashAmount { get; private set; }

    public decimal ExpectedCashAmount { get; private set; }

    public decimal? CountedCashAmount { get; private set; }

    public decimal? CashVariance { get; private set; }

    public decimal CashSalesTotal { get; private set; }

    public decimal CardSalesTotal { get; private set; }

    public decimal CardToCardSalesTotal { get; private set; }

    public decimal WalletSalesTotal { get; private set; }

    public decimal TotalSalesAmount { get; private set; }

    public int TotalOrderCount { get; private set; }

    public string? Notes { get; private set; }

    public bool IsClosed { get; private set; }

    public void Close(
        decimal countedCashAmount,
        decimal cashSalesTotal,
        decimal cardSalesTotal,
        decimal cardToCardSalesTotal,
        decimal walletSalesTotal,
        decimal totalSalesAmount,
        int totalOrderCount,
        DateTimeOffset closedAt,
        string? closedByName = null,
        string? notes = null)
    {
        if (IsClosed)
        {
            throw new DomainException("این شیفت قبلاً بسته شده است.");
        }

        if (countedCashAmount < 0m)
        {
            throw new DomainException("مبلغ نقد شمارش‌شده نمی‌تواند منفی باشد.");
        }

        CashSalesTotal = Math.Round(Math.Max(0m, cashSalesTotal), 2, MidpointRounding.AwayFromZero);
        CardSalesTotal = Math.Round(Math.Max(0m, cardSalesTotal), 2, MidpointRounding.AwayFromZero);
        CardToCardSalesTotal = Math.Round(Math.Max(0m, cardToCardSalesTotal), 2, MidpointRounding.AwayFromZero);
        WalletSalesTotal = Math.Round(Math.Max(0m, walletSalesTotal), 2, MidpointRounding.AwayFromZero);
        TotalSalesAmount = Math.Round(Math.Max(0m, totalSalesAmount), 2, MidpointRounding.AwayFromZero);
        TotalOrderCount = Math.Max(0, totalOrderCount);

        ExpectedCashAmount = Math.Round(OpeningCashAmount + CashSalesTotal, 2, MidpointRounding.AwayFromZero);
        CountedCashAmount = Math.Round(countedCashAmount, 2, MidpointRounding.AwayFromZero);
        CashVariance = Math.Round(CountedCashAmount.Value - ExpectedCashAmount, 2, MidpointRounding.AwayFromZero);
        ClosedAt = closedAt;
        ClosedByName = string.IsNullOrWhiteSpace(closedByName) ? OpenedByName : closedByName.Trim();
        if (!string.IsNullOrWhiteSpace(notes))
        {
            Notes = notes.Trim();
        }

        IsClosed = true;
    }
}
