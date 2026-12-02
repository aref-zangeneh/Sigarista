using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Accounting.Services;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Domain.Entities;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Application.Wallets.Commands.BulkAdjustWallets;

public record BulkAdjustWalletsCommand(
    decimal Amount,
    string Description,
    string Scope = "all",
    IReadOnlyCollection<Guid>? ExcludedCustomerIds = null,
    bool ClampToZeroOnDebit = false,
    bool AsCashback = false,
    int? CashbackExpiryDays = null) : IRequest<BulkAdjustWalletsResultDto>;

public record BulkAdjustWalletsResultDto(
    int AffectedCount,
    int SkippedCount,
    int ExcludedCount,
    decimal TotalDelta);

public class BulkAdjustWalletsCommandValidator : AbstractValidator<BulkAdjustWalletsCommand>
{
    public BulkAdjustWalletsCommandValidator()
    {
        RuleFor(c => c.Amount).NotEqual(0m).WithMessage("مبلغ نمی‌تواند صفر باشد.");
        RuleFor(c => c.Amount).GreaterThan(-1_000_000_000m).LessThan(1_000_000_000m);
        RuleFor(c => c.Description).NotEmpty().WithMessage("توضیح / علت تغییر گروهی الزامی است.").MaximumLength(300);
    }
}

public class BulkAdjustWalletsCommandHandler
    : IRequestHandler<BulkAdjustWalletsCommand, BulkAdjustWalletsResultDto>
{
    private readonly IApplicationDbContext _dbContext;
    private readonly IAccountingService? _accountingService;

    public BulkAdjustWalletsCommandHandler(
        IApplicationDbContext dbContext,
        IAccountingService? accountingService = null)
    {
        _dbContext = dbContext;
        _accountingService = accountingService;
    }

    public async Task<BulkAdjustWalletsResultDto> Handle(
        BulkAdjustWalletsCommand request,
        CancellationToken cancellationToken)
    {
        var excludedSet = (request.ExcludedCustomerIds ?? [])
            .Where(id => id != Guid.Empty)
            .ToHashSet();

        var scope = string.IsNullOrWhiteSpace(request.Scope) ? "all" : request.Scope.Trim().ToLowerInvariant();
        var description = request.Description.Trim();
        var amount = Math.Round(request.Amount, 2, MidpointRounding.AwayFromZero);

        var activeCustomers = await _dbContext.Customers
            .AsNoTracking()
            .Where(c => c.IsActive)
            .Select(c => new { c.Id, c.PersianName })
            .ToListAsync(cancellationToken);

        var existingWallets = await _dbContext.CustomerWallets
            .ToDictionaryAsync(w => w.CustomerId, cancellationToken);

        // Preload net cashback/gift pool per wallet so bulk debits reduce
        // cashback & gift totals first before touching regular balance.
        var netCashbackByWalletId = amount < 0m
            ? await _dbContext.WalletTransactions
                .AsNoTracking()
                .Where(t => t.Type == WalletTransactionType.Cashback)
                .GroupBy(t => t.WalletId)
                .Select(g => new { WalletId = g.Key, Net = g.Sum(x => x.Amount) })
                .ToDictionaryAsync(x => x.WalletId, x => Math.Max(0m, x.Net), cancellationToken)
            : new Dictionary<Guid, decimal>();

        var affectedCount = 0;
        var skippedCount = 0;
        var excludedCount = 0;
        var totalDelta = 0m;

        DateTimeOffset? expiresAt = request.AsCashback && amount > 0m && request.CashbackExpiryDays is > 0
            ? DateTimeOffset.UtcNow.AddDays(request.CashbackExpiryDays.Value)
            : null;

        foreach (var customer in activeCustomers)
        {
            if (excludedSet.Contains(customer.Id))
            {
                excludedCount++;
                continue;
            }

            existingWallets.TryGetValue(customer.Id, out var wallet);
            var currentBalance = wallet?.Balance ?? 0m;

            if (scope == "positive_balance" && currentBalance <= 0m)
            {
                skippedCount++;
                continue;
            }

            if (amount < 0m)
            {
                var debitNeeded = -amount;
                if (wallet is null || currentBalance <= 0m)
                {
                    skippedCount++;
                    continue;
                }

                decimal actualDebit;
                if (currentBalance >= debitNeeded)
                {
                    actualDebit = debitNeeded;
                }
                else if (request.ClampToZeroOnDebit)
                {
                    actualDebit = currentBalance;
                }
                else
                {
                    skippedCount++;
                    continue;
                }

                if (actualDebit <= 0m)
                {
                    skippedCount++;
                    continue;
                }

                netCashbackByWalletId.TryGetValue(wallet.Id, out var availableCashback);
                var cashbackPortion = Math.Min(actualDebit, Math.Max(0m, availableCashback));
                var regularPortion = actualDebit - cashbackPortion;

                if (cashbackPortion > 0m)
                {
                    wallet.Debit(cashbackPortion);
                    _dbContext.WalletTransactions.Add(new WalletTransaction(
                        wallet.Id,
                        WalletTransactionType.Cashback,
                        -cashbackPortion,
                        wallet.Balance,
                        description));
                    netCashbackByWalletId[wallet.Id] = availableCashback - cashbackPortion;
                }

                if (regularPortion > 0m)
                {
                    wallet.Debit(regularPortion);
                    _dbContext.WalletTransactions.Add(new WalletTransaction(
                        wallet.Id,
                        WalletTransactionType.Adjustment,
                        -regularPortion,
                        wallet.Balance,
                        description));
                }

                affectedCount++;
                totalDelta -= actualDebit;
            }
            else
            {
                if (wallet is null)
                {
                    wallet = new CustomerWallet(customer.Id);
                    _dbContext.CustomerWallets.Add(wallet);
                    existingWallets[customer.Id] = wallet;
                }

                wallet.Credit(amount);
                _dbContext.WalletTransactions.Add(new WalletTransaction(
                    wallet.Id,
                    request.AsCashback ? WalletTransactionType.Cashback : WalletTransactionType.Adjustment,
                    amount,
                    wallet.Balance,
                    description,
                    orderId: null,
                    expiresAt: expiresAt));

                affectedCount++;
                totalDelta += amount;
            }
        }

        if (affectedCount > 0)
        {
            await _dbContext.SaveChangesAsync(cancellationToken);

            if (_accountingService is not null && totalDelta != 0m)
            {
                await _accountingService.PostWalletAdjustmentAsync(
                    Guid.NewGuid(),
                    totalDelta,
                    $"{description} ({affectedCount} مشتری)",
                    cancellationToken);
            }
        }

        return new BulkAdjustWalletsResultDto(
            affectedCount,
            skippedCount,
            excludedCount,
            Math.Round(totalDelta, 2, MidpointRounding.AwayFromZero));
    }
}
