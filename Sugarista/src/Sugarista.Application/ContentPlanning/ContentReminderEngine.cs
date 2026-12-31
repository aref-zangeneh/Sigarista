using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Sms;
using Sugarista.Domain.Entities;

namespace Sugarista.Application.ContentPlanning;

public sealed record ContentReminderTickSummary(
    int MaterializedCount,
    int ProcessedCount,
    int SentCount,
    int RetryScheduledCount,
    int FailedCount,
    int CancelledCount);

public sealed record ContentTestSmsResult(
    bool Success,
    string RenderedMessage,
    string NormalizedMobile,
    string? ProviderMessageId,
    string? Error);

public sealed class ContentReminderEngine
{
    private readonly IApplicationDbContext _db;
    private readonly ISmsGateway _smsGateway;
    private readonly ISmsAutomationGuard _automationGuard;
    private readonly IDateTime _dateTime;
    private readonly ILogger<ContentReminderEngine> _logger;

    public ContentReminderEngine(
        IApplicationDbContext db,
        ISmsGateway smsGateway,
        ISmsAutomationGuard automationGuard,
        IDateTime dateTime,
        ILogger<ContentReminderEngine> logger)
    {
        _db = db;
        _smsGateway = smsGateway;
        _automationGuard = automationGuard;
        _dateTime = dateTime;
        _logger = logger;
    }

    public async Task<ContentReminderTickSummary> RunTickAsync(CancellationToken ct = default)
    {
        if (!_automationGuard.IsAllowed(SmsAutomationKey.ContentCalendarReminders, utcNow: _dateTime.UtcNow))
        {
            return new ContentReminderTickSummary(0, 0, 0, 0, 0, 0);
        }

        var setting = await _db.ContentModuleSettings.AsNoTracking().FirstOrDefaultAsync(ct);
        if (setting is null || !setting.IsEnabled)
        {
            return new ContentReminderTickSummary(0, 0, 0, 0, 0, 0);
        }

        var materialized = await MaterializeUpcomingRemindersAsync(setting, ct);
        var (processed, sent, retry, failed, cancelled) = await ProcessDueRemindersAsync(setting, ct);
        return new ContentReminderTickSummary(materialized, processed, sent, retry, failed, cancelled);
    }

