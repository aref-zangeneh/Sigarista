using ClosedXML.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Sugarista.Api.Authorization;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.ContentPlanning;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;
using System.Text;

namespace Sugarista.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/admin/content-planning")]
public sealed class AdminContentPlanningController : ControllerBase
{
    private readonly IApplicationDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly IDateTime _dateTime;
    private readonly IAuditLog _auditLog;
    private readonly ContentReminderEngine _reminderEngine;

    public AdminContentPlanningController(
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

    private bool HasPermission(string permission) => _currentUser.IsSuperAdmin || _currentUser.HasPermission(permission);

    private Guid? CurrentUserGuid => Guid.TryParse(_currentUser.UserId, out var g) ? g : null;

    private bool ShouldRestrictToAssigned(ContentModuleSetting setting) =>
        setting.RestrictUsersToAssignedOnly && !HasPermission(AdminPermissions.ContentCalendar.SettingsManage);

    private string ActorName => User.Identity?.Name ?? "ادمین";

    private async Task AddActivityAsync(
        string entityType,
        Guid entityId,
        string entityTitle,
        string action,
        string? fieldName = null,
        string? oldValue = null,
        string? newValue = null,
        string? note = null,
        CancellationToken ct = default)
    {
        _db.ContentActivityLogs.Add(new ContentActivityLog
        {
            EntityType = entityType,
            EntityId = entityId,
            EntityTitle = entityTitle.Length > 215 ? entityTitle[..215] : entityTitle,
            Action = action,
            FieldName = fieldName,
            OldValue = oldValue,
            NewValue = newValue,
            Note = note,
            ActorUserId = CurrentUserGuid,
            ActorName = ActorName
        });
        await Task.CompletedTask;
    }

    // ── Bootstrap ────────────────────────────────────────────────────────────
    [HttpGet("bootstrap")]
    [RequirePermission(AdminPermissions.ContentCalendar.View)]
    public async Task<IActionResult> GetBootstrap(CancellationToken ct)
    {
        var setting = await ContentPlanningSeeder.EnsureDefaultsAsync(_db, ct);
        var categories = await _db.OccasionCategories.AsNoTracking()
            .OrderBy(c => c.SortOrder).ThenBy(c => c.Name)
            .Select(c => new { c.Id, c.Name, c.Slug, c.ColorHex, c.IconKey, c.Description, c.IsSystem, c.IsActive, c.SortOrder })
            .ToListAsync(ct);

        var contentTypes = await _db.ContentTypeDefinitions.AsNoTracking()
            .OrderBy(t => t.SortOrder).ThenBy(t => t.Name)
            .Select(t => new { t.Id, t.Name, t.Slug, t.DefaultPlatform, t.ColorHex, t.IsSystem, t.IsActive, t.SortOrder })
            .ToListAsync(ct);

        var users = await _db.AdminUsers.AsNoTracking()
            .Where(u => u.IsActive)
            .OrderBy(u => u.DisplayName)
            .Select(u => new { u.Id, u.Username, u.DisplayName, u.Role, u.PhoneNumber })
            .ToListAsync(ct);

        var campaigns = await _db.MarketingCampaigns.AsNoTracking()
            .OrderByDescending(c => c.StartDateUtc)
            .Take(100)
            .Select(c => new { c.Id, c.Name, c.Status })
            .ToListAsync(ct);

        return Ok(new
        {
            setting,
            categories,
            contentTypes,
            users,
            campaigns,
            currentUserId = CurrentUserGuid,
            permissions = new
            {
                canCreateOccasion = HasPermission(AdminPermissions.ContentCalendar.OccasionsCreate),
                canUpdateOccasion = HasPermission(AdminPermissions.ContentCalendar.OccasionsUpdate),
                canDeleteOccasion = HasPermission(AdminPermissions.ContentCalendar.OccasionsDelete),
                canManageCampaigns = HasPermission(AdminPermissions.ContentCalendar.CampaignsManage),
                canCreateContent = HasPermission(AdminPermissions.ContentCalendar.ContentCreate),
                canUpdateContent = HasPermission(AdminPermissions.ContentCalendar.ContentUpdate),
                canApproveContent = HasPermission(AdminPermissions.ContentCalendar.ContentApprove),
                canManageTasks = HasPermission(AdminPermissions.ContentCalendar.TasksManage),
                canViewReports = HasPermission(AdminPermissions.ContentCalendar.ReportsView),
                canManageSettings = HasPermission(AdminPermissions.ContentCalendar.SettingsManage),
                canManageSms = HasPermission(AdminPermissions.ContentCalendar.SmsManage),
            }
        });
    }

    // ── Dashboard ────────────────────────────────────────────────────────────
    [HttpGet("dashboard")]
    [RequirePermission(AdminPermissions.ContentCalendar.View)]
    public async Task<IActionResult> GetDashboard(CancellationToken ct)
    {
        var setting = await ContentPlanningSeeder.EnsureDefaultsAsync(_db, ct);
        var tz = ContentPlanningHelpers.ResolveTimeZone(setting.TimeZoneId);
        var now = _dateTime.UtcNow;
        var in7 = now.AddDays(7);
        var in30 = now.AddDays(30);
        var restrict = ShouldRestrictToAssigned(setting);
        var uid = CurrentUserGuid;

        var activeOccasions = await _db.Occasions.AsNoTracking()
            .Include(o => o.Category)
            .Where(o => o.IsActive)
            .ToListAsync(ct);

        var upcomingOccasions = activeOccasions
            .Select(o => new
            {
                o.Id,
                o.Title,
                CategoryName = o.Category?.Name ?? "",
                CategoryColor = o.Category?.ColorHex ?? "#8b5cf6",
                o.Priority,
                o.IsRecurringYearly,
                NextUtc = ContentPlanningHelpers.ResolveNextOccurrenceUtc(o, now, tz)
            })
            .Where(x => x.NextUtc >= now.AddDays(-1) && x.NextUtc <= in30)
            .OrderBy(x => x.NextUtc)
            .Select(x => new
            {
                x.Id,
                x.Title,
                x.CategoryName,
                x.CategoryColor,
                Priority = x.Priority.ToString(),
                x.IsRecurringYearly,
                DateUtc = x.NextUtc,
                JalaliDate = ContentPlanningHelpers.FormatJalaliDate(x.NextUtc, tz),
                DaysRemaining = Math.Max(0, (int)Math.Ceiling((x.NextUtc - now).TotalDays))
            })
            .ToList();

        var eventsNext7Days = upcomingOccasions.Count(x => x.DateUtc <= in7);
        var eventsNext30Days = upcomingOccasions.Count;

        var taskQuery = _db.ContentTasks.AsNoTracking().AsQueryable();
        if (restrict && uid.HasValue)
        {
            var uidStr = uid.Value.ToString();
            taskQuery = taskQuery.Where(t => t.AssigneeUserId == uid || t.CollaboratorIdsJson.Contains(uidStr));
        }

        var openTasks = await taskQuery.CountAsync(t => t.Status != ContentTaskStatus.Completed && t.Status != ContentTaskStatus.Cancelled, ct);
        var overdueTasks = await taskQuery.CountAsync(t =>
            t.Status != ContentTaskStatus.Completed && t.Status != ContentTaskStatus.Cancelled && t.DueDateUtc != null && t.DueDateUtc < now, ct);

        var contentQuery = _db.ContentPlanItems.AsNoTracking().AsQueryable();
        if (restrict && uid.HasValue)
        {
            contentQuery = contentQuery.Where(c => c.CreatorUserId == uid || c.ApproverUserId == uid);
        }

        var pendingReviewContent = await contentQuery.CountAsync(c => c.Status == ContentPlanStatus.PendingReview, ct);
        var readyContent = await contentQuery.CountAsync(c => c.Status == ContentPlanStatus.Approved || c.Status == ContentPlanStatus.Scheduled, ct);
        var publishedContent = await contentQuery.CountAsync(c => c.Status == ContentPlanStatus.Published, ct);
        var activeCampaigns = await _db.MarketingCampaigns.AsNoTracking().CountAsync(c => c.Status == MarketingCampaignStatus.Active || c.Status == MarketingCampaignStatus.Planned, ct);

        var sentReminders = await _db.ContentScheduledReminders.AsNoTracking().CountAsync(r => r.Status == ScheduledReminderStatus.Sent, ct);
        var failedReminders = await _db.ContentScheduledReminders.AsNoTracking().CountAsync(r => r.Status == ScheduledReminderStatus.Failed, ct);
        var pendingReminders = await _db.ContentScheduledReminders.AsNoTracking().CountAsync(r => r.Status == ScheduledReminderStatus.Pending || r.Status == ScheduledReminderStatus.RetryScheduled, ct);

        var userNames = await _db.AdminUsers.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.DisplayName, ct);
        var rawTasksByAssignee = await taskQuery
            .Where(t => t.Status != ContentTaskStatus.Cancelled)
            .GroupBy(t => t.AssigneeUserId)
            .Select(g => new
            {
                AssigneeUserId = g.Key,
                Total = g.Count(),
                Open = g.Count(t => t.Status != ContentTaskStatus.Completed),
                Overdue = g.Count(t => t.Status != ContentTaskStatus.Completed && t.DueDateUtc != null && t.DueDateUtc < now),
                Completed = g.Count(t => t.Status == ContentTaskStatus.Completed)
            })
            .ToListAsync(ct);

        var tasksByAssignee = rawTasksByAssignee.Select(x => new
        {
            x.AssigneeUserId,
            AssigneeName = x.AssigneeUserId.HasValue && userNames.TryGetValue(x.AssigneeUserId.Value, out var n) ? n : "تعیین‌نشده",
            x.Total,
            x.Open,
            x.Overdue,
            x.Completed
        }).OrderByDescending(x => x.Open).ToList();

        return Ok(new
        {
            kpis = new
            {
                eventsNext7Days,
                eventsNext30Days,
                openTasks,
                overdueTasks,
                pendingReviewContent,
                readyContent,
                publishedContent,
                activeCampaigns,
                sentReminders,
                failedReminders,
                pendingReminders
            },
            upcomingOccasions = upcomingOccasions.Take(12),
            tasksByAssignee
        });
    }

