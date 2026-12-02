using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Accounting.Services;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Customers.Queries.GetAdminCustomerWallet;
using Sugarista.Application.Customers.Services;
using Sugarista.Domain.Entities;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Application.Customers.Commands.AdjustCustomerWallet;

/// <summary>
/// Admin wallet management: charges money in (positive, issued against the
/// cash the customer handed over) or corrects the balance (negative). Every
/// action writes one wallet transaction — history is never edited.
/// </summary>
public record AdjustCustomerWalletCommand(
    Guid CustomerId,
    decimal Amount,
    string? Description,
    PosPaymentMethod PaymentMethod = PosPaymentMethod.Card) : IRequest<AdminCustomerWalletDto?>;

public class AdjustCustomerWalletCommandValidator : AbstractValidator<AdjustCustomerWalletCommand>
{
    public AdjustCustomerWalletCommandValidator()
    {
        RuleFor(command => command.CustomerId).NotEmpty();
        RuleFor(command => command.Amount).NotEqual(0).WithMessage("مبلغ اصلاح نمی‌تواند صفر باشد.");
        RuleFor(command => command.Amount).GreaterThan(-1_000_000_000m);
        RuleFor(command => command.Amount).LessThan(1_000_000_000m);
    }
}

public class AdjustCustomerWalletCommandHandler : IRequestHandler<AdjustCustomerWalletCommand, AdminCustomerWalletDto?>
{
    private readonly IApplicationDbContext _dbContext;
    private readonly IAccountingService? _accountingService;

    public AdjustCustomerWalletCommandHandler(
        IApplicationDbContext dbContext,
        IAccountingService? accountingService = null)
    {
        _dbContext = dbContext;
        _accountingService = accountingService;
    }

    public async Task<AdminCustomerWalletDto?> Handle(AdjustCustomerWalletCommand request, CancellationToken cancellationToken)
    {
        var customer = await _dbContext.Customers
            .FirstOrDefaultAsync(entry => entry.Id == request.CustomerId, cancellationToken)
            ?? throw new KeyNotFoundException("Customer was not found.");

        var wallet = await WalletService.GetOrCreateAsync(_dbContext, customer.Id, cancellationToken);

        // Refuse impossible corrections up front — the balance must never go
        // below zero even for a mistaken admin adjustment.
        if (request.Amount < 0)
        {
            var balance = await _dbContext.CustomerWallets
                .AsNoTracking()
                .Where(walletEntry => walletEntry.CustomerId == customer.Id)
                .Select(walletEntry => (decimal?)walletEntry.Balance)
                .FirstOrDefaultAsync(cancellationToken) ?? 0m;
            if (balance < -request.Amount)
            {
                throw new DomainException("کسر بیشتر از موجودی کیف پول ممکن نیست.");
            }
        }

        if (request.Amount > 0)
        {
            var topUpDesc = request.Description ?? $"شارژ کیف پولِ {customer.PersianName}";
            await WalletService.TopUpAsync(
                _dbContext,
                wallet,
                request.Amount,
                topUpDesc,
                cancellationToken);

            if (_accountingService is not null)
            {
                var latestTxId = await _dbContext.WalletTransactions
                    .AsNoTracking()
                    .Where(t => t.WalletId == wallet.Id && t.Type == WalletTransactionType.TopUp)
                    .OrderByDescending(t => t.CreatedAt)
                    .Select(t => t.Id)
                    .FirstOrDefaultAsync(cancellationToken);

                await _accountingService.PostWalletTopUpAsync(
                    latestTxId,
                    request.Amount,
                    request.PaymentMethod,
                    topUpDesc,
                    cancellationToken);
            }
        }
        else
        {
            var debitAmount = -request.Amount;
            var debitDesc = string.IsNullOrWhiteSpace(request.Description)
                ? $"اصلاح دستی کیف پولِ {customer.PersianName}"
                : request.Description.Trim();

            var netCashbackPool = Math.Max(0m, await _dbContext.WalletTransactions
                .AsNoTracking()
                .Where(t => t.WalletId == wallet.Id && t.Type == WalletTransactionType.Cashback)
                .SumAsync(t => (decimal?)t.Amount, cancellationToken) ?? 0m);

            var cashbackPortion = Math.Min(debitAmount, netCashbackPool);
            var regularPortion = debitAmount - cashbackPortion;

            Guid lastTxId = Guid.Empty;
            if (cashbackPortion > 0m)
            {
                wallet.Debit(cashbackPortion);
                var cashbackTx = new WalletTransaction(
                    wallet.Id,
                    WalletTransactionType.Cashback,
                    -cashbackPortion,
                    wallet.Balance,
                    debitDesc);
                _dbContext.WalletTransactions.Add(cashbackTx);
                lastTxId = cashbackTx.Id;
            }

            if (regularPortion > 0m)
            {
                wallet.Debit(regularPortion);
                var adjTx = new WalletTransaction(
                    wallet.Id,
                    WalletTransactionType.Adjustment,
                    -regularPortion,
                    wallet.Balance,
                    debitDesc);
                _dbContext.WalletTransactions.Add(adjTx);
                lastTxId = adjTx.Id;
            }

            await _dbContext.SaveChangesAsync(cancellationToken);

            if (_accountingService is not null)
            {
                await _accountingService.PostWalletAdjustmentAsync(
                    lastTxId,
                    -debitAmount,
                    debitDesc,
                    cancellationToken);
            }
        }

        // Fresh load so the response matches what is actually stored.
        var reloaded = await _dbContext.CustomerWallets
            .AsNoTracking()
            .FirstAsync(walletEntry => walletEntry.CustomerId == customer.Id, cancellationToken);
        var records = await _dbContext.WalletTransactions
            .AsNoTracking()
            .Where(record => record.WalletId == reloaded.Id)
            .OrderByDescending(record => record.CreatedAt)
            .Take(50)
            .Select(record => new AdminWalletMovementDto(
                record.Id,
                record.Type,
                record.Amount,
                record.BalanceAfter,
                record.Description,
                record.OrderId,
                record.CreatedAt))
            .ToListAsync(cancellationToken);

        return new AdminCustomerWalletDto(
            customer.Id,
            customer.PersianName,
            customer.PhoneNumber,
            reloaded.Balance,
            records);
    }
}
