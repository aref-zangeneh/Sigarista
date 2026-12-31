using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Sugarista.Api.Authorization;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Hr.Services;
using Sugarista.Application.Sms;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;

namespace Sugarista.Api.Controllers;

/// <summary>
/// Barista &amp; Staff KPI, Payroll Transparency Portal, Checklists, Waste Log &amp; Rules Engine.
/// - Staff/Barista read-only personal portal: <c>/api/admin/kpi/me</c> (requires <c>admin.hr.my-portal</c>)
/// - Admin KPI &amp; Payroll Hub: <c>/api/admin/kpi/*</c> (mutations strictly SuperAdmin-only)
/// </summary>
[Authorize]
[ApiController]
[Route("api/admin/kpi")]
public sealed class AdminBaristaKpiController : ControllerBase
{
    private static readonly TimeSpan TehranOffset = TimeSpan.FromHours(3.5);

    private readonly IApplicationDbContext _dbContext;
    private readonly BaristaKpiCalculationService _kpiService;
    private readonly ISmsAutomationGuard _automationGuard;

    public AdminBaristaKpiController(
        IApplicationDbContext dbContext,
        BaristaKpiCalculationService kpiService,
        ISmsAutomationGuard automationGuard)
    {
        _dbContext = dbContext;
        _kpiService = kpiService;
        _automationGuard = automationGuard;
    }

    // ══════════════════════════════════════════════════════════════════════════
    // 1. STAFF / BARISTA PERSONAL PORTAL (READ-ONLY PAYROLL & KPI + CHECKLISTS)
    // ══════════════════════════════════════════════════════════════════════════

