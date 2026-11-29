using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Sugarista.Api.Authorization;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.ContentPlanning;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;

namespace Sugarista.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/admin/content-planning")]
public sealed class AdminContentPlanningRemindersController : ControllerBase
{
    private readonly IApplicationDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly IDateTime _dateTime;
    private readonly IAuditLog _auditLog;
    private readonly ContentReminderEngine _reminderEngine;

    public AdminContentPlanningRemindersController(
        IApplicationDbContext db,
        ICurrentUserService currentUser,
        IDateTime dateTime,
        IAuditLog auditLog,
        ContentReminderEngine reminderEngine)
    {
        _db = db;
        _currentUser = currentUser;
        _dateTime = dateTime;
        _auditLog = auditLog;
        _reminderEngine = reminderEngine;
    }

    private Guid? CurrentUserGuid => Guid.TryParse(_currentUser.UserId, out var g) ? g : null;

    private string ActorName => User.Identity?.Name ?? "ادمین";

    // ── Reminder Rules ───────────────────────────────────────────────────────
    [HttpGet("reminder-rules")]
    [RequirePermission(AdminPermissions.ContentCalendar.View)]
    public async Task<IActionResult> GetReminderRules(CancellationToken ct)
    {
        await ContentPlanningSeeder.EnsureDefaultsAsync(_db, ct);
        var rules = await _db.ContentReminderRules.AsNoTracking()
            .Include(r => r.Template)
            .OrderByDescending(r => r.IsActive)
            .ThenByDescending(r => r.DaysBefore)
            .ToListAsync(ct);

        return Ok(rules.Select(r => new
        {
            r.Id,
            r.Name,
            ScopeType = r.ScopeType.ToString(),
            r.OccasionId,
            r.CategoryId,
            r.CampaignId,
            r.TaskId,
            r.ContentPlanItemId,
            r.DaysBefore,
            r.SendTimeLocal,
            RecipientUserIds = ContentPlanningHelpers.ParseGuidList(r.RecipientUserIdsJson),
            CustomPhoneNumbers = ContentPlanningHelpers.ParseStringList(r.CustomPhoneNumbersJson),
            r.IncludeOwner,
            r.IncludeCoOwners,
            r.TemplateId,
            TemplateName = r.Template?.Name,
            r.RepeatIfIncomplete,
            r.RepeatIntervalHours,
            r.IsActive
        }));
    }

