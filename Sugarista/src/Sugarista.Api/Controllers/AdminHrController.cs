using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Sugarista.Api.Authorization;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Common.Models;
using Sugarista.Application.Hr;
using Sugarista.Domain.Entities;
using Sugarista.Domain.Exceptions;
using Sugarista.Application.Hr.Employees.CreateEmployee;
using Sugarista.Application.Hr.Employees.GetEmployeeDetail;
using Sugarista.Application.Hr.Employees.GetEmployees;
using Sugarista.Application.Hr.Employees.SetEmployeeActive;
using Sugarista.Application.Hr.Employees.UpdateEmployee;
using Sugarista.Application.Hr.Employees.UpsertPayPlan;
using Sugarista.Application.Hr.Glossary.GetHrGlossary;
using Sugarista.Application.Hr.Glossary.UpdateHrGlossaryTerm;
using Sugarista.Application.Hr.Periods.AdjustPayrollEntry;
using Sugarista.Application.Hr.Periods.CreatePayrollPeriod;
using Sugarista.Application.Hr.Periods.FinalizePayrollPeriod;
using Sugarista.Application.Hr.Periods.GetPayrollPeriodDetail;
using Sugarista.Application.Hr.Periods.GetPayrollPeriods;
using Sugarista.Application.Hr.Periods.PayPayrollEntry;
using Sugarista.Application.Hr.Periods.PayPayrollPeriod;
using Sugarista.Application.Hr.Periods.ReopenPayrollPeriod;
using Sugarista.Application.Hr.OpenHours.GetCafeOpenHours;
using Sugarista.Application.Hr.OpenHours.UpdateCafeOpenHours;
using Sugarista.Application.Hr.Punches.GetPunches;
using Sugarista.Application.Hr.Punches.GetPunchStatus;
using Sugarista.Application.Hr.Punches.PunchIn;
using Sugarista.Application.Hr.Punches.PunchOut;
using Sugarista.Application.Hr.Shifts.DeleteShiftPlan;
using Sugarista.Application.Hr.Shifts.GetShiftPlans;
using Sugarista.Application.Hr.Shifts.UpsertShiftPlan;
using Sugarista.Application.Users.Roles.CreateAdminRole;
using Sugarista.Application.Users.Roles.DeleteAdminRole;
using Sugarista.Application.Users.Roles.GetAdminRoles;
using Sugarista.Application.Users.Roles.UpdateAdminRole;
using Sugarista.Application.Hr.WorkLogs.DeleteEmployeeWorkLog;
using Sugarista.Application.Hr.WorkLogs.GetEmployeeWorkLogs;
using Sugarista.Application.Hr.WorkLogs.SaveEmployeeWorkLog;
using Sugarista.Domain.Constants;

namespace Sugarista.Api.Controllers;

/// <summary>HR module: staff files, pay plans, work logs, payroll periods and glossary.</summary>
[Authorize]
[Route("api/admin/hr")]
public class AdminHrController : ApiControllerBase
{
    private const string View = AdminPermissions.Hr.View;
    private const string Mutate = AdminPermissions.Hr.Update;
    private const string SelfAttendance = AdminPermissions.Hr.SelfAttendance;

    private readonly IApplicationDbContext _dbContext;
    private readonly ICurrentUserService _currentUserService;

    public AdminHrController(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUserService)
    {
        _dbContext = dbContext;
        _currentUserService = currentUserService;
    }

    // ── Employees ────────────────────────────────────────────────

    [HttpGet("employees")]
    [RequirePermission(View)]
    public async Task<IActionResult> GetEmployees(
        [FromQuery] int page = 1,
        [FromQuery] string? search = null,
        [FromQuery] bool? activeOnly = null,
        CancellationToken cancellationToken = default)
    {
        return Ok(await Mediator.Send(
            new GetEmployeesQuery(page, 25, search, activeOnly),
            cancellationToken));
    }