    // ── Unified Calendar Feed ────────────────────────────────────────────────
    [HttpGet("calendar")]
    [RequirePermission(AdminPermissions.ContentCalendar.View)]
    public async Task<IActionResult> GetCalendarFeed(
        [FromQuery] DateTimeOffset? from,
        [FromQuery] DateTimeOffset? to,
        [FromQuery] Guid? categoryId,
        [FromQuery] Guid? ownerId,
        [FromQuery] Guid? campaignId,
        [FromQuery] string? status,
        [FromQuery] string? search,
        CancellationToken ct = default)
    {
        var setting = await ContentPlanningSeeder.EnsureDefaultsAsync(_db, ct);
        var tz = ContentPlanningHelpers.ResolveTimeZone(setting.TimeZoneId);
        var rangeStart = from ?? _dateTime.UtcNow.AddDays(-15);
        var rangeEnd = to ?? _dateTime.UtcNow.AddDays(45);
        var restrict = ShouldRestrictToAssigned(setting);
        var uid = CurrentUserGuid;
        var q = search?.Trim().ToLowerInvariant();

        var users = await _db.AdminUsers.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.DisplayName, ct);
        string UserName(Guid? id) => id.HasValue && users.TryGetValue(id.Value, out var n) ? n : "";

        var items = new List<object>();

        // 1. Occasions (expanded for yearly recurrence)
        var occQuery = _db.Occasions.AsNoTracking().Include(o => o.Category).Where(o => o.IsActive);
        if (categoryId.HasValue) occQuery = occQuery.Where(o => o.CategoryId == categoryId.Value);
        if (ownerId.HasValue) occQuery = occQuery.Where(o => o.PrimaryOwnerId == ownerId.Value);
        if (campaignId.HasValue) occQuery = occQuery.Where(o => o.CampaignId == campaignId.Value);
        if (!string.IsNullOrWhiteSpace(q)) occQuery = occQuery.Where(o => o.Title.ToLower().Contains(q) || (o.Description != null && o.Description.ToLower().Contains(q)));

        var occasions = await occQuery.ToListAsync(ct);
        foreach (var occ in occasions)
        {
            var expanded = ContentPlanningHelpers.ExpandOccurrencesInRange(occ, rangeStart, rangeEnd, tz);
            foreach (var occDate in expanded)
            {
                var span = occ.EndDateUtc.HasValue ? occ.EndDateUtc.Value - occ.StartDateUtc : TimeSpan.Zero;
                var endDate = span > TimeSpan.Zero ? occDate + span : (DateTimeOffset?)null;
                items.Add(new
                {
                    id = occ.Id,
                    entityType = "Occasion",
                    title = occ.Title,
                    startUtc = occDate,
                    endUtc = endDate,
                    jalaliDate = ContentPlanningHelpers.FormatJalaliDate(occDate, tz),
                    color = occ.Category?.ColorHex ?? "#8b5cf6",
                    categoryName = occ.Category?.Name ?? "مناسبت",
                    status = occ.IsActive ? "Active" : "Inactive",
                    priority = occ.Priority.ToString(),
                    ownerName = UserName(occ.PrimaryOwnerId),
                    ownerId = occ.PrimaryOwnerId,
                    campaignId = occ.CampaignId,
                    isRecurringYearly = occ.IsRecurringYearly,
                    description = occ.Description
                });
            }
        }

        // 2. Content Plan Items
        if (!categoryId.HasValue)
        {
            var cQuery = _db.ContentPlanItems.AsNoTracking().Include(c => c.ContentType).AsQueryable();
            if (restrict && uid.HasValue) cQuery = cQuery.Where(c => c.CreatorUserId == uid || c.ApproverUserId == uid);
            if (ownerId.HasValue) cQuery = cQuery.Where(c => c.CreatorUserId == ownerId || c.ApproverUserId == ownerId);
            if (campaignId.HasValue) cQuery = cQuery.Where(c => c.CampaignId == campaignId);
            if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<ContentPlanStatus>(status, true, out var cs)) cQuery = cQuery.Where(c => c.Status == cs);
            if (!string.IsNullOrWhiteSpace(q)) cQuery = cQuery.Where(c => c.Title.ToLower().Contains(q));

            var plans = await cQuery
                .Where(c => (c.PublishAtUtc >= rangeStart && c.PublishAtUtc <= rangeEnd)
                         || (c.DueDateUtc >= rangeStart && c.DueDateUtc <= rangeEnd))
                .ToListAsync(ct);

