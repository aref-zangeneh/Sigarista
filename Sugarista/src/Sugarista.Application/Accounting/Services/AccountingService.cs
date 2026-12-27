using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Application.Accounting.Services;

public record ManualJournalLineInput(
    Guid AccountId,
    decimal Debit,
    decimal Credit,
    string? Description = null,
    Guid? PartnerId = null);

public record CloseAccountingPeriodResult(
    Guid JournalEntryId,
    string ReferenceNumber,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    decimal TotalRevenue,
    decimal TotalExpenses,
    decimal NetProfit);

public interface IAccountingService
{
    Task EnsureAccountsSeededAsync(CancellationToken cancellationToken = default);

    Task PostOrderPaymentAsync(Order order, CancellationToken cancellationToken = default);

    Task PostOrderAmendmentAsync(
        Order order,
        decimal differenceAmount,
        PosPaymentMethod? settlementMethod,
        decimal deltaCogs,
        string? reason = null,
        CancellationToken cancellationToken = default);

    Task UpdateOrderPaymentMethodAccountingAsync(Order order, CancellationToken cancellationToken = default);

    Task RemoveOrderJournalEntriesAsync(Guid orderId, CancellationToken cancellationToken = default);

    Task PostInventoryPurchaseAsync(InventoryPurchase purchase, CancellationToken cancellationToken = default);

    Task<Guid> PostPartnerCapitalAsync(
        PartnerCapitalTransaction transaction,
        CancellationToken cancellationToken = default);

    Task<Guid> PostManualExpenseAsync(
        DateOnly entryDate,
        decimal amount,
        string description,
        bool paidFromCash,
        CancellationToken cancellationToken = default);

    Task<Guid> PostProfitDistributionAsync(
        ProfitDistribution distribution,
        CancellationToken cancellationToken = default);

    Task<decimal> CalculateOrderCogsAsync(Order order, CancellationToken cancellationToken = default);

    Task PostAffiliateCommissionApprovedAsync(
        AffiliateCommission commission,
        string orderTrackingCode,
        string affiliateName,
        CancellationToken cancellationToken = default);

    Task ReverseAffiliateCommissionAsync(
        Guid commissionId,
        CancellationToken cancellationToken = default);

    Task PostAffiliatePayoutCompletedAsync(
        AffiliatePayout payout,
        string affiliateName,
        CancellationToken cancellationToken = default);

    Task<Guid?> PostInventoryWasteAsync(
        Guid sourceId,
        string itemName,
        decimal quantity,
        decimal unitCost,
        string? reason,
        DateOnly? entryDate = null,
        CancellationToken cancellationToken = default);

    Task<Guid?> PostWalletTopUpAsync(
        Guid sourceId,
        decimal amount,
        PosPaymentMethod paymentMethod,
        string description,
        CancellationToken cancellationToken = default) => Task.FromResult<Guid?>(null);

    /// <summary>
    /// Posts a non-cash wallet credit (promo gift / bulk cashback) or wallet debit/reversal
    /// so CustomerWalletLiability (2030) stays reconciled with CustomerWallets.Balance.
    /// Positive delta: DR ComplimentaryHospitalityExpense (5030) / CR CustomerWalletLiability (2030).
    /// Negative delta: DR CustomerWalletLiability (2030) / CR ComplimentaryHospitalityExpense (5030).
    /// </summary>
    Task<Guid?> PostWalletAdjustmentAsync(
        Guid sourceId,
        decimal signedDelta,
        string description,
        CancellationToken cancellationToken = default) => Task.FromResult<Guid?>(null);

    Task<Guid?> PostSubscriptionSaleAsync(
        Guid subscriptionId,
        decimal amount,
        PosPaymentMethod paymentMethod,
        string description,
        CancellationToken cancellationToken = default) => Task.FromResult<Guid?>(null);

    Task<Guid?> PostSubscriptionCancelRefundAsync(
        Guid subscriptionId,
        decimal refundAmount,
        string description,
        CancellationToken cancellationToken = default) => Task.FromResult<Guid?>(null);

    Task<Guid> PostManualJournalEntryAsync(
        DateOnly entryDate,
        string description,
        IReadOnlyCollection<ManualJournalLineInput> lines,
        CancellationToken cancellationToken = default);

    Task<Guid> ReverseJournalEntryAsync(
        Guid journalEntryId,
        DateOnly reversalDate,
        string? reason,
        CancellationToken cancellationToken = default);

    Task<CloseAccountingPeriodResult> CloseAccountingPeriodAsync(
        DateOnly periodStart,
        DateOnly periodEnd,
        string? description,
        CancellationToken cancellationToken = default);
}

internal sealed class AccountingService : IAccountingService
{
    private readonly IApplicationDbContext _dbContext;
    private readonly IDateTime _dateTime;

    public AccountingService(IApplicationDbContext dbContext, IDateTime dateTime)
    {
        _dbContext = dbContext;
        _dateTime = dateTime;
    }