    [HttpGet("me")]
    [RequirePermission(AdminPermissions.Hr.MyPortal)]
    public async Task<IActionResult> GetMyPortal(
        [FromQuery] int? year = null,
        [FromQuery] int? month = null,
        CancellationToken ct = default)
    {
        var employee = await ResolveCurrentEmployeeAsync(ct);
        if (employee is null)
        {
            return Ok(new
            {
                linked = false,
                message = "حساب کاربری شما هنوز به پرونده پرسنلی در «منابع انسانی» متصل نشده است. از مدیر کل بخواهید حساب شما را به پروفایل پرسنل متصل کند.",
            });
        }

        var summary = await _kpiService.CalculateMonthlySummaryAsync(employee, year, month, ct);
        var todayTehran = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TehranOffset).DateTime);

        var logs = await _dbContext.KpiLogEntries
            .AsNoTracking()
            .Where(l => l.EmployeeId == employee.Id &&
                        l.OccurredDate >= summary.RangeStart &&
                        l.OccurredDate <= summary.RangeEnd)
            .OrderByDescending(l => l.OccurredDate)
            .ThenByDescending(l => l.CreatedAt)
            .ToListAsync(ct);

        var todayChecklists = await _dbContext.ShiftChecklistLogs
            .AsNoTracking()
            .Where(c => c.EmployeeId == employee.Id && c.WorkDate == todayTehran)
            .ToListAsync(ct);

        var wasteLogs = await _dbContext.DailyWasteLogs
            .AsNoTracking()
            .Include(w => w.Ingredient)
            .Where(w => w.EmployeeId == employee.Id &&
                        w.WorkDate >= summary.RangeStart &&
                        w.WorkDate <= summary.RangeEnd)
            .OrderByDescending(w => w.WorkDate)
            .ThenByDescending(w => w.CreatedAt)
            .Take(30)
            .ToListAsync(ct);

        var notifications = await _dbContext.StaffNotifications
            .AsNoTracking()
            .Where(n => n.EmployeeId == employee.Id)
            .OrderByDescending(n => n.CreatedAt)
            .Take(20)
            .ToListAsync(ct);

        return Ok(new
        {
            linked = true,
            readOnly = !IsSuperAdmin(),
            todayDate = todayTehran.ToString("yyyy-MM-dd"),
            summary,
            logs = logs.Select(MapLogDto),
            todayChecklists = todayChecklists.Select(MapChecklistDto),
            wasteLogs = wasteLogs.Select(MapWasteDto),
            notifications = notifications.Select(n => new
            {
                id = n.Id,
                title = n.Title,
                message = n.Message,
                kind = n.Kind.ToString(),
                isRead = n.IsRead,
                createdAt = n.CreatedAt,
            }),
        });
    }

    [HttpPost("me/checklists")]
    [RequirePermission(AdminPermissions.Hr.MyPortal)]
    public async Task<IActionResult> SubmitMyChecklist(
        [FromBody] SubmitChecklistDto request,
        CancellationToken ct = default)
    {
        var employee = await ResolveCurrentEmployeeAsync(ct);
        if (employee is null)
        {
            return BadRequest(new { message = "حساب کاربری شما به پرونده پرسنلی متصل نیست." });
        }

        var workDate = request.WorkDate ?? DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TehranOffset).DateTime);
        var existing = await _dbContext.ShiftChecklistLogs
            .FirstOrDefaultAsync(c =>
                c.EmployeeId == employee.Id &&
                c.WorkDate == workDate &&
                c.ChecklistType == request.ChecklistType, ct);

        if (existing is not null)
        {
            existing.UpdateSubmission(
                request.ItemsJson ?? "[]",
                request.IsCompleted,
                request.PhotoUrl,
                request.Note,
                DateTimeOffset.UtcNow);
        }
        else
        {
            existing = ShiftChecklistLog.Create(
                employee.Id,
                workDate,
                request.ChecklistType,
                request.ItemsJson ?? "[]",
                request.IsCompleted,
                request.PhotoUrl,
                request.Note,
                ResolveCurrentAdminUserId(),
                DateTimeOffset.UtcNow);
            _dbContext.ShiftChecklistLogs.Add(existing);
        }

        await _dbContext.SaveChangesAsync(ct);
        return Ok(MapChecklistDto(existing));
    }

    [HttpPost("me/notifications/read")]
    [RequirePermission(AdminPermissions.Hr.MyPortal)]
    public async Task<IActionResult> MarkMyNotificationsRead(CancellationToken ct = default)
    {
        var employee = await ResolveCurrentEmployeeAsync(ct);
        if (employee is null) return Ok();

        var unread = await _dbContext.StaffNotifications
            .Where(n => n.EmployeeId == employee.Id && !n.IsRead)
            .ToListAsync(ct);

        foreach (var n in unread)
        {
            n.MarkRead();
        }

        await _dbContext.SaveChangesAsync(ct);
        return Ok(new { marked = unread.Count });
    }

    [HttpGet("me/unread-count")]
    [RequirePermission(AdminPermissions.Hr.MyPortal)]
    public async Task<IActionResult> GetMyUnreadCount(CancellationToken ct = default)
    {
        var employee = await ResolveCurrentEmployeeAsync(ct);
        if (employee is null) return Ok(new { unreadCount = 0 });

        var count = await _dbContext.StaffNotifications
            .AsNoTracking()
            .CountAsync(n => n.EmployeeId == employee.Id && !n.IsRead, ct);

        return Ok(new { unreadCount = count });
    }

    // ══════════════════════════════════════════════════════════════════════════
    // 2. ADMIN KPI & PAYROLL HUB (READ: KpiView | MUTATIONS: SUPERADMIN ONLY)
    // ══════════════════════════════════════════════════════════════════════════

    [HttpGet("leaderboard")]
    [RequirePermission(AdminPermissions.Hr.KpiView)]
    public async Task<IActionResult> GetLeaderboard(
        [FromQuery] int? year = null,
        [FromQuery] int? month = null,
        CancellationToken ct = default)
    {
        var employees = await _dbContext.Employees
            .AsNoTracking()
            .Where(e => e.IsActive)
            .OrderBy(e => e.PersianName)
            .ToListAsync(ct);

        var rows = new List<BaristaKpiPayrollSummaryDto>(employees.Count);
        foreach (var emp in employees)
        {
            rows.Add(await _kpiService.CalculateMonthlySummaryAsync(emp, year, month, ct));
        }

        var (y, m, start, end, label) = BaristaKpiCalculationService.ResolveShamsiMonthRange(year, month);
        return Ok(new
        {
            shamsiYear = y,
            shamsiMonth = m,
            shamsiMonthLabel = label,
            rangeStart = start,
            rangeEnd = end,
            canManage = IsSuperAdmin(),
            items = rows.OrderByDescending(r => r.FinalScore).ThenByDescending(r => r.AttributedSalesTotal),
        });
    }

    [HttpGet("settings")]
    [RequirePermission(AdminPermissions.Hr.KpiView)]
    public async Task<IActionResult> GetSettings(CancellationToken ct = default)
    {
        var s = await _kpiService.GetOrCreateSettingsAsync(ct);
        var categories = await _dbContext.Categories
            .AsNoTracking()
            .OrderBy(c => c.DisplayOrder)
            .Select(c => new { id = c.Id, name = c.Name })
            .ToListAsync(ct);

        return Ok(new
        {
            canManage = IsSuperAdmin(),
            settings = s,
            categories,
        });
    }

    [HttpPut("settings")]
    [RequirePermission(AdminPermissions.Hr.KpiManage)]
    public async Task<IActionResult> UpdateSettings([FromBody] UpdateKpiSettingsDto request, CancellationToken ct = default)
    {
        if (!IsSuperAdmin())
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "تغییر تنظیمات KPI فقط توسط ادمین کل مجاز است." });
        }

        var s = await _kpiService.GetOrCreateSettingsAsync(ct);
        s.Update(
            request.BaseKpiScore,
            request.KpiBonusPoolPercent,
            request.KpiBonusPoolFixedAmount,
            request.MaxPenaltyCapPercent,
            request.GracePeriodMinutes,
            request.AllowedWastePercent,
            request.LatePenaltyScore,
            request.LatePenaltyAmount,
            request.MissedChecklistPenaltyScore,
            request.LowWasteRewardScore,
            request.HighWastePenaltyScore,
            request.MonthlySalesTarget,
            request.SalesExcessBonusPercent,
            request.UpsellCommissionPercent,
            request.UpsellCategoryIdsJson,
            request.NotifyBaristaBySms);

        await _dbContext.SaveChangesAsync(ct);
        return Ok(s);
    }

    // ── KPI Rules CRUD (SuperAdmin only) ─────────────────────────────────────

    [HttpGet("rules")]
    [RequirePermission(AdminPermissions.Hr.KpiView)]
    public async Task<IActionResult> GetRules(CancellationToken ct = default)
    {
        var rules = await _dbContext.KpiRules
            .AsNoTracking()
            .OrderBy(r => r.Category)
            .ThenBy(r => r.Type)
            .ThenBy(r => r.Title)
            .ToListAsync(ct);

        return Ok(rules);
    }

    [HttpPost("rules")]
    [RequirePermission(AdminPermissions.Hr.KpiManage)]
    public async Task<IActionResult> CreateRule([FromBody] UpsertKpiRuleDto request, CancellationToken ct = default)
    {
        if (!IsSuperAdmin())
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "تعریف قوانین KPI فقط توسط ادمین کل مجاز است." });
        }

        var rule = KpiRule.Create(
            request.Title,
            request.Type,
            request.Category,
            request.ScoreImpact,
            request.AmountImpact,
            request.IsActive);

        _dbContext.KpiRules.Add(rule);
        await _dbContext.SaveChangesAsync(ct);
        return Ok(rule);
    }

    [HttpPut("rules/{id:guid}")]
    [RequirePermission(AdminPermissions.Hr.KpiManage)]
    public async Task<IActionResult> UpdateRule(Guid id, [FromBody] UpsertKpiRuleDto request, CancellationToken ct = default)
    {
        if (!IsSuperAdmin())
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "ویرایش قوانین KPI فقط توسط ادمین کل مجاز است." });
        }

        var rule = await _dbContext.KpiRules.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (rule is null) return NotFound(new { message = "قانون یافت نشد." });

        rule.Update(request.Title, request.Type, request.Category, request.ScoreImpact, request.AmountImpact, request.IsActive);
        await _dbContext.SaveChangesAsync(ct);
        return Ok(rule);
    }

    [HttpDelete("rules/{id:guid}")]
    [RequirePermission(AdminPermissions.Hr.KpiManage)]
    public async Task<IActionResult> DeleteRule(Guid id, CancellationToken ct = default)
    {
        if (!IsSuperAdmin())
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "حذف قوانین KPI فقط توسط ادمین کل مجاز است." });
        }

        var rule = await _dbContext.KpiRules.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (rule is null) return NotFound();

        _dbContext.KpiRules.Remove(rule);
        await _dbContext.SaveChangesAsync(ct);
        return NoContent();
    }

    // ── KPI Logs (Manual Entry + Override/Audit — SuperAdmin only) ───────────

    [HttpGet("logs")]
    [RequirePermission(AdminPermissions.Hr.KpiView)]
    public async Task<IActionResult> GetLogs(
        [FromQuery] int? year = null,
        [FromQuery] int? month = null,
        [FromQuery] Guid? employeeId = null,
        [FromQuery] KpiCategory? category = null,
        CancellationToken ct = default)
    {
        var (_, _, start, end, _) = BaristaKpiCalculationService.ResolveShamsiMonthRange(year, month);
        var query = _dbContext.KpiLogEntries
            .AsNoTracking()
            .Include(l => l.Employee)
            .Where(l => l.OccurredDate >= start && l.OccurredDate <= end);

        if (employeeId.HasValue) query = query.Where(l => l.EmployeeId == employeeId.Value);
        if (category.HasValue) query = query.Where(l => l.Category == category.Value);

        var list = await query
            .OrderByDescending(l => l.OccurredDate)
            .ThenByDescending(l => l.CreatedAt)
            .Take(250)
            .ToListAsync(ct);

        return Ok(list.Select(MapLogDto));
    }

    [HttpPost("logs")]
    [RequirePermission(AdminPermissions.Hr.KpiManage)]
    public async Task<IActionResult> CreateManualLog([FromBody] CreateManualKpiLogDto request, CancellationToken ct = default)
    {
        if (!IsSuperAdmin())
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "ثبت جریمه یا پاداش فقط توسط ادمین کل مجاز است." });
        }

        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            return BadRequest(new { message = "ثبت دلیل و توضیحات برای هر رکورد الزامی است." });
        }

        var employee = await _dbContext.Employees.FirstOrDefaultAsync(e => e.Id == request.EmployeeId, ct);
        if (employee is null) return NotFound(new { message = "پرسنل انتخاب‌شده یافت نشد." });

        var settings = await _kpiService.GetOrCreateSettingsAsync(ct);
        var adminName = ResolveCurrentAdminDisplayName();

        var entry = KpiLogEntry.Create(
            employeeId: employee.Id,
            ruleId: request.RuleId,
            type: request.Type,
            category: request.Category,
            title: request.Title,
            scoreImpact: request.ScoreImpact,
            amountImpact: request.AmountImpact,
            occurredDate: request.OccurredDate ?? DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TehranOffset).DateTime),
            reason: request.Reason,
            attachmentUrl: request.AttachmentUrl,
            source: KpiLogSource.Manual,
            referenceKey: null,
            recordedByAdminUserId: ResolveCurrentAdminUserId(),
            recordedByName: adminName);

        _dbContext.KpiLogEntries.Add(entry);

        var isReward = entry.Type == KpiRuleType.Reward;
        var notifTitle = isReward ? $"ثبت پاداش: {entry.Title}" : $"ثبت جریمه / تذکر: {entry.Title}";
        var impactText = entry.AmountImpact > 0
            ? $"امتیاز: {(isReward ? "+" : "")}{entry.ScoreImpact} | مبلغ: {entry.AmountImpact:N0} تومان"
            : $"امتیاز: {(isReward ? "+" : "")}{entry.ScoreImpact}";

        await _kpiService.NotifyEmployeeAsync(
            employee,
            notifTitle,
            $"{impactText}\nدلیل: {entry.Reason}",
            isReward ? StaffNotificationKind.KpiReward : StaffNotificationKind.KpiPenalty,
            trySms: _automationGuard.IsAllowed(SmsAutomationKey.BaristaKpiManualLog),
            ct,
            SmsAutomationSources.BaristaKpiManualLog);

        await _dbContext.SaveChangesAsync(ct);
        return Ok(MapLogDto(entry));
    }

    [HttpPost("logs/{id:guid}/override")]
    [RequirePermission(AdminPermissions.Hr.KpiManage)]
    public async Task<IActionResult> OverrideLog(Guid id, [FromBody] OverrideKpiLogDto request, CancellationToken ct = default)
    {
        if (!IsSuperAdmin())
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "لغو یا بازگردانی رکورد KPI فقط توسط ادمین کل مجاز است." });
        }

        var entry = await _dbContext.KpiLogEntries.FirstOrDefaultAsync(l => l.Id == id, ct);
        if (entry is null) return NotFound(new { message = "رکورد یافت نشد." });

        var adminName = ResolveCurrentAdminDisplayName();
        if (request.Restore)
        {
            entry.Restore(adminName, DateTimeOffset.UtcNow);
        }
        else
        {
            if (string.IsNullOrWhiteSpace(request.OverrideReason))
            {
                return BadRequest(new { message = "دلیل لغو (Override) الزامی است." });
            }
            entry.Override(request.OverrideReason, adminName, DateTimeOffset.UtcNow);
        }

        await _dbContext.SaveChangesAsync(ct);
        return Ok(MapLogDto(entry));
    }

    // ── Checklists & Daily Waste Logs ────────────────────────────────────────

    [HttpGet("checklists")]
    [RequirePermission(AdminPermissions.Hr.KpiView)]
    public async Task<IActionResult> GetChecklists([FromQuery] DateOnly? date = null, CancellationToken ct = default)
    {
        var targetDate = date ?? DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TehranOffset).DateTime);
        var list = await _dbContext.ShiftChecklistLogs
            .AsNoTracking()
            .Include(c => c.Employee)
            .Where(c => c.WorkDate == targetDate)
            .OrderByDescending(c => c.CreatedAt)
            .ToListAsync(ct);

        return Ok(list.Select(MapChecklistDto));
    }

    [HttpGet("waste")]
    [RequirePermission(AdminPermissions.Hr.KpiView)]
    public async Task<IActionResult> GetWasteLogs(
        [FromQuery] int? year = null,
        [FromQuery] int? month = null,
        CancellationToken ct = default)
    {
        var (_, _, start, end, _) = BaristaKpiCalculationService.ResolveShamsiMonthRange(year, month);
        var list = await _dbContext.DailyWasteLogs
            .AsNoTracking()
            .Include(w => w.Employee)
            .Include(w => w.Ingredient)
            .Where(w => w.WorkDate >= start && w.WorkDate <= end)
            .OrderByDescending(w => w.WorkDate)
            .ThenByDescending(w => w.CreatedAt)
            .Take(200)
            .ToListAsync(ct);

        return Ok(list.Select(MapWasteDto));
    }

    [HttpPost("waste")]
    [RequirePermission(AdminPermissions.Hr.KpiManage)]
    public async Task<IActionResult> CreateWasteLog([FromBody] CreateWasteLogDto request, CancellationToken ct = default)
    {
        if (!IsSuperAdmin())
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "ثبت ضایعات KPI فقط توسط ادمین کل مجاز است." });
        }

        var ingredient = await _dbContext.Ingredients.AsNoTracking().FirstOrDefaultAsync(i => i.Id == request.IngredientId, ct);
        if (ingredient is null) return NotFound(new { message = "ماده اولیه یافت نشد." });

        var estimatedCost = Math.Round(ingredient.UnitCost * request.Quantity, 0);
        var log = DailyWasteLog.Create(
            employeeId: request.EmployeeId,
            ingredientId: ingredient.Id,
            workDate: request.WorkDate ?? DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TehranOffset).DateTime),
            quantity: request.Quantity,
            unit: ingredient.Unit,
            estimatedCost: estimatedCost,
            reason: request.Reason,
            recordedByAdminUserId: ResolveCurrentAdminUserId(),
            recordedByName: ResolveCurrentAdminDisplayName());

        _dbContext.DailyWasteLogs.Add(log);
        await _dbContext.SaveChangesAsync(ct);
        return Ok(MapWasteDto(log));
    }

    [HttpPost("waste/evaluate")]
    [RequirePermission(AdminPermissions.Hr.KpiManage)]
    public async Task<IActionResult> EvaluateMonthlyWaste(
        [FromQuery] int? year = null,
        [FromQuery] int? month = null,
        CancellationToken ct = default)
    {
        if (!IsSuperAdmin())
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "ارزیابی خودکار ضایعات فقط توسط ادمین کل مجاز است." });
        }

        var settings = await _kpiService.GetOrCreateSettingsAsync(ct);
        var (y, m, _, endDate, label) = BaristaKpiCalculationService.ResolveShamsiMonthRange(year, month);
        var employees = await _dbContext.Employees.Where(e => e.IsActive).ToListAsync(ct);

        var createdCount = 0;
        foreach (var emp in employees)
        {
            var summary = await _kpiService.CalculateMonthlySummaryAsync(emp, y, m, ct);
            if (summary.AttributedSalesTotal <= 0 && summary.WasteTotalCost <= 0) continue;

            var refKey = $"waste:{emp.Id}:{y}-{m:D2}";
            if (await _dbContext.KpiLogEntries.AnyAsync(k => k.ReferenceKey == refKey, ct)) continue;

            var exceeded = summary.WastePercentOfSales > settings.AllowedWastePercent;
            var entry = KpiLogEntry.Create(
                employeeId: emp.Id,
                ruleId: null,
                type: exceeded ? KpiRuleType.Penalty : KpiRuleType.Reward,
                category: KpiCategory.Waste,
                title: exceeded ? $"ضایعات بیش از سقف مجاز ({label})" : $"پاداش ضایعات کنترل‌شده ({label})",
                scoreImpact: exceeded ? settings.HighWastePenaltyScore : settings.LowWasteRewardScore,
                amountImpact: 0m,
                occurredDate: endDate,
                reason: $"نسبت ضایعات ماه {label}: {summary.WastePercentOfSales:0.##}٪ (سقف مجاز: {settings.AllowedWastePercent:0.##}٪ — هزینه ضایعات: {summary.WasteTotalCost:N0} تومان).",
                attachmentUrl: null,
                source: KpiLogSource.AutoWaste,
                referenceKey: refKey,
                recordedByAdminUserId: ResolveCurrentAdminUserId(),
                recordedByName: ResolveCurrentAdminDisplayName());

            _dbContext.KpiLogEntries.Add(entry);
            await _kpiService.NotifyEmployeeAsync(
                emp,
                entry.Title,
                entry.Reason,
                exceeded ? StaffNotificationKind.KpiPenalty : StaffNotificationKind.KpiReward,
                trySms: _automationGuard.IsAllowed(SmsAutomationKey.BaristaKpiWasteEvaluation),
                ct,
                SmsAutomationSources.BaristaKpiWasteEvaluation);
            createdCount++;
        }

        await _dbContext.SaveChangesAsync(ct);
        return Ok(new { evaluated = employees.Count, created = createdCount, monthLabel = label });
    }

    [HttpPost("notifications/weekly-summary")]
    [RequirePermission(AdminPermissions.Hr.KpiManage)]
    public async Task<IActionResult> SendWeeklySummary(CancellationToken ct = default)
    {
        if (!IsSuperAdmin())
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "ارسال خلاصه هفتگی فقط توسط ادمین کل مجاز است." });
        }

        var employees = await _dbContext.Employees.AsNoTracking().Where(e => e.IsActive).ToListAsync(ct);
        var smsAllowed = _automationGuard.IsAllowed(SmsAutomationKey.BaristaKpiWeeklySummary);

        var sentCount = 0;
        foreach (var emp in employees)
        {
            var summary = await _kpiService.CalculateMonthlySummaryAsync(emp, null, null, ct);
            var msg = $"امتیاز فعلی شما در {summary.ShamsiMonthLabel}: {summary.FinalScore} از {summary.BaseKpiScore} ({summary.PerformanceTier}) | برآورد پاداش عملکرد: {summary.EarnedKpiBonus:N0} تومان | فروش ثبت‌شده: {summary.AttributedSalesTotal:N0} تومان.";
            await _kpiService.NotifyEmployeeAsync(
                emp,
                $"خلاصه هفتگی عملکرد ({summary.ShamsiMonthLabel})",
                msg,
                StaffNotificationKind.WeeklySummary,
                trySms: smsAllowed,
                ct,
                SmsAutomationSources.BaristaKpiWeeklySummary);
            sentCount++;
        }

        await _dbContext.SaveChangesAsync(ct);
        return Ok(new { sent = sentCount });
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private bool IsSuperAdmin() =>
        string.Equals(
            User.FindFirst(AdminPermissions.SuperAdminClaimType)?.Value,
            "true",
            StringComparison.OrdinalIgnoreCase);

    private Guid? ResolveCurrentAdminUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(raw, out var id) ? id : null;
    }

    private string ResolveCurrentAdminDisplayName() =>
        User.FindFirstValue("display_name") ?? User.Identity?.Name ?? "ادمین کل";

    private async Task<Employee?> ResolveCurrentEmployeeAsync(CancellationToken ct)
    {
        var adminUserId = ResolveCurrentAdminUserId();
        if (!adminUserId.HasValue) return null;

        var direct = await _dbContext.Employees
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.AdminUserId == adminUserId.Value && e.IsActive, ct);
        if (direct is not null)
        {
            return direct;
        }

        // Smart fallback (same as AdminHrController): match active employee by DisplayName if not yet explicitly linked
        var adminUser = await _dbContext.AdminUsers
            .AsNoTracking()
            .Where(u => u.Id == adminUserId.Value)
            .Select(u => new { u.DisplayName, u.Username })
            .FirstOrDefaultAsync(ct);
        if (adminUser is null)
        {
            return null;
        }

        var name = (adminUser.DisplayName ?? string.Empty).Trim();
        if (!string.IsNullOrWhiteSpace(name))
        {
            return await _dbContext.Employees
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.IsActive && e.PersianName == name, ct);
        }

        return null;
    }

    private static object MapLogDto(KpiLogEntry l) => new
    {
        id = l.Id,
        employeeId = l.EmployeeId,
        employeeName = l.Employee?.PersianName ?? "",
        ruleId = l.RuleId,
        type = l.Type.ToString(),
        category = l.Category.ToString(),
        title = l.Title,
        scoreImpact = l.ScoreImpact,
        amountImpact = l.AmountImpact,
        occurredDate = l.OccurredDate.ToString("yyyy-MM-dd"),
        reason = l.Reason,
        attachmentUrl = l.AttachmentUrl,
        source = l.Source.ToString(),
        recordedByName = l.RecordedByName,
        isOverridden = l.IsOverridden,
        overrideReason = l.OverrideReason,
        overriddenByName = l.OverriddenByName,
        overriddenAtUtc = l.OverriddenAtUtc,
        createdAt = l.CreatedAt,
    };

    private static object MapChecklistDto(ShiftChecklistLog c) => new
    {
        id = c.Id,
        employeeId = c.EmployeeId,
        employeeName = c.Employee?.PersianName ?? "",
        workDate = c.WorkDate.ToString("yyyy-MM-dd"),
        checklistType = c.ChecklistType.ToString(),
        itemsJson = c.ItemsJson,
        isCompleted = c.IsCompleted,
        completedAtUtc = c.CompletedAtUtc,
        photoUrl = c.PhotoUrl,
        note = c.Note,
    };

    private static object MapWasteDto(DailyWasteLog w) => new
    {
        id = w.Id,
        employeeId = w.EmployeeId,
        employeeName = w.Employee?.PersianName ?? "عمومی شیفت",
        ingredientId = w.IngredientId,
        ingredientName = w.Ingredient?.PersianName ?? "",
        workDate = w.WorkDate.ToString("yyyy-MM-dd"),
        quantity = w.Quantity,
        unit = w.Unit,
        estimatedCost = w.EstimatedCost,
        reason = w.Reason,
        recordedByName = w.RecordedByName,
    };
}

