using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Sms;
using Sugarista.Domain.Entities;

namespace Sugarista.Application.Hr.Services;

public sealed record BaristaKpiPayrollSummaryDto(
    Guid EmployeeId,
    string EmployeeName,
    string Position,
    int ShamsiYear,
    int ShamsiMonth,
    string ShamsiMonthLabel,
    DateOnly RangeStart,
    DateOnly RangeEnd,
    int BaseKpiScore,
    int TotalRewardPoints,
    int TotalPenaltyPoints,
    int FinalScore,
    string PerformanceTier,
    decimal BonusTierMultiplierPercent,
    decimal BaseSalary,
    decimal WorkedHours,
    decimal OvertimeHours,
    decimal OvertimePay,
    int ShiftsWorked,
    int LateCount,
    int CompletedChecklistsCount,
    decimal WasteTotalCost,
    decimal WastePercentOfSales,
    decimal AllowedWastePercent,
    decimal AttributedSalesTotal,
    decimal MonthlySalesTarget,
    decimal UpsellSalesTotal,
    decimal UpsellCommissionAmount,
    decimal ExcessSalesBonusAmount,
    decimal TotalSalesCommission,
    decimal KpiBonusPoolAmount,
    decimal EarnedKpiBonus,
    decimal DirectRewardAmount,
    decimal RawPenaltyAmount,
    decimal MaxPenaltyCapAmount,
    decimal CappedPenaltyAmount,
    decimal NetPayable);

public sealed class BaristaKpiCalculationService
{
    private static readonly TimeSpan TehranOffset = TimeSpan.FromHours(3.5);
    private static readonly PersianCalendar Persian = new();
    private static readonly string[] PersianMonths =
    [
        "", "فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور",
        "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند"
    ];

    private readonly IApplicationDbContext _dbContext;
    private readonly IMaintenanceSmsSender? _smsSender;
    private readonly ISmsAutomationGuard? _automationGuard;

    public BaristaKpiCalculationService(
        IApplicationDbContext dbContext,
        IMaintenanceSmsSender? smsSender = null,
        ISmsAutomationGuard? automationGuard = null)
    {
        _dbContext = dbContext;
        _smsSender = smsSender;
        _automationGuard = automationGuard;
    }

    public async Task<KpiSettings> GetOrCreateSettingsAsync(CancellationToken ct = default)
    {
        var settings = await _dbContext.KpiSettings.FirstOrDefaultAsync(ct);
        if (settings is not null)
        {
            return settings;
        }

        settings = KpiSettings.CreateDefault();
        _dbContext.KpiSettings.Add(settings);
        await _dbContext.SaveChangesAsync(ct);
        return settings;
    }

    public static (int Year, int Month, DateOnly StartDate, DateOnly EndDate, string Label) ResolveShamsiMonthRange(
        int? shamsiYear,
        int? shamsiMonth)
    {
        var tehranNow = DateTimeOffset.UtcNow.ToOffset(TehranOffset).DateTime;
        var y = shamsiYear is >= 1390 and <= 1500 ? shamsiYear.Value : Persian.GetYear(tehranNow);
        var m = shamsiMonth is >= 1 and <= 12 ? shamsiMonth.Value : Persian.GetMonth(tehranNow);

        var startDt = Persian.ToDateTime(y, m, 1, 0, 0, 0, 0);
        var nextY = m == 12 ? y + 1 : y;
        var nextM = m == 12 ? 1 : m + 1;
        var endExclusiveDt = Persian.ToDateTime(nextY, nextM, 1, 0, 0, 0, 0);

        return (
            y,
            m,
            DateOnly.FromDateTime(startDt),
            DateOnly.FromDateTime(endExclusiveDt.AddDays(-1)),
            $"{PersianMonths[m]} {y}");
    }

