using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;

namespace Sugarista.Application.Accounting.Queries.GetClosedPeriods;

public record GetClosedPeriodsQuery : IRequest<IReadOnlyCollection<ClosedPeriodDto>>;

public record ClosedPeriodDto(
    Guid JournalEntryId,
    string ReferenceNumber,
    DateOnly ClosingDate,
    DateTimeOffset? PostedAt,
    string Description,
    decimal NetProfitTransferred,
    bool IsReversed);

public class GetClosedPeriodsQueryHandler : IRequestHandler<GetClosedPeriodsQuery, IReadOnlyCollection<ClosedPeriodDto>>
{
    private readonly IApplicationDbContext _dbContext;

    public GetClosedPeriodsQueryHandler(IApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IReadOnlyCollection<ClosedPeriodDto>> Handle(
        GetClosedPeriodsQuery request,
        CancellationToken cancellationToken)
    {
        var entries = await _dbContext.JournalEntries
            .AsNoTracking()
            .Include(e => e.Lines)
                .ThenInclude(l => l.Account)
            .Where(e => e.IsPosted && e.SourceType == JournalSourceType.PeriodClosing)
            .OrderByDescending(e => e.EntryDate)
            .ThenByDescending(e => e.PostedAt)
            .ToListAsync(cancellationToken);

        if (entries.Count == 0)
        {
            return [];
        }

        var closingIds = entries.Select(e => e.Id).ToList();
        var reversedIds = await _dbContext.JournalEntries
            .AsNoTracking()
            .Where(e => e.IsPosted && e.SourceType == JournalSourceType.Reversal && e.SourceId != null && closingIds.Contains(e.SourceId.Value))
            .Select(e => e.SourceId!.Value)
            .ToListAsync(cancellationToken);

        return entries.Select(e =>
        {
            var retainedLine = e.Lines.FirstOrDefault(l => l.Account.Code == AccountingAccountCodes.RetainedEarnings);
            var netProfit = retainedLine is null ? 0m : retainedLine.Credit - retainedLine.Debit;
            return new ClosedPeriodDto(
                e.Id,
                e.ReferenceNumber,
                e.EntryDate,
                e.PostedAt,
                e.Description,
                netProfit,
                reversedIds.Contains(e.Id));
        }).ToList();
    }
}
