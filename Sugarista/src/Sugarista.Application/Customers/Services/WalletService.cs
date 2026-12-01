using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Domain.Entities;

namespace Sugarista.Application.Customers.Services;

/// <summary>
/// Single entry point for every wallet movement: each mutation credits or
/// debits the wallet through the domain and writes one immutable
/// <see cref="WalletTransaction"/> — so the full history is always derivable
/// from the log and the balance can never silently go negative.
/// </summary>
public static class WalletService
{
    public static async Task<CustomerWallet> GetOrCreateAsync(
        IApplicationDbContext dbContext,
        Guid customerId,
        CancellationToken cancellationToken = default)
    {
        var wallet = await dbContext.CustomerWallets
            .FirstOrDefaultAsync(entry => entry.CustomerId == customerId, cancellationToken);

        if (wallet is not null)
        {
            return wallet;
        }

        wallet = new CustomerWallet(customerId);
        dbContext.CustomerWallets.Add(wallet);
        await dbContext.SaveChangesAsync(cancellationToken);
        return wallet;
    }

    /// <summary>Charges money in via the POS; logged as TopUp.</summary>
    public static async Task<CustomerWallet> TopUpAsync(
        IApplicationDbContext dbContext,
        CustomerWallet wallet,
        decimal amount,
        string description,
        CancellationToken cancellationToken = default)
    {
        wallet.Credit(amount);
        dbContext.WalletTransactions.Add(new WalletTransaction(
            wallet.Id,
            WalletTransactionType.TopUp,
            amount,
            wallet.Balance,
            description));
        await dbContext.SaveChangesAsync(cancellationToken);
        return wallet;
    }

    /// <summary>Admin correction; logged as Adjustment (signed amount, either direction).</summary>
    public static async Task<CustomerWallet> AdjustAsync(
        IApplicationDbContext dbContext,
        CustomerWallet wallet,
        decimal signedAmount,
        string description,
        CancellationToken cancellationToken = default)
    {
        if (signedAmount < 0)
        {
            wallet.Debit(-signedAmount);
        }
        else
        {
            wallet.Credit(signedAmount);
        }

        dbContext.WalletTransactions.Add(new WalletTransaction(
            wallet.Id,
            WalletTransactionType.Adjustment,
            signedAmount,
            wallet.Balance,
            description));
        await dbContext.SaveChangesAsync(cancellationToken);
        return wallet;
    }

    /// <summary>
    /// Pays an order (or part of it) from the wallet. The wallet is debited
    /// first and exactly once; the caller then reduces the order payable by
    /// the same amount. Logged as Purchase for the order.
    /// </summary>
    public static async Task<decimal> SpendForOrderAsync(
        IApplicationDbContext dbContext,
        CustomerWallet wallet,
        Order order,
        decimal payable,
        int paymentMaxPercent = 100,
        CancellationToken cancellationToken = default)
    {
        if (payable <= 0)
        {
            return 0m;
        }

        // Idempotency: never spend twice for the same order.
        var alreadySpent = await dbContext.WalletTransactions
            .AnyAsync(transaction => transaction.OrderId == order.Id && transaction.Type == WalletTransactionType.Purchase, cancellationToken);
        if (alreadySpent)
        {
            return 0m;
        }

        var amount = Math.Min(wallet.Balance, payable);

        // سقف پرداخت از کیف پول: بیش از این درصدِ هر سفارش از کیف پول کسر نمی‌شود.
        if (paymentMaxPercent < 100)
        {
            amount = Math.Min(amount, Math.Floor(payable * paymentMaxPercent / 100m));
        }

        if (amount <= 0)
        {
            return 0m;
        }

        wallet.Debit(amount);
        dbContext.WalletTransactions.Add(new WalletTransaction(
            wallet.Id,
            WalletTransactionType.Purchase,
            -amount,
            wallet.Balance,
            $"پرداخت سفارش {order.TrackingCode} با کیف پول",
            order.Id));
        await dbContext.SaveChangesAsync(cancellationToken);
        return amount;
    }