    /// <summary>
    /// Computes the complete transparent KPI score + monthly payroll breakdown
    /// for a single employee in the given Shamsi month.
    /// </summary>
    public async Task<BaristaKpiPayrollSummaryDto> CalculateMonthlySummaryAsync(
        Employee employee,
        int? shamsiYear,
        int? shamsiMonth,
        CancellationToken ct = default)
    {
        var settings = await GetOrCreateSettingsAsync(ct);
        var (y, m, startDate, endDate, monthLabel) = ResolveShamsiMonthRange(shamsiYear, shamsiMonth);

        var startUtc = new DateTimeOffset(startDate.ToDateTime(TimeOnly.MinValue), TehranOffset).ToUniversalTime();
        var endUtc = new DateTimeOffset(endDate.AddDays(1).ToDateTime(TimeOnly.MinValue), TehranOffset).ToUniversalTime();

        // 1. Active Pay Plan
        var payPlan = await _dbContext.EmployeePayPlans
            .AsNoTracking()
            .Where(p => p.EmployeeId == employee.Id && p.IsActive)
            .OrderByDescending(p => p.CreatedAt)
            .FirstOrDefaultAsync(ct);

        // 2. Work logs & Punches in month
        var punches = await _dbContext.PunchAttendances
            .AsNoTracking()
            .Where(p => p.EmployeeId == employee.Id && p.WorkDate >= startDate && p.WorkDate <= endDate)
            .ToListAsync(ct);

        var workLogs = await _dbContext.EmployeeWorkLogs
            .AsNoTracking()
            .Where(w => w.EmployeeId == employee.Id && w.WorkDate >= startDate && w.WorkDate <= endDate)
            .ToListAsync(ct);

        var workedMinutesFromPunches = punches.Sum(p => p.WorkedMinutes);
        var workedHoursFromLogs = workLogs.Sum(w => w.WorkedHours + w.OvertimeHours);
        var workedHours = workedHoursFromLogs > 0
            ? workedHoursFromLogs
            : Math.Round(workedMinutesFromPunches / 60m, 2);
        var overtimeHours = workLogs.Sum(w => w.OvertimeHours);
        var shiftsWorked = Math.Max(punches.Count, workLogs.Sum(w => w.ShiftCount));

        var baseSalary = payPlan is null
            ? 0m
            : payPlan.Kind switch
            {
                PayPlanKind.Monthly => payPlan.SalaryAmount,
                PayPlanKind.Hourly => Math.Round(payPlan.HourlyRate * workedHours, 0),
                PayPlanKind.HourlyPlusCommission => Math.Round(payPlan.HourlyRate * workedHours, 0),
                PayPlanKind.ShiftBased => Math.Round(payPlan.ShiftRate * shiftsWorked, 0),
                PayPlanKind.MonthlyPlusCommission => payPlan.SalaryAmount,
                PayPlanKind.CommissionOnly => 0m,
                _ => payPlan.SalaryAmount,
            };

        var hourlyEquivalent = payPlan is null
            ? 0m
            : payPlan.HourlyRate > 0
                ? payPlan.HourlyRate
                : (payPlan.SalaryAmount > 0 ? payPlan.SalaryAmount / 192m : 0m);
        var overtimeMultiplier = payPlan?.OvertimeMultiplier > 0 ? payPlan.OvertimeMultiplier : 1.4m;
        var overtimePay = Math.Round(overtimeHours * hourlyEquivalent * overtimeMultiplier, 0);

        // 3. KPI Logs (only non-overridden count toward score & financials)
        var kpiLogs = await _dbContext.KpiLogEntries
            .AsNoTracking()
            .Where(k => k.EmployeeId == employee.Id &&
                        k.OccurredDate >= startDate &&
                        k.OccurredDate <= endDate &&
                        !k.IsOverridden)
            .ToListAsync(ct);

        var rewardPoints = kpiLogs.Where(k => k.Type == KpiRuleType.Reward).Sum(k => Math.Abs(k.ScoreImpact));
        var penaltyPoints = kpiLogs.Where(k => k.Type == KpiRuleType.Penalty).Sum(k => Math.Abs(k.ScoreImpact));
        var finalScore = Math.Max(0, settings.BaseKpiScore + rewardPoints - penaltyPoints);

        var (tierLabel, tierMultiplierPct) = ResolvePerformanceTier(finalScore);

        var kpiBonusPool = settings.KpiBonusPoolFixedAmount > 0
            ? settings.KpiBonusPoolFixedAmount
            : Math.Round(baseSalary * (settings.KpiBonusPoolPercent / 100m), 0);

        var earnedKpiBonus = Math.Round(kpiBonusPool * (tierMultiplierPct / 100m), 0);
        var directRewardAmount = kpiLogs.Where(k => k.Type == KpiRuleType.Reward).Sum(k => k.AmountImpact);
        var rawPenaltyAmount = kpiLogs.Where(k => k.Type == KpiRuleType.Penalty).Sum(k => k.AmountImpact);

        var maxPenaltyCap = baseSalary > 0
            ? Math.Round(baseSalary * (settings.MaxPenaltyCapPercent / 100m), 0)
            : rawPenaltyAmount;
        var cappedPenaltyAmount = Math.Min(rawPenaltyAmount, maxPenaltyCap);

        var lateCount = kpiLogs.Count(k => k.Source == KpiLogSource.AutoLate);

        // 4. Checklists & Waste
        var completedChecklists = await _dbContext.ShiftChecklistLogs
            .AsNoTracking()
            .CountAsync(c =>
                c.EmployeeId == employee.Id &&
                c.WorkDate >= startDate &&
                c.WorkDate <= endDate &&
                c.IsCompleted,
                ct);

        var wasteCost = await _dbContext.DailyWasteLogs
            .AsNoTracking()
            .Where(w => w.EmployeeId == employee.Id && w.WorkDate >= startDate && w.WorkDate <= endDate)
            .SumAsync(w => (decimal?)w.EstimatedCost, ct) ?? 0m;

        // 5. Sales & Upsell Commission (attributed via Order.ServedByAdminUserId == Employee.AdminUserId)
        var attributedSales = 0m;
        var upsellSales = 0m;
        if (employee.AdminUserId is { } adminUid)
        {
            var upsellCatIds = ParseGuidSet(settings.UpsellCategoryIdsJson);

            var orders = await _dbContext.Orders
                .AsNoTracking()
                .Where(o =>
                    o.ServedByAdminUserId == adminUid &&
                    o.Status == OrderStatus.Paid &&
                    o.CreatedAt >= startUtc &&
                    o.CreatedAt < endUtc)
                .Select(o => new
                {
                    o.Id,
                    o.TotalAmount,
                })
                .ToListAsync(ct);

            attributedSales = orders.Sum(o => o.TotalAmount);

            if (upsellCatIds.Count > 0 && orders.Count > 0)
            {
                var orderIds = orders.Select(o => o.Id).ToList();
                var upsellLines = await _dbContext.OrderLines
                    .AsNoTracking()
                    .Where(l => orderIds.Contains(l.OrderId))
                    .Join(
                        _dbContext.MenuItems.AsNoTracking(),
                        l => l.MenuItemId,
                        mi => mi.Id,
                        (l, mi) => new { mi.CategoryId, l.UnitPrice, l.Quantity })
                    .Where(x => upsellCatIds.Contains(x.CategoryId))
                    .ToListAsync(ct);

                upsellSales = upsellLines.Sum(x => x.UnitPrice * x.Quantity);
            }
        }

        var upsellCommission = Math.Round(upsellSales * (settings.UpsellCommissionPercent / 100m), 0);
        var excessSalesBonus = settings.MonthlySalesTarget > 0 && attributedSales > settings.MonthlySalesTarget
            ? Math.Round((attributedSales - settings.MonthlySalesTarget) * (settings.SalesExcessBonusPercent / 100m), 0)
            : 0m;
        var totalSalesCommission = upsellCommission + excessSalesBonus;

        var wastePercentOfSales = attributedSales > 0
            ? Math.Round((wasteCost / attributedSales) * 100m, 2)
            : 0m;

        var netPayable = Math.Max(
            0m,
            baseSalary + overtimePay + earnedKpiBonus + directRewardAmount + totalSalesCommission - cappedPenaltyAmount);

        return new BaristaKpiPayrollSummaryDto(
            EmployeeId: employee.Id,
            EmployeeName: employee.PersianName,
            Position: employee.Position,
            ShamsiYear: y,
            ShamsiMonth: m,
            ShamsiMonthLabel: monthLabel,
            RangeStart: startDate,
            RangeEnd: endDate,
            BaseKpiScore: settings.BaseKpiScore,
            TotalRewardPoints: rewardPoints,
            TotalPenaltyPoints: penaltyPoints,
            FinalScore: finalScore,
            PerformanceTier: tierLabel,
            BonusTierMultiplierPercent: tierMultiplierPct,
            BaseSalary: baseSalary,
            WorkedHours: workedHours,
            OvertimeHours: overtimeHours,
            OvertimePay: overtimePay,
            ShiftsWorked: shiftsWorked,
            LateCount: lateCount,
            CompletedChecklistsCount: completedChecklists,
            WasteTotalCost: wasteCost,
            WastePercentOfSales: wastePercentOfSales,
            AllowedWastePercent: settings.AllowedWastePercent,
            AttributedSalesTotal: attributedSales,
            MonthlySalesTarget: settings.MonthlySalesTarget,
            UpsellSalesTotal: upsellSales,
            UpsellCommissionAmount: upsellCommission,
            ExcessSalesBonusAmount: excessSalesBonus,
            TotalSalesCommission: totalSalesCommission,
            KpiBonusPoolAmount: kpiBonusPool,
            EarnedKpiBonus: earnedKpiBonus,
            DirectRewardAmount: directRewardAmount,
            RawPenaltyAmount: rawPenaltyAmount,
            MaxPenaltyCapAmount: maxPenaltyCap,
            CappedPenaltyAmount: cappedPenaltyAmount,
            NetPayable: netPayable);
    }