// ── DTOs ──────────────────────────────────────────────────────────────────────

public sealed record SubmitChecklistDto(
    ShiftChecklistType ChecklistType,
    DateOnly? WorkDate,
    string? ItemsJson,
    bool IsCompleted,
    string? PhotoUrl,
    string? Note);

public sealed record UpdateKpiSettingsDto(
    int BaseKpiScore,
    decimal KpiBonusPoolPercent,
    decimal KpiBonusPoolFixedAmount,
    decimal MaxPenaltyCapPercent,
    int GracePeriodMinutes,
    decimal AllowedWastePercent,
    int LatePenaltyScore,
    decimal LatePenaltyAmount,
    int MissedChecklistPenaltyScore,
    int LowWasteRewardScore,
    int HighWastePenaltyScore,
    decimal MonthlySalesTarget,
    decimal SalesExcessBonusPercent,
    decimal UpsellCommissionPercent,
    string? UpsellCategoryIdsJson,
    bool NotifyBaristaBySms);

public sealed record UpsertKpiRuleDto(
    string Title,
    KpiRuleType Type,
    KpiCategory Category,
    int ScoreImpact,
    decimal AmountImpact,
    bool IsActive = true);

public sealed record CreateManualKpiLogDto(
    Guid EmployeeId,
    Guid? RuleId,
    KpiRuleType Type,
    KpiCategory Category,
    string Title,
    int ScoreImpact,
    decimal AmountImpact,
    DateOnly? OccurredDate,
    string Reason,
    string? AttachmentUrl);

public sealed record OverrideKpiLogDto(
    bool Restore,
    string? OverrideReason);

public sealed record CreateWasteLogDto(
    Guid? EmployeeId,
    Guid IngredientId,
    DateOnly? WorkDate,
    decimal Quantity,
    string Reason);