    [HttpPost("reminder-rules")]
    [RequirePermission(AdminPermissions.ContentCalendar.SmsManage)]
    public async Task<IActionResult> CreateReminderRule([FromBody] UpsertReminderRuleRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Name)) return BadRequest(new { message = "نام قانون یادآوری الزامی است." });
        var rule = new ContentReminderRule
        {
            Name = req.Name.Trim(),
            ScopeType = req.ScopeType,
            OccasionId = req.OccasionId,
            CategoryId = req.CategoryId,
            CampaignId = req.CampaignId,
            TaskId = req.TaskId,
            ContentPlanItemId = req.ContentPlanItemId,
            DaysBefore = Math.Clamp(req.DaysBefore, 0, 180),
            SendTimeLocal = string.IsNullOrWhiteSpace(req.SendTimeLocal) ? "10:00" : req.SendTimeLocal.Trim(),
            RecipientUserIdsJson = ContentPlanningHelpers.SerializeJson(req.RecipientUserIds ?? []),
            CustomPhoneNumbersJson = ContentPlanningHelpers.SerializeJson(req.CustomPhoneNumbers ?? []),
            IncludeOwner = req.IncludeOwner,
            IncludeCoOwners = req.IncludeCoOwners,
            TemplateId = req.TemplateId,
            RepeatIfIncomplete = req.RepeatIfIncomplete,
            RepeatIntervalHours = Math.Clamp(req.RepeatIntervalHours, 1, 720),
            IsActive = req.IsActive
        };
        _db.ContentReminderRules.Add(rule);
        _db.ContentActivityLogs.Add(new ContentActivityLog
        {
            EntityType = "ReminderRule",
            EntityId = rule.Id,
            EntityTitle = rule.Name,
            Action = "Created",
            ActorUserId = CurrentUserGuid,
            ActorName = ActorName
        });
        await _db.SaveChangesAsync(ct);
        return Ok(new { rule.Id });
    }

    [HttpPut("reminder-rules/{id:guid}")]
    [RequirePermission(AdminPermissions.ContentCalendar.SmsManage)]
    public async Task<IActionResult> UpdateReminderRule(Guid id, [FromBody] UpsertReminderRuleRequest req, CancellationToken ct)
    {
        var rule = await _db.ContentReminderRules.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (rule is null) return NotFound();
        if (string.IsNullOrWhiteSpace(req.Name)) return BadRequest(new { message = "نام قانون یادآوری الزامی است." });

        rule.Name = req.Name.Trim();
        rule.ScopeType = req.ScopeType;
        rule.OccasionId = req.OccasionId;
        rule.CategoryId = req.CategoryId;
        rule.CampaignId = req.CampaignId;
        rule.TaskId = req.TaskId;
        rule.ContentPlanItemId = req.ContentPlanItemId;
        rule.DaysBefore = Math.Clamp(req.DaysBefore, 0, 180);
        rule.SendTimeLocal = string.IsNullOrWhiteSpace(req.SendTimeLocal) ? "10:00" : req.SendTimeLocal.Trim();
        rule.RecipientUserIdsJson = ContentPlanningHelpers.SerializeJson(req.RecipientUserIds ?? []);
        rule.CustomPhoneNumbersJson = ContentPlanningHelpers.SerializeJson(req.CustomPhoneNumbers ?? []);
        rule.IncludeOwner = req.IncludeOwner;
        rule.IncludeCoOwners = req.IncludeCoOwners;
        rule.TemplateId = req.TemplateId;
        rule.RepeatIfIncomplete = req.RepeatIfIncomplete;
        rule.RepeatIntervalHours = Math.Clamp(req.RepeatIntervalHours, 1, 720);
        rule.IsActive = req.IsActive;

        await _db.SaveChangesAsync(ct);
        return Ok(new { rule.Id });
    }

    [HttpDelete("reminder-rules/{id:guid}")]
    [RequirePermission(AdminPermissions.ContentCalendar.SmsManage)]
    public async Task<IActionResult> DeleteReminderRule(Guid id, CancellationToken ct)
    {
        var rule = await _db.ContentReminderRules.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (rule is null) return NotFound();
        _db.ContentReminderRules.Remove(rule);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    // ── SMS Templates ────────────────────────────────────────────────────────
    [HttpGet("sms-templates")]
    [RequirePermission(AdminPermissions.ContentCalendar.View)]
    public async Task<IActionResult> GetSmsTemplates(CancellationToken ct)
    {
        await ContentPlanningSeeder.EnsureDefaultsAsync(_db, ct);
        var rows = await _db.ContentSmsTemplates.AsNoTracking()
            .OrderBy(t => t.Category).ThenBy(t => t.Name)
            .ToListAsync(ct);
        return Ok(rows);
    }

    [HttpPost("sms-templates")]
    [RequirePermission(AdminPermissions.ContentCalendar.SmsManage)]
    public async Task<IActionResult> CreateSmsTemplate([FromBody] UpsertSmsTemplateRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Name) || string.IsNullOrWhiteSpace(req.Body))
            return BadRequest(new { message = "نام و متن قالب پیامک الزامی است." });

        var code = string.IsNullOrWhiteSpace(req.Code)
            ? $"tpl-{Guid.NewGuid():N}"[..16]
            : req.Code.Trim().ToLowerInvariant();

        if (await _db.ContentSmsTemplates.AnyAsync(t => t.Code == code, ct))
            return Conflict(new { message = "کد قالب تکراری است." });

        var tpl = new ContentSmsTemplate
        {
            Name = req.Name.Trim(),
            Code = code,
            Body = req.Body.Trim(),
            Category = string.IsNullOrWhiteSpace(req.Category) ? "Occasion" : req.Category.Trim(),
            IsActive = req.IsActive
        };
        _db.ContentSmsTemplates.Add(tpl);
        await _db.SaveChangesAsync(ct);
        return Ok(new { tpl.Id });
    }

    [HttpPut("sms-templates/{id:guid}")]
    [RequirePermission(AdminPermissions.ContentCalendar.SmsManage)]
    public async Task<IActionResult> UpdateSmsTemplate(Guid id, [FromBody] UpsertSmsTemplateRequest req, CancellationToken ct)
    {
        var tpl = await _db.ContentSmsTemplates.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (tpl is null) return NotFound();
        if (string.IsNullOrWhiteSpace(req.Name) || string.IsNullOrWhiteSpace(req.Body))
            return BadRequest(new { message = "نام و متن قالب پیامک الزامی است." });

        tpl.Name = req.Name.Trim();
        tpl.Body = req.Body.Trim();
        tpl.Category = string.IsNullOrWhiteSpace(req.Category) ? tpl.Category : req.Category.Trim();
        tpl.IsActive = req.IsActive;
        await _db.SaveChangesAsync(ct);
        return Ok(new { tpl.Id });
    }

    [HttpDelete("sms-templates/{id:guid}")]
    [RequirePermission(AdminPermissions.ContentCalendar.SmsManage)]
    public async Task<IActionResult> DeleteSmsTemplate(Guid id, CancellationToken ct)
    {
        var tpl = await _db.ContentSmsTemplates.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (tpl is null) return NotFound();
        _db.ContentSmsTemplates.Remove(tpl);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    // ── Scheduled Reminders & History ────────────────────────────────────────
    [HttpGet("reminders")]
    [RequirePermission(AdminPermissions.ContentCalendar.View)]
    public async Task<IActionResult> GetScheduledReminders(
        [FromQuery] ScheduledReminderStatus? status,
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 40,
        CancellationToken ct = default)
    {
        var setting = await ContentPlanningSeeder.EnsureDefaultsAsync(_db, ct);
        var tz = ContentPlanningHelpers.ResolveTimeZone(setting.TimeZoneId);
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.ContentScheduledReminders.AsNoTracking().AsQueryable();
        if (status.HasValue) query = query.Where(r => r.Status == status.Value);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var q = search.Trim().ToLowerInvariant();
            query = query.Where(r =>
                r.TargetTitle.ToLower().Contains(q) ||
                r.RecipientPhone.Contains(q) ||
                (r.RecipientName != null && r.RecipientName.ToLower().Contains(q)));
        }

        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(r => r.ScheduledForUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return Ok(new
        {
            total,
            page,
            pageSize,
            items = rows.Select(r => new
            {
                r.Id,
                TargetEntityType = r.TargetEntityType.ToString(),
                r.TargetEntityId,
                r.TargetTitle,
                r.RecipientPhone,
                r.RecipientName,
                r.RenderedMessage,
                r.ScheduledForUtc,
                JalaliScheduledFor = ContentPlanningHelpers.FormatJalaliDate(r.ScheduledForUtc, tz),
                Status = r.Status.ToString(),
                r.RetryCount,
                r.NextRetryAtUtc,
                r.SentAtUtc,
                r.ProviderMessageId,
                r.LastError
            })
        });
    }

    [HttpPost("reminders/{id:guid}/retry")]
    [RequirePermission(AdminPermissions.ContentCalendar.SmsManage)]
    public async Task<IActionResult> RetryReminder(Guid id, CancellationToken ct)
    {
        var r = await _db.ContentScheduledReminders.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (r is null) return NotFound();
        r.Status = ScheduledReminderStatus.RetryScheduled;
        r.NextRetryAtUtc = _dateTime.UtcNow;
        r.LockedUntilUtc = null;
        r.LastError = null;
        await _db.SaveChangesAsync(ct);
        return Ok(new { queued = true });
    }

    [HttpPost("reminders/{id:guid}/cancel")]
    [RequirePermission(AdminPermissions.ContentCalendar.SmsManage)]
    public async Task<IActionResult> CancelReminder(Guid id, CancellationToken ct)
    {
        var r = await _db.ContentScheduledReminders.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (r is null) return NotFound();
        if (r.Status == ScheduledReminderStatus.Sent) return BadRequest(new { message = "پیامک ارسال‌شده قابل لغو نیست." });
        r.Status = ScheduledReminderStatus.Cancelled;
        r.LockedUntilUtc = null;
        r.LastError = $"لغو دستی توسط {ActorName}";
        await _db.SaveChangesAsync(ct);
        return Ok(new { cancelled = true });
    }

    [HttpPost("reminders/run-now")]
    [RequirePermission(AdminPermissions.ContentCalendar.SmsManage)]
    public async Task<IActionResult> RunRemindersNow(CancellationToken ct)
    {
        var summary = await _reminderEngine.RunTickAsync(ct);
        _auditLog.Write("content.reminders.manual-tick", ActorName, summary);
        return Ok(summary);
    }

    [HttpPost("reminders/test-sms")]
    [RequirePermission(AdminPermissions.ContentCalendar.SmsManage)]
    public async Task<IActionResult> SendTestSms([FromBody] SendContentTestSmsRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.PhoneNumber)) return BadRequest(new { message = "شماره موبایل الزامی است." });
        var result = await _reminderEngine.SendTestSmsAsync(req.PhoneNumber.Trim(), req.TemplateId, req.CustomBody, ActorName, ct);
        _auditLog.Write("content.reminders.test-sms", req.PhoneNumber.Trim(), new { result.Success, result.Error });
        return Ok(result);
    }

    // ── Settings & Taxonomies ────────────────────────────────────────────────
    [HttpGet("settings")]
    [RequirePermission(AdminPermissions.ContentCalendar.View)]
    public async Task<IActionResult> GetSettings(CancellationToken ct)
    {
        var setting = await ContentPlanningSeeder.EnsureDefaultsAsync(_db, ct);
        return Ok(setting);
    }

    [HttpPut("settings")]
    [RequirePermission(AdminPermissions.ContentCalendar.SettingsManage)]
    public async Task<IActionResult> UpdateSettings([FromBody] UpdateContentModuleSettingRequest req, CancellationToken ct)
    {
        var setting = await ContentPlanningSeeder.EnsureDefaultsAsync(_db, ct);
        setting.IsEnabled = req.IsEnabled;
        setting.SmsRemindersEnabled = req.SmsRemindersEnabled;
        setting.TimeZoneId = string.IsNullOrWhiteSpace(req.TimeZoneId) ? "Asia/Tehran" : req.TimeZoneId.Trim();
        setting.DefaultCalendarType = string.IsNullOrWhiteSpace(req.DefaultCalendarType) ? "Jalali" : req.DefaultCalendarType.Trim();
        setting.DefaultSendTime = string.IsNullOrWhiteSpace(req.DefaultSendTime) ? "10:00" : req.DefaultSendTime.Trim();
        if (!string.IsNullOrWhiteSpace(req.DefaultLeadDaysJson)) setting.DefaultLeadDaysJson = req.DefaultLeadDaysJson;
        if (!string.IsNullOrWhiteSpace(req.DefaultRecipientUserIdsJson)) setting.DefaultRecipientUserIdsJson = req.DefaultRecipientUserIdsJson;
        if (!string.IsNullOrWhiteSpace(req.DefaultCustomPhonesJson)) setting.DefaultCustomPhonesJson = req.DefaultCustomPhonesJson;
        setting.DefaultSmsTemplateId = req.DefaultSmsTemplateId;
        setting.MaxRetryCount = Math.Clamp(req.MaxRetryCount, 0, 10);
        setting.RetryDelayMinutes = Math.Clamp(req.RetryDelayMinutes, 1, 1440);
        setting.TaskRemindersEnabled = req.TaskRemindersEnabled;
        setting.InternalNotificationsEnabled = req.InternalNotificationsEnabled;
        setting.RestrictUsersToAssignedOnly = req.RestrictUsersToAssignedOnly;
        setting.DefaultCalendarView = string.IsNullOrWhiteSpace(req.DefaultCalendarView) ? "month" : req.DefaultCalendarView.Trim();
        if (!string.IsNullOrWhiteSpace(req.CampaignTypesJson)) setting.CampaignTypesJson = req.CampaignTypesJson;
        if (!string.IsNullOrWhiteSpace(req.WorkflowStatusesJson)) setting.WorkflowStatusesJson = req.WorkflowStatusesJson;
        setting.RequireApprovalBeforeSchedule = req.RequireApprovalBeforeSchedule;
        setting.BlockDeleteLinkedOccasion = req.BlockDeleteLinkedOccasion;
        setting.WorkerBatchSize = Math.Clamp(req.WorkerBatchSize, 5, 100);

        _db.ContentActivityLogs.Add(new ContentActivityLog
        {
            EntityType = "Settings",
            EntityId = setting.Id,
            EntityTitle = "تنظیمات ماژول تقویم محتوایی",
            Action = "Updated",
            ActorUserId = CurrentUserGuid,
            ActorName = ActorName
        });
        await _db.SaveChangesAsync(ct);
        _auditLog.Write("content.settings.updated", ActorName, new { setting.IsEnabled, setting.SmsRemindersEnabled });
        return Ok(setting);
    }

    [HttpPost("categories")]
    [RequirePermission(AdminPermissions.ContentCalendar.SettingsManage)]
    public async Task<IActionResult> CreateCategory([FromBody] UpsertCategoryRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Name)) return BadRequest(new { message = "نام دسته الزامی است." });
        var slug = string.IsNullOrWhiteSpace(req.Slug) ? $"cat-{Guid.NewGuid():N}"[..14] : req.Slug.Trim().ToLowerInvariant();
        if (await _db.OccasionCategories.AnyAsync(c => c.Slug == slug, ct))
            return Conflict(new { message = "شناسه دسته تکراری است." });

        var cat = new OccasionCategory
        {
            Name = req.Name.Trim(),
            Slug = slug,
            ColorHex = string.IsNullOrWhiteSpace(req.ColorHex) ? "#8b5cf6" : req.ColorHex.Trim(),
            IconKey = string.IsNullOrWhiteSpace(req.IconKey) ? "calendar" : req.IconKey.Trim(),
            Description = req.Description?.Trim(),
            IsActive = req.IsActive,
            SortOrder = req.SortOrder
        };
        _db.OccasionCategories.Add(cat);
        await _db.SaveChangesAsync(ct);
        return Ok(cat);
    }

    [HttpDelete("categories/{id:guid}")]
    [RequirePermission(AdminPermissions.ContentCalendar.SettingsManage)]
    public async Task<IActionResult> DeleteCategory(Guid id, CancellationToken ct)
    {
        var cat = await _db.OccasionCategories.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (cat is null) return NotFound();
        if (await _db.Occasions.AnyAsync(o => o.CategoryId == id, ct))
            return Conflict(new { message = "مناسبت‌هایی به این دسته متصل هستند و امکان حذف آن نیست." });
        _db.OccasionCategories.Remove(cat);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("content-types")]
    [RequirePermission(AdminPermissions.ContentCalendar.SettingsManage)]
    public async Task<IActionResult> CreateContentType([FromBody] UpsertContentTypeRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Name)) return BadRequest(new { message = "نام نوع محتوا الزامی است." });
        var slug = string.IsNullOrWhiteSpace(req.Slug) ? $"ct-{Guid.NewGuid():N}"[..14] : req.Slug.Trim().ToLowerInvariant();
        if (await _db.ContentTypeDefinitions.AnyAsync(c => c.Slug == slug, ct))
            return Conflict(new { message = "شناسه نوع محتوا تکراری است." });

        var ctDef = new ContentTypeDefinition
        {
            Name = req.Name.Trim(),
            Slug = slug,
            DefaultPlatform = string.IsNullOrWhiteSpace(req.DefaultPlatform) ? "Instagram" : req.DefaultPlatform.Trim(),
            ColorHex = string.IsNullOrWhiteSpace(req.ColorHex) ? "#0ea5e9" : req.ColorHex.Trim(),
            IsActive = req.IsActive,
            SortOrder = req.SortOrder
        };
        _db.ContentTypeDefinitions.Add(ctDef);
        await _db.SaveChangesAsync(ct);
        return Ok(ctDef);
    }

    [HttpDelete("content-types/{id:guid}")]
    [RequirePermission(AdminPermissions.ContentCalendar.SettingsManage)]
    public async Task<IActionResult> DeleteContentType(Guid id, CancellationToken ct)
    {
        var ctDef = await _db.ContentTypeDefinitions.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (ctDef is null) return NotFound();
        _db.ContentTypeDefinitions.Remove(ctDef);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPut("users/{id:guid}/phone")]
    [RequirePermission(AdminPermissions.ContentCalendar.SettingsManage)]
    public async Task<IActionResult> UpdateUserPhone(Guid id, [FromBody] UpdateUserPhoneRequest req, CancellationToken ct)
    {
        var user = await _db.AdminUsers.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null) return NotFound();
        user.SetPhoneNumber(req.PhoneNumber);
        await _db.SaveChangesAsync(ct);
        return Ok(new { user.Id, user.DisplayName, user.PhoneNumber });
    }

    // ── Reports & Audit Log ──────────────────────────────────────────────────
    [HttpGet("reports")]
    [RequirePermission(AdminPermissions.ContentCalendar.ReportsView)]
    public async Task<IActionResult> GetReports(CancellationToken ct)
    {
        var now = _dateTime.UtcNow;

        var smsByStatus = await _db.ContentScheduledReminders.AsNoTracking()
            .GroupBy(r => r.Status)
            .Select(g => new { Status = g.Key.ToString(), Count = g.Count() })
            .ToListAsync(ct);

        var contentByStatus = await _db.ContentPlanItems.AsNoTracking()
            .GroupBy(c => c.Status)
            .Select(g => new { Status = g.Key.ToString(), Count = g.Count() })
            .ToListAsync(ct);

        var tasksTotal = await _db.ContentTasks.AsNoTracking().CountAsync(ct);
        var tasksCompleted = await _db.ContentTasks.AsNoTracking().CountAsync(t => t.Status == ContentTaskStatus.Completed, ct);
        var tasksOverdue = await _db.ContentTasks.AsNoTracking().CountAsync(t =>
            t.Status != ContentTaskStatus.Completed && t.Status != ContentTaskStatus.Cancelled && t.DueDateUtc != null && t.DueDateUtc < now, ct);

        var campaigns = await _db.MarketingCampaigns.AsNoTracking()
            .OrderByDescending(c => c.StartDateUtc)
            .Take(25)
            .Select(c => new
            {
                c.Id,
                c.Name,
                Status = c.Status.ToString(),
                c.PlannedBudget,
                ContentTotal = c.ContentItems.Count,
                ContentPublished = c.ContentItems.Count(x => x.Status == ContentPlanStatus.Published),
                TasksTotal = c.Tasks.Count,
                TasksCompleted = c.Tasks.Count(x => x.Status == ContentTaskStatus.Completed)
            })
            .ToListAsync(ct);

        return Ok(new
        {
            smsByStatus,
            contentByStatus,
            tasksSummary = new { total = tasksTotal, completed = tasksCompleted, overdue = tasksOverdue },
            campaigns
        });
    }

    [HttpGet("activity-logs")]
    [RequirePermission(AdminPermissions.ContentCalendar.ReportsView)]
    public async Task<IActionResult> GetActivityLogs(
        [FromQuery] string? entityType,
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken ct = default)
    {
        var setting = await ContentPlanningSeeder.EnsureDefaultsAsync(_db, ct);
        var tz = ContentPlanningHelpers.ResolveTimeZone(setting.TimeZoneId);
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.ContentActivityLogs.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(entityType)) query = query.Where(a => a.EntityType == entityType);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var q = search.Trim().ToLowerInvariant();
            query = query.Where(a =>
                a.EntityTitle.ToLower().Contains(q) ||
                a.ActorName.ToLower().Contains(q) ||
                a.Action.ToLower().Contains(q));
        }

        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(a => a.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return Ok(new
        {
            total,
            page,
            pageSize,
            items = rows.Select(a => new
            {
                a.Id,
                a.EntityType,
                a.EntityId,
                a.EntityTitle,
                a.Action,
                a.FieldName,
                a.OldValue,
                a.NewValue,
                a.Note,
                a.ActorName,
                a.CreatedAt,
                JalaliDate = ContentPlanningHelpers.FormatJalaliDate(a.CreatedAt, tz)
            })
        });
    }
}