    public async Task EnsureAccountsSeededAsync(CancellationToken cancellationToken = default)
    {
        var existingCodes = await _dbContext.Accounts
            .Select(account => account.Code)
            .ToListAsync(cancellationToken);

        foreach (var seed in AccountingAccountCodes.SeedAccounts)
        {
            if (existingCodes.Contains(seed.Code))
            {
                continue;
            }

            _dbContext.Accounts.Add(new Account(seed.Code, seed.Name, seed.NamePersian, seed.Type, isSystem: true));
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task PostOrderPaymentAsync(Order order, CancellationToken cancellationToken = default)
    {
        if (order.Status != OrderStatus.Paid || order.IsExcludedFromAccounting)
        {
            return;
        }

        if (await AlreadyPostedAsync(JournalSourceType.OrderPayment, order.Id, cancellationToken))
        {
            return;
        }

        await EnsureAccountsSeededAsync(cancellationToken);

        var entryDate = DateOnly.FromDateTime((order.PaidAt ?? _dateTime.UtcNow).DateTime);
        var cogs = await CalculateOrderCogsAsync(order, cancellationToken);

        if (order.IsNonRevenue)
        {
            if (cogs <= 0)
            {
                return;
            }

            var expenseCode = order.OrderKind == OrderKind.InternalUse
                ? AccountingAccountCodes.InternalConsumptionExpense
                : AccountingAccountCodes.ComplimentaryHospitalityExpense;
            var expenseAccount = await GetAccountAsync(expenseCode, cancellationToken);
            var inventoryAccountForNonRev = await GetAccountAsync(AccountingAccountCodes.Inventory, cancellationToken);
            var kindTitle = order.OrderKind == OrderKind.InternalUse
                ? "مصرف داخلی"
                : "مهمان / رایگان";
            var reasonSuffix = string.IsNullOrWhiteSpace(order.ComplimentaryReason)
                ? string.Empty
                : $" ({order.ComplimentaryReason})";

            var nonRevReference = await NextReferenceAsync(entryDate, cancellationToken);
            var nonRevEntry = new JournalEntry(
                nonRevReference,
                entryDate,
                JournalSourceType.OrderPayment,
                $"{kindTitle} — سفارش {order.TrackingCode}{reasonSuffix}",
                order.Id);

            nonRevEntry.AddLine(new JournalLine(nonRevEntry.Id, expenseAccount.Id, cogs, 0, kindTitle));
            nonRevEntry.AddLine(new JournalLine(nonRevEntry.Id, inventoryAccountForNonRev.Id, 0, cogs, "Inventory reduction"));
            nonRevEntry.ValidateBalanced();
            await AddAndSaveJournalEntryAsync(nonRevEntry, entryDate, cancellationToken);

            return;
        }

        var walletPurchaseTotal = await _dbContext.WalletTransactions
            .AsNoTracking()
            .Where(t => t.OrderId == order.Id && t.Type == WalletTransactionType.Purchase)
            .Select(t => (decimal?)(-t.Amount))
            .SumAsync(cancellationToken) ?? 0m;
        walletPurchaseTotal = Math.Round(Math.Max(0m, walletPurchaseTotal), 2, MidpointRounding.AwayFromZero);

        if (order.TotalAmount <= 0 && walletPurchaseTotal <= 0 && cogs <= 0)
        {
            return;
        }

        var cashAccount = await GetAccountAsync(AccountingAccountCodes.Cash, cancellationToken);
        var cardAccount = await GetAccountAsync(AccountingAccountCodes.CardReceivable, cancellationToken);
        var walletLiabilityAccount = await GetAccountAsync(AccountingAccountCodes.CustomerWalletLiability, cancellationToken);
        var revenueAccount = await GetAccountAsync(AccountingAccountCodes.SalesRevenue, cancellationToken);
        var cogsAccount = await GetAccountAsync(AccountingAccountCodes.CostOfGoodsSold, cancellationToken);
        var inventoryAccount = await GetAccountAsync(AccountingAccountCodes.Inventory, cancellationToken);

        var reference = await NextReferenceAsync(entryDate, cancellationToken);
        var discountMemo = order.ManualDiscountAmount > 0m
            ? $" (تخفیف دلخواه: {order.ManualDiscountAmount:N0})"
            : order.DiscountTotal > 0m
                ? $" (تخفیف: {order.DiscountTotal:N0})"
                : string.Empty;
        var entry = new JournalEntry(
            reference,
            entryDate,
            JournalSourceType.OrderPayment,
            $"Payment for order {order.TrackingCode}{discountMemo}",
            order.Id);

        var paidLegs = order.Payments
            .Where(p => p.Status == OrderPaymentStatus.Paid && p.PaymentMethod != null && p.Amount > 0m)
            .ToList();

        if (paidLegs.Count == 0)
        {
            paidLegs = await _dbContext.OrderPayments
                .AsNoTracking()
                .Where(p => p.OrderId == order.Id && p.Status == OrderPaymentStatus.Paid && p.PaymentMethod != null && p.Amount > 0m)
                .ToListAsync(cancellationToken);
        }

        var hasWalletPaymentLeg = paidLegs.Any(p => p.PaymentMethod == PosPaymentMethod.Wallet)
            || order.PaymentMethod == PosPaymentMethod.Wallet;
        var onlineWalletOffset = !hasWalletPaymentLeg ? walletPurchaseTotal : 0m;
        var totalRecognizedRevenue = Math.Round(
            Math.Max(0m, order.TotalAmount) + onlineWalletOffset,
            2,
            MidpointRounding.AwayFromZero);

        if (totalRecognizedRevenue > 0)
        {
            if (order.TotalAmount > 0)
            {
                var legsSum = Math.Round(paidLegs.Sum(p => p.Amount), 2, MidpointRounding.AwayFromZero);
                if (paidLegs.Count > 0 && legsSum == Math.Round(order.TotalAmount, 2, MidpointRounding.AwayFromZero))
                {
                    foreach (var group in paidLegs.GroupBy(p => p.PaymentMethod!.Value))
                    {
                        var groupAmount = Math.Round(group.Sum(p => p.Amount), 2, MidpointRounding.AwayFromZero);
                        if (groupAmount <= 0m)
                        {
                            continue;
                        }

                        var targetAccount = group.Key switch
                        {
                            PosPaymentMethod.Cash => cashAccount,
                            PosPaymentMethod.Wallet => walletLiabilityAccount,
                            _ => cardAccount
                        };
                        var lineMemo = group.Key switch
                        {
                            PosPaymentMethod.Cash => "دریافت نقدی صندوق",
                            PosPaymentMethod.Card => "دریافت کارت‌خوان (POS)",
                            PosPaymentMethod.CardToCard => "دریافت کارت به کارت",
                            PosPaymentMethod.Wallet => "پرداخت از کیف پول مشتری",
                            _ => "Receipt of payment"
                        };
                        entry.AddLine(new JournalLine(entry.Id, targetAccount.Id, groupAmount, 0, lineMemo));
                    }
                }
                else
                {
                    var targetAccount = order.PaymentMethod switch
                    {
                        PosPaymentMethod.Cash => cashAccount,
                        PosPaymentMethod.Wallet => walletLiabilityAccount,
                        _ => cardAccount
                    };
                    var lineMemo = order.PaymentMethod switch
                    {
                        PosPaymentMethod.Cash => "دریافت نقدی صندوق",
                        PosPaymentMethod.Card => "دریافت کارت‌خوان (POS)",
                        PosPaymentMethod.CardToCard => "دریافت کارت به کارت",
                        PosPaymentMethod.Wallet => "پرداخت از کیف پول مشتری",
                        _ => "Receipt of payment"
                    };
                    entry.AddLine(new JournalLine(entry.Id, targetAccount.Id, order.TotalAmount, 0, lineMemo));
                }
            }

            if (onlineWalletOffset > 0)
            {
                entry.AddLine(new JournalLine(
                    entry.Id,
                    walletLiabilityAccount.Id,
                    onlineWalletOffset,
                    0,
                    "پرداخت آنلاین از کیف پول مشتری"));
            }

            entry.AddLine(new JournalLine(entry.Id, revenueAccount.Id, 0, totalRecognizedRevenue, "Sales revenue"));
        }

        if (cogs > 0)
        {
            entry.AddLine(new JournalLine(entry.Id, cogsAccount.Id, cogs, 0, "Cost of goods sold"));
            entry.AddLine(new JournalLine(entry.Id, inventoryAccount.Id, 0, cogs, "Inventory reduction"));
        }

        entry.ValidateBalanced();
        await AddAndSaveJournalEntryAsync(entry, entryDate, cancellationToken);
    }

    /// <summary>
    /// Posts a balanced incremental adjustment journal entry when a paid POS order is amended
    /// (collect extra payment from customer, refund difference to customer, and/or adjust COGS).
    /// Historical journal entries remain immutable.
    /// </summary>
    public async Task PostOrderAmendmentAsync(
        Order order,
        decimal differenceAmount,
        PosPaymentMethod? settlementMethod,
        decimal deltaCogs,
        string? reason = null,
        CancellationToken cancellationToken = default)
    {
        if (order.IsExcludedFromAccounting || order.IsNonRevenue)
        {
            return;
        }

        var roundedDiff = Math.Round(differenceAmount, 2, MidpointRounding.AwayFromZero);
        var roundedCogs = Math.Round(deltaCogs, 2, MidpointRounding.AwayFromZero);
        if (roundedDiff == 0m && roundedCogs == 0m)
        {
            return;
        }

        await EnsureAccountsSeededAsync(cancellationToken);

        var cashAccount = await GetAccountAsync(AccountingAccountCodes.Cash, cancellationToken);
        var cardAccount = await GetAccountAsync(AccountingAccountCodes.CardReceivable, cancellationToken);
        var walletLiabilityAccount = await GetAccountAsync(AccountingAccountCodes.CustomerWalletLiability, cancellationToken);
        var revenueAccount = await GetAccountAsync(AccountingAccountCodes.SalesRevenue, cancellationToken);
        var cogsAccount = await GetAccountAsync(AccountingAccountCodes.CostOfGoodsSold, cancellationToken);
        var inventoryAccount = await GetAccountAsync(AccountingAccountCodes.Inventory, cancellationToken);

        var entryDate = DateOnly.FromDateTime(_dateTime.UtcNow.UtcDateTime);
        var reference = await NextReferenceAsync(entryDate, cancellationToken);
        var directionLabel = roundedDiff > 0m
            ? "دریافت مابه‌التفاوت اصلاح سفارش"
            : roundedDiff < 0m
                ? "استرداد مابه‌التفاوت اصلاح سفارش"
                : "تعدیل بهای تمام‌شده اصلاح سفارش";
        var description = string.IsNullOrWhiteSpace(reason)
            ? $"{directionLabel} #{order.TrackingCode}"
            : $"{directionLabel} #{order.TrackingCode} ({reason.Trim()})";

        var entry = new JournalEntry(
            reference,
            entryDate,
            JournalSourceType.OrderPayment,
            description,
            order.Id);

        if (roundedDiff != 0m)
        {
            var effectiveMethod = settlementMethod ?? order.PaymentMethod ?? PosPaymentMethod.Cash;
            var settlementAccount = effectiveMethod switch
            {
                PosPaymentMethod.Cash => cashAccount,
                PosPaymentMethod.Wallet => walletLiabilityAccount,
                _ => cardAccount,
            };
            var methodLabel = effectiveMethod switch
            {
                PosPaymentMethod.Cash => "نقدی صندوق",
                PosPaymentMethod.Card => "کارت‌خوان (POS)",
                PosPaymentMethod.CardToCard => "کارت به کارت",
                PosPaymentMethod.Wallet => "کیف پول مشتری",
                _ => "حساب بانکی",
            };

            if (roundedDiff > 0m)
            {
                entry.AddLine(new JournalLine(entry.Id, settlementAccount.Id, roundedDiff, 0m, $"دریافت مابه‌التفاوت ({methodLabel})"));
                entry.AddLine(new JournalLine(entry.Id, revenueAccount.Id, 0m, roundedDiff, "افزایش درآمد فروش (اصلاح سفارش)"));
            }
            else
            {
                var refund = Math.Abs(roundedDiff);
                entry.AddLine(new JournalLine(entry.Id, revenueAccount.Id, refund, 0m, "کاهش درآمد فروش (استرداد اصلاح سفارش)"));
                entry.AddLine(new JournalLine(entry.Id, settlementAccount.Id, 0m, refund, $"استرداد مابه‌التفاوت ({methodLabel})"));
            }
        }

        if (roundedCogs > 0m)
        {
            entry.AddLine(new JournalLine(entry.Id, cogsAccount.Id, roundedCogs, 0m, "افزایش بهای تمام‌شده (اصلاح سفارش)"));
            entry.AddLine(new JournalLine(entry.Id, inventoryAccount.Id, 0m, roundedCogs, "کاهش موجودی انبار (اصلاح سفارش)"));
        }
        else if (roundedCogs < 0m)
        {
            var restored = Math.Abs(roundedCogs);
            entry.AddLine(new JournalLine(entry.Id, inventoryAccount.Id, restored, 0m, "بازگشت موجودی انبار (اصلاح سفارش)"));
            entry.AddLine(new JournalLine(entry.Id, cogsAccount.Id, 0m, restored, "کاهش بهای تمام‌شده (اصلاح سفارش)"));
        }

        entry.ValidateBalanced();
        await AddAndSaveJournalEntryAsync(entry, entryDate, cancellationToken);
    }

    /// <summary>
    /// Surgically reclassifies ONLY the Cash/Bank debit lines of an existing OrderPayment journal entry
    /// when an order's payment method changes (e.g., Card -> CardToCard or Card -> Cash).
    /// Historical COGS, Inventory, Revenue, Wallet lines, and EntryDate remain 100% untouched.
    /// </summary>
    public async Task UpdateOrderPaymentMethodAccountingAsync(Order order, CancellationToken cancellationToken = default)
    {
        if (order.IsExcludedFromAccounting || order.IsNonRevenue || order.TotalAmount <= 0m)
        {
            return;
        }

        var entry = await _dbContext.JournalEntries
            .Include(e => e.Lines)
            .FirstOrDefaultAsync(
                e => e.SourceType == JournalSourceType.OrderPayment && e.SourceId == order.Id,
                cancellationToken);

        if (entry is null)
        {
            return;
        }

        await EnsureAccountsSeededAsync(cancellationToken);

        var cashAccount = await GetAccountAsync(AccountingAccountCodes.Cash, cancellationToken);
        var cardAccount = await GetAccountAsync(AccountingAccountCodes.CardReceivable, cancellationToken);

        // Identify only the existing Cash / CardBank debit lines to replace.
        var existingPaymentDebitLines = entry.Lines
            .Where(l => l.Debit > 0m && l.Credit == 0m && (l.AccountId == cashAccount.Id || l.AccountId == cardAccount.Id))
            .ToList();

        if (existingPaymentDebitLines.Count == 0)
        {
            return;
        }

        var expectedDebitTotal = Math.Round(existingPaymentDebitLines.Sum(l => l.Debit), 2, MidpointRounding.AwayFromZero);

        foreach (var oldLine in existingPaymentDebitLines)
        {
            entry.Lines.Remove(oldLine);
            _dbContext.JournalLines.Remove(oldLine);
        }

        var paidLegs = order.Payments
            .Where(p => p.Status == OrderPaymentStatus.Paid && p.PaymentMethod != null && p.Amount > 0m)
            .ToList();

        var legsSum = Math.Round(paidLegs.Sum(p => p.Amount), 2, MidpointRounding.AwayFromZero);
        if (paidLegs.Count > 0 && legsSum == expectedDebitTotal)
        {
            foreach (var group in paidLegs.GroupBy(p => p.PaymentMethod!.Value))
            {
                var groupAmount = Math.Round(group.Sum(p => p.Amount), 2, MidpointRounding.AwayFromZero);
                if (groupAmount <= 0m)
                {
                    continue;
                }

                var targetAccount = group.Key == PosPaymentMethod.Cash ? cashAccount : cardAccount;
                var lineMemo = group.Key switch
                {
                    PosPaymentMethod.Cash => "دریافت نقدی صندوق (اصلاح روش پرداخت)",
                    PosPaymentMethod.Card => "دریافت کارت‌خوان (POS) (اصلاح روش پرداخت)",
                    PosPaymentMethod.CardToCard => "دریافت کارت به کارت (اصلاح روش پرداخت)",
                    PosPaymentMethod.OnlineGateway => "دریافت درگاه اینترنتی (اصلاح روش پرداخت)",
                    _ => "Receipt of payment"
                };

                var newLine = new JournalLine(entry.Id, targetAccount.Id, groupAmount, 0m, lineMemo);
                entry.AddLine(newLine);
                _dbContext.JournalLines.Add(newLine);
            }
        }
        else
        {
            var targetAccount = order.PaymentMethod == PosPaymentMethod.Cash ? cashAccount : cardAccount;
            var lineMemo = order.PaymentMethod switch
            {
                PosPaymentMethod.Cash => "دریافت نقدی صندوق (اصلاح روش پرداخت)",
                PosPaymentMethod.Card => "دریافت کارت‌خوان (POS) (اصلاح روش پرداخت)",
                PosPaymentMethod.CardToCard => "دریافت کارت به کارت (اصلاح روش پرداخت)",
                PosPaymentMethod.OnlineGateway => "دریافت درگاه اینترنتی (اصلاح روش پرداخت)",
                _ => "Receipt of payment"
            };

            var newLine = new JournalLine(entry.Id, targetAccount.Id, expectedDebitTotal, 0m, lineMemo);
            entry.AddLine(newLine);
            _dbContext.JournalLines.Add(newLine);
        }

        entry.ValidateBalanced();
    }

    public async Task RemoveOrderJournalEntriesAsync(Guid orderId, CancellationToken cancellationToken = default)
    {
        var entries = await _dbContext.JournalEntries
            .Include(entry => entry.Lines)
            .Where(entry => entry.SourceType == JournalSourceType.OrderPayment && entry.SourceId == orderId)
            .ToListAsync(cancellationToken);

        if (entries.Count == 0)
        {
            return;
        }

        foreach (var entry in entries)
        {
            if (entry.Lines.Count > 0)
            {
                _dbContext.JournalLines.RemoveRange(entry.Lines);
            }
        }

        _dbContext.JournalEntries.RemoveRange(entries);
    }

    public async Task PostInventoryPurchaseAsync(InventoryPurchase purchase, CancellationToken cancellationToken = default)
    {
        if (await AlreadyPostedAsync(JournalSourceType.InventoryPurchase, purchase.Id, cancellationToken))
        {
            return;
        }

        await EnsureAccountsSeededAsync(cancellationToken);

        var inventoryAccount = await GetAccountAsync(AccountingAccountCodes.Inventory, cancellationToken);
        var vatAccount = await GetAccountAsync(AccountingAccountCodes.InputVat, cancellationToken);
        var payableAccount = await GetAccountAsync(AccountingAccountCodes.AccountsPayable, cancellationToken);

        var inventoryAmount = purchase.TotalCost - purchase.TaxAmount;
        var entryDate = DateOnly.FromDateTime(purchase.ReceivedAt.DateTime);
        var reference = await NextReferenceAsync(entryDate, cancellationToken);
        var entry = new JournalEntry(
            reference,
            entryDate,
            JournalSourceType.InventoryPurchase,
            $"Inventory purchase #{purchase.Id.ToString()[..8]}",
            purchase.Id);

        if (inventoryAmount > 0)
        {
            entry.AddLine(new JournalLine(entry.Id, inventoryAccount.Id, inventoryAmount, 0, "Inventory asset"));
        }

        if (purchase.TaxAmount > 0)
        {
            entry.AddLine(new JournalLine(entry.Id, vatAccount.Id, purchase.TaxAmount, 0, "Input VAT"));
        }

        var creditAmount = inventoryAmount + purchase.TaxAmount;
        if (creditAmount <= 0)
        {
            return;
        }

        entry.AddLine(new JournalLine(entry.Id, payableAccount.Id, 0, creditAmount, "Accounts payable"));

        entry.ValidateBalanced();
        await AddAndSaveJournalEntryAsync(entry, entryDate, cancellationToken);
    }

    public async Task<Guid> PostPartnerCapitalAsync(
        PartnerCapitalTransaction transaction,
        CancellationToken cancellationToken = default)
    {
        await EnsureAccountsSeededAsync(cancellationToken);

        var cashAccount = await GetAccountAsync(AccountingAccountCodes.Cash, cancellationToken);
        var capitalAccount = await GetAccountAsync(AccountingAccountCodes.PartnerCapital, cancellationToken);
        var drawingsAccount = await GetAccountAsync(AccountingAccountCodes.PartnerDrawings, cancellationToken);

        var sourceType = transaction.Type == PartnerCapitalTransactionType.Contribution
            ? JournalSourceType.PartnerCapital
            : JournalSourceType.PartnerWithdrawal;

        var reference = await NextReferenceAsync(transaction.TransactionDate, cancellationToken);
        var entry = new JournalEntry(
            reference,
            transaction.TransactionDate,
            sourceType,
            transaction.Description ?? $"Partner {transaction.Type}",
            transaction.Id);

        if (transaction.Type == PartnerCapitalTransactionType.Contribution)
        {
            entry.AddLine(new JournalLine(entry.Id, cashAccount.Id, transaction.Amount, 0, "Capital contribution", transaction.PartnerId));
            entry.AddLine(new JournalLine(entry.Id, capitalAccount.Id, 0, transaction.Amount, "Partner capital", transaction.PartnerId));
        }
        else
        {
            entry.AddLine(new JournalLine(entry.Id, drawingsAccount.Id, transaction.Amount, 0, "Partner withdrawal", transaction.PartnerId));
            entry.AddLine(new JournalLine(entry.Id, cashAccount.Id, 0, transaction.Amount, "Cash paid out", transaction.PartnerId));
        }

        entry.ValidateBalanced();
        await AddAndSaveJournalEntryAsync(entry, transaction.TransactionDate, cancellationToken);
        return entry.Id;
    }

    public async Task<Guid> PostManualExpenseAsync(
        DateOnly entryDate,
        decimal amount,
        string description,
        bool paidFromCash,
        CancellationToken cancellationToken = default)
    {
        await EnsureAccountsSeededAsync(cancellationToken);
        await EnsurePeriodOpenAsync(entryDate, cancellationToken);

        var expenseAccount = await GetAccountAsync(AccountingAccountCodes.OperatingExpense, cancellationToken);
        var cashAccount = await GetAccountAsync(AccountingAccountCodes.Cash, cancellationToken);
        var payableAccount = await GetAccountAsync(AccountingAccountCodes.AccountsPayable, cancellationToken);
        var creditAccount = paidFromCash ? cashAccount : payableAccount;

        var reference = await NextReferenceAsync(entryDate, cancellationToken);
        var entry = new JournalEntry(reference, entryDate, JournalSourceType.OperatingExpense, description);

        entry.AddLine(new JournalLine(entry.Id, expenseAccount.Id, amount, 0, description));
        entry.AddLine(new JournalLine(entry.Id, creditAccount.Id, 0, amount, description));

        entry.ValidateBalanced();
        await AddAndSaveJournalEntryAsync(entry, entryDate, cancellationToken);
        return entry.Id;
    }

    public async Task EnsurePeriodOpenAsync(DateOnly entryDate, CancellationToken cancellationToken = default)
    {
        var closingEntries = await _dbContext.JournalEntries
            .AsNoTracking()
            .Where(e => e.IsPosted && e.SourceType == JournalSourceType.PeriodClosing && e.EntryDate >= entryDate)
            .Select(e => new { e.Id, e.EntryDate })
            .ToListAsync(cancellationToken);

        if (closingEntries.Count == 0)
        {
            return;
        }

        var closingIds = closingEntries.Select(e => e.Id).ToList();
        var reversedClosingIds = await _dbContext.JournalEntries
            .AsNoTracking()
            .Where(e => e.IsPosted && e.SourceType == JournalSourceType.Reversal && e.SourceId != null && closingIds.Contains(e.SourceId.Value))
            .Select(e => e.SourceId!.Value)
            .ToListAsync(cancellationToken);

        var activeLock = closingEntries
            .Where(e => !reversedClosingIds.Contains(e.Id))
            .OrderByDescending(e => e.EntryDate)
            .FirstOrDefault();

        if (activeLock is not null)
        {
            throw new DomainException(
                $"دوره مالی تا تاریخ {activeLock.EntryDate:yyyy-MM-dd} بسته شده است و امکان ثبت سند در تاریخ {entryDate:yyyy-MM-dd} وجود ندارد.");
        }
    }

    public async Task<Guid> PostManualJournalEntryAsync(
        DateOnly entryDate,
        string description,
        IReadOnlyCollection<ManualJournalLineInput> lines,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            throw new DomainException("شرح سند حسابداری الزامی است.");
        }

        if (lines is null || lines.Count < 2)
        {
            throw new DomainException("سند حسابداری باید حداقل شامل دو ردیف (بدهکار و بستانکار) باشد.");
        }

        await EnsureAccountsSeededAsync(cancellationToken);
        await EnsurePeriodOpenAsync(entryDate, cancellationToken);

        var accountIds = lines.Select(l => l.AccountId).Distinct().ToList();
        var validAccounts = await _dbContext.Accounts
            .AsNoTracking()
            .Where(a => accountIds.Contains(a.Id) && a.IsActive)
            .Select(a => a.Id)
            .ToListAsync(cancellationToken);

        if (validAccounts.Count != accountIds.Count)
        {
            throw new DomainException("یک یا چند حساب انتخاب‌شده معتبر یا فعال نیست.");
        }

        var reference = await NextReferenceAsync(entryDate, cancellationToken);
        var entry = new JournalEntry(reference, entryDate, JournalSourceType.Manual, description.Trim());

        foreach (var line in lines)
        {
            var debit = Math.Round(line.Debit, 2, MidpointRounding.AwayFromZero);
            var credit = Math.Round(line.Credit, 2, MidpointRounding.AwayFromZero);
            entry.AddLine(new JournalLine(
                entry.Id,
                line.AccountId,
                debit,
                credit,
                string.IsNullOrWhiteSpace(line.Description) ? description.Trim() : line.Description.Trim(),
                line.PartnerId));
        }

        entry.ValidateBalanced();
        await AddAndSaveJournalEntryAsync(entry, entryDate, cancellationToken);
        return entry.Id;
    }

    public async Task<Guid> ReverseJournalEntryAsync(
        Guid journalEntryId,
        DateOnly reversalDate,
        string? reason,
        CancellationToken cancellationToken = default)
    {
        await EnsureAccountsSeededAsync(cancellationToken);

        var original = await _dbContext.JournalEntries
            .Include(e => e.Lines)
            .FirstOrDefaultAsync(e => e.Id == journalEntryId, cancellationToken)
            ?? throw new KeyNotFoundException("سند حسابداری موردنظر یافت نشد.");

        if (original.SourceType == JournalSourceType.Reversal)
        {
            throw new DomainException("امکان معکوس کردن یک سند معکوس وجود ندارد.");
        }

        var alreadyReversed = await _dbContext.JournalEntries
            .AsNoTracking()
            .AnyAsync(e => e.SourceType == JournalSourceType.Reversal && e.SourceId == original.Id, cancellationToken);

        if (alreadyReversed)
        {
            throw new DomainException($"سند {original.ReferenceNumber} قبلاً معکوس شده است.");
        }

        // Only enforce open-period check on non-closing entries (reversing a PeriodClosing entry is how you reopen a month).
        if (original.SourceType != JournalSourceType.PeriodClosing)
        {
            await EnsurePeriodOpenAsync(reversalDate, cancellationToken);
        }

        var memo = string.IsNullOrWhiteSpace(reason)
            ? $"سند معکوس / اصلاحی برای سند {original.ReferenceNumber}"
            : $"سند معکوس برای {original.ReferenceNumber} — {reason.Trim()}";

        var reference = await NextReferenceAsync(reversalDate, cancellationToken);
        var reversal = new JournalEntry(reference, reversalDate, JournalSourceType.Reversal, memo, original.Id);

        foreach (var line in original.Lines)
        {
            reversal.AddLine(new JournalLine(
                reversal.Id,
                line.AccountId,
                debit: line.Credit,
                credit: line.Debit,
                description: string.IsNullOrWhiteSpace(line.Description)
                    ? $"معکوس {original.ReferenceNumber}"
                    : $"معکوس: {line.Description}",
                partnerId: line.PartnerId));
        }

        reversal.ValidateBalanced();
        await AddAndSaveJournalEntryAsync(reversal, reversalDate, cancellationToken);
        return reversal.Id;
    }

    public async Task<CloseAccountingPeriodResult> CloseAccountingPeriodAsync(
        DateOnly periodStart,
        DateOnly periodEnd,
        string? description,
        CancellationToken cancellationToken = default)
    {
        if (periodEnd < periodStart)
        {
            throw new DomainException("تاریخ پایان دوره نمی‌تواند قبل از تاریخ شروع باشد.");
        }

        await EnsureAccountsSeededAsync(cancellationToken);

        // Prevent closing a period that is already actively closed.
        var existingClosings = await _dbContext.JournalEntries
            .AsNoTracking()
            .Where(e => e.IsPosted && e.SourceType == JournalSourceType.PeriodClosing && e.EntryDate == periodEnd)
            .Select(e => e.Id)
            .ToListAsync(cancellationToken);

        if (existingClosings.Count > 0)
        {
            var reversedIds = await _dbContext.JournalEntries
                .AsNoTracking()
                .Where(e => e.IsPosted && e.SourceType == JournalSourceType.Reversal && e.SourceId != null && existingClosings.Contains(e.SourceId.Value))
                .Select(e => e.SourceId!.Value)
                .ToListAsync(cancellationToken);

            if (existingClosings.Any(id => !reversedIds.Contains(id)))
            {
                throw new DomainException($"دوره منتهی به تاریخ {periodEnd:yyyy-MM-dd} قبلاً بسته شده است.");
            }
        }

        var revenueAccounts = await _dbContext.Accounts
            .AsNoTracking()
            .Where(a => a.IsActive && a.Type == AccountType.Revenue)
            .ToListAsync(cancellationToken);

        var expenseAccounts = await _dbContext.Accounts
            .AsNoTracking()
            .Where(a => a.IsActive && a.Type == AccountType.Expense)
            .ToListAsync(cancellationToken);

        var plAccountIds = revenueAccounts.Select(a => a.Id)
            .Concat(expenseAccounts.Select(a => a.Id))
            .ToList();

        var lines = await _dbContext.JournalLines
            .AsNoTracking()
            .Where(l =>
                l.JournalEntry.IsPosted &&
                l.JournalEntry.EntryDate >= periodStart &&
                l.JournalEntry.EntryDate <= periodEnd &&
                plAccountIds.Contains(l.AccountId))
            .GroupBy(l => l.AccountId)
            .Select(g => new
            {
                AccountId = g.Key,
                TotalDebit = g.Sum(l => l.Debit),
                TotalCredit = g.Sum(l => l.Credit),
            })
            .ToListAsync(cancellationToken);

        var totalsByAccount = lines.ToDictionary(x => x.AccountId);
        var retainedAccount = await GetAccountAsync(AccountingAccountCodes.RetainedEarnings, cancellationToken);

        var reference = await NextReferenceAsync(periodEnd, cancellationToken);
        var entryMemo = string.IsNullOrWhiteSpace(description)
            ? $"سند اختتامیه بستن حساب دوره {periodStart:yyyy-MM-dd} تا {periodEnd:yyyy-MM-dd}"
            : description.Trim();

        var entry = new JournalEntry(reference, periodEnd, JournalSourceType.PeriodClosing, entryMemo);

        decimal totalRevenue = 0m;
        decimal totalExpenses = 0m;

        // Close Revenue accounts: normally Credit > Debit -> Debit the Revenue account to zero it out.
        foreach (var account in revenueAccounts)
        {
            if (!totalsByAccount.TryGetValue(account.Id, out var total)) continue;
            var balance = Math.Round(total.TotalCredit - total.TotalDebit, 2, MidpointRounding.AwayFromZero);
            if (balance == 0m) continue;
            totalRevenue += balance;
            if (balance > 0m)
            {
                entry.AddLine(new JournalLine(entry.Id, account.Id, balance, 0m, $"بستن حساب {account.NamePersian}"));
            }
            else
            {
                entry.AddLine(new JournalLine(entry.Id, account.Id, 0m, Math.Abs(balance), $"بستن حساب {account.NamePersian}"));
            }
        }

        // Close Expense accounts: normally Debit > Credit -> Credit the Expense account to zero it out.
        foreach (var account in expenseAccounts)
        {
            if (!totalsByAccount.TryGetValue(account.Id, out var total)) continue;
            var balance = Math.Round(total.TotalDebit - total.TotalCredit, 2, MidpointRounding.AwayFromZero);
            if (balance == 0m) continue;
            totalExpenses += balance;
            if (balance > 0m)
            {
                entry.AddLine(new JournalLine(entry.Id, account.Id, 0m, balance, $"بستن حساب {account.NamePersian}"));
            }
            else
            {
                entry.AddLine(new JournalLine(entry.Id, account.Id, Math.Abs(balance), 0m, $"بستن حساب {account.NamePersian}"));
            }
        }

        var netProfit = Math.Round(totalRevenue - totalExpenses, 2, MidpointRounding.AwayFromZero);
        if (entry.Lines.Count == 0)
        {
            throw new DomainException("در این بازه زمانی هیچ گردش درآمد یا هزینه‌ای برای بستن حساب وجود ندارد.");
        }

        if (netProfit > 0m)
        {
            entry.AddLine(new JournalLine(entry.Id, retainedAccount.Id, 0m, netProfit, "انتقال سود خالص دوره به سود انباشته"));
        }
        else if (netProfit < 0m)
        {
            entry.AddLine(new JournalLine(entry.Id, retainedAccount.Id, Math.Abs(netProfit), 0m, "انتقال زیان خالص دوره به سود انباشته"));
        }

        entry.ValidateBalanced();
        await AddAndSaveJournalEntryAsync(entry, periodEnd, cancellationToken);

        return new CloseAccountingPeriodResult(
            entry.Id,
            entry.ReferenceNumber,
            periodStart,
            periodEnd,
            totalRevenue,
            totalExpenses,
            netProfit);
    }

    public async Task<Guid> PostProfitDistributionAsync(
        ProfitDistribution distribution,
        CancellationToken cancellationToken = default)
    {
        await EnsureAccountsSeededAsync(cancellationToken);

        var retainedAccount = await GetAccountAsync(AccountingAccountCodes.RetainedEarnings, cancellationToken);
        var capitalAccount = await GetAccountAsync(AccountingAccountCodes.PartnerCapital, cancellationToken);

        var reference = await NextReferenceAsync(distribution.PeriodEnd, cancellationToken);
        var entry = new JournalEntry(
            reference,
            distribution.PeriodEnd,
            JournalSourceType.ProfitDistribution,
            $"Profit distribution {distribution.PeriodStart:yyyy-MM-dd} to {distribution.PeriodEnd:yyyy-MM-dd}",
            distribution.Id);

        if (distribution.TotalNetProfit >= 0)
        {
            entry.AddLine(new JournalLine(entry.Id, retainedAccount.Id, distribution.TotalNetProfit, 0, "Allocate net profit"));
            foreach (var line in distribution.Lines)
            {
                entry.AddLine(new JournalLine(
                    entry.Id,
                    capitalAccount.Id,
                    0,
                    line.AllocatedAmount,
                    "Profit share for partner",
                    line.PartnerId));
            }
        }
        else
        {
            var lossAmount = Math.Abs(distribution.TotalNetProfit);
            entry.AddLine(new JournalLine(entry.Id, retainedAccount.Id, 0, lossAmount, "Absorb net loss"));
            foreach (var line in distribution.Lines)
            {
                entry.AddLine(new JournalLine(
                    entry.Id,
                    capitalAccount.Id,
                    Math.Abs(line.AllocatedAmount),
                    0,
                    "Loss share for partner",
                    line.PartnerId));
            }
        }

        entry.ValidateBalanced();
        await AddAndSaveJournalEntryAsync(entry, distribution.PeriodEnd, cancellationToken);
        return entry.Id;
    }

    public async Task<decimal> CalculateOrderCogsAsync(Order order, CancellationToken cancellationToken = default)
    {
        var menuItemIds = order.Lines.Select(line => line.MenuItemId).Distinct().ToList();
        if (menuItemIds.Count == 0)
        {
            return 0;
        }

        var isTakeAway = order.ServiceType == PosServiceType.TakeAway || order.Channel != OrderChannel.Pos;

        var recipes = await _dbContext.RecipeItems
            .AsNoTracking()
            .Include(recipe => recipe.Ingredient)
            .Where(recipe => menuItemIds.Contains(recipe.MenuItemId))
            .ToListAsync(cancellationToken);

        var recipesByMenuItem = recipes.GroupBy(recipe => recipe.MenuItemId).ToDictionary(group => group.Key, group => group.ToList());

        var purchasePrices = await _dbContext.MenuItems
            .AsNoTracking()
            .Where(m => menuItemIds.Contains(m.Id) && m.PurchasePrice != null && m.PurchasePrice > 0)
            .ToDictionaryAsync(m => m.Id, m => m.PurchasePrice!.Value, cancellationToken);

        var sideComponents = await _dbContext.MenuItemSideComponents
            .AsNoTracking()
            .Include(s => s.Ingredient)
            .Include(s => s.ComponentMenuItem)
                .ThenInclude(m => m!.RecipeItems)
                .ThenInclude(r => r.Ingredient)
            .Where(s => menuItemIds.Contains(s.MenuItemId) && s.IsActive)
            .ToListAsync(cancellationToken);

        var sidesByMenuItem = sideComponents.GroupBy(s => s.MenuItemId).ToDictionary(g => g.Key, g => g.ToList());

        decimal total = 0;
        foreach (var line in order.Lines)
        {
            decimal lineUnitCost = 0m;
            if (recipesByMenuItem.TryGetValue(line.MenuItemId, out var recipeLines))
            {
                lineUnitCost += recipeLines
                    .Where(r => r.ServiceScope == CostServiceScope.All ||
                                (isTakeAway && r.ServiceScope == CostServiceScope.TakeAwayOnly) ||
                                (!isTakeAway && r.ServiceScope == CostServiceScope.DineInOnly))
                    .Sum(recipe => recipe.Quantity * recipe.Ingredient.UnitCost);
            }

            if (lineUnitCost <= 0m && purchasePrices.TryGetValue(line.MenuItemId, out var purchasePrice))
            {
                lineUnitCost = purchasePrice;
            }

            if (sidesByMenuItem.TryGetValue(line.MenuItemId, out var sides))
            {
                foreach (var side in sides)
                {
                    var matchesScope = side.ServiceScope == CostServiceScope.All ||
                                       (isTakeAway && side.ServiceScope == CostServiceScope.TakeAwayOnly) ||
                                       (!isTakeAway && side.ServiceScope == CostServiceScope.DineInOnly);
                    if (!matchesScope) continue;

                    decimal sideUnitCost = 0m;
                    if (side.ComponentMenuItem is not null)
                    {
                        var compRecipe = side.ComponentMenuItem.RecipeItems.Sum(r => r.Quantity * r.Ingredient.UnitCost);
                        sideUnitCost = compRecipe > 0m ? compRecipe : (side.ComponentMenuItem.PurchasePrice ?? 0m);
                    }
                    else if (side.Ingredient is not null)
                    {
                        sideUnitCost = side.Ingredient.UnitCost;
                    }

                    lineUnitCost += sideUnitCost * side.Quantity;
                }
            }

            total += lineUnitCost * line.Quantity;
        }

        // Include immutable historical COGS snapshots from Smart OrderPackagings
        var hasSmartPackagings = await _dbContext.OrderPackagings
            .AsNoTracking()
            .AnyAsync(p => p.OrderId == order.Id, cancellationToken);

        // If no OrderPackagings snapshot exists on this order, include product-level MenuItemPackagings matching channel
        if (!hasSmartPackagings)
        {
            var menuPackagings = await _dbContext.MenuItemPackagings
                .AsNoTracking()
                .Include(p => p.Ingredient)
                .Where(p => menuItemIds.Contains(p.MenuItemId) && p.IsActive)
                .ToListAsync(cancellationToken);

            var packByMenu = menuPackagings.GroupBy(p => p.MenuItemId).ToDictionary(g => g.Key, g => g.ToList());
            foreach (var line in order.Lines)
            {
                if (!packByMenu.TryGetValue(line.MenuItemId, out var packs)) continue;
                foreach (var pack in packs)
                {
                    if (pack.ApplyOnTakeAwayOnly && !isTakeAway) continue;
                    if (pack.Ingredient is not null && pack.Ingredient.UnitCost > 0m)
                    {
                        total += pack.Quantity * pack.Ingredient.UnitCost * line.Quantity;
                    }
                }
            }
        }

        if (order.DeliveryMethodId.HasValue)
        {
            var packagings = await _dbContext.DeliveryMethodPackagings
                .AsNoTracking()
                .Include(p => p.Ingredient)
                .Where(p => p.DeliveryMethodId == order.DeliveryMethodId.Value)
                .ToListAsync(cancellationToken);

            var totalItemQuantity = order.Lines.Sum(l => l.Quantity);
            foreach (var packaging in packagings)
            {
                var qty = packaging.ResolveQuantity(totalItemQuantity);
                if (packaging.Ingredient is not null && qty > 0m && packaging.Ingredient.UnitCost > 0m)
                {
                    total += qty * packaging.Ingredient.UnitCost;
                }
            }
        }

        // Include immutable historical COGS snapshots from Smart OrderPackagings
        var smartPackagingCogs = await _dbContext.OrderPackagings
            .AsNoTracking()
            .Where(p => p.OrderId == order.Id)
            .SumAsync(p => (decimal?)p.TotalCost, cancellationToken) ?? 0m;
        if (smartPackagingCogs > 0m)
        {
            total += smartPackagingCogs;
        }

        // Also include COGS of custom POS packaging items selected by the cashier.
        var customPackagingMovements = await _dbContext.StockMovements
            .AsNoTracking()
            .Where(m => m.OrderId == order.Id &&
                        m.MovementType == StockMovementType.PackagingConsumption &&
                        m.SourceMenuItemName == "بسته‌بندی سفارشی صندوق" &&
                        m.Quantity < 0m)
            .Select(m => new { m.IngredientId, Qty = -m.Quantity })
            .ToListAsync(cancellationToken);

        if (customPackagingMovements.Count > 0)
        {
            var customIds = customPackagingMovements.Select(m => m.IngredientId).Distinct().ToList();
            var unitCosts = await _dbContext.Ingredients
                .AsNoTracking()
                .Where(i => customIds.Contains(i.Id))
                .ToDictionaryAsync(i => i.Id, i => i.UnitCost, cancellationToken);

            foreach (var movement in customPackagingMovements)
            {
                if (unitCosts.TryGetValue(movement.IngredientId, out var unitCost) && unitCost > 0m)
                {
                    total += movement.Qty * unitCost;
                }
            }
        }

        return Math.Round(total, 2);
    }

    private async Task<bool> AlreadyPostedAsync(JournalSourceType sourceType, Guid sourceId, CancellationToken cancellationToken)
    {
        return await _dbContext.JournalEntries
            .AnyAsync(entry => entry.SourceType == sourceType && entry.SourceId == sourceId, cancellationToken);
    }

    private async Task<Account> GetAccountAsync(string code, CancellationToken cancellationToken)
    {
        return await _dbContext.Accounts
            .FirstAsync(account => account.Code == code, cancellationToken);
    }

    private static readonly object ReferenceSequenceLock = new();
    private static readonly Dictionary<DateOnly, int> ReferenceHighWaterMarks = new();

    private async Task AddAndSaveJournalEntryAsync(
        JournalEntry entry,
        DateOnly entryDate,
        CancellationToken cancellationToken)
    {
        _dbContext.JournalEntries.Add(entry);
        foreach (var line in entry.Lines)
        {
            _dbContext.JournalLines.Add(line);
        }

        const int maxAttempts = 5;
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                await _dbContext.SaveChangesAsync(cancellationToken);
                return;
            }
            catch (DbUpdateException ex) when (attempt < maxAttempts && IsDuplicateReferenceException(ex))
            {
                var nextRef = await NextReferenceAsync(entryDate, cancellationToken);
                entry.UpdateReferenceNumber(nextRef);
            }
        }
    }

    internal static bool IsDuplicateReferenceException(DbUpdateException ex)
    {
        var message = ex.InnerException?.Message ?? ex.Message;
        return message.Contains("IX_JournalEntries_ReferenceNumber", StringComparison.OrdinalIgnoreCase)
            || message.Contains("23505", StringComparison.OrdinalIgnoreCase)
               && message.Contains("ReferenceNumber", StringComparison.OrdinalIgnoreCase);
    }

    private async Task<string> NextReferenceAsync(DateOnly entryDate, CancellationToken cancellationToken)
    {
        var prefix = $"JE-{entryDate.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}-";
        var dbReferences = await _dbContext.JournalEntries
            .AsNoTracking()
            .Where(entry => entry.ReferenceNumber.StartsWith(prefix))
            .Select(entry => entry.ReferenceNumber)
            .ToListAsync(cancellationToken);

        var localReferences = _dbContext.JournalEntries.Local
            .Where(entry => entry.ReferenceNumber.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .Select(entry => entry.ReferenceNumber);

        var allReferences = dbReferences.Concat(localReferences).ToList();

        lock (ReferenceSequenceLock)
        {
            ReferenceHighWaterMarks.TryGetValue(entryDate, out var currentHighWater);
            var nextReference = ComputeNextReferenceNumber(entryDate, allReferences, currentHighWater);
            if (int.TryParse(nextReference[prefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var assignedSeq))
            {
                ReferenceHighWaterMarks[entryDate] = Math.Max(currentHighWater, assignedSeq);
            }

            return nextReference;
        }
    }

    public async Task PostAffiliateCommissionApprovedAsync(
        AffiliateCommission commission,
        string orderTrackingCode,
        string affiliateName,
        CancellationToken cancellationToken = default)
    {
        if (commission.CommissionAmount <= 0m)
        {
            return;
        }

        if (await AlreadyPostedAsync(JournalSourceType.AffiliateCommission, commission.Id, cancellationToken))
        {
            return;
        }

        await EnsureAccountsSeededAsync(cancellationToken);
        var accounts = await _dbContext.Accounts
            .Where(a => a.Code == AccountingAccountCodes.AffiliateCommissionExpense ||
                        a.Code == AccountingAccountCodes.AffiliatePayable)
            .ToDictionaryAsync(a => a.Code, cancellationToken);

        if (!accounts.TryGetValue(AccountingAccountCodes.AffiliateCommissionExpense, out var expenseAcc) ||
            !accounts.TryGetValue(AccountingAccountCodes.AffiliatePayable, out var payableAcc))
        {
            return;
        }

        var entryDate = DateOnly.FromDateTime(_dateTime.UtcNow.DateTime);
        var reference = await NextReferenceAsync(entryDate, cancellationToken);
        var entry = new JournalEntry(
            reference,
            entryDate,
            JournalSourceType.AffiliateCommission,
            $"پورسانت همکاری در فروش سفارش {orderTrackingCode} — {affiliateName}",
            commission.Id);

        entry.AddLine(new JournalLine(entry.Id, expenseAcc.Id, commission.CommissionAmount, 0m, $"هزینه پورسانت سفارش {orderTrackingCode}"));
        entry.AddLine(new JournalLine(entry.Id, payableAcc.Id, 0m, commission.CommissionAmount, $"بدهی پورسانت به {affiliateName}"));
        entry.ValidateBalanced();

        await AddAndSaveJournalEntryAsync(entry, entryDate, cancellationToken);
    }

    public async Task ReverseAffiliateCommissionAsync(
        Guid commissionId,
        CancellationToken cancellationToken = default)
    {
        var entries = await _dbContext.JournalEntries
            .Where(e => e.SourceType == JournalSourceType.AffiliateCommission && e.SourceId == commissionId)
            .ToListAsync(cancellationToken);

        if (entries.Count == 0)
        {
            return;
        }

        _dbContext.JournalEntries.RemoveRange(entries);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task PostAffiliatePayoutCompletedAsync(
        AffiliatePayout payout,
        string affiliateName,
        CancellationToken cancellationToken = default)
    {
        if (payout.Amount <= 0m || payout.PayoutType != AffiliatePayoutType.Cash)
        {
            return;
        }

        if (await AlreadyPostedAsync(JournalSourceType.AffiliatePayout, payout.Id, cancellationToken))
        {
            return;
        }

        await EnsureAccountsSeededAsync(cancellationToken);
        var accounts = await _dbContext.Accounts
            .Where(a => a.Code == AccountingAccountCodes.AffiliatePayable ||
                        a.Code == AccountingAccountCodes.CardReceivable)
            .ToDictionaryAsync(a => a.Code, cancellationToken);

        if (!accounts.TryGetValue(AccountingAccountCodes.AffiliatePayable, out var payableAcc) ||
            !accounts.TryGetValue(AccountingAccountCodes.CardReceivable, out var bankAcc))
        {
            return;
        }

        var entryDate = DateOnly.FromDateTime((payout.ProcessedAt ?? _dateTime.UtcNow).DateTime);
        var reference = await NextReferenceAsync(entryDate, cancellationToken);
        var refSuffix = string.IsNullOrWhiteSpace(payout.TrackingCode) ? string.Empty : $" (کد رهگیری: {payout.TrackingCode})";
        var entry = new JournalEntry(
            reference,
            entryDate,
            JournalSourceType.AffiliatePayout,
            $"تسویه بانکی همکار فروش {affiliateName}{refSuffix}",
            payout.Id);

        entry.AddLine(new JournalLine(entry.Id, payableAcc.Id, payout.Amount, 0m, $"تسویه بدهی پورسانت {affiliateName}"));
        entry.AddLine(new JournalLine(entry.Id, bankAcc.Id, 0m, payout.Amount, $"واریز بانکی به شبا {affiliateName}"));
        entry.ValidateBalanced();

        await AddAndSaveJournalEntryAsync(entry, entryDate, cancellationToken);
    }

    internal static string ComputeNextReferenceNumber(
        DateOnly entryDate,
        IEnumerable<string> existingReferences,
        int minSequenceExclusive = 0)
    {
        var prefix = $"JE-{entryDate.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}-";
        var existingSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var maxSeq = Math.Max(0, minSequenceExclusive);

        foreach (var reference in existingReferences)
        {
            if (string.IsNullOrWhiteSpace(reference))
            {
                continue;
            }

            existingSet.Add(reference);
            if (!reference.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var suffix = reference[prefix.Length..];
            if (int.TryParse(suffix, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) && parsed > maxSeq)
            {
                maxSeq = parsed;
            }
        }

        var nextSeq = maxSeq + 1;
        while (true)
        {
            var candidate = $"{prefix}{nextSeq.ToString(CultureInfo.InvariantCulture).PadLeft(4, '0')}";
            if (!existingSet.Contains(candidate))
            {
                return candidate;
            }

            nextSeq++;
        }
    }

    public async Task<Guid?> PostInventoryWasteAsync(
        Guid sourceId,
        string itemName,
        decimal quantity,
        decimal unitCost,
        string? reason,
        DateOnly? entryDate = null,
        CancellationToken cancellationToken = default)
    {
        var totalLoss = Math.Round(quantity * unitCost, 2, MidpointRounding.AwayFromZero);
        if (quantity <= 0m || unitCost <= 0m || totalLoss <= 0m)
        {
            return null;
        }

        if (sourceId != Guid.Empty &&
            await AlreadyPostedAsync(JournalSourceType.InventoryWaste, sourceId, cancellationToken))
        {
            return null;
        }

        await EnsureAccountsSeededAsync(cancellationToken);

        var wasteAccount = await GetAccountAsync(AccountingAccountCodes.WasteAndSpoilageExpense, cancellationToken);
        var inventoryAccount = await GetAccountAsync(AccountingAccountCodes.Inventory, cancellationToken);

        var tehranNow = _dateTime.UtcNow.ToOffset(TimeSpan.FromHours(3.5));
        var resolvedDate = entryDate ?? DateOnly.FromDateTime(tehranNow.DateTime);
        var reference = await NextReferenceAsync(resolvedDate, cancellationToken);

        var safeName = string.IsNullOrWhiteSpace(itemName) ? "آیتم منو" : itemName.Trim();
        var reasonSuffix = string.IsNullOrWhiteSpace(reason) ? string.Empty : $" — {reason.Trim()}";
        var description = $"ضایعات / فساد: {safeName} × {quantity:0.##} (فی خرید: {unitCost:N0} ت){reasonSuffix}";
        if (description.Length > 380)
        {
            description = description[..380];
        }

        var entry = new JournalEntry(
            reference,
            resolvedDate,
            JournalSourceType.InventoryWaste,
            description,
            sourceId == Guid.Empty ? null : sourceId);

        entry.AddLine(new JournalLine(
            entry.Id,
            wasteAccount.Id,
            totalLoss,
            0m,
            $"هزینه ضایعات و فساد (Waste) — {safeName}"));

        entry.AddLine(new JournalLine(
            entry.Id,
            inventoryAccount.Id,
            0m,
            totalLoss,
            $"کاهش موجودی بابت ضایعات — {safeName}"));

        entry.ValidateBalanced();
        await AddAndSaveJournalEntryAsync(entry, resolvedDate, cancellationToken);
        return entry.Id;
    }

    public async Task<Guid?> PostWalletTopUpAsync(
        Guid sourceId,
        decimal amount,
        PosPaymentMethod paymentMethod,
        string description,
        CancellationToken cancellationToken = default)
    {
        var rounded = Math.Round(amount, 2, MidpointRounding.AwayFromZero);
        if (rounded <= 0m)
        {
            return null;
        }

        if (sourceId != Guid.Empty &&
            await AlreadyPostedAsync(JournalSourceType.WalletTopUp, sourceId, cancellationToken))
        {
            return null;
        }

        await EnsureAccountsSeededAsync(cancellationToken);

        var assetAccount = paymentMethod == PosPaymentMethod.Cash
            ? await GetAccountAsync(AccountingAccountCodes.Cash, cancellationToken)
            : await GetAccountAsync(AccountingAccountCodes.CardReceivable, cancellationToken);
        var walletLiabilityAccount = await GetAccountAsync(AccountingAccountCodes.CustomerWalletLiability, cancellationToken);

        var tehranNow = _dateTime.UtcNow.ToOffset(TimeSpan.FromHours(3.5));
        var entryDate = DateOnly.FromDateTime(tehranNow.DateTime);
        var reference = await NextReferenceAsync(entryDate, cancellationToken);

        var entry = new JournalEntry(
            reference,
            entryDate,
            JournalSourceType.WalletTopUp,
            string.IsNullOrWhiteSpace(description) ? "شارژ کیف پول مشتری" : description.Trim(),
            sourceId == Guid.Empty ? null : sourceId);

        entry.AddLine(new JournalLine(
            entry.Id,
            assetAccount.Id,
            rounded,
            0m,
            paymentMethod == PosPaymentMethod.Cash ? "دریافت نقدی شارژ کیف پول" : "دریافت کارتی شارژ کیف پول"));
        entry.AddLine(new JournalLine(
            entry.Id,
            walletLiabilityAccount.Id,
            0m,
            rounded,
            "افزایش بدهی کیف پول مشتریان"));

        entry.ValidateBalanced();
        await AddAndSaveJournalEntryAsync(entry, entryDate, cancellationToken);
        return entry.Id;
    }

    public async Task<Guid?> PostWalletAdjustmentAsync(
        Guid sourceId,
        decimal signedDelta,
        string description,
        CancellationToken cancellationToken = default)
    {
        var rounded = Math.Round(signedDelta, 2, MidpointRounding.AwayFromZero);
        if (rounded == 0m)
        {
            return null;
        }

        if (sourceId != Guid.Empty &&
            await AlreadyPostedAsync(JournalSourceType.WalletTopUp, sourceId, cancellationToken))
        {
            return null;
        }

        await EnsureAccountsSeededAsync(cancellationToken);

        var walletLiabilityAccount = await GetAccountAsync(AccountingAccountCodes.CustomerWalletLiability, cancellationToken);
        var promoExpenseAccount = await GetAccountAsync(AccountingAccountCodes.ComplimentaryHospitalityExpense, cancellationToken);

        var tehranNow = _dateTime.UtcNow.ToOffset(TimeSpan.FromHours(3.5));
        var entryDate = DateOnly.FromDateTime(tehranNow.DateTime);
        var reference = await NextReferenceAsync(entryDate, cancellationToken);
        var absAmount = Math.Abs(rounded);
        var isCredit = rounded > 0m;

        var entry = new JournalEntry(
            reference,
            entryDate,
            JournalSourceType.WalletTopUp,
            string.IsNullOrWhiteSpace(description)
                ? (isCredit ? "اعطای اعتبار / هدیه به کیف پول مشتریان" : "کسر و تعدیل کیف پول مشتریان")
                : description.Trim(),
            sourceId == Guid.Empty ? null : sourceId);

        if (isCredit)
        {
            entry.AddLine(new JournalLine(
                entry.Id,
                promoExpenseAccount.Id,
                absAmount,
                0m,
                "هزینه اعتبار هدیه / کش‌بک کیف پول مشتریان"));
            entry.AddLine(new JournalLine(
                entry.Id,
                walletLiabilityAccount.Id,
                0m,
                absAmount,
                "افزایش بدهی کیف پول مشتریان"));
        }
        else
        {
            entry.AddLine(new JournalLine(
                entry.Id,
                walletLiabilityAccount.Id,
                absAmount,
                0m,
                "کاهش بدهی کیف پول مشتریان (کسر / برگشت کش‌بک و اعتبار)"));
            entry.AddLine(new JournalLine(
                entry.Id,
                promoExpenseAccount.Id,
                0m,
                absAmount,
                "برگشت هزینه هدیه / کش‌بک و تعدیل کیف پول"));
        }

        entry.ValidateBalanced();
        await AddAndSaveJournalEntryAsync(entry, entryDate, cancellationToken);
        return entry.Id;
    }

    public async Task<Guid?> PostSubscriptionSaleAsync(
        Guid subscriptionId,
        decimal amount,
        PosPaymentMethod paymentMethod,
        string description,
        CancellationToken cancellationToken = default)
    {
        var rounded = Math.Round(amount, 2, MidpointRounding.AwayFromZero);
        if (rounded <= 0m)
        {
            return null;
        }

        if (subscriptionId != Guid.Empty &&
            await AlreadyPostedAsync(JournalSourceType.SubscriptionSale, subscriptionId, cancellationToken))
        {
            return null;
        }

        await EnsureAccountsSeededAsync(cancellationToken);

        var assetAccount = paymentMethod == PosPaymentMethod.Cash
            ? await GetAccountAsync(AccountingAccountCodes.Cash, cancellationToken)
            : await GetAccountAsync(AccountingAccountCodes.CardReceivable, cancellationToken);
        var deferredAccount = await GetAccountAsync(AccountingAccountCodes.SubscriptionDeferredRevenue, cancellationToken);

        var tehranNow = _dateTime.UtcNow.ToOffset(TimeSpan.FromHours(3.5));
        var entryDate = DateOnly.FromDateTime(tehranNow.DateTime);
        var reference = await NextReferenceAsync(entryDate, cancellationToken);

        var entry = new JournalEntry(
            reference,
            entryDate,
            JournalSourceType.SubscriptionSale,
            string.IsNullOrWhiteSpace(description) ? "فروش بسته اشتراک مشتری" : description.Trim(),
            subscriptionId == Guid.Empty ? null : subscriptionId);

        entry.AddLine(new JournalLine(
            entry.Id,
            assetAccount.Id,
            rounded,
            0m,
            paymentMethod == PosPaymentMethod.Cash ? "دریافت نقدی فروش اشتراک" : "دریافت کارتی فروش اشتراک"));
        entry.AddLine(new JournalLine(
            entry.Id,
            deferredAccount.Id,
            0m,
            rounded,
            "پیش‌دریافت فروش اشتراک"));

        entry.ValidateBalanced();
        await AddAndSaveJournalEntryAsync(entry, entryDate, cancellationToken);
        return entry.Id;
    }

    public async Task<Guid?> PostSubscriptionCancelRefundAsync(
        Guid subscriptionId,
        decimal refundAmount,
        string description,
        CancellationToken cancellationToken = default)
    {
        var rounded = Math.Round(refundAmount, 2, MidpointRounding.AwayFromZero);
        if (rounded <= 0m)
        {
            return null;
        }

        if (subscriptionId != Guid.Empty &&
            await AlreadyPostedAsync(JournalSourceType.SubscriptionRefund, subscriptionId, cancellationToken))
        {
            return null;
        }

        await EnsureAccountsSeededAsync(cancellationToken);

        var deferredAccount = await GetAccountAsync(AccountingAccountCodes.SubscriptionDeferredRevenue, cancellationToken);
        var walletLiabilityAccount = await GetAccountAsync(AccountingAccountCodes.CustomerWalletLiability, cancellationToken);

        var tehranNow = _dateTime.UtcNow.ToOffset(TimeSpan.FromHours(3.5));
        var entryDate = DateOnly.FromDateTime(tehranNow.DateTime);
        var reference = await NextReferenceAsync(entryDate, cancellationToken);

        var entry = new JournalEntry(
            reference,
            entryDate,
            JournalSourceType.SubscriptionRefund,
            string.IsNullOrWhiteSpace(description) ? "انتقال مانده لغو اشتراک به کیف پول" : description.Trim(),
            subscriptionId == Guid.Empty ? null : subscriptionId);

        entry.AddLine(new JournalLine(entry.Id, deferredAccount.Id, rounded, 0m, "کاهش پیش‌دریافت بابت لغو اشتراک"));
        entry.AddLine(new JournalLine(entry.Id, walletLiabilityAccount.Id, 0m, rounded, "افزایش کیف پول مشتری بابت لغو اشتراک"));

        entry.ValidateBalanced();
        await AddAndSaveJournalEntryAsync(entry, entryDate, cancellationToken);
        return entry.Id;
    }
}