    public async Task<int> MaterializeUpcomingRemindersAsync(
        ContentModuleSetting setting,
        CancellationToken ct = default)
    {
        var now = _dateTime.UtcNow;
        var tz = ContentPlanningHelpers.ResolveTimeZone(setting.TimeZoneId);
        var windowStart = now.AddHours(-24);
        var windowEnd = now.AddHours(48);

        var cafeName = await _db.SiteSettings.AsNoTracking()
            .Select(s => s.CafeName)
            .FirstOrDefaultAsync(ct) ?? "کافه شوگریستا";

        var rules = await _db.ContentReminderRules.AsNoTracking()
            .Where(r => r.IsActive)
            .ToListAsync(ct);

        if (rules.Count == 0)
        {
            return 0;
        }

        var templates = await _db.ContentSmsTemplates.AsNoTracking()
            .Where(t => t.IsActive)
            .ToDictionaryAsync(t => t.Id, ct);

        var defaultTemplateBody = (setting.DefaultSmsTemplateId.HasValue && templates.TryGetValue(setting.DefaultSmsTemplateId.Value, out var defTpl))
            ? defTpl.Body
            : "یادآوری {CafeName}: تا مناسبت {OccasionTitle} فقط {DaysRemaining} روز باقی مانده است ({EventDate}).";

        var users = await _db.AdminUsers.AsNoTracking()
            .Where(u => u.IsActive)
            .Select(u => new { u.Id, u.DisplayName, u.PhoneNumber })
            .ToDictionaryAsync(u => u.Id, ct);

        var existingKeys = (await _db.ContentScheduledReminders.AsNoTracking()
            .Where(r => r.ScheduledForUtc >= windowStart.AddDays(-30))
            .Select(r => r.IdempotencyKey)
            .ToListAsync(ct))
            .ToHashSet(StringComparer.Ordinal);

        var newReminders = new List<ContentScheduledReminder>();

        // 1. Occasion rules
        var occasionRules = rules.Where(r => r.ScopeType is ReminderScopeType.GlobalDefault or ReminderScopeType.Category or ReminderScopeType.Occasion).ToList();
        if (occasionRules.Count > 0)
        {
            var activeOccasions = await _db.Occasions.AsNoTracking()
                .Where(o => o.IsActive)
                .ToListAsync(ct);

            var campaignNames = await _db.MarketingCampaigns.AsNoTracking()
                .Select(c => new { c.Id, c.Name })
                .ToDictionaryAsync(c => c.Id, c => c.Name, ct);

            foreach (var occ in activeOccasions)
            {
                var nextUtc = ContentPlanningHelpers.ResolveNextOccurrenceUtc(occ, now.AddDays(-1), tz);
                if (nextUtc > now.AddDays(90) || nextUtc < now.AddDays(-2))
                {
                    continue;
                }

                var matchingRules = occasionRules.Where(r =>
                    r.ScopeType == ReminderScopeType.GlobalDefault ||
                    (r.ScopeType == ReminderScopeType.Category && r.CategoryId == occ.CategoryId) ||
                    (r.ScopeType == ReminderScopeType.Occasion && r.OccasionId == occ.Id)).ToList();

                var occYear = TimeZoneInfo.ConvertTime(nextUtc, tz).Year;
                var occDateLabel = ContentPlanningHelpers.FormatJalaliDate(nextUtc, tz);
                var campName = occ.CampaignId.HasValue && campaignNames.TryGetValue(occ.CampaignId.Value, out var cn) ? cn : "";

                foreach (var rule in matchingRules)
                {
                    var targetLocalBase = nextUtc.AddDays(-rule.DaysBefore);
                    var scheduledForUtc = ContentPlanningHelpers.CombineLocalDateAndTimeToUtc(targetLocalBase, rule.SendTimeLocal, tz);

                    if (scheduledForUtc < windowStart || scheduledForUtc > windowEnd)
                    {
                        continue;
                    }

                    var tplBody = rule.TemplateId.HasValue && templates.TryGetValue(rule.TemplateId.Value, out var tpl)
                        ? tpl.Body
                        : defaultTemplateBody;

                    var recipients = ResolveRecipients(rule, occ.PrimaryOwnerId, ContentPlanningHelpers.ParseGuidList(occ.CoOwnerIdsJson), setting, users);
                    foreach (var (phone, userId, name) in recipients)
                    {
                        var key = $"occ:{rule.Id}:{occ.Id}:{occYear}:{rule.DaysBefore}:{phone}";
                        if (!existingKeys.Add(key))
                        {
                            continue;
                        }

                        var rendered = ContentPlanningHelpers.RenderSmsTemplate(tplBody, new Dictionary<string, string?>
                        {
                            ["OccasionTitle"] = occ.Title,
                            ["EventDate"] = occDateLabel,
                            ["DaysRemaining"] = rule.DaysBefore.ToString(),
                            ["TaskTitle"] = occ.Title,
                            ["TaskDescription"] = occ.Description,
                            ["DueDate"] = occDateLabel,
                            ["AssigneeName"] = name,
                            ["CampaignName"] = campName,
                            ["CafeName"] = cafeName
                        });

                        newReminders.Add(new ContentScheduledReminder
                        {
                            RuleId = rule.Id,
                            TargetEntityType = ReminderTargetType.Occasion,
                            TargetEntityId = occ.Id,
                            TargetTitle = occ.Title,
                            IdempotencyKey = key,
                            RecipientPhone = phone,
                            RecipientUserId = userId,
                            RecipientName = name,
                            RenderedMessage = rendered,
                            ScheduledForUtc = scheduledForUtc,
                            Status = ScheduledReminderStatus.Pending
                        });
                    }
                }
            }
        }

        // 2. Task rules
        var taskRules = rules.Where(r => r.ScopeType == ReminderScopeType.Task).ToList();
        if (setting.TaskRemindersEnabled && taskRules.Count > 0)
        {
            var openTasks = await _db.ContentTasks.AsNoTracking()
                .Where(t => t.DueDateUtc != null && t.Status != ContentTaskStatus.Completed && t.Status != ContentTaskStatus.Cancelled)
                .ToListAsync(ct);

            foreach (var task in openTasks)
            {
                var dueUtc = task.DueDateUtc!.Value;
                var matchingRules = taskRules.Where(r => r.TaskId == null || r.TaskId == task.Id).ToList();
                var dueDateLabel = ContentPlanningHelpers.FormatJalaliDate(dueUtc, tz);

                foreach (var rule in matchingRules)
                {
                    var scheduledForUtc = ContentPlanningHelpers.CombineLocalDateAndTimeToUtc(dueUtc.AddDays(-rule.DaysBefore), rule.SendTimeLocal, tz);
                    var stage = $"d{rule.DaysBefore}";

                    // Handle RepeatIfIncomplete when overdue
                    if (rule.RepeatIfIncomplete && now > dueUtc && rule.RepeatIntervalHours > 0)
                    {
                        var hoursOverdue = (now - dueUtc).TotalHours;
                        var repeatBucket = Math.Max(1, (int)Math.Floor(hoursOverdue / rule.RepeatIntervalHours));
                        scheduledForUtc = dueUtc.AddHours(repeatBucket * rule.RepeatIntervalHours);
                        stage = $"rep{repeatBucket}";
                    }

                    if (scheduledForUtc < windowStart || scheduledForUtc > windowEnd)
                    {
                        continue;
                    }

                    var tplBody = rule.TemplateId.HasValue && templates.TryGetValue(rule.TemplateId.Value, out var tpl)
                        ? tpl.Body
                        : "سلام {AssigneeName}، یادآوری وظیفه «{TaskTitle}». مهلت انجام: {DueDate}.";

                    var recipients = ResolveRecipients(rule, task.AssigneeUserId, ContentPlanningHelpers.ParseGuidList(task.CollaboratorIdsJson), setting, users);
                    var daysRem = Math.Max(0, (int)Math.Ceiling((dueUtc - now).TotalDays));

                    foreach (var (phone, userId, name) in recipients)
                    {
                        var key = $"tsk:{rule.Id}:{task.Id}:{stage}:{phone}";
                        if (!existingKeys.Add(key)) continue;

                        var rendered = ContentPlanningHelpers.RenderSmsTemplate(tplBody, new Dictionary<string, string?>
                        {
                            ["OccasionTitle"] = task.Title,
                            ["EventDate"] = dueDateLabel,
                            ["DaysRemaining"] = daysRem.ToString(),
                            ["TaskTitle"] = task.Title,
                            ["TaskDescription"] = task.Description,
                            ["DueDate"] = dueDateLabel,
                            ["AssigneeName"] = name,
                            ["CampaignName"] = "",
                            ["CafeName"] = cafeName
                        });

                        newReminders.Add(new ContentScheduledReminder
                        {
                            RuleId = rule.Id,
                            TargetEntityType = ReminderTargetType.Task,
                            TargetEntityId = task.Id,
                            TargetTitle = task.Title,
                            IdempotencyKey = key,
                            RecipientPhone = phone,
                            RecipientUserId = userId,
                            RecipientName = name,
                            RenderedMessage = rendered,
                            ScheduledForUtc = scheduledForUtc,
                            Status = ScheduledReminderStatus.Pending
                        });
                    }
                }
            }
        }

        // 3. ContentPlan & Campaign rules
        var planRules = rules.Where(r => r.ScopeType == ReminderScopeType.ContentPlan).ToList();
        if (planRules.Count > 0)
        {
            var openPlans = await _db.ContentPlanItems.AsNoTracking()
                .Where(p => (p.PublishAtUtc != null || p.DueDateUtc != null)
                    && p.Status != ContentPlanStatus.Published
                    && p.Status != ContentPlanStatus.Cancelled)
                .ToListAsync(ct);

            foreach (var plan in openPlans)
            {
                var anchorUtc = plan.PublishAtUtc ?? plan.DueDateUtc!.Value;
                var matchingRules = planRules.Where(r => r.ContentPlanItemId == null || r.ContentPlanItemId == plan.Id).ToList();
                var dueLabel = ContentPlanningHelpers.FormatJalaliDate(anchorUtc, tz);

                foreach (var rule in matchingRules)
                {
                    var scheduledForUtc = ContentPlanningHelpers.CombineLocalDateAndTimeToUtc(anchorUtc.AddDays(-rule.DaysBefore), rule.SendTimeLocal, tz);
                    if (scheduledForUtc < windowStart || scheduledForUtc > windowEnd) continue;

                    var tplBody = rule.TemplateId.HasValue && templates.TryGetValue(rule.TemplateId.Value, out var tpl)
                        ? tpl.Body
                        : "یادآوری محتوای «{TaskTitle}» در {CafeName}: موعد تحویل/انتشار {DueDate}.";

                    var coOwners = plan.ApproverUserId.HasValue ? new List<Guid> { plan.ApproverUserId.Value } : new List<Guid>();
                    var recipients = ResolveRecipients(rule, plan.CreatorUserId, coOwners, setting, users);

                    foreach (var (phone, userId, name) in recipients)
                    {
                        var key = $"cnt:{rule.Id}:{plan.Id}:{rule.DaysBefore}:{phone}";
                        if (!existingKeys.Add(key)) continue;

                        var rendered = ContentPlanningHelpers.RenderSmsTemplate(tplBody, new Dictionary<string, string?>
                        {
                            ["OccasionTitle"] = plan.Title,
                            ["EventDate"] = dueLabel,
                            ["DaysRemaining"] = rule.DaysBefore.ToString(),
                            ["TaskTitle"] = plan.Title,
                            ["TaskDescription"] = plan.Brief,
                            ["DueDate"] = dueLabel,
                            ["AssigneeName"] = name,
                            ["CampaignName"] = "",
                            ["CafeName"] = cafeName
                        });

                        newReminders.Add(new ContentScheduledReminder
                        {
                            RuleId = rule.Id,
                            TargetEntityType = ReminderTargetType.ContentPlan,
                            TargetEntityId = plan.Id,
                            TargetTitle = plan.Title,
                            IdempotencyKey = key,
                            RecipientPhone = phone,
                            RecipientUserId = userId,
                            RecipientName = name,
                            RenderedMessage = rendered,
                            ScheduledForUtc = scheduledForUtc,
                            Status = ScheduledReminderStatus.Pending
                        });
                    }
                }
            }
        }

        var campaignRules = rules.Where(r => r.ScopeType == ReminderScopeType.Campaign).ToList();
        if (campaignRules.Count > 0)
        {
            var activeCampaigns = await _db.MarketingCampaigns.AsNoTracking()
                .Where(c => c.Status == MarketingCampaignStatus.Planned || c.Status == MarketingCampaignStatus.Active)
                .ToListAsync(ct);

            foreach (var camp in activeCampaigns)
            {
                var matchingRules = campaignRules.Where(r => r.CampaignId == null || r.CampaignId == camp.Id).ToList();
                var startLabel = ContentPlanningHelpers.FormatJalaliDate(camp.StartDateUtc, tz);

                foreach (var rule in matchingRules)
                {
                    var scheduledForUtc = ContentPlanningHelpers.CombineLocalDateAndTimeToUtc(camp.StartDateUtc.AddDays(-rule.DaysBefore), rule.SendTimeLocal, tz);
                    if (scheduledForUtc < windowStart || scheduledForUtc > windowEnd) continue;

                    var tplBody = rule.TemplateId.HasValue && templates.TryGetValue(rule.TemplateId.Value, out var tpl)
                        ? tpl.Body
                        : "یادآوری کمپین «{CampaignName}» در {CafeName}: تاریخ شروع {EventDate} ({DaysRemaining} روز دیگر).";

                    var recipients = ResolveRecipients(rule, camp.OwnerId, ContentPlanningHelpers.ParseGuidList(camp.MemberIdsJson), setting, users);
                    foreach (var (phone, userId, name) in recipients)
                    {
                        var key = $"cmp:{rule.Id}:{camp.Id}:{rule.DaysBefore}:{phone}";
                        if (!existingKeys.Add(key)) continue;

                        var rendered = ContentPlanningHelpers.RenderSmsTemplate(tplBody, new Dictionary<string, string?>
                        {
                            ["OccasionTitle"] = camp.Name,
                            ["EventDate"] = startLabel,
                            ["DaysRemaining"] = rule.DaysBefore.ToString(),
                            ["TaskTitle"] = camp.Name,
                            ["TaskDescription"] = camp.Description,
                            ["DueDate"] = startLabel,
                            ["AssigneeName"] = name,
                            ["CampaignName"] = camp.Name,
                            ["CafeName"] = cafeName
                        });

                        newReminders.Add(new ContentScheduledReminder
                        {
                            RuleId = rule.Id,
                            TargetEntityType = ReminderTargetType.Campaign,
                            TargetEntityId = camp.Id,
                            TargetTitle = camp.Name,
                            IdempotencyKey = key,
                            RecipientPhone = phone,
                            RecipientUserId = userId,
                            RecipientName = name,
                            RenderedMessage = rendered,
                            ScheduledForUtc = scheduledForUtc,
                            Status = ScheduledReminderStatus.Pending
                        });
                    }
                }
            }
        }

        if (newReminders.Count > 0)
        {
            _db.ContentScheduledReminders.AddRange(newReminders);
            await _db.SaveChangesAsync(ct);
        }

        return newReminders.Count;
    }

