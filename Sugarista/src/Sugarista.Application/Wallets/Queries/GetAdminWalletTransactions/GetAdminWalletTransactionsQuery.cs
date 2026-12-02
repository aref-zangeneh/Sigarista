using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Common.Extensions;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Common.Models;
using Sugarista.Application.Common.Text;
using Sugarista.Domain.Entities;

namespace Sugarista.Application.Wallets.Queries.GetAdminWalletTransactions;

public record AdminGlobalWalletTransactionDto(
    Guid Id,
    Guid WalletId,
    Guid CustomerId,
    string CustomerName,
    string PhoneNumber,
    WalletTransactionType Type,
    decimal Amount,
    decimal BalanceAfter,
    string Description,
    Guid? OrderId,
    string? OrderTrackingCode,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset CreatedAt,
    string? OrderChannel = null,
    string? CreatedBy = null);

public record GetAdminWalletTransactionsQuery(
    int Page = 1,
    int PageSize = 30,
    Guid? CustomerId = null,
    WalletTransactionType? Type = null,
    string? Direction = null,
    string? Search = null,
    DateTimeOffset? FromDate = null,
    DateTimeOffset? ToDate = null,
    decimal? MinAmount = null,
    decimal? MaxAmount = null,
    string? Channel = null) : IRequest<PaginatedList<AdminGlobalWalletTransactionDto>>;

public class GetAdminWalletTransactionsQueryHandler
    : IRequestHandler<GetAdminWalletTransactionsQuery, PaginatedList<AdminGlobalWalletTransactionDto>>
{
    private readonly IApplicationDbContext _dbContext;

    public GetAdminWalletTransactionsQueryHandler(IApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<PaginatedList<AdminGlobalWalletTransactionDto>> Handle(
        GetAdminWalletTransactionsQuery request,
        CancellationToken cancellationToken)
    {
        var pagination = new PaginationQuery(request.Page, request.PageSize, request.Search);

        var query = _dbContext.WalletTransactions
            .AsNoTracking()
            .Include(t => t.Wallet)
                .ThenInclude(w => w.Customer)
            .Include(t => t.Order)
            .AsQueryable();

        if (request.CustomerId.HasValue && request.CustomerId.Value != Guid.Empty)
        {
            query = query.Where(t => t.Wallet.CustomerId == request.CustomerId.Value);
        }

        if (request.Type.HasValue)
        {
            query = query.Where(t => t.Type == request.Type.Value);
        }

        var direction = (request.Direction ?? string.Empty).Trim().ToLowerInvariant();
        if (direction == "in")
        {
            query = query.Where(t => t.Amount > 0m);
        }
        else if (direction == "out")
        {
            query = query.Where(t => t.Amount < 0m);
        }

        if (request.FromDate.HasValue)
        {
            query = query.Where(t => t.CreatedAt >= request.FromDate.Value);
        }

        if (request.ToDate.HasValue)
        {
            query = query.Where(t => t.CreatedAt <= request.ToDate.Value);
        }

        if (request.MinAmount.HasValue)
        {
            var minAbs = Math.Abs(request.MinAmount.Value);
            query = query.Where(t => t.Amount >= minAbs || t.Amount <= -minAbs);
        }

        if (request.MaxAmount.HasValue)
        {
            var maxAbs = Math.Abs(request.MaxAmount.Value);
            query = query.Where(t => t.Amount <= maxAbs && t.Amount >= -maxAbs);
        }

        if (!string.IsNullOrWhiteSpace(request.Channel) &&
            Enum.TryParse<OrderChannel>(request.Channel, true, out var channelFilter))
        {
            query = query.Where(t => t.Order != null && t.Order.Channel == channelFilter);
        }

        if (!string.IsNullOrWhiteSpace(pagination.Search))
        {
            var rawSearch = (DigitNormalizer.ToEnglishDigits(pagination.Search) ?? pagination.Search).Trim();
            var normalizedPersian = rawSearch
                .Replace('ي', 'ی')
                .Replace('ك', 'ک')
                .ToLowerInvariant();
            var normalizedArabic = normalizedPersian
                .Replace('ی', 'ي')
                .Replace('ک', 'ك');
            var digitsOnly = new string(rawSearch.Where(char.IsAsciiDigit).ToArray());
            var phoneTail = digitsOnly.StartsWith("98") && digitsOnly.Length > 2
                ? digitsOnly[2..]
                : digitsOnly.StartsWith('0') && digitsOnly.Length > 1
                    ? digitsOnly[1..]
                    : digitsOnly;

            query = query.Where(t =>
                t.Description.ToLower().Contains(normalizedPersian) ||
                t.Description.ToLower().Contains(normalizedArabic) ||
                t.Wallet.Customer.PersianName.ToLower().Contains(normalizedPersian) ||
                t.Wallet.Customer.PersianName.ToLower().Contains(normalizedArabic) ||
                t.Wallet.Customer.PhoneNumber.Contains(normalizedPersian) ||
                (digitsOnly.Length >= 2 && t.Wallet.Customer.PhoneNumber.Contains(digitsOnly)) ||
                (phoneTail.Length >= 2 && t.Wallet.Customer.PhoneNumber.Contains(phoneTail)) ||
                (t.Order != null && t.Order.TrackingCode.ToLower().Contains(normalizedPersian)));
        }

        return await query
            .OrderByDescending(t => t.CreatedAt)
            .Select(t => new AdminGlobalWalletTransactionDto(
                t.Id,
                t.WalletId,
                t.Wallet.CustomerId,
                t.Wallet.Customer.PersianName,
                t.Wallet.Customer.PhoneNumber,
                t.Type,
                t.Amount,
                t.BalanceAfter,
                t.Description,
                t.OrderId,
                t.Order != null ? t.Order.TrackingCode : null,
                t.ExpiresAt,
                t.CreatedAt,
                t.Order != null ? t.Order.Channel.ToString() : null,
                t.CreatedBy))
            .ToPaginatedListAsync(pagination, cancellationToken);
    }
}