    /// <summary>Percent cashback after a paid order; logged as Cashback.</summary>
    public static async Task AwardCashbackAsync(
        IApplicationDbContext dbContext,
        Sugarista.Domain.Entities.SiteSettings settings,
        Order order,
        Customer customer,
        CancellationToken cancellationToken = default)
    {
        if (!settings.WalletEnabled || order.IsNonRevenue)
        {
            return;
        }

        // Tier-specific percent: the customer's current level may override
        // (including zeroing) the global cashback percent.
        var percent = settings.WalletCashbackPercent;
        if (customer.MembershipTierId is not null)
        {
            var tierPercent = await dbContext.MembershipTiers
                .AsNoTracking()
                .Where(tier => tier.Id == customer.MembershipTierId)
                .Select(tier => (decimal?)tier.CashbackPercent)
                .FirstOrDefaultAsync(cancellationToken);
            if (tierPercent.HasValue)
            {
                percent = tierPercent.Value;
            }
        }

        if (percent <= 0)
        {
            return;
        }

        // Idempotency: one cashback per order.
        var alreadyGranted = await dbContext.WalletTransactions
            .AnyAsync(transaction => transaction.OrderId == order.Id && transaction.Type == WalletTransactionType.Cashback, cancellationToken);
        if (alreadyGranted)
        {
            return;
        }

        // Cashback is granted on what the customer actually paid, in total —
        // this is the net amount after all discounts and wallet payments.
        var paidAmount = Math.Max(0m, order.TotalAmount);
        if (paidAmount < settings.WalletCashbackMinOrderAmount)
        {
            return;
        }

        var cashback = Math.Floor(paidAmount * percent / 100m);

        // سقف کش‌بک: بیش از این مبلغ برای یک سفارش کش‌بک نمی‌گیرد.
        if (settings.WalletCashbackMaxPerOrderAmount > 0)
        {
            cashback = Math.Min(cashback, settings.WalletCashbackMaxPerOrderAmount);
        }

        if (cashback <= 0)
        {
            return;
        }

        var expiresAt = settings.WalletCashbackExpiryDays > 0
            ? (DateTimeOffset?)DateTimeOffset.UtcNow.AddDays(settings.WalletCashbackExpiryDays)
            : null;

        var wallet = await GetOrCreateAsync(dbContext, customer.Id, cancellationToken);
        wallet.Credit(cashback);
        dbContext.WalletTransactions.Add(new WalletTransaction(
            wallet.Id,
            WalletTransactionType.Cashback,
            cashback,
            wallet.Balance,
            $"کش‌بک سفارش {order.TrackingCode} ({percent:0.##}٪)",
            order.Id,
            expiresAt));
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Retires expired cashback using cashback-first FIFO accounting so that
    /// cashback already spent on orders is never deducted again from a
    /// customer's real cash top-ups. Every due cashback lot is marked retired
    /// once its expiry passes, making the sweep strictly idempotent.
    /// </summary>
    public static async Task<int> ExpireDueCashbackAsync(
        IApplicationDbContext dbContext,
        CustomerWallet wallet,
        CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;

        var hasDue = await dbContext.WalletTransactions
            .AnyAsync(transaction => transaction.WalletId == wallet.Id &&
                                     transaction.Type == WalletTransactionType.Cashback &&
                                     transaction.ExpiresAt != null &&
                                     transaction.ExpiresAt <= now,
                      cancellationToken);

        if (!hasDue)
        {
            return 0;
        }

        // Load full wallet ledger chronologically to compute exact unspent
        // remaining amount per cashback lot via FIFO consumption.
        var history = await dbContext.WalletTransactions
            .Where(transaction => transaction.WalletId == wallet.Id)
            .OrderBy(transaction => transaction.CreatedAt)
            .ThenBy(transaction => transaction.Id)
            .ToListAsync(cancellationToken);

        var activeCashbackLots = new List<(WalletTransaction Tx, decimal Remaining)>();

        foreach (var tx in history)
        {
            if (tx.Type == WalletTransactionType.Cashback && tx.Amount > 0m)
            {
                activeCashbackLots.Add((tx, tx.Amount));
                continue;
            }

            if (tx.Amount < 0m)
            {
                // Skip prior expiry log lines when calculating spend consumption
                // against still-unretired lots, because retired lots already had
                // ExpiresAt cleared.
                var isExpiryLine = tx.Type == WalletTransactionType.Adjustment &&
                                   tx.Description.StartsWith("انقضای کش‌بک", StringComparison.Ordinal);
                if (isExpiryLine)
                {
                    continue;
                }

                var toConsume = -tx.Amount;
                for (var i = 0; i < activeCashbackLots.Count && toConsume > 0m; i++)
                {
                    var lot = activeCashbackLots[i];
                    if (lot.Remaining <= 0m)
                    {
                        continue;
                    }

                    // A lot can only be consumed by debits before it expired.
                    if (lot.Tx.ExpiresAt is { } lotExpiry && tx.CreatedAt > lotExpiry)
                    {
                        continue;
                    }

                    var consumed = Math.Min(lot.Remaining, toConsume);
                    activeCashbackLots[i] = (lot.Tx, lot.Remaining - consumed);
                    toConsume -= consumed;
                }
            }
        }

        var expiredCount = 0;
        var anyMarked = false;

        foreach (var (tx, remainingUnspent) in activeCashbackLots)
        {
            if (tx.ExpiresAt is null || tx.ExpiresAt > now)
            {
                continue;
            }

            var expireAmount = Math.Min(Math.Max(0m, remainingUnspent), wallet.Balance);
            if (expireAmount > 0m)
            {
                wallet.Debit(expireAmount);
                dbContext.WalletTransactions.Add(new WalletTransaction(
                    wallet.Id,
                    WalletTransactionType.Adjustment,
                    -expireAmount,
                    wallet.Balance,
                    $"انقضای کش‌بک ({tx.Description})"));
                expiredCount++;
            }

            // Always retire the lot once its expiry has passed so already-spent
            // cashback can never stay pending and eat future cash top-ups.
            tx.MarkExpiryLogged();
            anyMarked = true;
        }

        if (expiredCount > 0 || anyMarked)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return expiredCount;
    }

    /// <summary>
    /// Returns the wallet spend of a paid/failed order when it is cancelled,
    /// and claws back any cashback previously awarded for that order (clamped
    /// to the current wallet balance so the balance never goes negative).
    /// </summary>
    public static async Task RefundCancelledOrderAsync(
        IApplicationDbContext dbContext,
        Order order,
        CancellationToken cancellationToken = default)
    {
        var changed = false;

        var purchaseTransactions = await dbContext.WalletTransactions
            .Include(transaction => transaction.Wallet)
            .Where(transaction => transaction.OrderId == order.Id && transaction.Type == WalletTransactionType.Purchase)
            .ToListAsync(cancellationToken);

        var alreadyRefunded = await dbContext.WalletTransactions
            .AnyAsync(transaction => transaction.OrderId == order.Id && transaction.Type == WalletTransactionType.Refund, cancellationToken);

        if (purchaseTransactions.Count > 0 && !alreadyRefunded)
        {
            var refundTotal = purchaseTransactions.Sum(transaction => -transaction.Amount);
            if (refundTotal > 0)
            {
                foreach (var walletGroup in purchaseTransactions.GroupBy(transaction => transaction.WalletId))
                {
                    var wallet = walletGroup.First().Wallet;
                    wallet.Credit(refundTotal);
                    dbContext.WalletTransactions.Add(new WalletTransaction(
                        walletGroup.Key,
                        WalletTransactionType.Refund,
                        refundTotal,
                        wallet.Balance,
                        $"برگشت هزینهٔ کیف پول سفارش لغو شده {order.TrackingCode}",
                        order.Id));
                    changed = true;
                }
            }
        }

        // Claw back cashback granted for this cancelled order (idempotent).
        var cashbackTransactions = await dbContext.WalletTransactions
            .Include(transaction => transaction.Wallet)
            .Where(transaction => transaction.OrderId == order.Id && transaction.Type == WalletTransactionType.Cashback && transaction.Amount > 0m)
            .ToListAsync(cancellationToken);

        var alreadyClawedBack = await dbContext.WalletTransactions
            .AnyAsync(transaction => transaction.OrderId == order.Id &&
                                     transaction.Type == WalletTransactionType.Adjustment &&
                                     transaction.Amount < 0m,
                      cancellationToken);

        if (cashbackTransactions.Count > 0 && !alreadyClawedBack)
        {
            foreach (var walletGroup in cashbackTransactions.GroupBy(transaction => transaction.WalletId))
            {
                var wallet = walletGroup.First().Wallet;
                var grantedCashback = walletGroup.Sum(t => t.Amount);
                var clawback = Math.Min(grantedCashback, wallet.Balance);
                if (clawback > 0m)
                {
                    wallet.Debit(clawback);
                    dbContext.WalletTransactions.Add(new WalletTransaction(
                        walletGroup.Key,
                        WalletTransactionType.Adjustment,
                        -clawback,
                        wallet.Balance,
                        $"بازگشت کش‌بک سفارش لغو شده {order.TrackingCode}",
                        order.Id));
                    changed = true;
                }

                foreach (var cbTx in walletGroup)
                {
                    cbTx.MarkExpiryLogged();
                    changed = true;
                }
            }
        }

        if (changed)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
    }
}