public sealed record UpsertReminderRuleRequest(
    string Name,
    ReminderScopeType ScopeType,
    Guid? OccasionId,
    Guid? CategoryId,
    Guid? CampaignId,
    Guid? TaskId,
    Guid? ContentPlanItemId,
    int DaysBefore,
    string SendTimeLocal,
    List<Guid>? RecipientUserIds,
    List<string>? CustomPhoneNumbers,
    bool IncludeOwner,
    bool IncludeCoOwners,
    Guid? TemplateId,
    bool RepeatIfIncomplete,
    int RepeatIntervalHours,
    bool IsActive);

public sealed record UpsertSmsTemplateRequest(string Name, string? Code, string Body, string? Category, bool IsActive);

public sealed record SendContentTestSmsRequest(string PhoneNumber, Guid? TemplateId, string? CustomBody);

public sealed record UpdateContentModuleSettingRequest(
    bool IsEnabled,
    bool SmsRemindersEnabled,
    string? TimeZoneId,
    string? DefaultCalendarType,
    string? DefaultSendTime,
    string? DefaultLeadDaysJson,
    string? DefaultRecipientUserIdsJson,
    string? DefaultCustomPhonesJson,
    Guid? DefaultSmsTemplateId,
    int MaxRetryCount,
    int RetryDelayMinutes,
    bool TaskRemindersEnabled,
    bool InternalNotificationsEnabled,
    bool RestrictUsersToAssignedOnly,
    string? DefaultCalendarView,
    string? CampaignTypesJson,
    string? WorkflowStatusesJson,
    bool RequireApprovalBeforeSchedule,
    bool BlockDeleteLinkedOccasion,
    int WorkerBatchSize);

public sealed record UpsertCategoryRequest(string Name, string? Slug, string? ColorHex, string? IconKey, string? Description, bool IsActive, int SortOrder);

public sealed record UpsertContentTypeRequest(string Name, string? Slug, string? DefaultPlatform, string? ColorHex, bool IsActive, int SortOrder);

public sealed record UpdateUserPhoneRequest(string? PhoneNumber);