    /// <summary>
    /// Automatically checks if a punch-in exceeded the employee's scheduled shift start
    /// plus <c>GracePeriodMinutes</c>, and if so logs an idempotent AutoLate penalty + notification.
    /// </summary>
    public async Task EvaluatePunchInLatenessAsync(
        Employee employee,
        PunchAttendance punch,
        CancellationToken ct = default)
    {
        var settings = await GetOrCreateSettingsAsync(ct);
        if (settings.LatePenaltyScore == 0 && settings.LatePenaltyAmount == 0)
        {
            return;
        }

        var refKey = $"late:{punch.Id}";
        if (await _dbContext.KpiLogEntries.AnyAsync(k => k.ReferenceKey == refKey, ct))
        {
            return;
        }

        if (!punch.PunchInAt.HasValue)
        {
            return;
        }

        var persianWeekday = ((int)punch.WorkDate.DayOfWeek - (int)DayOfWeek.Saturday + 7) % 7;
        var shiftPlan = await _dbContext.EmployeeShiftPlans
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.EmployeeId == employee.Id && s.Weekday == persianWeekday, ct);

        if (shiftPlan is null)
        {
            return;
        }

        var punchInTehran = punch.PunchInAt.Value.ToOffset(TehranOffset);
        var scheduledStart = punch.WorkDate.ToDateTime(shiftPlan.StartTime);
        var deadline = scheduledStart.AddMinutes(settings.GracePeriodMinutes);

