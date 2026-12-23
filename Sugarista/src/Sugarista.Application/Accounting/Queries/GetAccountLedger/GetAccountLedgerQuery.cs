namespace Sugarista.Application.Accounting.Queries.GetAccountLedger;

public record GetAccountLedgerQuery(
    Guid AccountId,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null) : IRequest<AccountLedgerDto>;

public record AccountLedgerDto(
    Guid AccountId,
    string Code,
    string NamePersian,
    string Type,
    decimal OpeningBalance,
    decimal TotalDebit,
    decimal TotalCredit,
    decimal ClosingBalance,
    IReadOnlyCollection<AccountLedgerLineDto> Lines);

public record AccountLedgerLineDto(
    Guid JournalEntryId,
    string ReferenceNumber,
    DateOnly EntryDate,
    string SourceType,
    string Description,
    decimal Debit,
    decimal Credit,
    decimal RunningBalance);

public class GetAccountLedgerQueryHandler : IRequestHandler<GetAccountLedgerQuery, AccountLedgerDto>
{
    private readonly IApplicationDbContext _dbContext;

    public GetAccountLedgerQueryHandler(IApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<AccountLedgerDto> Handle(
        GetAccountLedgerQuery request,
        CancellationToken cancellationToken)
    {
        var account = await _dbContext.Accounts
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == request.AccountId, cancellationToken)
            ?? throw new KeyNotFoundException("حساب موردنظر یافت نشد.");

        decimal openingBalance = 0m;
        if (request.FromDate.HasValue)
        {
            var priorTotals = await _dbContext.JournalLines
                .AsNoTracking()
                .Where(l =>
                    l.JournalEntry.IsPosted &&
                    l.AccountId == account.Id &&
                    l.JournalEntry.EntryDate < request.FromDate.Value)
                .GroupBy(_ => 1)
                .Select(g => new
                {
                    Debit = g.Sum(l => l.Debit),
                    Credit = g.Sum(l => l.Credit),
                })
                .FirstOrDefaultAsync(cancellationToken);

            openingBalance = AccountingLedgerHelper.SignedBalance(
                account.Type,
                priorTotals?.Debit ?? 0m,
                priorTotals?.Credit ?? 0m);
        }

        var query = _dbContext.JournalLines
            .AsNoTracking()
            .Where(l => l.JournalEntry.IsPosted && l.AccountId == account.Id);

        if (request.FromDate.HasValue)
        {
            query = query.Where(l => l.JournalEntry.EntryDate >= request.FromDate.Value);
        }

        if (request.ToDate.HasValue)
        {
            query = query.Where(l => l.JournalEntry.EntryDate <= request.ToDate.Value);
        }

        var rawLines = await query
            .OrderBy(l => l.JournalEntry.EntryDate)
            .ThenBy(l => l.JournalEntry.ReferenceNumber)
            .Select(l => new
            {
                l.JournalEntryId,
                l.JournalEntry.ReferenceNumber,
                l.JournalEntry.EntryDate,
                SourceType = l.JournalEntry.SourceType.ToString(),
                Description = l.Description ?? l.JournalEntry.Description,
                l.Debit,
                l.Credit,
            })
            .ToListAsync(cancellationToken);

        var running = openingBalance;
        var ledgerLines = new List<AccountLedgerLineDto>(rawLines.Count);
        foreach (var line in rawLines)
        {
            running += AccountingLedgerHelper.SignedBalance(account.Type, line.Debit, line.Credit);
            ledgerLines.Add(new AccountLedgerLineDto(
                line.JournalEntryId,
                line.ReferenceNumber,
                line.EntryDate,
                line.SourceType,
                line.Description,
                line.Debit,
                line.Credit,
                running));
        }

        var totalDebit = rawLines.Sum(l => l.Debit);
        var totalCredit = rawLines.Sum(l => l.Credit);

        return new AccountLedgerDto(
            account.Id,
            account.Code,
            account.NamePersian,
            account.Type.ToString(),
            openingBalance,
            totalDebit,
            totalCredit,
            running,
            ledgerLines);
    }
}