    public async Task<(int Processed, int Sent, int RetryScheduled, int Failed, int Cancelled)> ProcessDueRemindersAsync(
        ContentModuleSetting setting,
        CancellationToken ct = default)
    {
        var now = _dateTime.UtcNow;
        var batchSize = Math.Clamp(setting.WorkerBatchSize, 1, 100);
        var leaseUntil = now.AddMinutes(2);

        var dueList = await _db.ContentScheduledReminders
            .Where(r =>
                ((r.Status == ScheduledReminderStatus.Pending && r.ScheduledForUtc <= now) ||
                 (r.Status == ScheduledReminderStatus.RetryScheduled && (r.NextRetryAtUtc == null || r.NextRetryAtUtc <= now)) ||
                 (r.Status == ScheduledReminderStatus.Processing && r.LockedUntilUtc != null && r.LockedUntilUtc < now))
                && (r.LockedUntilUtc == null || r.LockedUntilUtc < now))
            .OrderBy(r => r.ScheduledForUtc)
            .Take(batchSize)
            .ToListAsync(ct);

        if (dueList.Count == 0)
        {
            return (0, 0, 0, 0, 0);
        }

        // Claim batch with lease
        foreach (var item in dueList)
        {
            item.Status = ScheduledReminderStatus.Processing;
            item.LockedUntilUtc = leaseUntil;
        }
        await _db.SaveChangesAsync(ct);

        int sent = 0, retry = 0, failed = 0, cancelled = 0;
        var maxRetries = Math.Clamp(setting.MaxRetryCount, 0, 10);
        var retryDelay = Math.Clamp(setting.RetryDelayMinutes, 1, 1440);

        foreach (var item in dueList)
        {
            if (await IsTargetNoLongerActiveAsync(item.TargetEntityType, item.TargetEntityId, ct))
            {
                item.Status = ScheduledReminderStatus.Cancelled;
                item.LockedUntilUtc = null;
                item.LastError = "هدف یادآوری تکمیل، غیرفعال یا لغو شده است.";
                cancelled++;
                continue;
            }

            try
            {
                var outcome = await _smsGateway.SendSingleAsync(
                    new SmsSendRequest(
                        Mobile: item.RecipientPhone,
                        ProviderId: null,
                        TemplateId: null,
                        Body: item.RenderedMessage,
                        Kind: SmsMessageKind.Service,
                        SenderLine: null,
                        RequestedBy: SmsAutomationSources.ContentCalendarReminders),
                    ct);

                item.LockedUntilUtc = null;
                if (outcome.Success)
                {
                    item.Status = ScheduledReminderStatus.Sent;
                    item.SentAtUtc = _dateTime.UtcNow;
                    item.ProviderMessageId = outcome.ProviderMessageId;
                    item.SmsMessageId = outcome.MessageId;
                    item.LastError = null;
                    sent++;
                }
                else
                {
                    ApplyFailure(item, outcome.Error ?? "خطا در ارسال پیامک از طریق سرویس‌دهنده.", maxRetries, retryDelay, ref retry, ref failed);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Content reminder SMS send failed for {ReminderId}", item.Id);
                item.LockedUntilUtc = null;
                ApplyFailure(item, ex.Message, maxRetries, retryDelay, ref retry, ref failed);
            }
        }

        await _db.SaveChangesAsync(ct);
        return (dueList.Count, sent, retry, failed, cancelled);
    }

    public async Task<int> InvalidatePendingRemindersForTargetAsync(
        ReminderTargetType targetType,
        Guid targetId,
        string reason,
        CancellationToken ct = default)
    {
        var pending = await _db.ContentScheduledReminders
            .Where(r => r.TargetEntityType == targetType
                && r.TargetEntityId == targetId
                && (r.Status == ScheduledReminderStatus.Pending || r.Status == ScheduledReminderStatus.RetryScheduled))
            .ToListAsync(ct);

        if (pending.Count == 0) return 0;

        foreach (var r in pending)
        {
            r.Status = ScheduledReminderStatus.Cancelled;
            r.LastError = reason;
            r.LockedUntilUtc = null;
        }

        await _db.SaveChangesAsync(ct);
        return pending.Count;
    }

    public async Task<ContentTestSmsResult> SendTestSmsAsync(
        string phoneNumber,
        Guid? templateId,
        string? customBody,
        string actorName,
        CancellationToken ct = default)
    {
        var setting = await ContentPlanningSeeder.EnsureDefaultsAsync(_db, ct);
        var tz = ContentPlanningHelpers.ResolveTimeZone(setting.TimeZoneId);
        var cafeName = await _db.SiteSettings.AsNoTracking().Select(s => s.CafeName).FirstOrDefaultAsync(ct) ?? "کافه شوگریستا";

        string templateBody;
        if (!string.IsNullOrWhiteSpace(customBody))
        {
            templateBody = customBody.Trim();
        }
        else if (templateId.HasValue)
        {
            templateBody = await _db.ContentSmsTemplates.AsNoTracking()
                .Where(t => t.Id == templateId.Value)
                .Select(t => t.Body)
                .FirstOrDefaultAsync(ct) ?? "پیامک آزمایشی تقویم محتوایی {CafeName}";
        }
        else
        {
            templateBody = "پیامک آزمایشی تقویم محتوایی {CafeName}: تا مناسبت {OccasionTitle} فقط {DaysRemaining} روز باقی مانده است.";
        }

        var sampleDate = ContentPlanningHelpers.FormatJalaliDate(_dateTime.UtcNow.AddDays(3), tz);
        var rendered = ContentPlanningHelpers.RenderSmsTemplate(templateBody, new Dictionary<string, string?>
        {
            ["OccasionTitle"] = "شب یلدا (آزمایشی)",
            ["EventDate"] = sampleDate,
            ["DaysRemaining"] = "3",
            ["TaskTitle"] = "عکاسی و تولید ریلز ویژه",
            ["TaskDescription"] = "بررسی نهایی نور و کپشن",
            ["DueDate"] = sampleDate,
            ["AssigneeName"] = actorName,
            ["CampaignName"] = "کمپین یلدایی شوگریستا",
            ["CafeName"] = cafeName
        });

        var outcome = await _smsGateway.SendSingleAsync(
            new SmsSendRequest(
                Mobile: phoneNumber,
                ProviderId: null,
                TemplateId: null,
                Body: rendered,
                Kind: SmsMessageKind.Service,
                SenderLine: null,
                RequestedBy: actorName),
            ct);

        return new ContentTestSmsResult(
            outcome.Success,
            rendered,
            outcome.NormalizedMobile,
            outcome.ProviderMessageId,
            outcome.Error);
    }

    private void ApplyFailure(
        ContentScheduledReminder item,
        string error,
        int maxRetries,
        int retryDelayMinutes,
        ref int retry,
        ref int failed)
    {
        item.RetryCount++;
        item.LastError = error.Length > 950 ? error[..950] : error;
        if (item.RetryCount <= maxRetries)
        {
            item.Status = ScheduledReminderStatus.RetryScheduled;
            item.NextRetryAtUtc = _dateTime.UtcNow.AddMinutes(retryDelayMinutes * item.RetryCount);
            retry++;
        }
        else
        {
            item.Status = ScheduledReminderStatus.Failed;
            item.NextRetryAtUtc = null;
            failed++;
        }
    }

    private async Task<bool> IsTargetNoLongerActiveAsync(ReminderTargetType type, Guid id, CancellationToken ct)
    {
        return type switch
        {
            ReminderTargetType.Occasion => !await _db.Occasions.AsNoTracking().AnyAsync(o => o.Id == id && o.IsActive, ct),
            ReminderTargetType.Task => !await _db.ContentTasks.AsNoTracking().AnyAsync(t => t.Id == id && t.Status != ContentTaskStatus.Completed && t.Status != ContentTaskStatus.Cancelled, ct),
            ReminderTargetType.ContentPlan => !await _db.ContentPlanItems.AsNoTracking().AnyAsync(p => p.Id == id && p.Status != ContentPlanStatus.Published && p.Status != ContentPlanStatus.Cancelled, ct),
            ReminderTargetType.Campaign => !await _db.MarketingCampaigns.AsNoTracking().AnyAsync(c => c.Id == id && c.Status != MarketingCampaignStatus.Completed && c.Status != MarketingCampaignStatus.Cancelled, ct),
            _ => false
        };
    }

    private static List<(string Phone, Guid? UserId, string Name)> ResolveRecipients<TUser>(
        ContentReminderRule rule,
        Guid? ownerId,
        List<Guid> coOwnerIds,
        ContentModuleSetting setting,
        Dictionary<Guid, TUser> users) where TUser : class
    {
        var result = new Dictionary<string, (Guid? UserId, string Name)>(StringComparer.Ordinal);

        void TryAddUser(Guid uid)
        {
            if (!users.TryGetValue(uid, out var u)) return;
            var phoneProp = typeof(TUser).GetProperty("PhoneNumber")?.GetValue(u) as string;
            var nameProp = typeof(TUser).GetProperty("DisplayName")?.GetValue(u) as string ?? "همکار";
            if (!string.IsNullOrWhiteSpace(phoneProp))
            {
                var p = phoneProp.Trim();
                result.TryAdd(p, (uid, nameProp));
            }
        }

        if (rule.IncludeOwner && ownerId.HasValue)
        {
            TryAddUser(ownerId.Value);
        }

        if (rule.IncludeCoOwners)
        {
            foreach (var cid in coOwnerIds) TryAddUser(cid);
        }

        foreach (var uid in ContentPlanningHelpers.ParseGuidList(rule.RecipientUserIdsJson))
        {
            TryAddUser(uid);
        }

        foreach (var phone in ContentPlanningHelpers.ParseStringList(rule.CustomPhoneNumbersJson))
        {
            if (!string.IsNullOrWhiteSpace(phone))
            {
                result.TryAdd(phone.Trim(), (null, "گیرنده"));
            }
        }

        // Fallback to module default recipients if rule has none
        if (result.Count == 0)
        {
            foreach (var uid in ContentPlanningHelpers.ParseGuidList(setting.DefaultRecipientUserIdsJson))
            {
                TryAddUser(uid);
            }
            foreach (var phone in ContentPlanningHelpers.ParseStringList(setting.DefaultCustomPhonesJson))
            {
                if (!string.IsNullOrWhiteSpace(phone))
                {
                    result.TryAdd(phone.Trim(), (null, "گیرنده پیش‌فرض"));
                }
            }
        }

        return result.Select(kv => (kv.Key, kv.Value.UserId, kv.Value.Name)).ToList();
    }
}