    [HttpGet("employees/{id:guid}")]
    [RequirePermission(View)]
    public async Task<IActionResult> GetEmployeeDetail(
        Guid id,
        CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(new GetEmployeeDetailQuery(id), cancellationToken));
    }

    [HttpPost("employees")]
    [RequirePermission(AdminPermissions.Hr.Create)]
    public async Task<IActionResult> CreateEmployee(
        [FromBody] CreateEmployeeCommand command,
        CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(command, cancellationToken));
    }

    [HttpPut("employees/{id:guid}")]
    [RequirePermission(Mutate)]
    public async Task<IActionResult> UpdateEmployee(
        Guid id,
        [FromBody] UpdateEmployeeRequest request,
        CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(new UpdateEmployeeCommand(
            id,
            request.PersianName,
            request.EnglishName,
            request.PhoneNumber,
            request.NationalId,
            request.Position,
            request.HireDate,
            request.Notes), cancellationToken));
    }

    [HttpPatch("employees/{id:guid}/active")]
    [RequirePermission(Mutate)]
    public async Task<IActionResult> SetActive(
        Guid id,
        [FromBody] SetEmployeeActiveRequest request,
        CancellationToken cancellationToken)
    {
        await Mediator.Send(
            new SetEmployeeActiveCommand(id, request.IsActive, request.TerminationDate),
            cancellationToken);
        return NoContent();
    }

    [HttpPost("employees/{id:guid}/pay-plan")]
    [RequirePermission(AdminPermissions.Hr.Create)]
    public async Task<IActionResult> UpsertPayPlan(
        Guid id,
        [FromBody] UpsertEmployeePayPlanRequest request,
        CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(new UpsertEmployeePayPlanCommand(
            id,
            request.Kind,
            request.SalaryAmount,
            request.HourlyRate,
            request.ShiftRate,
            request.CommissionPercent,
            request.OvertimeMultiplier,
            request.Notes), cancellationToken));
    }

    // ── Work logs ────────────────────────────────────────────────

    [HttpGet("work-logs")]
    [RequirePermission(View)]
    public async Task<IActionResult> GetWorkLogs(
        [FromQuery] Guid? employeeId = null,
        [FromQuery] DateOnly? from = null,
        [FromQuery] DateOnly? to = null,
        [FromQuery] int page = 1,
        CancellationToken cancellationToken = default)
    {
        return Ok(await Mediator.Send(
            new GetEmployeeWorkLogsQuery(employeeId, from, to, page, 50),
            cancellationToken));
    }

    [HttpPost("work-logs")]
    [RequirePermission(Mutate)]
    public async Task<IActionResult> SaveWorkLog(
        [FromBody] SaveEmployeeWorkLogRequest request,
        CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(new SaveEmployeeWorkLogCommand(
            request.EmployeeId,
            request.WorkDate,
            request.WorkedHours,
            request.OvertimeHours,
            request.ShiftCount,
            request.Note), cancellationToken));
    }

    [HttpDelete("work-logs/{id:guid}")]
    [RequirePermission(AdminPermissions.Hr.Delete)]
    public async Task<IActionResult> DeleteWorkLog(
        Guid id,
        CancellationToken cancellationToken)
    {
        await Mediator.Send(new DeleteEmployeeWorkLogCommand(id), cancellationToken);
        return NoContent();
    }

    // ── Payroll periods ──────────────────────────────────────────

    [HttpGet("periods")]
    [RequirePermission(View)]
    public async Task<IActionResult> GetPeriods(CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(new GetPayrollPeriodsQuery(), cancellationToken));
    }

    [HttpGet("periods/{id:guid}")]
    [RequirePermission(View)]
    public async Task<IActionResult> GetPeriodDetail(
        Guid id,
        CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(new GetPayrollPeriodDetailQuery(id), cancellationToken));
    }

    [HttpPost("periods")]
    [RequirePermission(Mutate)]
    public async Task<IActionResult> CreatePeriod(
        [FromBody] CreatePayrollPeriodRequest request,
        CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(
            new CreatePayrollPeriodCommand(request.ShamsiYear, request.ShamsiMonth),
            cancellationToken));
    }

    [HttpPut("periods/{periodId:guid}/entries/{entryId:guid}")]
    [RequirePermission(Mutate)]
    public async Task<IActionResult> AdjustEntry(
        Guid periodId,
        Guid entryId,
        [FromBody] AdjustPayrollEntryRequest request,
        CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(new AdjustPayrollEntryCommand(
            periodId,
            entryId,
            request.CommissionSalesAmount,
            request.Bonus,
            request.Deductions,
            request.Advance,
            request.Note), cancellationToken));
    }

    [HttpPost("periods/{periodId:guid}/finalize")]
    [RequirePermission(Mutate)]
    public async Task<IActionResult> Finalize(
        Guid periodId,
        CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(new FinalizePayrollPeriodCommand(periodId), cancellationToken));
    }

    [HttpPost("periods/{periodId:guid}/reopen")]
    [RequirePermission(Mutate)]
    public async Task<IActionResult> Reopen(
        Guid periodId,
        CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(new ReopenPayrollPeriodCommand(periodId), cancellationToken));
    }

    [HttpPost("periods/{periodId:guid}/entries/{entryId:guid}/pay")]
    [RequirePermission(Mutate)]
    public async Task<IActionResult> PayEntry(
        Guid periodId,
        Guid entryId,
        CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(new PayPayrollEntryCommand(periodId, entryId), cancellationToken));
    }

    [HttpPost("periods/{periodId:guid}/pay-all")]
    [RequirePermission(Mutate)]
    public async Task<IActionResult> PayAll(
        Guid periodId,
        CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(new PayPayrollPeriodCommand(periodId), cancellationToken));
    }

    // ── Café opening hours (ساعات بازگشایی) ──────────────────────

    [HttpGet("open-hours")]
    [RequirePermission(View)]
    public async Task<IActionResult> GetOpenHours(CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(new GetCafeOpenHoursQuery(), cancellationToken));
    }

    [HttpPut("open-hours")]
    [RequirePermission(Mutate)]
    public async Task<IActionResult> UpdateOpenHours(
        [FromBody] UpdateCafeOpenHoursRequest request,
        CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(
            new UpdateCafeOpenHoursCommand(request.Days), cancellationToken));
    }

    // ── Approved shift plans (شیفت مصوب) ─────────────────────────

    [HttpGet("shifts")]
    [RequirePermission(View)]
    public async Task<IActionResult> GetShiftPlans(
        [FromQuery] Guid? employeeId = null,
        CancellationToken cancellationToken = default)
    {
        return Ok(await Mediator.Send(new GetShiftPlansQuery(employeeId), cancellationToken));
    }

    [HttpPost("shifts")]
    [RequirePermission(Mutate)]
    public async Task<IActionResult> UpsertShiftPlan(
        [FromBody] UpsertShiftPlanRequest request,
        CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(new UpsertShiftPlanCommand(
            request.EmployeeId,
            request.Weekday,
            request.StartTime,
            request.EndTime), cancellationToken));
    }

    [HttpDelete("shifts/{id:guid}")]
    [RequirePermission(AdminPermissions.Hr.Delete)]
    public async Task<IActionResult> DeleteShiftPlan(
        Guid id,
        CancellationToken cancellationToken)
    {
        await Mediator.Send(new DeleteShiftPlanCommand(id), cancellationToken);
        return NoContent();
    }

    // ── Punch in / out (حضور واقعی) ──────────────────────────────

    [HttpGet("punches/status")]
    [RequirePermission(View)]
    public async Task<IActionResult> GetPunchStatus(
        [FromQuery] Guid? employeeId = null,
        CancellationToken cancellationToken = default)
    {
        return Ok(await Mediator.Send(new GetPunchStatusQuery(), cancellationToken));
    }

    [HttpGet("punches")]
    [RequirePermission(View)]
    public async Task<IActionResult> GetPunches(
        [FromQuery] Guid? employeeId = null,
        [FromQuery] DateOnly? from = null,
        [FromQuery] DateOnly? to = null,
        [FromQuery] int page = 1,
        CancellationToken cancellationToken = default)
    {
        return Ok(await Mediator.Send(
            new GetPunchesQuery(employeeId, from, to, page, 50),
            cancellationToken));
    }

    [HttpPost("punches/in")]
    [RequirePermission(Mutate)]
    public async Task<IActionResult> PunchIn(
        [FromBody] PunchInRequest request,
        CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(new PunchInCommand(request.EmployeeId, request.Note), cancellationToken));
    }

    [HttpPost("punches/out")]
    [RequirePermission(Mutate)]
    public async Task<IActionResult> PunchOut(
        [FromBody] PunchOutRequest request,
        CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(new PunchOutCommand(request.EmployeeId), cancellationToken));
    }

    // ── Self-Attendance in Header (ورود و خروج شخصی باریستا/پرسنل) ──

    [HttpGet("punches/me")]
    [RequirePermission(SelfAttendance)]
    public async Task<ActionResult<SelfPunchStatusDto>> GetMyPunchStatus(CancellationToken cancellationToken)
    {
        var employee = await ResolveCurrentUserEmployeeAsync(cancellationToken);
        if (employee is null)
        {
            return Ok(new SelfPunchStatusDto(
                Linked: false,
                EmployeeId: null,
                EmployeeName: null,
                Position: null,
                State: "Unlinked",
                OpenPunchId: null,
                PunchInAt: null,
                PunchOutAt: null,
                WorkDate: CafeClock.CafeToday(CafeClock.NowUtc),
                TodayWorkedMinutes: 0m));
        }

        return Ok(await BuildSelfPunchStatusAsync(employee, cancellationToken));
    }

    [HttpPost("punches/me/in")]
    [RequirePermission(SelfAttendance)]
    public async Task<ActionResult<SelfPunchStatusDto>> SelfPunchIn(
        [FromBody] SelfPunchInRequest? request,
        [FromServices] Sugarista.Application.Hr.Services.BaristaKpiCalculationService kpiService,
        CancellationToken cancellationToken)
    {
        var employee = await ResolveCurrentUserEmployeeAsync(cancellationToken)
            ?? throw new DomainException("حساب کاربری شما هنوز به پرونده پرسنلی در «منابع انسانی» متصل نشده است. از مدیر بخواهید حساب شما را به پروفایل پرسنل وصل کند.");

        var now = CafeClock.NowUtc;
        var today = CafeClock.CafeToday(now);

        var openPunch = await _dbContext.PunchAttendances
            .FirstOrDefaultAsync(p => p.EmployeeId == employee.Id && p.PunchInAt != null && p.PunchOutAt == null, cancellationToken);

        if (openPunch is not null)
        {
            throw new DomainException("شما هم‌اکنون در شیفت هستید (ورود شما قبلاً ثبت شده است).");
        }

        var punch = new PunchAttendance(
            employee.Id,
            now,
            today,
            "header-self",
            request?.Note);

        _dbContext.PunchAttendances.Add(punch);
        await _dbContext.SaveChangesAsync(cancellationToken);

        // Auto-evaluate lateness against shift plan + grace period (non-blocking)
        try
        {
            await kpiService.EvaluatePunchInLatenessAsync(employee, punch, cancellationToken);
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            // Never block clock-in if KPI evaluation fails
        }

        return Ok(await BuildSelfPunchStatusAsync(employee, cancellationToken));
    }

    [HttpPost("punches/me/out")]
    [RequirePermission(SelfAttendance)]
    public async Task<ActionResult<SelfPunchStatusDto>> SelfPunchOut(CancellationToken cancellationToken)
    {
        var employee = await ResolveCurrentUserEmployeeAsync(cancellationToken)
            ?? throw new DomainException("حساب کاربری شما هنوز به پرونده پرسنلی در «منابع انسانی» متصل نشده است.");

        var openPunch = await _dbContext.PunchAttendances
            .Where(p => p.EmployeeId == employee.Id && p.PunchInAt != null && p.PunchOutAt == null)
            .OrderByDescending(p => p.PunchInAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (openPunch is null)
        {
            throw new DomainException("ورود بازی برای ثبت خروج یافت نشد.");
        }

        openPunch.PunchOut(CafeClock.NowUtc);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Ok(await BuildSelfPunchStatusAsync(employee, cancellationToken));
    }

    // ── Admin Manual Punch Control & Employee-User Linking ───────

    private bool IsCurrentUserSuperAdmin() =>
        string.Equals(
            User.FindFirst(AdminPermissions.SuperAdminClaimType)?.Value,
            "true",
            StringComparison.OrdinalIgnoreCase);

    [HttpPut("punches/{id:guid}")]
    [RequirePermission(Mutate)]
    public async Task<ActionResult<PunchDto>> AdminUpdatePunch(
        Guid id,
        [FromBody] AdminUpdatePunchRequest request,
        CancellationToken cancellationToken)
    {
        if (!IsCurrentUserSuperAdmin())
        {
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                message = "ویرایش رکورد حضور و غیاب فقط توسط ادمین کل مجاز است."
            });
        }

        var punch = await _dbContext.PunchAttendances
            .Include(p => p.Employee)
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (punch is null)
        {
            return NotFound(new { message = "رکورد حضور و غیاب پیدا نشد." });
        }

        punch.AdminAdjust(
            request.WorkDate,
            request.PunchInAt?.ToUniversalTime(),
            request.PunchOutAt?.ToUniversalTime(),
            request.Note);

        await _dbContext.SaveChangesAsync(cancellationToken);
        return Ok(PunchMapper.ToDto(punch, punch.Employee?.PersianName ?? "پرسنل"));
    }

    [HttpDelete("punches/{id:guid}")]
    [RequirePermission(Mutate)]
    public async Task<IActionResult> AdminDeletePunch(
        Guid id,
        CancellationToken cancellationToken)
    {
        if (!IsCurrentUserSuperAdmin())
        {
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                message = "حذف رکورد حضور و غیاب فقط توسط ادمین کل مجاز است."
            });
        }

        var punch = await _dbContext.PunchAttendances
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (punch is null)
        {
            return NotFound(new { message = "رکورد حضور و غیاب پیدا نشد." });
        }

        _dbContext.PunchAttendances.Remove(punch);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpGet("admin-user-options")]
    [RequirePermission(View)]
    public async Task<ActionResult<IReadOnlyList<HrAdminUserOptionDto>>> GetAdminUserOptions(
        CancellationToken cancellationToken)
    {
        var users = await _dbContext.AdminUsers
            .AsNoTracking()
            .Where(u => u.IsActive)
            .OrderBy(u => u.DisplayName)
            .Select(u => new { u.Id, u.Username, u.DisplayName })
            .ToListAsync(cancellationToken);

        var links = await _dbContext.Employees
            .AsNoTracking()
            .Where(e => e.AdminUserId != null)
            .Select(e => new { e.Id, e.PersianName, e.AdminUserId })
            .ToListAsync(cancellationToken);

        var byUser = links
            .GroupBy(l => l.AdminUserId!.Value)
            .ToDictionary(g => g.Key, g => g.First());

        var result = users.Select(u =>
        {
            byUser.TryGetValue(u.Id, out var linked);
            return new HrAdminUserOptionDto(
                u.Id,
                u.Username,
                u.DisplayName,
                linked?.Id,
                linked?.PersianName);
        }).ToList();

        return Ok(result);
    }

    [HttpPatch("employees/{id:guid}/admin-user")]
    [RequirePermission(Mutate)]
    public async Task<IActionResult> LinkEmployeeAdminUser(
        Guid id,
        [FromBody] LinkEmployeeAdminUserRequest request,
        CancellationToken cancellationToken)
    {
        var employee = await _dbContext.Employees
            .FirstOrDefaultAsync(e => e.Id == id, cancellationToken);
        if (employee is null)
        {
            return NotFound(new { message = "پرسنل مورد نظر پیدا نشد." });
        }

        if (request.AdminUserId.HasValue && request.AdminUserId.Value != Guid.Empty)
        {
            var userExists = await _dbContext.AdminUsers
                .AnyAsync(u => u.Id == request.AdminUserId.Value, cancellationToken);
            if (!userExists)
            {
                return NotFound(new { message = "حساب کاربری انتخاب‌شده یافت نشد." });
            }

            // Ensure 1:1 link by unlinking any other employee pointing to the same admin user
            var others = await _dbContext.Employees
                .Where(e => e.Id != id && e.AdminUserId == request.AdminUserId.Value)
                .ToListAsync(cancellationToken);
            foreach (var other in others)
            {
                other.SetAdminUserId(null);
            }

            employee.SetAdminUserId(request.AdminUserId.Value);
        }
        else
        {
            employee.SetAdminUserId(null);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    private async Task<Employee?> ResolveCurrentUserEmployeeAsync(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(_currentUserService.UserId, out var adminUserId))
        {
            return null;
        }

        var direct = await _dbContext.Employees
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.AdminUserId == adminUserId && e.IsActive, cancellationToken);
        if (direct is not null)
        {
            return direct;
        }

        // Smart fallback: match active employee by exact display name if not yet explicitly linked
        var adminUser = await _dbContext.AdminUsers
            .AsNoTracking()
            .Where(u => u.Id == adminUserId)
            .Select(u => new { u.DisplayName, u.Username })
            .FirstOrDefaultAsync(cancellationToken);
        if (adminUser is null)
        {
            return null;
        }

        var name = (adminUser.DisplayName ?? string.Empty).Trim();
        if (!string.IsNullOrWhiteSpace(name))
        {
            return await _dbContext.Employees
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.IsActive && e.PersianName == name, cancellationToken);
        }

        return null;
    }

    private async Task<SelfPunchStatusDto> BuildSelfPunchStatusAsync(
        Employee employee,
        CancellationToken cancellationToken)
    {
        var today = CafeClock.CafeToday(CafeClock.NowUtc);

        var openPunch = await _dbContext.PunchAttendances
            .AsNoTracking()
            .Where(p => p.EmployeeId == employee.Id && p.PunchInAt != null && p.PunchOutAt == null)
            .OrderByDescending(p => p.PunchInAt)
            .FirstOrDefaultAsync(cancellationToken);

        var todayPunches = await _dbContext.PunchAttendances
            .AsNoTracking()
            .Where(p => p.EmployeeId == employee.Id && p.WorkDate == today)
            .OrderByDescending(p => p.PunchInAt)
            .ToListAsync(cancellationToken);

        var todayWorkedMinutes = Math.Round(todayPunches.Sum(p => p.WorkedMinutes), 1);

        if (openPunch is not null)
        {
            return new SelfPunchStatusDto(
                Linked: true,
                EmployeeId: employee.Id,
                EmployeeName: employee.PersianName,
                Position: employee.Position,
                State: "In",
                OpenPunchId: openPunch.Id,
                PunchInAt: openPunch.PunchInAt,
                PunchOutAt: null,
                WorkDate: openPunch.WorkDate,
                TodayWorkedMinutes: todayWorkedMinutes);
        }

        var latestToday = todayPunches.FirstOrDefault();
        return new SelfPunchStatusDto(
            Linked: true,
            EmployeeId: employee.Id,
            EmployeeName: employee.PersianName,
            Position: employee.Position,
            State: latestToday is not null ? "Out" : "NotPunched",
            OpenPunchId: null,
            PunchInAt: latestToday?.PunchInAt,
            PunchOutAt: latestToday?.PunchOutAt,
            WorkDate: today,
            TodayWorkedMinutes: todayWorkedMinutes);
    }

    // ── Glossary ─────────────────────────────────────────────────

    [HttpGet("glossary")]
    [RequirePermission(View)]
    public async Task<IActionResult> GetGlossary(CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(new GetHrGlossaryQuery(), cancellationToken));
    }

    [HttpPut("glossary/{key}")]
    [RequirePermission(Mutate)]
    public async Task<IActionResult> UpdateGlossaryTerm(
        string key,
        [FromBody] UpdateHrGlossaryTermRequest request,
        CancellationToken cancellationToken)
    {
        await Mediator.Send(new UpdateHrGlossaryTermCommand(key, request.Definition), cancellationToken);
        return NoContent();
    }
}

