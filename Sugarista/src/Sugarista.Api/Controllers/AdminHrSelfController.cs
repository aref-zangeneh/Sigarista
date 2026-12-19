using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Sugarista.Api.Authorization;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Api.Controllers;

/// <summary>
/// Self-service HR page data and admin configuration for KPI/fine/reward
/// items plus display visibility toggles. Staff only ever receive their own
/// linked employee file; HR admins may preview any employee.
/// </summary>
[Authorize]
[Route("api/admin/hr")]
public class AdminHrSelfController : ApiControllerBase
{
    private readonly IApplicationDbContext _dbContext;
    private readonly ICurrentUserService _currentUserService;

    public AdminHrSelfController(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUserService)
    {
        _dbContext = dbContext;
        _currentUserService = currentUserService;
    }

    // ── Admin: KPI / fine / reward definitions ──────────────────

    [HttpGet("kpi-definitions")]
    [RequirePermission(AdminPermissions.Hr.View)]
    public async Task<ActionResult<IReadOnlyList<HrKpiDefinitionDto>>> GetKpiDefinitions(
        [FromQuery] bool? activeOnly = null,
        CancellationToken cancellationToken = default)
    {
        var query = _dbContext.HrKpiDefinitions.AsNoTracking();
        if (activeOnly == true)
        {
            query = query.Where(definition => definition.IsActive);
        }

        var definitions = await query
            .OrderBy(definition => definition.SortOrder)
            .ThenBy(definition => definition.Title)
            .ToListAsync(cancellationToken);

        return Ok(definitions.Select(MapDefinition).ToList());
    }

    [HttpPost("kpi-definitions")]
    [RequirePermission(AdminPermissions.Hr.Create)]
    public async Task<ActionResult<HrKpiDefinitionDto>> CreateKpiDefinition(
        [FromBody] SaveHrKpiDefinitionRequest request,
        CancellationToken cancellationToken)
    {
        var definition = new HrKpiDefinition(
            request.Title,
            request.Description,
            request.Kind,
            request.Unit,
            request.TargetValue,
            request.IsVisibleToEmployee,
            request.IsActive,
            request.SortOrder);

        _dbContext.HrKpiDefinitions.Add(definition);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Ok(MapDefinition(definition));
    }

    [HttpPut("kpi-definitions/{id:guid}")]
    [RequirePermission(AdminPermissions.Hr.Update)]
    public async Task<ActionResult<HrKpiDefinitionDto>> UpdateKpiDefinition(
        Guid id,
        [FromBody] SaveHrKpiDefinitionRequest request,
        CancellationToken cancellationToken)
    {
        var definition = await _dbContext.HrKpiDefinitions
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (definition is null)
        {
            return NotFound(new { message = "مورد KPI پیدا نشد." });
        }

        definition.Update(
            request.Title,
            request.Description,
            request.Kind,
            request.Unit,
            request.TargetValue,
            request.IsVisibleToEmployee,
            request.IsActive,
            request.SortOrder);

        await _dbContext.SaveChangesAsync(cancellationToken);
        return Ok(MapDefinition(definition));
    }

