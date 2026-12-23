using Sugarista.Application.Accounting.Services;

namespace Sugarista.Application.Accounting.Queries.ListAccounts;

public record ListAccountsQuery(DateOnly? AsOfDate = null) : IRequest<IReadOnlyCollection<AccountSummaryDto>>;

public record AccountSummaryDto(
    Guid Id,
    string Code,
    string Name,
    string NamePersian,
    string Type,
    decimal Balance,
    bool IsSystem);

public class ListAccountsQueryHandler : IRequestHandler<ListAccountsQuery, IReadOnlyCollection<AccountSummaryDto>>
{
    private readonly IApplicationDbContext _dbContext;
    private readonly IAccountingService _accountingService;

    public ListAccountsQueryHandler(
        IApplicationDbContext dbContext,
        IAccountingService accountingService)
    {
        _dbContext = dbContext;
        _accountingService = accountingService;
    }

    public async Task<IReadOnlyCollection<AccountSummaryDto>> Handle(
        ListAccountsQuery request,
        CancellationToken cancellationToken)
    {
        await _accountingService.EnsureAccountsSeededAsync(cancellationToken);

        var balances = await AccountingLedgerHelper.GetAccountBalancesAsync(
            _dbContext,
            request.AsOfDate,
            cancellationToken);

        return balances.Values
            .OrderBy(entry => entry.Account.Code)
            .Select(entry => new AccountSummaryDto(
                entry.Account.Id,
                entry.Account.Code,
                entry.Account.Name,
                entry.Account.NamePersian,
                entry.Account.Type.ToString(),
                entry.Balance,
                entry.Account.IsSystem))
            .ToList();
    }
}