public record UpdateEmployeeRequest(
    string PersianName,
    string? EnglishName,
    string? PhoneNumber,
    string? NationalId,
    string Position,
    DateOnly HireDate,
    string? Notes);

public record SetEmployeeActiveRequest(
    bool IsActive,
    DateOnly? TerminationDate);

public record UpsertEmployeePayPlanRequest(
    string Kind,
    decimal SalaryAmount,
    decimal HourlyRate,
    decimal ShiftRate,
    decimal CommissionPercent,
    decimal OvertimeMultiplier,
    string? Notes);

public record SaveEmployeeWorkLogRequest(
    Guid EmployeeId,
    DateOnly WorkDate,
    decimal WorkedHours,
    decimal OvertimeHours,
    int ShiftCount,
    string? Note);

public record CreatePayrollPeriodRequest(int ShamsiYear, int ShamsiMonth);

public record AdjustPayrollEntryRequest(
    decimal CommissionSalesAmount,
    decimal Bonus,
    decimal Deductions,
    decimal Advance,
    string? Note);

public record UpdateHrGlossaryTermRequest(string Definition);

public record UpdateCafeOpenHoursRequest(IReadOnlyList<CafeOpenHourInput> Days);

public record UpsertShiftPlanRequest(
    Guid EmployeeId,
    int Weekday,
    string StartTime,
    string EndTime);

public record PunchInRequest(
    Guid EmployeeId,
    string? Note);

public record PunchOutRequest(Guid EmployeeId);

public record SelfPunchInRequest(string? Note = null);

public record SelfPunchStatusDto(
    bool Linked,
    Guid? EmployeeId,
    string? EmployeeName,
    string? Position,
    string State,
    Guid? OpenPunchId,
    DateTimeOffset? PunchInAt,
    DateTimeOffset? PunchOutAt,
    DateOnly WorkDate,
    decimal TodayWorkedMinutes);

public record AdminUpdatePunchRequest(
    DateOnly WorkDate,
    DateTimeOffset? PunchInAt,
    DateTimeOffset? PunchOutAt,
    string? Note = null);

public record HrAdminUserOptionDto(
    Guid AdminUserId,
    string Username,
    string DisplayName,
    Guid? LinkedEmployeeId,
    string? LinkedEmployeeName);

public record LinkEmployeeAdminUserRequest(Guid? AdminUserId);
