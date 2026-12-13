using System.Globalization;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Domain.Entities;

namespace Sugarista.Application.Orders.Queries.GetAdminOrderVolumeTrends;

public sealed record GetAdminOrderVolumeTrendsQuery(string Granularity = "day")
    : IRequest<AdminOrderVolumeTrendsDto>;

public sealed record AdminOrderVolumePointDto(
    string Key,
    string Label,
    string FullLabel,
    int OrderCount,
    int PaidCount,
    decimal Revenue,
    bool IsCurrent);

public sealed record AdminOrderVolumeTrendsDto(
    string Granularity,
    string CurrentPeriodLabel,
    string PreviousPeriodLabel,
    int CurrentPeriodCount,
    int PreviousPeriodCount,
    decimal? ChangePercent,
    int TotalOrdersInRange,
    decimal AveragePerBucket,
    string PeakLabel,
    int PeakCount,
    IReadOnlyList<AdminOrderVolumePointDto> Points);

public sealed class GetAdminOrderVolumeTrendsQueryHandler
    : IRequestHandler<GetAdminOrderVolumeTrendsQuery, AdminOrderVolumeTrendsDto>
{
    private static readonly TimeSpan TehranOffset = TimeSpan.FromHours(3.5);
    private static readonly PersianCalendar Persian = new();
    private static readonly string[] PersianMonths =
    [
        "", "فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور",
        "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند"
    ];

    private readonly IApplicationDbContext _dbContext;

    public GetAdminOrderVolumeTrendsQueryHandler(IApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<AdminOrderVolumeTrendsDto> Handle(
        GetAdminOrderVolumeTrendsQuery request,
        CancellationToken cancellationToken)
    {
        var granularity = (request.Granularity ?? "day").Trim().ToLowerInvariant();
        if (granularity is not ("day" or "week" or "month" or "year"))
        {
            granularity = "day";
        }

        var nowUtc = DateTimeOffset.UtcNow;
        var nowTehran = nowUtc.ToOffset(TehranOffset).DateTime;

        var buckets = BuildBuckets(granularity, nowTehran);
        var earliestStartUtc = buckets.First().StartUtc;

        var rows = await _dbContext.Orders
            .AsNoTracking()
            .Where(o =>
                o.CreatedAt >= earliestStartUtc &&
                o.Status != OrderStatus.Cancelled &&
                o.Status != OrderStatus.Failed)
            .Select(o => new
            {
                o.CreatedAt,
                o.Status,
                o.TotalAmount,
            })
            .ToListAsync(cancellationToken);

        var points = new List<AdminOrderVolumePointDto>(buckets.Count);
        foreach (var bucket in buckets)
        {
            var count = 0;
            var paid = 0;
            var revenue = 0m;

            foreach (var row in rows)
            {
                if (row.CreatedAt >= bucket.StartUtc && row.CreatedAt < bucket.EndUtc)
                {
                    count++;
                    if (row.Status == OrderStatus.Paid)
                    {
                        paid++;
                        revenue += row.TotalAmount;
                    }
                }
            }

            points.Add(new AdminOrderVolumePointDto(
                bucket.Key,
                bucket.Label,
                bucket.FullLabel,
                count,
                paid,
                revenue,
                bucket.IsCurrent));
        }

        var current = points.LastOrDefault();
        var previous = points.Count >= 2 ? points[^2] : null;
        var currentCount = current?.OrderCount ?? 0;
        var previousCount = previous?.OrderCount ?? 0;

        decimal? changePercent = previousCount > 0
            ? Math.Round(((decimal)(currentCount - previousCount) / previousCount) * 100m, 1)
            : (currentCount > 0 ? 100m : 0m);

        var totalInRange = points.Sum(p => p.OrderCount);
        var avg = points.Count > 0 ? Math.Round((decimal)totalInRange / points.Count, 1) : 0m;
        var peak = points.OrderByDescending(p => p.OrderCount).FirstOrDefault();

        var (curLabel, prevLabel) = granularity switch
        {
            "week" => ("هفته جاری", "هفته قبل"),
            "month" => ("ماه جاری", "ماه قبل"),
            "year" => ("امسال", "پارسال"),
            _ => ("امروز", "دیروز"),
        };

        return new AdminOrderVolumeTrendsDto(
            Granularity: granularity,
            CurrentPeriodLabel: curLabel,
            PreviousPeriodLabel: prevLabel,
            CurrentPeriodCount: currentCount,
            PreviousPeriodCount: previousCount,
            ChangePercent: changePercent,
            TotalOrdersInRange: totalInRange,
            AveragePerBucket: avg,
            PeakLabel: peak?.FullLabel ?? "—",
            PeakCount: peak?.OrderCount ?? 0,
            Points: points);
    }

    private static List<TimeBucket> BuildBuckets(string granularity, DateTime nowTehran)
    {
        var list = new List<TimeBucket>();

        if (granularity == "day")
        {
            const int daysCount = 14;
            var todayStart = nowTehran.Date;
            for (var i = daysCount - 1; i >= 0; i--)
            {
                var startTehran = todayStart.AddDays(-i);
                var endTehran = startTehran.AddDays(1);
                var py = Persian.GetYear(startTehran);
                var pm = Persian.GetMonth(startTehran);
                var pd = Persian.GetDayOfMonth(startTehran);
                var monthName = PersianMonths[pm];
                list.Add(new TimeBucket(
                    Key: $"{py:D4}-{pm:D2}-{pd:D2}",
                    Label: $"{pd} {monthName}",
                    FullLabel: $"{pd} {monthName} {py}",
                    StartUtc: ToUtc(startTehran),
                    EndUtc: ToUtc(endTehran),
                    IsCurrent: i == 0));
            }

            return list;
        }

        if (granularity == "week")
        {
            const int weeksCount = 12;
            var daysSinceSaturday = ((int)nowTehran.DayOfWeek - (int)DayOfWeek.Saturday + 7) % 7;
            var thisWeekStart = nowTehran.Date.AddDays(-daysSinceSaturday);
            for (var i = weeksCount - 1; i >= 0; i--)
            {
                var startTehran = thisWeekStart.AddDays(-7 * i);
                var endTehran = startTehran.AddDays(7);
                var endDisplay = endTehran.AddDays(-1);
                var pm1 = Persian.GetMonth(startTehran);
                var pd1 = Persian.GetDayOfMonth(startTehran);
                var pm2 = Persian.GetMonth(endDisplay);
                var pd2 = Persian.GetDayOfMonth(endDisplay);
                var py2 = Persian.GetYear(endDisplay);
                list.Add(new TimeBucket(
                    Key: startTehran.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    Label: $"{pd1} {PersianMonths[pm1]}",
                    FullLabel: $"هفته {pd1} {PersianMonths[pm1]} تا {pd2} {PersianMonths[pm2]} {py2}",
                    StartUtc: ToUtc(startTehran),
                    EndUtc: ToUtc(endTehran),
                    IsCurrent: i == 0));
            }

            return list;
        }

        if (granularity == "month")
        {
            const int monthsCount = 12;
            var curYear = Persian.GetYear(nowTehran);
            var curMonth = Persian.GetMonth(nowTehran);

            for (var i = monthsCount - 1; i >= 0; i--)
            {
                var (y, m) = SubtractPersianMonths(curYear, curMonth, i);
                var (ny, nm) = AddPersianMonths(y, m, 1);
                var startTehran = Persian.ToDateTime(y, m, 1, 0, 0, 0, 0);
                var endTehran = Persian.ToDateTime(ny, nm, 1, 0, 0, 0, 0);
                list.Add(new TimeBucket(
                    Key: $"{y:D4}-{m:D2}",
                    Label: PersianMonths[m],
                    FullLabel: $"{PersianMonths[m]} {y}",
                    StartUtc: ToUtc(startTehran),
                    EndUtc: ToUtc(endTehran),
                    IsCurrent: i == 0));
            }

            return list;
        }

        // granularity == "year" (last 4 Shamsi years)
        const int yearsCount = 4;
        var currentPersianYear = Persian.GetYear(nowTehran);
        for (var i = yearsCount - 1; i >= 0; i--)
        {
            var y = currentPersianYear - i;
            var startTehran = Persian.ToDateTime(y, 1, 1, 0, 0, 0, 0);
            var endTehran = Persian.ToDateTime(y + 1, 1, 1, 0, 0, 0, 0);
            list.Add(new TimeBucket(
                Key: y.ToString(CultureInfo.InvariantCulture),
                Label: y.ToString(CultureInfo.InvariantCulture),
                FullLabel: $"سال {y}",
                StartUtc: ToUtc(startTehran),
                EndUtc: ToUtc(endTehran),
                IsCurrent: i == 0));
        }

        return list;
    }

    private static DateTimeOffset ToUtc(DateTime tehranLocal) =>
        new DateTimeOffset(DateTime.SpecifyKind(tehranLocal, DateTimeKind.Unspecified), TehranOffset).ToUniversalTime();

    private static (int Year, int Month) SubtractPersianMonths(int year, int month, int subtract)
    {
        var total = (year * 12 + (month - 1)) - subtract;
        return (total / 12, (total % 12) + 1);
    }

    private static (int Year, int Month) AddPersianMonths(int year, int month, int add)
    {
        var total = (year * 12 + (month - 1)) + add;
        return (total / 12, (total % 12) + 1);
    }

    private sealed record TimeBucket(
        string Key,
        string Label,
        string FullLabel,
        DateTimeOffset StartUtc,
        DateTimeOffset EndUtc,
        bool IsCurrent);
}