    [HttpDelete("kpi-definitions/{id:guid}")]
    [RequirePermission(AdminPermissions.Hr.Delete)]
    public async Task<IActionResult> DeleteKpiDefinition(
        Guid id,
        CancellationToken cancellationToken)
    {
        var definition = await _dbContext.HrKpiDefinitions
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (definition is null)
        {
            return NotFound(new { message = "مورد KPI پیدا نشد." });
        }

        var hasEntries = await _dbContext.HrKpiEntries
            .AnyAsync(entry => entry.DefinitionId == id, cancellationToken);
        if (hasEntries)
        {
            throw new DomainException("این مورد دارای ثبت برای پرسنل است؛ ابتدا ثبت‌های مرتبط را حذف کنید.");
        }

        _dbContext.HrKpiDefinitions.Remove(definition);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    // ── Admin: KPI / fine / reward entries ──────────────────────

    [HttpGet("kpi-entries")]
    [RequirePermission(AdminPermissions.Hr.View)]
    public async Task<ActionResult<IReadOnlyList<HrKpiEntryAdminDto>>> GetKpiEntries(
        [FromQuery] Guid? employeeId = null,
        [FromQuery] Guid? definitionId = null,
        [FromQuery] int? year = null,
        [FromQuery] int? month = null,
        CancellationToken cancellationToken = default)
    {
        var query = _dbContext.HrKpiEntries
            .AsNoTracking()
            .Include(entry => entry.Definition)
            .Include(entry => entry.Employee)
            .AsQueryable();

        if (employeeId.HasValue)
        {
            query = query.Where(entry => entry.EmployeeId == employeeId.Value);
        }

        if (definitionId.HasValue)
        {
            query = query.Where(entry => entry.DefinitionId == definitionId.Value);
        }

        if (year.HasValue)
        {
            query = query.Where(entry => entry.PeriodYear == year.Value);
        }

        if (month.HasValue)
        {
            query = query.Where(entry => entry.PeriodMonth == month.Value);
        }

        var entries = await query
            .OrderByDescending(entry => entry.PeriodYear)
            .ThenByDescending(entry => entry.PeriodMonth)
            .ThenBy(entry => entry.Definition!.SortOrder)
            .ThenBy(entry => entry.Definition!.Title)
            .ThenByDescending(entry => entry.CreatedAt)
            .ToListAsync(cancellationToken);

        return Ok(entries.Select(MapAdminEntry).ToList());
    }

    [HttpPost("kpi-entries")]
    [RequirePermission(AdminPermissions.Hr.Create)]
    public async Task<ActionResult<HrKpiEntryAdminDto>> CreateKpiEntry(
        [FromBody] SaveHrKpiEntryRequest request,
        CancellationToken cancellationToken)
    {
        var definition = await _dbContext.HrKpiDefinitions
            .FirstOrDefaultAsync(item => item.Id == request.DefinitionId, cancellationToken)
            ?? throw new DomainException("مورد KPI انتخاب‌شده پیدا نشد.");
        var employee = await _dbContext.Employees
            .FirstOrDefaultAsync(item => item.Id == request.EmployeeId, cancellationToken)
            ?? throw new DomainException("پرسنل انتخاب‌شده پیدا نشد.");

        var entry = new HrKpiEntry(
            request.DefinitionId,
            request.EmployeeId,
            request.PeriodYear,
            request.PeriodMonth,
            request.Amount,
            request.Note);

        _dbContext.HrKpiEntries.Add(entry);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Ok(new HrKpiEntryAdminDto(
            entry.Id,
            entry.DefinitionId,
            definition.Title,
            definition.Kind.ToString(),
            definition.Unit,
            entry.EmployeeId,
            employee.PersianName,
            entry.PeriodYear,
            entry.PeriodMonth,
            entry.Amount,
            entry.Note,
            entry.CreatedAt));
    }

    [HttpPut("kpi-entries/{id:guid}")]
    [RequirePermission(AdminPermissions.Hr.Update)]
    public async Task<ActionResult<HrKpiEntryAdminDto>> UpdateKpiEntry(
        Guid id,
        [FromBody] SaveHrKpiEntryRequest request,
        CancellationToken cancellationToken)
    {
        var entry = await _dbContext.HrKpiEntries
            .Include(item => item.Definition)
            .Include(item => item.Employee)
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (entry is null)
        {
            return NotFound(new { message = "ثبت مورد KPI پیدا نشد." });
        }

        var definition = await _dbContext.HrKpiDefinitions
            .FirstOrDefaultAsync(item => item.Id == request.DefinitionId, cancellationToken)
            ?? throw new DomainException("مورد KPI انتخاب‌شده پیدا نشد.");
        var employee = await _dbContext.Employees
            .FirstOrDefaultAsync(item => item.Id == request.EmployeeId, cancellationToken)
            ?? throw new DomainException("پرسنل انتخاب‌شده پیدا نشد.");

        entry.Update(
            request.DefinitionId,
            request.EmployeeId,
            request.PeriodYear,
            request.PeriodMonth,
            request.Amount,
            request.Note);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return Ok(new HrKpiEntryAdminDto(
            entry.Id,
            entry.DefinitionId,
            definition.Title,
            definition.Kind.ToString(),
            definition.Unit,
            entry.EmployeeId,
            employee.PersianName,
            entry.PeriodYear,
            entry.PeriodMonth,
            entry.Amount,
            entry.Note,
            entry.CreatedAt));
    }

    [HttpDelete("kpi-entries/{id:guid}")]
    [RequirePermission(AdminPermissions.Hr.Delete)]
    public async Task<IActionResult> DeleteKpiEntry(
        Guid id,
        CancellationToken cancellationToken)
    {
        var entry = await _dbContext.HrKpiEntries
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (entry is null)
        {
            return NotFound(new { message = "ثبت مورد KPI پیدا نشد." });
        }

        _dbContext.HrKpiEntries.Remove(entry);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    // ── Admin: self-service visibility settings ─────────────────

    [HttpGet("self-service-settings")]
    [RequirePermission(AdminPermissions.Hr.View)]
    public async Task<ActionResult<HrSelfServiceSettingsDto>> GetSelfServiceSettings(
        CancellationToken cancellationToken)
    {
        var settings = await GetSettingsAsync(cancellationToken);
        return Ok(MapSettings(settings));
    }

    [HttpPut("self-service-settings")]
    [RequirePermission(AdminPermissions.Hr.Update)]
    public async Task<ActionResult<HrSelfServiceSettingsDto>> UpdateSelfServiceSettings(
        [FromBody] HrSelfServiceSettingsRequest request,
        CancellationToken cancellationToken)
    {
        var existing = await _dbContext.HrSelfServiceSettings
            .OrderBy(setting => setting.Id)
            .FirstOrDefaultAsync(cancellationToken);
        var settings = existing ?? new HrSelfServiceSetting();

        settings.Update(
            request.ShowPosition,
            request.ShowPhoneNumber,
            request.ShowNationalId,
            request.ShowHireDate,
            request.ShowNotes,
            request.ShowPayPlan,
            request.ShowWorkLogs,
            request.ShowAttendance,
            request.ShowShiftPlans,
            request.ShowPayroll,
            request.ShowTasks,
            request.ShowKpi,
            request.ShowFines,
            request.ShowRewards);

        if (existing is null)
        {
            _dbContext.HrSelfServiceSettings.Add(settings);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        return Ok(MapSettings(settings));
    }

    // ── Self-service overview (staff own file / admin preview) ──

    [HttpGet("me/overview")]
    [RequireAnyPermission(AdminPermissions.Hr.SelfView, AdminPermissions.Hr.View)]
    public async Task<ActionResult<HrSelfOverviewDto>> GetMyOverview(
        [FromQuery] Guid? employeeId = null,
        CancellationToken cancellationToken = default)
    {
        var hasAdminView = _currentUserService.IsSuperAdmin
            || _currentUserService.HasPermission(AdminPermissions.Hr.View);
        var currentUserId = Guid.TryParse(_currentUserService.UserId, out var parsedUserId)
            ? parsedUserId
            : (Guid?)null;

        Employee? employee;
        if (hasAdminView && employeeId.HasValue)
        {
            // HR admins may preview any staff file.
            employee = await _dbContext.Employees
                .AsNoTracking()
                .FirstOrDefaultAsync(item => item.Id == employeeId.Value, cancellationToken);
            if (employee is null)
            {
                return NotFound(new { message = "پرونده پرسنلی پیدا نشد." });
            }
        }
        else
        {
            // Staff (and admins without a selection) only resolve their own linked file.
            employee = await ResolveOwnEmployeeAsync(currentUserId, cancellationToken);
        }

        if (employee is null)
        {
            return Ok(UnlinkedOverview(
                "حساب کاربری شما هنوز به پرونده پرسنلی متصل نشده است. از مدیر بخواهید حساب شما را در بخش منابع انسانی به پرسنل متصل کند."));
        }

        var settings = await GetSettingsAsync(cancellationToken);

        var profile = new HrSelfProfileDto(
            employee.PersianName,
            settings.ShowPosition ? employee.Position : null,
            settings.ShowPhoneNumber ? employee.PhoneNumber : null,
            settings.ShowNationalId ? employee.NationalId : null,
            settings.ShowHireDate ? employee.HireDate : null,
            settings.ShowNotes ? employee.Notes : null,
            employee.IsActive);

        // Active pay plan
        HrSelfPayPlanDto? payPlan = null;
        if (settings.ShowPayPlan)
        {
            var plan = await _dbContext.EmployeePayPlans
                .AsNoTracking()
                .Where(item => item.EmployeeId == employee.Id && item.IsActive)
                .OrderByDescending(item => item.CreatedAt)
                .FirstOrDefaultAsync(cancellationToken);
            if (plan is not null)
            {
                payPlan = new HrSelfPayPlanDto(
                    plan.Kind.ToString(),
                    plan.SalaryAmount,
                    plan.HourlyRate,
                    plan.ShiftRate,
                    plan.CommissionPercent,
                    plan.OvertimeMultiplier,
                    plan.Notes);
            }
        }

        // Work logs
        IReadOnlyList<HrSelfWorkLogDto>? workLogs = null;
        if (settings.ShowWorkLogs)
        {
            workLogs = await _dbContext.EmployeeWorkLogs
                .AsNoTracking()
                .Where(log => log.EmployeeId == employee.Id)
                .OrderByDescending(log => log.WorkDate)
                .Take(100)
                .Select(log => new HrSelfWorkLogDto(
                    log.WorkDate,
                    log.WorkedHours,
                    log.OvertimeHours,
                    log.ShiftCount,
                    log.Note))
                .ToListAsync(cancellationToken);
        }

        // Attendance punches
        IReadOnlyList<HrSelfPunchDto>? punches = null;
        if (settings.ShowAttendance)
        {
            punches = await _dbContext.PunchAttendances
                .AsNoTracking()
                .Where(punch => punch.EmployeeId == employee.Id)
                .OrderByDescending(punch => punch.WorkDate)
                .ThenByDescending(punch => punch.PunchInAt)
                .Take(100)
                .Select(punch => new HrSelfPunchDto(
                    punch.WorkDate,
                    punch.PunchInAt,
                    punch.PunchOutAt,
                    punch.WorkedMinutes,
                    punch.IsOpen))
                .ToListAsync(cancellationToken);
        }

        // Approved weekly shifts
        IReadOnlyList<HrSelfShiftDto>? shifts = null;
        if (settings.ShowShiftPlans)
        {
            var shiftRows = await _dbContext.EmployeeShiftPlans
                .AsNoTracking()
                .Where(shift => shift.EmployeeId == employee.Id)
                .OrderBy(shift => shift.Weekday)
                .ThenBy(shift => shift.StartTime)
                .ToListAsync(cancellationToken);
            shifts = shiftRows
                .Select(shift => new HrSelfShiftDto(
                    shift.Weekday,
                    shift.StartTime.ToString("HH:mm"),
                    shift.EndTime.ToString("HH:mm")))
                .ToList();
        }

        // Payroll entries
        IReadOnlyList<HrSelfPayrollDto>? payroll = null;
        if (settings.ShowPayroll)
        {
            var payrollRows = await _dbContext.PayrollEntries
                .AsNoTracking()
                .Include(entry => entry.Period)
                .Where(entry => entry.EmployeeId == employee.Id)
                .OrderByDescending(entry => entry.CreatedAt)
                .Take(24)
                .ToListAsync(cancellationToken);
            payroll = payrollRows
                .Select(entry => new HrSelfPayrollDto(
                    entry.Id,
                    entry.Period?.MonthLabel ?? string.Empty,
                    entry.Status.ToString(),
                    entry.BasePay,
                    entry.OvertimePay,
                    entry.CommissionPay,
                    entry.Bonus,
                    entry.Deductions,
                    entry.Advance,
                    entry.UnderworkDeduction,
                    entry.TotalPay,
                    entry.PaidAt,
                    entry.Note))
                .ToList();
        }

        // Staff tasks assigned to the linked admin user
        IReadOnlyList<HrSelfTaskDto>? tasks = null;
        if (settings.ShowTasks)
        {
            var tasksUserId = hasAdminView && employeeId.HasValue
                ? employee.AdminUserId
                : currentUserId ?? employee.AdminUserId;

            if (tasksUserId.HasValue)
            {
                tasks = await _dbContext.StaffTasks
                    .AsNoTracking()
                    .Where(task => task.AssignedToAdminUserId == tasksUserId.Value && task.IsActive)
                    .OrderByDescending(task => task.Priority)
                    .ThenBy(task => task.RaiseTimeOfDay)
                    .Select(task => new HrSelfTaskDto(
                        task.Id,
                        task.Title,
                        task.Description,
                        task.Category,
                        task.Priority.ToString(),
                        task.RaiseTimeOfDay,
                        task.IsActive))
                    .ToListAsync(cancellationToken);
            }
            else
            {
                tasks = [];
            }
        }

        // Admin-defined KPI / fine / reward entries (only visible items + enabled kinds)
        IReadOnlyList<HrSelfKpiEntryDto>? kpiEntries = null;
        IReadOnlyList<HrSelfKpiEntryDto>? fineEntries = null;
        IReadOnlyList<HrSelfKpiEntryDto>? rewardEntries = null;
        if (settings.ShowKpi || settings.ShowFines || settings.ShowRewards)
        {
            var rawEntries = await _dbContext.HrKpiEntries
                .AsNoTracking()
                .Include(entry => entry.Definition)
                .Where(entry => entry.EmployeeId == employee.Id
                    && entry.Definition != null
                    && entry.Definition.IsActive
                    && entry.Definition.IsVisibleToEmployee
                    && ((settings.ShowKpi && entry.Definition.Kind == HrKpiKind.Kpi)
                        || (settings.ShowFines && entry.Definition.Kind == HrKpiKind.Fine)
                        || (settings.ShowRewards && entry.Definition.Kind == HrKpiKind.Reward)))
                .OrderByDescending(entry => entry.PeriodYear)
                .ThenByDescending(entry => entry.PeriodMonth)
                .ThenBy(entry => entry.Definition!.SortOrder)
                .ThenBy(entry => entry.Definition!.Title)
                .ToListAsync(cancellationToken);

            IReadOnlyList<HrSelfKpiEntryDto> MapKind(HrKpiKind kind) => rawEntries
                .Where(entry => entry.Definition!.Kind == kind)
                .Select(entry => new HrSelfKpiEntryDto(
                    entry.Id,
                    entry.DefinitionId,
                    entry.Definition!.Title,
                    entry.Definition.Description,
                    entry.Definition.Unit,
                    entry.Definition.TargetValue,
                    entry.PeriodYear,
                    entry.PeriodMonth,
                    entry.Amount,
                    entry.Note))
                .ToList();

            if (settings.ShowKpi) kpiEntries = MapKind(HrKpiKind.Kpi);
            if (settings.ShowFines) fineEntries = MapKind(HrKpiKind.Fine);
            if (settings.ShowRewards) rewardEntries = MapKind(HrKpiKind.Reward);
        }

        return Ok(new HrSelfOverviewDto(
            Linked: true,
            Message: null,
            Profile: profile,
            PayPlan: payPlan,
            WorkLogs: workLogs,
            Punches: punches,
            Shifts: shifts,
            Payroll: payroll,
            Tasks: tasks,
            KpiEntries: kpiEntries,
            FineEntries: fineEntries,
            RewardEntries: rewardEntries));
    }

    private async Task<HrSelfServiceSetting> GetSettingsAsync(CancellationToken cancellationToken)
    {
        return await _dbContext.HrSelfServiceSettings
            .AsNoTracking()
            .OrderBy(setting => setting.Id)
            .FirstOrDefaultAsync(cancellationToken)
            ?? new HrSelfServiceSetting();
    }

    private async Task<Employee?> ResolveOwnEmployeeAsync(
        Guid? currentUserId,
        CancellationToken cancellationToken)
    {
        if (!currentUserId.HasValue)
        {
            return null;
        }

        var direct = await _dbContext.Employees
            .AsNoTracking()
            .FirstOrDefaultAsync(
                employee => employee.AdminUserId == currentUserId.Value && employee.IsActive,
                cancellationToken);
        if (direct is not null)
        {
            return direct;
        }

        // Same name-based fallback as the self-attendance widget.
        var adminUser = await _dbContext.AdminUsers
            .AsNoTracking()
            .Where(user => user.Id == currentUserId.Value)
            .Select(user => new { user.DisplayName })
            .FirstOrDefaultAsync(cancellationToken);
        var name = adminUser?.DisplayName?.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        return await _dbContext.Employees
            .AsNoTracking()
            .FirstOrDefaultAsync(
                employee => employee.IsActive && employee.PersianName == name,
                cancellationToken);
    }

    private static HrSelfOverviewDto UnlinkedOverview(string message) => new(
        Linked: false,
        Message: message,
        Profile: null,
        PayPlan: null,
        WorkLogs: null,
        Punches: null,
        Shifts: null,
        Payroll: null,
        Tasks: null,
        KpiEntries: null,
        FineEntries: null,
        RewardEntries: null);

    private static HrKpiDefinitionDto MapDefinition(HrKpiDefinition definition) => new(
        definition.Id,
        definition.Title,
        definition.Description,
        definition.Kind.ToString(),
        definition.Unit,
        definition.TargetValue,
        definition.IsVisibleToEmployee,
        definition.IsActive,
        definition.SortOrder);

    private static HrKpiEntryAdminDto MapAdminEntry(HrKpiEntry entry) => new(
        entry.Id,
        entry.DefinitionId,
        entry.Definition?.Title ?? string.Empty,
        entry.Definition?.Kind.ToString() ?? HrKpiKind.Kpi.ToString(),
        entry.Definition?.Unit,
        entry.EmployeeId,
        entry.Employee?.PersianName ?? string.Empty,
        entry.PeriodYear,
        entry.PeriodMonth,
        entry.Amount,
        entry.Note,
        entry.CreatedAt);

    private static HrSelfServiceSettingsDto MapSettings(HrSelfServiceSetting setting) => new(
        setting.ShowPosition,
        setting.ShowPhoneNumber,
        setting.ShowNationalId,
        setting.ShowHireDate,
        setting.ShowNotes,
        setting.ShowPayPlan,
        setting.ShowWorkLogs,
        setting.ShowAttendance,
        setting.ShowShiftPlans,
        setting.ShowPayroll,
        setting.ShowTasks,
        setting.ShowKpi,
        setting.ShowFines,
        setting.ShowRewards);
}

public sealed record SaveHrKpiDefinitionRequest(
    string Title,
    string? Description,
    HrKpiKind Kind,
    string? Unit,
    decimal? TargetValue,
    bool IsVisibleToEmployee,
    bool IsActive,
    int SortOrder);

public sealed record HrKpiDefinitionDto(
    Guid Id,
    string Title,
    string? Description,
    string Kind,
    string? Unit,
    decimal? TargetValue,
    bool IsVisibleToEmployee,
    bool IsActive,
    int SortOrder);

public sealed record SaveHrKpiEntryRequest(
    Guid DefinitionId,
    Guid EmployeeId,
    int PeriodYear,
    int PeriodMonth,
    decimal Amount,
    string? Note);

public sealed record HrKpiEntryAdminDto(
    Guid Id,
    Guid DefinitionId,
    string DefinitionTitle,
    string DefinitionKind,
    string? DefinitionUnit,
    Guid EmployeeId,
    string EmployeeName,
    int PeriodYear,
    int PeriodMonth,
    decimal Amount,
    string? Note,
    DateTimeOffset CreatedAt);

public sealed record HrSelfServiceSettingsRequest(
    bool ShowPosition,
    bool ShowPhoneNumber,
    bool ShowNationalId,
    bool ShowHireDate,
    bool ShowNotes,
    bool ShowPayPlan,
    bool ShowWorkLogs,
    bool ShowAttendance,
    bool ShowShiftPlans,
    bool ShowPayroll,
    bool ShowTasks,
    bool ShowKpi,
    bool ShowFines,
    bool ShowRewards);

public sealed record HrSelfServiceSettingsDto(
    bool ShowPosition,
    bool ShowPhoneNumber,
    bool ShowNationalId,
    bool ShowHireDate,
    bool ShowNotes,
    bool ShowPayPlan,
    bool ShowWorkLogs,
    bool ShowAttendance,
    bool ShowShiftPlans,
    bool ShowPayroll,
    bool ShowTasks,
    bool ShowKpi,
    bool ShowFines,
    bool ShowRewards);

public sealed record HrSelfProfileDto(
    string PersianName,
    string? Position,
    string? PhoneNumber,
    string? NationalId,
    DateOnly? HireDate,
    string? Notes,
    bool IsActive);

public sealed record HrSelfPayPlanDto(
    string Kind,
    decimal SalaryAmount,
    decimal HourlyRate,
    decimal ShiftRate,
    decimal CommissionPercent,
    decimal OvertimeMultiplier,
    string? Notes);

public sealed record HrSelfWorkLogDto(
    DateOnly WorkDate,
    decimal WorkedHours,
    decimal OvertimeHours,
    int ShiftCount,
    string? Note);

public sealed record HrSelfPunchDto(
    DateOnly WorkDate,
    DateTimeOffset? PunchInAt,
    DateTimeOffset? PunchOutAt,
    decimal WorkedMinutes,
    bool IsOpen);

public sealed record HrSelfShiftDto(
    int Weekday,
    string StartTime,
    string EndTime);

public sealed record HrSelfPayrollDto(
    Guid Id,
    string PeriodLabel,
    string Status,
    decimal BasePay,
    decimal OvertimePay,
    decimal CommissionPay,
    decimal Bonus,
    decimal Deductions,
    decimal Advance,
    decimal UnderworkDeduction,
    decimal TotalPay,
    DateTimeOffset? PaidAt,
    string? Note);

public sealed record HrSelfTaskDto(
    Guid Id,
    string Title,
    string? Description,
    string Category,
    string Priority,
    TimeOnly RaiseTimeOfDay,
    bool IsActive);

public sealed record HrSelfKpiEntryDto(
    Guid Id,
    Guid DefinitionId,
    string DefinitionTitle,
    string? DefinitionDescription,
    string? DefinitionUnit,
    decimal? TargetValue,
    int PeriodYear,
    int PeriodMonth,
    decimal Amount,
    string? Note);

public sealed record HrSelfOverviewDto(
    bool Linked,
    string? Message,
    HrSelfProfileDto? Profile,
    HrSelfPayPlanDto? PayPlan,
    IReadOnlyList<HrSelfWorkLogDto>? WorkLogs,
    IReadOnlyList<HrSelfPunchDto>? Punches,
    IReadOnlyList<HrSelfShiftDto>? Shifts,
    IReadOnlyList<HrSelfPayrollDto>? Payroll,
    IReadOnlyList<HrSelfTaskDto>? Tasks,
    IReadOnlyList<HrSelfKpiEntryDto>? KpiEntries,
    IReadOnlyList<HrSelfKpiEntryDto>? FineEntries,
    IReadOnlyList<HrSelfKpiEntryDto>? RewardEntries);