            foreach (var p in plans)
            {
                var anchor = p.PublishAtUtc ?? p.DueDateUtc!.Value;
                items.Add(new
                {
                    id = p.Id,
                    entityType = "ContentPlan",
                    title = p.Title,
                    startUtc = anchor,
                    endUtc = (DateTimeOffset?)null,
                    jalaliDate = ContentPlanningHelpers.FormatJalaliDate(anchor, tz),
                    color = p.ContentType?.ColorHex ?? "#0284c7",
                    categoryName = p.ContentType?.Name ?? p.Platform,
                    status = p.Status.ToString(),
                    priority = p.Priority.ToString(),
                    ownerName = UserName(p.CreatorUserId),
                    ownerId = p.CreatorUserId,
                    campaignId = p.CampaignId,
                    isRecurringYearly = false,
                    description = p.Brief
                });
            }
        }

        // 3. Campaigns
        if (!categoryId.HasValue)
        {
            var campQuery = _db.MarketingCampaigns.AsNoTracking()
                .Where(c => c.StartDateUtc <= rangeEnd && (c.EndDateUtc ?? c.StartDateUtc) >= rangeStart);
            if (ownerId.HasValue) campQuery = campQuery.Where(c => c.OwnerId == ownerId);
            if (campaignId.HasValue) campQuery = campQuery.Where(c => c.Id == campaignId);
            if (!string.IsNullOrWhiteSpace(q)) campQuery = campQuery.Where(c => c.Name.ToLower().Contains(q));

            var camps = await campQuery.ToListAsync(ct);
            foreach (var c in camps)
            {
                items.Add(new
                {
                    id = c.Id,
                    entityType = "Campaign",
                    title = c.Name,
                    startUtc = c.StartDateUtc,
                    endUtc = c.EndDateUtc,
                    jalaliDate = ContentPlanningHelpers.FormatJalaliDate(c.StartDateUtc, tz),
                    color = "#e11d48",
                    categoryName = "کمپین بازاریابی",
                    status = c.Status.ToString(),
                    priority = "High",
                    ownerName = UserName(c.OwnerId),
                    ownerId = c.OwnerId,
                    campaignId = (Guid?)c.Id,
                    isRecurringYearly = false,
                    description = c.Goal ?? c.Description
                });
            }
        }

        // 4. Tasks
        if (!categoryId.HasValue)
        {
            var tQuery = _db.ContentTasks.AsNoTracking()
                .Where(t => t.DueDateUtc != null && t.DueDateUtc >= rangeStart && t.DueDateUtc <= rangeEnd);
            if (restrict && uid.HasValue)
            {
                var uidStr = uid.Value.ToString();
                tQuery = tQuery.Where(t => t.AssigneeUserId == uid || t.CollaboratorIdsJson.Contains(uidStr));
            }
            if (ownerId.HasValue) tQuery = tQuery.Where(t => t.AssigneeUserId == ownerId);
            if (campaignId.HasValue) tQuery = tQuery.Where(t => t.CampaignId == campaignId);
            if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<ContentTaskStatus>(status, true, out var ts)) tQuery = tQuery.Where(t => t.Status == ts);
            if (!string.IsNullOrWhiteSpace(q)) tQuery = tQuery.Where(t => t.Title.ToLower().Contains(q));

            var tasks = await tQuery.ToListAsync(ct);
            foreach (var t in tasks)
            {
                items.Add(new
                {
                    id = t.Id,
                    entityType = "Task",
                    title = t.Title,
                    startUtc = t.DueDateUtc!.Value,
                    endUtc = (DateTimeOffset?)null,
                    jalaliDate = ContentPlanningHelpers.FormatJalaliDate(t.DueDateUtc!.Value, tz),
                    color = "#16a34a",
                    categoryName = "وظیفه",
                    status = t.Status.ToString(),
                    priority = t.Priority.ToString(),
                    ownerName = UserName(t.AssigneeUserId),
                    ownerId = t.AssigneeUserId,
                    campaignId = t.CampaignId,
                    isRecurringYearly = false,
                    description = t.Description
                });
            }
        }

        return Ok(new { items });
    }

    // ── Drag & Drop Move ─────────────────────────────────────────────────────
    [HttpPatch("calendar/move")]
    [RequireAnyPermission(
        AdminPermissions.ContentCalendar.OccasionsUpdate,
        AdminPermissions.ContentCalendar.ContentUpdate,
        AdminPermissions.ContentCalendar.TasksManage,
        AdminPermissions.ContentCalendar.CampaignsManage)]
    public async Task<IActionResult> MoveCalendarItem([FromBody] MoveCalendarItemRequest req, CancellationToken ct)
    {
        var setting = await ContentPlanningSeeder.EnsureDefaultsAsync(_db, ct);
        var tz = ContentPlanningHelpers.ResolveTimeZone(setting.TimeZoneId);

        switch (req.EntityType)
        {
            case "Occasion":
                if (!HasPermission(AdminPermissions.ContentCalendar.OccasionsUpdate)) return Forbid();
                var occ = await _db.Occasions.FirstOrDefaultAsync(x => x.Id == req.EntityId, ct);
                if (occ is null) return NotFound();
                var oldDate = ContentPlanningHelpers.FormatJalaliDate(occ.StartDateUtc, tz);
                var span = occ.EndDateUtc.HasValue ? occ.EndDateUtc.Value - occ.StartDateUtc : TimeSpan.Zero;
                occ.StartDateUtc = req.NewDateUtc.ToUniversalTime();
                if (span > TimeSpan.Zero) occ.EndDateUtc = occ.StartDateUtc + span;
                if (occ.CalendarSource == OccasionCalendarSource.Jalali)
                {
                    var j = ContentPlanningHelpers.ToJalali(occ.StartDateUtc, tz);
                    occ.JalaliMonth = j.Month;
                    occ.JalaliDay = j.Day;
                }
                occ.DedupeKey = ContentPlanningHelpers.BuildOccasionDedupeKey(occ.Title, occ.StartDateUtc, occ.IsRecurringYearly, occ.CalendarSource, occ.JalaliMonth, occ.JalaliDay, tz);
                await AddActivityAsync("Occasion", occ.Id, occ.Title, "Rescheduled", "StartDateUtc", oldDate, ContentPlanningHelpers.FormatJalaliDate(occ.StartDateUtc, tz), "جابه‌جایی در تقویم", ct);
                await _db.SaveChangesAsync(ct);
                await _reminderEngine.InvalidatePendingRemindersForTargetAsync(ReminderTargetType.Occasion, occ.Id, "تاریخ مناسبت تغییر کرد.", ct);
                return Ok(new { moved = true });

            case "ContentPlan":
                if (!HasPermission(AdminPermissions.ContentCalendar.ContentUpdate)) return Forbid();
                var plan = await _db.ContentPlanItems.FirstOrDefaultAsync(x => x.Id == req.EntityId, ct);
                if (plan is null) return NotFound();
                var oldPub = plan.PublishAtUtc.HasValue ? ContentPlanningHelpers.FormatJalaliDate(plan.PublishAtUtc.Value, tz) : "—";
                plan.PublishAtUtc = req.NewDateUtc.ToUniversalTime();
                await AddActivityAsync("ContentPlan", plan.Id, plan.Title, "Rescheduled", "PublishAtUtc", oldPub, ContentPlanningHelpers.FormatJalaliDate(plan.PublishAtUtc.Value, tz), "جابه‌جایی در تقویم", ct);
                await _db.SaveChangesAsync(ct);
                await _reminderEngine.InvalidatePendingRemindersForTargetAsync(ReminderTargetType.ContentPlan, plan.Id, "تاریخ انتشار محتوا تغییر کرد.", ct);
                return Ok(new { moved = true });

            case "Task":
                if (!HasPermission(AdminPermissions.ContentCalendar.TasksManage)) return Forbid();
                var task = await _db.ContentTasks.FirstOrDefaultAsync(x => x.Id == req.EntityId, ct);
                if (task is null) return NotFound();
                var oldDue = task.DueDateUtc.HasValue ? ContentPlanningHelpers.FormatJalaliDate(task.DueDateUtc.Value, tz) : "—";
                task.DueDateUtc = req.NewDateUtc.ToUniversalTime();
                await AddActivityAsync("Task", task.Id, task.Title, "Rescheduled", "DueDateUtc", oldDue, ContentPlanningHelpers.FormatJalaliDate(task.DueDateUtc.Value, tz), "جابه‌جایی در تقویم", ct);
                await _db.SaveChangesAsync(ct);
                await _reminderEngine.InvalidatePendingRemindersForTargetAsync(ReminderTargetType.Task, task.Id, "مهلت وظیفه تغییر کرد.", ct);
                return Ok(new { moved = true });

            case "Campaign":
                if (!HasPermission(AdminPermissions.ContentCalendar.CampaignsManage)) return Forbid();
                var camp = await _db.MarketingCampaigns.FirstOrDefaultAsync(x => x.Id == req.EntityId, ct);
                if (camp is null) return NotFound();
                var oldStart = ContentPlanningHelpers.FormatJalaliDate(camp.StartDateUtc, tz);
                var cSpan = camp.EndDateUtc.HasValue ? camp.EndDateUtc.Value - camp.StartDateUtc : TimeSpan.Zero;
                camp.StartDateUtc = req.NewDateUtc.ToUniversalTime();
                if (cSpan > TimeSpan.Zero) camp.EndDateUtc = camp.StartDateUtc + cSpan;
                await AddActivityAsync("Campaign", camp.Id, camp.Name, "Rescheduled", "StartDateUtc", oldStart, ContentPlanningHelpers.FormatJalaliDate(camp.StartDateUtc, tz), "جابه‌جایی در تقویم", ct);
                await _db.SaveChangesAsync(ct);
                await _reminderEngine.InvalidatePendingRemindersForTargetAsync(ReminderTargetType.Campaign, camp.Id, "تاریخ کمپین تغییر کرد.", ct);
                return Ok(new { moved = true });

            default:
                return BadRequest(new { message = "نوع رویداد نامعتبر است." });
        }
    }

    // ── Occasions CRUD, Bulk, Seed, Import/Export ────────────────────────────
    [HttpGet("occasions")]
    [RequirePermission(AdminPermissions.ContentCalendar.View)]
    public async Task<IActionResult> GetOccasions(
        [FromQuery] string? search,
        [FromQuery] Guid? categoryId,
        [FromQuery] ContentPriority? priority,
        [FromQuery] bool? isActive,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken ct = default)
    {
        var setting = await ContentPlanningSeeder.EnsureDefaultsAsync(_db, ct);
        var tz = ContentPlanningHelpers.ResolveTimeZone(setting.TimeZoneId);
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);

        var query = _db.Occasions.AsNoTracking().Include(o => o.Category).AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var q = search.Trim().ToLowerInvariant();
            query = query.Where(o => o.Title.ToLower().Contains(q) || (o.Description != null && o.Description.ToLower().Contains(q)));
        }
        if (categoryId.HasValue) query = query.Where(o => o.CategoryId == categoryId.Value);
        if (priority.HasValue) query = query.Where(o => o.Priority == priority.Value);
        if (isActive.HasValue) query = query.Where(o => o.IsActive == isActive.Value);

        var total = await query.CountAsync(ct);
        var list = await query
            .OrderBy(o => o.StartDateUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var items = list.Select(o => new
        {
            o.Id,
            o.Title,
            o.Description,
            o.InternalNotes,
            o.CategoryId,
            CategoryName = o.Category?.Name ?? "",
            CategoryColor = o.Category?.ColorHex ?? "#8b5cf6",
            o.StartDateUtc,
            o.EndDateUtc,
            JalaliStartDate = ContentPlanningHelpers.FormatJalaliDate(o.StartDateUtc, tz),
            JalaliEndDate = o.EndDateUtc.HasValue ? ContentPlanningHelpers.FormatJalaliDate(o.EndDateUtc.Value, tz) : null,
            CalendarSource = o.CalendarSource.ToString(),
            o.JalaliMonth,
            o.JalaliDay,
            o.IsRecurringYearly,
            Priority = o.Priority.ToString(),
            o.IsActive,
            o.PrepLeadDays,
            o.PosterUrl,
            o.PrimaryOwnerId,
            CoOwnerIds = ContentPlanningHelpers.ParseGuidList(o.CoOwnerIdsJson),
            o.CampaignId
        }).ToList();

        return Ok(new { total, page, pageSize, items });
    }

    [HttpPost("occasions")]
    [RequirePermission(AdminPermissions.ContentCalendar.OccasionsCreate)]
    public async Task<IActionResult> CreateOccasion([FromBody] UpsertOccasionRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Title)) return BadRequest(new { message = "عنوان مناسبت الزامی است." });
        var setting = await ContentPlanningSeeder.EnsureDefaultsAsync(_db, ct);
        var tz = ContentPlanningHelpers.ResolveTimeZone(setting.TimeZoneId);

        var startUtc = req.StartDateUtc.ToUniversalTime();
        var (jm, jd) = req.CalendarSource == OccasionCalendarSource.Jalali
            ? ContentPlanningHelpers.ToJalali(startUtc, tz) switch { var t => ((int?)t.Month, (int?)t.Day) }
            : (req.JalaliMonth, req.JalaliDay);

        var dedupeKey = ContentPlanningHelpers.BuildOccasionDedupeKey(req.Title, startUtc, req.IsRecurringYearly, req.CalendarSource, jm, jd, tz);
        if (await _db.Occasions.AnyAsync(o => o.DedupeKey == dedupeKey, ct))
        {
            return Conflict(new { message = "مناسبت مشابهی در این تاریخ قبلاً ثبت شده است." });
        }

        var occ = new Occasion
        {
            Title = req.Title.Trim(),
            Description = req.Description?.Trim(),
            InternalNotes = req.InternalNotes?.Trim(),
            CategoryId = req.CategoryId,
            StartDateUtc = startUtc,
            EndDateUtc = req.EndDateUtc?.ToUniversalTime(),
            CalendarSource = req.CalendarSource,
            JalaliMonth = jm,
            JalaliDay = jd,
            IsRecurringYearly = req.IsRecurringYearly,
            Priority = req.Priority,
            IsActive = req.IsActive,
            PrepLeadDays = Math.Clamp(req.PrepLeadDays, 0, 180),
            PosterUrl = req.PosterUrl?.Trim(),
            PrimaryOwnerId = req.PrimaryOwnerId,
            CoOwnerIdsJson = ContentPlanningHelpers.SerializeJson(req.CoOwnerIds ?? []),
            CampaignId = req.CampaignId,
            DedupeKey = dedupeKey
        };

        _db.Occasions.Add(occ);
        await AddActivityAsync("Occasion", occ.Id, occ.Title, "Created", note: $"تاریخ: {ContentPlanningHelpers.FormatJalaliDate(startUtc, tz)}", ct: ct);
        await _db.SaveChangesAsync(ct);
        _auditLog.Write("content.occasion.created", occ.Title, new { occ.Id, occ.StartDateUtc });
        return Ok(new { occ.Id });
    }

    [HttpPut("occasions/{id:guid}")]
    [RequirePermission(AdminPermissions.ContentCalendar.OccasionsUpdate)]
    public async Task<IActionResult> UpdateOccasion(Guid id, [FromBody] UpsertOccasionRequest req, CancellationToken ct)
    {
        var occ = await _db.Occasions.FirstOrDefaultAsync(o => o.Id == id, ct);
        if (occ is null) return NotFound();
        if (string.IsNullOrWhiteSpace(req.Title)) return BadRequest(new { message = "عنوان مناسبت الزامی است." });

        var setting = await ContentPlanningSeeder.EnsureDefaultsAsync(_db, ct);
        var tz = ContentPlanningHelpers.ResolveTimeZone(setting.TimeZoneId);
        var newStart = req.StartDateUtc.ToUniversalTime();
        var dateOrActiveChanged = occ.StartDateUtc != newStart || occ.IsActive != req.IsActive;
        var ownerChanged = occ.PrimaryOwnerId != req.PrimaryOwnerId;

        var (jm, jd) = req.CalendarSource == OccasionCalendarSource.Jalali
            ? ContentPlanningHelpers.ToJalali(newStart, tz) switch { var t => ((int?)t.Month, (int?)t.Day) }
            : (req.JalaliMonth, req.JalaliDay);

        var dedupeKey = ContentPlanningHelpers.BuildOccasionDedupeKey(req.Title, newStart, req.IsRecurringYearly, req.CalendarSource, jm, jd, tz);
        if (await _db.Occasions.AnyAsync(o => o.Id != id && o.DedupeKey == dedupeKey, ct))
        {
            return Conflict(new { message = "مناسبت دیگری با همین عنوان و تاریخ وجود دارد." });
        }

        if (occ.StartDateUtc != newStart)
        {
            await AddActivityAsync("Occasion", occ.Id, occ.Title, "DateChanged", "StartDateUtc",
                ContentPlanningHelpers.FormatJalaliDate(occ.StartDateUtc, tz),
                ContentPlanningHelpers.FormatJalaliDate(newStart, tz), ct: ct);
        }
        if (ownerChanged)
        {
            await AddActivityAsync("Occasion", occ.Id, occ.Title, "OwnerChanged", "PrimaryOwnerId",
                occ.PrimaryOwnerId?.ToString(), req.PrimaryOwnerId?.ToString(), ct: ct);
        }

        occ.Title = req.Title.Trim();
        occ.Description = req.Description?.Trim();
        occ.InternalNotes = req.InternalNotes?.Trim();
        occ.CategoryId = req.CategoryId;
        occ.StartDateUtc = newStart;
        occ.EndDateUtc = req.EndDateUtc?.ToUniversalTime();
        occ.CalendarSource = req.CalendarSource;
        occ.JalaliMonth = jm;
        occ.JalaliDay = jd;
        occ.IsRecurringYearly = req.IsRecurringYearly;
        occ.Priority = req.Priority;
        occ.IsActive = req.IsActive;
        occ.PrepLeadDays = Math.Clamp(req.PrepLeadDays, 0, 180);
        occ.PosterUrl = req.PosterUrl?.Trim();
        occ.PrimaryOwnerId = req.PrimaryOwnerId;
        occ.CoOwnerIdsJson = ContentPlanningHelpers.SerializeJson(req.CoOwnerIds ?? []);
        occ.CampaignId = req.CampaignId;
        occ.DedupeKey = dedupeKey;

        await AddActivityAsync("Occasion", occ.Id, occ.Title, "Updated", ct: ct);
        await _db.SaveChangesAsync(ct);

        if (dateOrActiveChanged || ownerChanged)
        {
            await _reminderEngine.InvalidatePendingRemindersForTargetAsync(ReminderTargetType.Occasion, occ.Id, "اطلاعات یا تاریخ مناسبت ویرایش شد.", ct);
        }

        return Ok(new { occ.Id });
    }

    [HttpDelete("occasions/{id:guid}")]
    [RequirePermission(AdminPermissions.ContentCalendar.OccasionsDelete)]
    public async Task<IActionResult> DeleteOccasion(Guid id, CancellationToken ct)
    {
        var setting = await ContentPlanningSeeder.EnsureDefaultsAsync(_db, ct);
        var occ = await _db.Occasions.FirstOrDefaultAsync(o => o.Id == id, ct);
        if (occ is null) return NotFound();

        if (setting.BlockDeleteLinkedOccasion)
        {
            var hasActiveCampaign = await _db.MarketingCampaigns.AnyAsync(c =>
                c.OccasionId == id && c.Status != MarketingCampaignStatus.Cancelled && c.Status != MarketingCampaignStatus.Completed, ct);
            var hasActiveContent = await _db.ContentPlanItems.AnyAsync(p =>
                p.OccasionId == id && p.Status != ContentPlanStatus.Cancelled && p.Status != ContentPlanStatus.Published, ct);
            if (hasActiveCampaign || hasActiveContent)
            {
                return Conflict(new { message = "این مناسبت به کمپین یا برنامه محتوای فعال متصل است. ابتدا آن‌ها را لغو یا جدا کنید یا مناسبت را غیرفعال نمایید." });
            }
        }

        await _reminderEngine.InvalidatePendingRemindersForTargetAsync(ReminderTargetType.Occasion, occ.Id, "مناسبت حذف شد.", ct);
        await AddActivityAsync("Occasion", occ.Id, occ.Title, "Deleted", ct: ct);
        _db.Occasions.Remove(occ);
        await _db.SaveChangesAsync(ct);
        _auditLog.Write("content.occasion.deleted", occ.Title, new { occ.Id });
        return NoContent();
    }

    [HttpPost("occasions/bulk-update")]
    [RequirePermission(AdminPermissions.ContentCalendar.OccasionsUpdate)]
    public async Task<IActionResult> BulkUpdateOccasions([FromBody] BulkUpdateOccasionsRequest req, CancellationToken ct)
    {
        if (req.Ids is null || req.Ids.Count == 0) return BadRequest(new { message = "حداقل یک مناسبت انتخاب کنید." });
        var rows = await _db.Occasions.Where(o => req.Ids.Contains(o.Id)).ToListAsync(ct);
        foreach (var o in rows)
        {
            if (req.CategoryId.HasValue) o.CategoryId = req.CategoryId.Value;
            if (req.Priority.HasValue) o.Priority = req.Priority.Value;
            if (req.IsActive.HasValue) o.IsActive = req.IsActive.Value;
            if (req.PrimaryOwnerId.HasValue) o.PrimaryOwnerId = req.PrimaryOwnerId.Value;
        }
        await _db.SaveChangesAsync(ct);
        return Ok(new { updated = rows.Count });
    }

    [HttpPost("occasions/seed-defaults")]
    [RequirePermission(AdminPermissions.ContentCalendar.OccasionsCreate)]
    public async Task<IActionResult> SeedDefaultOccasions([FromQuery] int? jalaliYear, CancellationToken ct)
    {
        var (created, skipped) = await ContentPlanningSeeder.SeedDefaultOccasionsAsync(_db, jalaliYear, ct);
        return Ok(new { created, skipped, message = $"{created} مناسبت پیش‌فرض اضافه شد ({skipped} مورد قبلاً موجود بود)." });
    }

    [HttpGet("occasions/export")]
    [RequirePermission(AdminPermissions.ContentCalendar.View)]
    public async Task<IActionResult> ExportOccasions([FromQuery] string format = "xlsx", CancellationToken ct = default)
    {
        var setting = await ContentPlanningSeeder.EnsureDefaultsAsync(_db, ct);
        var tz = ContentPlanningHelpers.ResolveTimeZone(setting.TimeZoneId);
        var rows = await _db.Occasions.AsNoTracking().Include(o => o.Category).OrderBy(o => o.StartDateUtc).ToListAsync(ct);

        if (string.Equals(format, "csv", StringComparison.OrdinalIgnoreCase))
        {
            var sb = new StringBuilder();
            sb.AppendLine("Title,CategorySlug,StartDateIso,JalaliDate,IsRecurringYearly,Priority,PrepLeadDays,Description");
            foreach (var o in rows)
            {
                static string Esc(string? s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
                sb.AppendLine(string.Join(",",
                    Esc(o.Title),
                    Esc(o.Category?.Slug),
                    o.StartDateUtc.ToString("yyyy-MM-dd"),
                    ContentPlanningHelpers.FormatJalaliDate(o.StartDateUtc, tz),
                    o.IsRecurringYearly,
                    o.Priority,
                    o.PrepLeadDays,
                    Esc(o.Description)));
            }
            var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
            return File(bytes, "text/csv; charset=utf-8", $"occasions-{DateTime.UtcNow:yyyyMMdd}.csv");
        }

        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Occasions");
        ws.RightToLeft = true;
        var headers = new[] { "عنوان", "دسته (Slug)", "تاریخ میلادی (YYYY-MM-DD)", "تاریخ شمسی", "تکرار سالانه", "اولویت", "روز آماده‌سازی", "توضیحات" };
        for (var i = 0; i < headers.Length; i++)
        {
            ws.Cell(1, i + 1).Value = headers[i];
            ws.Cell(1, i + 1).Style.Font.Bold = true;
        }

        for (var r = 0; r < rows.Count; r++)
        {
            var o = rows[r];
            ws.Cell(r + 2, 1).Value = o.Title;
            ws.Cell(r + 2, 2).Value = o.Category?.Slug ?? "national";
            ws.Cell(r + 2, 3).Value = o.StartDateUtc.ToString("yyyy-MM-dd");
            ws.Cell(r + 2, 4).Value = ContentPlanningHelpers.FormatJalaliDate(o.StartDateUtc, tz);
            ws.Cell(r + 2, 5).Value = o.IsRecurringYearly ? "true" : "false";
            ws.Cell(r + 2, 6).Value = o.Priority.ToString();
            ws.Cell(r + 2, 7).Value = o.PrepLeadDays;
            ws.Cell(r + 2, 8).Value = o.Description ?? "";
        }

        ws.Columns().AdjustToContents();
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"occasions-{DateTime.UtcNow:yyyyMMdd}.xlsx");
    }

    [HttpPost("occasions/import")]
    [RequirePermission(AdminPermissions.ContentCalendar.OccasionsCreate)]
    public async Task<IActionResult> ImportOccasions(IFormFile file, CancellationToken ct)
    {
        if (file is null || file.Length == 0) return BadRequest(new { message = "فایل اکسل یا CSV ارسال نشده است." });
        var setting = await ContentPlanningSeeder.EnsureDefaultsAsync(_db, ct);
        var tz = ContentPlanningHelpers.ResolveTimeZone(setting.TimeZoneId);
        var cats = await _db.OccasionCategories.AsNoTracking().ToDictionaryAsync(c => c.Slug, c => c.Id, StringComparer.OrdinalIgnoreCase, ct);
        var defaultCatId = cats.Values.First();
        var existingKeys = (await _db.Occasions.AsNoTracking().Select(o => o.DedupeKey).ToListAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var parsedRows = new List<(string Title, string CatSlug, string DateIso, bool Recurring, string Priority, int PrepDays, string Desc)>();
        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();

        if (ext == ".xlsx")
        {
            using var stream = file.OpenReadStream();
            using var wb = new XLWorkbook(stream);
            var ws = wb.Worksheets.First();
            foreach (var row in ws.RowsUsed().Skip(1))
            {
                var title = row.Cell(1).GetString().Trim();
                if (string.IsNullOrWhiteSpace(title)) continue;
                parsedRows.Add((
                    title,
                    row.Cell(2).GetString().Trim(),
                    row.Cell(3).GetString().Trim(),
                    bool.TryParse(row.Cell(5).GetString().Trim(), out var rec) && rec,
                    row.Cell(6).GetString().Trim(),
                    int.TryParse(row.Cell(7).GetString().Trim(), out var prep) ? prep : 7,
                    row.Cell(8).GetString().Trim()));
            }
        }
        else
        {
            using var reader = new StreamReader(file.OpenReadStream(), Encoding.UTF8);
            var isFirst = true;
            while (await reader.ReadLineAsync(ct) is { } line)
            {
                if (isFirst) { isFirst = false; continue; }
                if (string.IsNullOrWhiteSpace(line)) continue;
                var cols = SplitCsvLine(line);
                if (cols.Count < 3 || string.IsNullOrWhiteSpace(cols[0])) continue;
                parsedRows.Add((
                    cols[0].Trim(),
                    cols.ElementAtOrDefault(1)?.Trim() ?? "",
                    cols.ElementAtOrDefault(2)?.Trim() ?? "",
                    bool.TryParse(cols.ElementAtOrDefault(4)?.Trim(), out var rec) && rec,
                    cols.ElementAtOrDefault(5)?.Trim() ?? "Medium",
                    int.TryParse(cols.ElementAtOrDefault(6)?.Trim(), out var prep) ? prep : 7,
                    cols.ElementAtOrDefault(7)?.Trim() ?? ""));
            }
        }

        int imported = 0, skipped = 0;
        foreach (var r in parsedRows)
        {
            if (!DateTimeOffset.TryParse(r.DateIso, out var dt)) { skipped++; continue; }
            var startUtc = dt.ToUniversalTime();
            var j = ContentPlanningHelpers.ToJalali(startUtc, tz);
            var key = ContentPlanningHelpers.BuildOccasionDedupeKey(r.Title, startUtc, r.Recurring, OccasionCalendarSource.Jalali, j.Month, j.Day, tz);
            if (!existingKeys.Add(key)) { skipped++; continue; }

            var catId = !string.IsNullOrWhiteSpace(r.CatSlug) && cats.TryGetValue(r.CatSlug, out var cid) ? cid : defaultCatId;
            var prio = Enum.TryParse<ContentPriority>(r.Priority, true, out var p) ? p : ContentPriority.Medium;

            _db.Occasions.Add(new Occasion
            {
                Title = r.Title,
                Description = r.Desc,
                CategoryId = catId,
                StartDateUtc = startUtc,
                CalendarSource = OccasionCalendarSource.Jalali,
                JalaliMonth = j.Month,
                JalaliDay = j.Day,
                IsRecurringYearly = r.Recurring,
                Priority = prio,
                IsActive = true,
                PrepLeadDays = Math.Clamp(r.PrepDays, 0, 180),
                DedupeKey = key
            });
            imported++;
        }

        if (imported > 0) await _db.SaveChangesAsync(ct);
        return Ok(new { imported, skipped, message = $"{imported} مناسبت وارد شد و {skipped} ردیف تکراری یا نامعتبر رد شد." });
    }

    // ── Campaigns CRUD ───────────────────────────────────────────────────────
    [HttpGet("campaigns")]
    [RequirePermission(AdminPermissions.ContentCalendar.View)]
    public async Task<IActionResult> GetCampaigns([FromQuery] string? search, [FromQuery] MarketingCampaignStatus? status, CancellationToken ct)
    {
        var setting = await ContentPlanningSeeder.EnsureDefaultsAsync(_db, ct);
        var tz = ContentPlanningHelpers.ResolveTimeZone(setting.TimeZoneId);
        var query = _db.MarketingCampaigns.AsNoTracking().Include(c => c.Occasion).AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var q = search.Trim().ToLowerInvariant();
            query = query.Where(c => c.Name.ToLower().Contains(q) || (c.Goal != null && c.Goal.ToLower().Contains(q)));
        }
        if (status.HasValue) query = query.Where(c => c.Status == status.Value);

        var rows = await query.OrderByDescending(c => c.StartDateUtc).ToListAsync(ct);
        var contentCounts = await _db.ContentPlanItems.AsNoTracking().Where(x => x.CampaignId != null)
            .GroupBy(x => x.CampaignId!.Value).Select(g => new { g.Key, Total = g.Count(), Published = g.Count(x => x.Status == ContentPlanStatus.Published) })
            .ToDictionaryAsync(x => x.Key, ct);
        var taskCounts = await _db.ContentTasks.AsNoTracking().Where(x => x.CampaignId != null)
            .GroupBy(x => x.CampaignId!.Value).Select(g => new { g.Key, Total = g.Count(), Done = g.Count(x => x.Status == ContentTaskStatus.Completed) })
            .ToDictionaryAsync(x => x.Key, ct);

        return Ok(rows.Select(c => new
        {
            c.Id,
            c.Name,
            c.Description,
            c.CampaignType,
            c.Goal,
            c.OccasionId,
            OccasionTitle = c.Occasion?.Title,
            c.StartDateUtc,
            c.EndDateUtc,
            JalaliStartDate = ContentPlanningHelpers.FormatJalaliDate(c.StartDateUtc, tz),
            JalaliEndDate = c.EndDateUtc.HasValue ? ContentPlanningHelpers.FormatJalaliDate(c.EndDateUtc.Value, tz) : null,
            c.PlannedBudget,
            Status = c.Status.ToString(),
            c.OwnerId,
            MemberIds = ContentPlanningHelpers.ParseGuidList(c.MemberIdsJson),
            Attachments = ContentPlanningHelpers.ParseStringList(c.AttachmentsJson),
            c.ResultsSummary,
            ContentTotal = contentCounts.TryGetValue(c.Id, out var cc) ? cc.Total : 0,
            ContentPublished = contentCounts.TryGetValue(c.Id, out var cp) ? cp.Published : 0,
            TaskTotal = taskCounts.TryGetValue(c.Id, out var tc) ? tc.Total : 0,
            TaskDone = taskCounts.TryGetValue(c.Id, out var td) ? td.Done : 0
        }));
    }

    [HttpPost("campaigns")]
    [RequirePermission(AdminPermissions.ContentCalendar.CampaignsManage)]
    public async Task<IActionResult> CreateCampaign([FromBody] UpsertCampaignRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Name)) return BadRequest(new { message = "نام کمپین الزامی است." });
        var camp = new MarketingCampaign
        {
            Name = req.Name.Trim(),
            Description = req.Description?.Trim(),
            CampaignType = req.CampaignType?.Trim(),
            Goal = req.Goal?.Trim(),
            OccasionId = req.OccasionId,
            StartDateUtc = req.StartDateUtc.ToUniversalTime(),
            EndDateUtc = req.EndDateUtc?.ToUniversalTime(),
            PlannedBudget = req.PlannedBudget,
            Status = req.Status,
            OwnerId = req.OwnerId,
            MemberIdsJson = ContentPlanningHelpers.SerializeJson(req.MemberIds ?? []),
            AttachmentsJson = ContentPlanningHelpers.SerializeJson(req.Attachments ?? []),
            ResultsSummary = req.ResultsSummary?.Trim()
        };
        _db.MarketingCampaigns.Add(camp);
        await AddActivityAsync("Campaign", camp.Id, camp.Name, "Created", ct: ct);
        await _db.SaveChangesAsync(ct);
        return Ok(new { camp.Id });
    }

    [HttpPut("campaigns/{id:guid}")]
    [RequirePermission(AdminPermissions.ContentCalendar.CampaignsManage)]
    public async Task<IActionResult> UpdateCampaign(Guid id, [FromBody] UpsertCampaignRequest req, CancellationToken ct)
    {
        var camp = await _db.MarketingCampaigns.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (camp is null) return NotFound();
        if (string.IsNullOrWhiteSpace(req.Name)) return BadRequest(new { message = "نام کمپین الزامی است." });

        var oldStatus = camp.Status;
        var dateChanged = camp.StartDateUtc != req.StartDateUtc.ToUniversalTime();

        camp.Name = req.Name.Trim();
        camp.Description = req.Description?.Trim();
        camp.CampaignType = req.CampaignType?.Trim();
        camp.Goal = req.Goal?.Trim();
        camp.OccasionId = req.OccasionId;
        camp.StartDateUtc = req.StartDateUtc.ToUniversalTime();
        camp.EndDateUtc = req.EndDateUtc?.ToUniversalTime();
        camp.PlannedBudget = req.PlannedBudget;
        camp.Status = req.Status;
        camp.OwnerId = req.OwnerId;
        camp.MemberIdsJson = ContentPlanningHelpers.SerializeJson(req.MemberIds ?? []);
        camp.AttachmentsJson = ContentPlanningHelpers.SerializeJson(req.Attachments ?? []);
        camp.ResultsSummary = req.ResultsSummary?.Trim();

        await AddActivityAsync("Campaign", camp.Id, camp.Name, oldStatus != camp.Status ? "StatusChanged" : "Updated",
            oldStatus != camp.Status ? "Status" : null, oldStatus.ToString(), camp.Status.ToString(), ct: ct);
        await _db.SaveChangesAsync(ct);

        if (dateChanged || camp.Status == MarketingCampaignStatus.Cancelled)
        {
            await _reminderEngine.InvalidatePendingRemindersForTargetAsync(ReminderTargetType.Campaign, camp.Id, "وضعیت یا تاریخ کمپین تغییر کرد.", ct);
        }
        return Ok(new { camp.Id });
    }

    [HttpDelete("campaigns/{id:guid}")]
    [RequirePermission(AdminPermissions.ContentCalendar.CampaignsManage)]
    public async Task<IActionResult> DeleteCampaign(Guid id, CancellationToken ct)
    {
        var camp = await _db.MarketingCampaigns.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (camp is null) return NotFound();
        await _reminderEngine.InvalidatePendingRemindersForTargetAsync(ReminderTargetType.Campaign, camp.Id, "کمپین حذف شد.", ct);
        await AddActivityAsync("Campaign", camp.Id, camp.Name, "Deleted", ct: ct);
        _db.MarketingCampaigns.Remove(camp);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    // ── Content Production Plan Items ────────────────────────────────────────
    [HttpGet("content-items")]
    [RequirePermission(AdminPermissions.ContentCalendar.View)]
    public async Task<IActionResult> GetContentItems(
        [FromQuery] string? search,
        [FromQuery] ContentPlanStatus? status,
        [FromQuery] Guid? occasionId,
        [FromQuery] Guid? campaignId,
        [FromQuery] Guid? creatorUserId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken ct = default)
    {
        var setting = await ContentPlanningSeeder.EnsureDefaultsAsync(_db, ct);
        var tz = ContentPlanningHelpers.ResolveTimeZone(setting.TimeZoneId);
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);

        var query = _db.ContentPlanItems.AsNoTracking()
            .Include(c => c.Occasion)
            .Include(c => c.Campaign)
            .Include(c => c.ContentType)
            .AsQueryable();

        if (ShouldRestrictToAssigned(setting) && CurrentUserGuid.HasValue)
        {
            var uid = CurrentUserGuid.Value;
            query = query.Where(c => c.CreatorUserId == uid || c.ApproverUserId == uid);
        }
        if (!string.IsNullOrWhiteSpace(search))
        {
            var q = search.Trim().ToLowerInvariant();
            query = query.Where(c => c.Title.ToLower().Contains(q) || (c.Brief != null && c.Brief.ToLower().Contains(q)));
        }
        if (status.HasValue) query = query.Where(c => c.Status == status.Value);
        if (occasionId.HasValue) query = query.Where(c => c.OccasionId == occasionId.Value);
        if (campaignId.HasValue) query = query.Where(c => c.CampaignId == campaignId.Value);
        if (creatorUserId.HasValue) query = query.Where(c => c.CreatorUserId == creatorUserId.Value);

        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(c => c.PublishAtUtc ?? c.DueDateUtc ?? c.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return Ok(new
        {
            total,
            page,
            pageSize,
            items = rows.Select(c => new
            {
                c.Id,
                c.Title,
                c.OccasionId,
                OccasionTitle = c.Occasion?.Title,
                c.CampaignId,
                CampaignName = c.Campaign?.Name,
                c.ContentTypeId,
                ContentTypeName = c.ContentType?.Name,
                ContentTypeColor = c.ContentType?.ColorHex ?? "#0284c7",
                c.Platform,
                c.Brief,
                c.InitialIdea,
                c.DraftCopy,
                c.CreatorUserId,
                c.ApproverUserId,
                c.ProductionStartUtc,
                c.DueDateUtc,
                c.PublishAtUtc,
                JalaliDueDate = c.DueDateUtc.HasValue ? ContentPlanningHelpers.FormatJalaliDate(c.DueDateUtc.Value, tz) : null,
                JalaliPublishDate = c.PublishAtUtc.HasValue ? ContentPlanningHelpers.FormatJalaliDate(c.PublishAtUtc.Value, tz) : null,
                c.PublishedUrl,
                Attachments = ContentPlanningHelpers.ParseStringList(c.AttachmentsJson),
                Priority = c.Priority.ToString(),
                Status = c.Status.ToString(),
                c.RevisionNote,
                c.ApprovedAtUtc,
                c.PublishedAtUtc
            })
        });
    }

    [HttpPost("content-items")]
    [RequirePermission(AdminPermissions.ContentCalendar.ContentCreate)]
    public async Task<IActionResult> CreateContentItem([FromBody] UpsertContentPlanRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Title)) return BadRequest(new { message = "عنوان محتوا الزامی است." });
        var item = new ContentPlanItem
        {
            Title = req.Title.Trim(),
            OccasionId = req.OccasionId,
            CampaignId = req.CampaignId,
            ContentTypeId = req.ContentTypeId,
            Platform = string.IsNullOrWhiteSpace(req.Platform) ? "Instagram" : req.Platform.Trim(),
            Brief = req.Brief?.Trim(),
            InitialIdea = req.InitialIdea?.Trim(),
            DraftCopy = req.DraftCopy?.Trim(),
            CreatorUserId = req.CreatorUserId ?? CurrentUserGuid,
            ApproverUserId = req.ApproverUserId,
            ProductionStartUtc = req.ProductionStartUtc?.ToUniversalTime(),
            DueDateUtc = req.DueDateUtc?.ToUniversalTime(),
            PublishAtUtc = req.PublishAtUtc?.ToUniversalTime(),
            PublishedUrl = req.PublishedUrl?.Trim(),
            AttachmentsJson = ContentPlanningHelpers.SerializeJson(req.Attachments ?? []),
            Priority = req.Priority,
            Status = req.Status == ContentPlanStatus.Approved && !HasPermission(AdminPermissions.ContentCalendar.ContentApprove)
                ? ContentPlanStatus.PendingReview
                : req.Status
        };
        _db.ContentPlanItems.Add(item);
        await AddActivityAsync("ContentPlan", item.Id, item.Title, "Created", "Status", null, item.Status.ToString(), ct: ct);
        await _db.SaveChangesAsync(ct);
        return Ok(new { item.Id });
    }

    [HttpPut("content-items/{id:guid}")]
    [RequirePermission(AdminPermissions.ContentCalendar.ContentUpdate)]
    public async Task<IActionResult> UpdateContentItem(Guid id, [FromBody] UpsertContentPlanRequest req, CancellationToken ct)
    {
        var item = await _db.ContentPlanItems.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (item is null) return NotFound();
        if (string.IsNullOrWhiteSpace(req.Title)) return BadRequest(new { message = "عنوان محتوا الزامی است." });

        var publishChanged = item.PublishAtUtc != req.PublishAtUtc?.ToUniversalTime() || item.DueDateUtc != req.DueDateUtc?.ToUniversalTime();
        var creatorChanged = item.CreatorUserId != req.CreatorUserId;

        item.Title = req.Title.Trim();
        item.OccasionId = req.OccasionId;
        item.CampaignId = req.CampaignId;
        item.ContentTypeId = req.ContentTypeId;
        item.Platform = string.IsNullOrWhiteSpace(req.Platform) ? item.Platform : req.Platform.Trim();
        item.Brief = req.Brief?.Trim();
        item.InitialIdea = req.InitialIdea?.Trim();
        item.DraftCopy = req.DraftCopy?.Trim();
        item.CreatorUserId = req.CreatorUserId;
        item.ApproverUserId = req.ApproverUserId;
        item.ProductionStartUtc = req.ProductionStartUtc?.ToUniversalTime();
        item.DueDateUtc = req.DueDateUtc?.ToUniversalTime();
        item.PublishAtUtc = req.PublishAtUtc?.ToUniversalTime();
        item.PublishedUrl = req.PublishedUrl?.Trim();
        item.AttachmentsJson = ContentPlanningHelpers.SerializeJson(req.Attachments ?? []);
        item.Priority = req.Priority;

        if (creatorChanged)
        {
            await AddActivityAsync("ContentPlan", item.Id, item.Title, "OwnerChanged", "CreatorUserId", null, item.CreatorUserId?.ToString(), ct: ct);
        }
        await AddActivityAsync("ContentPlan", item.Id, item.Title, "Updated", ct: ct);
        await _db.SaveChangesAsync(ct);

        if (publishChanged)
        {
            await _reminderEngine.InvalidatePendingRemindersForTargetAsync(ReminderTargetType.ContentPlan, item.Id, "تاریخ محتوا تغییر کرد.", ct);
        }

        return Ok(new { item.Id });
    }

    [HttpPost("content-items/{id:guid}/transition")]
    [RequirePermission(AdminPermissions.ContentCalendar.ContentUpdate)]
    public async Task<IActionResult> TransitionContentStatus(Guid id, [FromBody] TransitionContentStatusRequest req, CancellationToken ct)
    {
        var setting = await ContentPlanningSeeder.EnsureDefaultsAsync(_db, ct);
        var item = await _db.ContentPlanItems.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (item is null) return NotFound();

        if ((req.NewStatus == ContentPlanStatus.Approved || req.NewStatus == ContentPlanStatus.RevisionRequired)
            && !HasPermission(AdminPermissions.ContentCalendar.ContentApprove))
        {
            return Forbid();
        }

        if (setting.RequireApprovalBeforeSchedule
            && (req.NewStatus == ContentPlanStatus.Scheduled || req.NewStatus == ContentPlanStatus.Published)
            && item.Status != ContentPlanStatus.Approved
            && item.Status != ContentPlanStatus.Scheduled
            && !HasPermission(AdminPermissions.ContentCalendar.ContentApprove))
        {
            return BadRequest(new { message = "طبق تنظیمات سیستم، پیش از زمان‌بندی یا انتشار باید محتوا توسط مسئول تأیید، تأیید شود." });
        }

        var oldStatus = item.Status;
        item.Status = req.NewStatus;

        if (req.NewStatus == ContentPlanStatus.RevisionRequired)
        {
            item.RevisionNote = req.Note?.Trim();
        }
        else if (req.NewStatus == ContentPlanStatus.Approved)
        {
            item.ApprovedAtUtc = _dateTime.UtcNow;
            item.ApprovedByUserId = CurrentUserGuid;
            item.RevisionNote = null;
        }
        else if (req.NewStatus == ContentPlanStatus.Published)
        {
            item.PublishedAtUtc = _dateTime.UtcNow;
            if (!string.IsNullOrWhiteSpace(req.PublishedUrl)) item.PublishedUrl = req.PublishedUrl.Trim();
        }

        await AddActivityAsync("ContentPlan", item.Id, item.Title, "StatusChanged", "Status",
            oldStatus.ToString(), req.NewStatus.ToString(), req.Note?.Trim(), ct);
        await _db.SaveChangesAsync(ct);

        if (req.NewStatus is ContentPlanStatus.Published or ContentPlanStatus.Cancelled)
        {
            await _reminderEngine.InvalidatePendingRemindersForTargetAsync(ReminderTargetType.ContentPlan, item.Id, $"وضعیت محتوا به {req.NewStatus} تغییر کرد.", ct);
        }

        return Ok(new { item.Id, Status = item.Status.ToString(), item.RevisionNote });
    }

    [HttpDelete("content-items/{id:guid}")]
    [RequirePermission(AdminPermissions.ContentCalendar.ContentUpdate)]
    public async Task<IActionResult> DeleteContentItem(Guid id, CancellationToken ct)
    {
        var item = await _db.ContentPlanItems.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (item is null) return NotFound();
        await _reminderEngine.InvalidatePendingRemindersForTargetAsync(ReminderTargetType.ContentPlan, item.Id, "محتوا حذف شد.", ct);
        await AddActivityAsync("ContentPlan", item.Id, item.Title, "Deleted", ct: ct);
        _db.ContentPlanItems.Remove(item);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    // ── Tasks CRUD (with Subtasks, Dependencies & My Tasks view) ─────────────
    [HttpGet("tasks")]
    [RequirePermission(AdminPermissions.ContentCalendar.View)]
    public async Task<IActionResult> GetTasks(
        [FromQuery] string? search,
        [FromQuery] ContentTaskStatus? status,
        [FromQuery] Guid? assigneeUserId,
        [FromQuery] bool myTasksOnly = false,
        [FromQuery] bool overdueOnly = false,
        [FromQuery] Guid? occasionId = null,
        [FromQuery] Guid? campaignId = null,
        [FromQuery] Guid? contentPlanItemId = null,
        CancellationToken ct = default)
    {
        var setting = await ContentPlanningSeeder.EnsureDefaultsAsync(_db, ct);
        var tz = ContentPlanningHelpers.ResolveTimeZone(setting.TimeZoneId);
        var now = _dateTime.UtcNow;

        var query = _db.ContentTasks.AsNoTracking()
            .Include(t => t.Occasion)
            .Include(t => t.Campaign)
            .Include(t => t.ContentPlanItem)
            .AsQueryable();

        if ((myTasksOnly || ShouldRestrictToAssigned(setting)) && CurrentUserGuid.HasValue)
        {
            var uid = CurrentUserGuid.Value;
            var uidStr = uid.ToString();
            query = query.Where(t => t.AssigneeUserId == uid || t.CollaboratorIdsJson.Contains(uidStr));
        }
        else if (assigneeUserId.HasValue)
        {
            query = query.Where(t => t.AssigneeUserId == assigneeUserId.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var q = search.Trim().ToLowerInvariant();
            query = query.Where(t => t.Title.ToLower().Contains(q) || (t.Description != null && t.Description.ToLower().Contains(q)));
        }
        if (status.HasValue) query = query.Where(t => t.Status == status.Value);
        if (overdueOnly) query = query.Where(t => t.Status != ContentTaskStatus.Completed && t.Status != ContentTaskStatus.Cancelled && t.DueDateUtc != null && t.DueDateUtc < now);
        if (occasionId.HasValue) query = query.Where(t => t.OccasionId == occasionId.Value);
        if (campaignId.HasValue) query = query.Where(t => t.CampaignId == campaignId.Value);
        if (contentPlanItemId.HasValue) query = query.Where(t => t.ContentPlanItemId == contentPlanItemId.Value);

        var rows = await query.OrderBy(t => t.Status == ContentTaskStatus.Completed ? 1 : 0).ThenBy(t => t.DueDateUtc ?? DateTimeOffset.MaxValue).ToListAsync(ct);

        return Ok(rows.Select(t => new
        {
            t.Id,
            t.Title,
            t.Description,
            t.OccasionId,
            OccasionTitle = t.Occasion?.Title,
            t.CampaignId,
            CampaignName = t.Campaign?.Name,
            t.ContentPlanItemId,
            ContentPlanTitle = t.ContentPlanItem?.Title,
            t.ParentTaskId,
            t.AssigneeUserId,
            CollaboratorIds = ContentPlanningHelpers.ParseGuidList(t.CollaboratorIdsJson),
            DependencyTaskIds = ContentPlanningHelpers.ParseGuidList(t.DependencyTaskIdsJson),
            t.StartDateUtc,
            t.DueDateUtc,
            JalaliDueDate = t.DueDateUtc.HasValue ? ContentPlanningHelpers.FormatJalaliDate(t.DueDateUtc.Value, tz) : null,
            IsOverdue = t.Status != ContentTaskStatus.Completed && t.Status != ContentTaskStatus.Cancelled && t.DueDateUtc.HasValue && t.DueDateUtc < now,
            Priority = t.Priority.ToString(),
            Status = t.Status.ToString(),
            t.ProgressPercent,
            Attachments = ContentPlanningHelpers.ParseStringList(t.AttachmentsJson),
            t.Notes,
            t.CompletedAtUtc
        }));
    }

    [HttpPost("tasks")]
    [RequirePermission(AdminPermissions.ContentCalendar.TasksManage)]
    public async Task<IActionResult> CreateTask([FromBody] UpsertContentTaskRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Title)) return BadRequest(new { message = "عنوان وظیفه الزامی است." });
        var task = new ContentTask
        {
            Title = req.Title.Trim(),
            Description = req.Description?.Trim(),
            OccasionId = req.OccasionId,
            CampaignId = req.CampaignId,
            ContentPlanItemId = req.ContentPlanItemId,
            ParentTaskId = req.ParentTaskId,
            AssigneeUserId = req.AssigneeUserId,
            CollaboratorIdsJson = ContentPlanningHelpers.SerializeJson(req.CollaboratorIds ?? []),
            DependencyTaskIdsJson = ContentPlanningHelpers.SerializeJson(req.DependencyTaskIds ?? []),
            StartDateUtc = req.StartDateUtc?.ToUniversalTime(),
            DueDateUtc = req.DueDateUtc?.ToUniversalTime(),
            Priority = req.Priority,
            Status = req.Status,
            ProgressPercent = Math.Clamp(req.ProgressPercent, 0, 100),
            AttachmentsJson = ContentPlanningHelpers.SerializeJson(req.Attachments ?? []),
            Notes = req.Notes?.Trim(),
            CompletedAtUtc = req.Status == ContentTaskStatus.Completed ? _dateTime.UtcNow : null
        };
        _db.ContentTasks.Add(task);
        await AddActivityAsync("Task", task.Id, task.Title, "Created", ct: ct);
        await _db.SaveChangesAsync(ct);
        return Ok(new { task.Id });
    }

    [HttpPut("tasks/{id:guid}")]
    [RequirePermission(AdminPermissions.ContentCalendar.TasksManage)]
    public async Task<IActionResult> UpdateTask(Guid id, [FromBody] UpsertContentTaskRequest req, CancellationToken ct)
    {
        var task = await _db.ContentTasks.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (task is null) return NotFound();
        if (string.IsNullOrWhiteSpace(req.Title)) return BadRequest(new { message = "عنوان وظیفه الزامی است." });

        var oldAssignee = task.AssigneeUserId;
        var oldStatus = task.Status;
        var dateChanged = task.DueDateUtc != req.DueDateUtc?.ToUniversalTime();

        task.Title = req.Title.Trim();
        task.Description = req.Description?.Trim();
        task.OccasionId = req.OccasionId;
        task.CampaignId = req.CampaignId;
        task.ContentPlanItemId = req.ContentPlanItemId;
        task.ParentTaskId = req.ParentTaskId;
        task.AssigneeUserId = req.AssigneeUserId;
        task.CollaboratorIdsJson = ContentPlanningHelpers.SerializeJson(req.CollaboratorIds ?? []);
        task.DependencyTaskIdsJson = ContentPlanningHelpers.SerializeJson(req.DependencyTaskIds ?? []);
        task.StartDateUtc = req.StartDateUtc?.ToUniversalTime();
        task.DueDateUtc = req.DueDateUtc?.ToUniversalTime();
        task.Priority = req.Priority;
        task.Status = req.Status;
        task.ProgressPercent = req.Status == ContentTaskStatus.Completed ? 100 : Math.Clamp(req.ProgressPercent, 0, 100);
        task.AttachmentsJson = ContentPlanningHelpers.SerializeJson(req.Attachments ?? []);
        task.Notes = req.Notes?.Trim();
        if (req.Status == ContentTaskStatus.Completed && task.CompletedAtUtc is null) task.CompletedAtUtc = _dateTime.UtcNow;
        else if (req.Status != ContentTaskStatus.Completed) task.CompletedAtUtc = null;

        if (oldAssignee != task.AssigneeUserId)
        {
            await AddActivityAsync("Task", task.Id, task.Title, "AssigneeChanged", "AssigneeUserId", oldAssignee?.ToString(), task.AssigneeUserId?.ToString(), ct: ct);
        }
        if (oldStatus != task.Status)
        {
            await AddActivityAsync("Task", task.Id, task.Title, "StatusChanged", "Status", oldStatus.ToString(), task.Status.ToString(), ct: ct);
        }
        await _db.SaveChangesAsync(ct);

        if (dateChanged || task.Status is ContentTaskStatus.Completed or ContentTaskStatus.Cancelled || oldAssignee != task.AssigneeUserId)
        {
            await _reminderEngine.InvalidatePendingRemindersForTargetAsync(ReminderTargetType.Task, task.Id, "وظیفه به‌روزرسانی یا تکمیل شد.", ct);
        }

        return Ok(new { task.Id });
    }

    [HttpDelete("tasks/{id:guid}")]
    [RequirePermission(AdminPermissions.ContentCalendar.TasksManage)]
    public async Task<IActionResult> DeleteTask(Guid id, CancellationToken ct)
    {
        var task = await _db.ContentTasks.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (task is null) return NotFound();
        await _reminderEngine.InvalidatePendingRemindersForTargetAsync(ReminderTargetType.Task, task.Id, "وظیفه حذف شد.", ct);
        await AddActivityAsync("Task", task.Id, task.Title, "Deleted", ct: ct);
        _db.ContentTasks.Remove(task);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    private static List<string> SplitCsvLine(string line)
    {
        var list = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (ch == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"') { current.Append('"'); i++; }
                else inQuotes = !inQuotes;
            }
            else if (ch == ',' && !inQuotes)
            {
                list.Add(current.ToString());
                current.Clear();
            }
            else current.Append(ch);
        }
        list.Add(current.ToString());
        return list;
    }
}