        if (punchInTehran.DateTime <= deadline)
        {
            return;
        }

        var lateMinutes = (int)Math.Ceiling((punchInTehran.DateTime - scheduledStart).TotalMinutes);
        var reason = $"تأخیر خودکار در ورود به شیفت: ساعت مقرر {shiftPlan.StartTime:HH:mm}، ورود ثبت‌شده {punchInTehran:HH:mm} ({lateMinutes} دقیقه تأخیر؛ ارفاق {settings.GracePeriodMinutes} دقیقه).";

        var entry = KpiLogEntry.Create(
            employeeId: employee.Id,
            ruleId: null,
            type: KpiRuleType.Penalty,
            category: KpiCategory.Discipline,
            title: "تأخیر در ورود به شیفت",
            scoreImpact: settings.LatePenaltyScore,
            amountImpact: settings.LatePenaltyAmount,
            occurredDate: punch.WorkDate,
            reason: reason,
            attachmentUrl: null,
            source: KpiLogSource.AutoLate,
            referenceKey: refKey,
            recordedByAdminUserId: null,
            recordedByName: "سیستم حضور و غیاب");

        _dbContext.KpiLogEntries.Add(entry);
        await NotifyEmployeeAsync(
            employee,
            "ثبت خودکار تأخیر در ورود",
            reason,
            StaffNotificationKind.KpiPenalty,
            trySms: _automationGuard?.IsAllowed(SmsAutomationKey.BaristaKpiAutoLate) == true,
            ct,
            SmsAutomationSources.BaristaKpiAutoLate);
    }

    public async Task NotifyEmployeeAsync(
        Employee employee,
        string title,
        string message,
        StaffNotificationKind kind,
        bool trySms,
        CancellationToken ct = default,
        string? smsSourceAction = null)
    {
        var smsSent = false;
        if (trySms && _smsSender is not null && !string.IsNullOrWhiteSpace(employee.PhoneNumber))
        {
            try
            {
                await _smsSender.SendAsync(
                    employee.PhoneNumber,
                    $"شوگریستا | {title}\n{message}",
                    smsSourceAction ?? SmsAutomationSources.BaristaKpiManualLog,
                    ct);
                smsSent = true;
            }
            catch
            {
                // Non-blocking: in-app notification is still persisted
            }
        }

        _dbContext.StaffNotifications.Add(StaffNotification.Create(
            employee.Id,
            title,
            message,
            kind,
            smsSent));
    }

    public static (string TierLabel, decimal BonusMultiplierPercent) ResolvePerformanceTier(int finalScore) =>
        finalScore switch
        {
            >= 90 => ("عالی (۱۰۰٪ صندوق پاداش)", 100m),
            >= 75 => ("خوب (۷۵٪ صندوق پاداش)", 75m),
            >= 60 => ("متوسط (۵۰٪ صندوق پاداش)", 50m),
            _ => ("نیاز به بهبود (۰٪ صندوق پاداش)", 0m),
        };

    private static HashSet<Guid> ParseGuidSet(string? json)
    {
        var set = new HashSet<Guid>();
        if (string.IsNullOrWhiteSpace(json)) return set;
        try
        {
            var list = JsonSerializer.Deserialize<List<string>>(json);
            if (list is not null)
            {
                foreach (var item in list)
                {
                    if (Guid.TryParse(item, out var id))
                    {
                        set.Add(id);
                    }
                }
            }
        }
        catch
        {
            // ignore malformed JSON
        }
        return set;
    }
}