public sealed record MoveCalendarItemRequest(string EntityType, Guid EntityId, DateTimeOffset NewDateUtc);

public sealed record UpsertOccasionRequest(
    string Title,
    string? Description,
    string? InternalNotes,
    Guid CategoryId,
    DateTimeOffset StartDateUtc,
    DateTimeOffset? EndDateUtc,
    OccasionCalendarSource CalendarSource,
    int? JalaliMonth,
    int? JalaliDay,
    bool IsRecurringYearly,
    ContentPriority Priority,
    bool IsActive,
    int PrepLeadDays,
    string? PosterUrl,
    Guid? PrimaryOwnerId,
    List<Guid>? CoOwnerIds,
    Guid? CampaignId);

public sealed record BulkUpdateOccasionsRequest(
    List<Guid> Ids,
    Guid? CategoryId,
    ContentPriority? Priority,
    bool? IsActive,
    Guid? PrimaryOwnerId);

public sealed record UpsertCampaignRequest(
    string Name,
    string? Description,
    string? CampaignType,
    string? Goal,
    Guid? OccasionId,
    DateTimeOffset StartDateUtc,
    DateTimeOffset? EndDateUtc,
    decimal? PlannedBudget,
    MarketingCampaignStatus Status,
    Guid? OwnerId,
    List<Guid>? MemberIds,
    List<string>? Attachments,
    string? ResultsSummary);

public sealed record UpsertContentPlanRequest(
    string Title,
    Guid? OccasionId,
    Guid? CampaignId,
    Guid? ContentTypeId,
    string? Platform,
    string? Brief,
    string? InitialIdea,
    string? DraftCopy,
    Guid? CreatorUserId,
    Guid? ApproverUserId,
    DateTimeOffset? ProductionStartUtc,
    DateTimeOffset? DueDateUtc,
    DateTimeOffset? PublishAtUtc,
    string? PublishedUrl,
    List<string>? Attachments,
    ContentPriority Priority,
    ContentPlanStatus Status);

public sealed record TransitionContentStatusRequest(ContentPlanStatus NewStatus, string? Note, string? PublishedUrl);

public sealed record UpsertContentTaskRequest(
    string Title,
    string? Description,
    Guid? OccasionId,
    Guid? CampaignId,
    Guid? ContentPlanItemId,
    Guid? ParentTaskId,
    Guid? AssigneeUserId,
    List<Guid>? CollaboratorIds,
    List<Guid>? DependencyTaskIds,
    DateTimeOffset? StartDateUtc,
    DateTimeOffset? DueDateUtc,
    ContentPriority Priority,
    ContentTaskStatus Status,
    int ProgressPercent,
    List<string>? Attachments,
    string? Notes);
