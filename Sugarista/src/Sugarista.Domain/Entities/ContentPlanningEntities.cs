using Sugarista.Domain.Common;

namespace Sugarista.Domain.Entities;

public enum ContentPriority
{
    Low = 0,
    Medium = 1,
    High = 2,
    Critical = 3
}

public enum OccasionCalendarSource
{
    Jalali = 0,
    Gregorian = 1,
    LunarHijri = 2
}

public enum MarketingCampaignStatus
{
    Draft = 0,
    Planned = 1,
    Active = 2,
    Paused = 3,
    Completed = 4,
    Cancelled = 5
}

public enum ContentPlanStatus
{
    Draft = 0,
    Planned = 1,
    InProgress = 2,
    PendingReview = 3,
    RevisionRequired = 4,
    Approved = 5,
    Scheduled = 6,
    Published = 7,
    Cancelled = 8
}

public enum ContentTaskStatus
{
    Todo = 0,
    InProgress = 1,
    InReview = 2,
    Blocked = 3,
    Completed = 4,
    Cancelled = 5
}

public enum ReminderScopeType
{
    GlobalDefault = 0,
    Category = 1,
    Occasion = 2,
    Campaign = 3,
    Task = 4,
    ContentPlan = 5
}

public enum ReminderTargetType
{
    Occasion = 0,
    ContentPlan = 1,
    Task = 2,
    Campaign = 3
}

public enum ScheduledReminderStatus
{
    Pending = 0,
    Processing = 1,
    Sent = 2,
    RetryScheduled = 3,
    Failed = 4,
    Cancelled = 5,
    Skipped = 6
}

public class ContentModuleSetting : BaseAuditableEntity
{
    public bool IsEnabled { get; set; } = true;
    public bool SmsRemindersEnabled { get; set; } = true;
    public string TimeZoneId { get; set; } = "Asia/Tehran";
    public string DefaultCalendarType { get; set; } = "Jalali";
    public string DefaultSendTime { get; set; } = "10:00";
    public string DefaultLeadDaysJson { get; set; } = "[14,7,3,1,0]";
    public string DefaultRecipientUserIdsJson { get; set; } = "[]";
    public string DefaultCustomPhonesJson { get; set; } = "[]";
    public Guid? DefaultSmsTemplateId { get; set; }
    public int MaxRetryCount { get; set; } = 3;
    public int RetryDelayMinutes { get; set; } = 15;
    public bool TaskRemindersEnabled { get; set; } = true;
    public bool InternalNotificationsEnabled { get; set; } = true;
    public bool RestrictUsersToAssignedOnly { get; set; }
    public string DefaultCalendarView { get; set; } = "month";
    public string CampaignTypesJson { get; set; } = "[\"مناسبتی\",\"معرفی محصول\",\"تخفیف و فروش\",\"جذب مشتری\",\"وفاداری و باشگاه\",\"فصلی\"]";
    public string WorkflowStatusesJson { get; set; } = "[\"Draft\",\"Planned\",\"InProgress\",\"PendingReview\",\"RevisionRequired\",\"Approved\",\"Scheduled\",\"Published\",\"Cancelled\"]";
    public bool RequireApprovalBeforeSchedule { get; set; } = true;
    public bool BlockDeleteLinkedOccasion { get; set; } = true;
    public int WorkerBatchSize { get; set; } = 25;
}

public class OccasionCategory : BaseAuditableEntity
{
    public string Name { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public string ColorHex { get; set; } = "#8b5cf6";
    public string IconKey { get; set; } = "calendar";
    public string? Description { get; set; }
    public bool IsSystem { get; set; }
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }

    public ICollection<Occasion> Occasions { get; set; } = [];
}

public class ContentTypeDefinition : BaseAuditableEntity
{
    public string Name { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public string DefaultPlatform { get; set; } = "Instagram";
    public string ColorHex { get; set; } = "#0ea5e9";
    public bool IsSystem { get; set; }
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }
}

public class Occasion : BaseAuditableEntity
{
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? InternalNotes { get; set; }
    public Guid CategoryId { get; set; }
    public OccasionCategory? Category { get; set; }
    public DateTimeOffset StartDateUtc { get; set; }
    public DateTimeOffset? EndDateUtc { get; set; }
    public OccasionCalendarSource CalendarSource { get; set; } = OccasionCalendarSource.Jalali;
    public int? JalaliMonth { get; set; }
    public int? JalaliDay { get; set; }
    public bool IsRecurringYearly { get; set; }
    public ContentPriority Priority { get; set; } = ContentPriority.Medium;
    public bool IsActive { get; set; } = true;
    public int PrepLeadDays { get; set; } = 7;
    public string? PosterUrl { get; set; }
    public Guid? PrimaryOwnerId { get; set; }
    public string CoOwnerIdsJson { get; set; } = "[]";
    public Guid? CampaignId { get; set; }
    public string DedupeKey { get; set; } = string.Empty;

    public ICollection<ContentPlanItem> ContentItems { get; set; } = [];
    public ICollection<ContentTask> Tasks { get; set; } = [];
}

public class MarketingCampaign : BaseAuditableEntity
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? CampaignType { get; set; }
    public string? Goal { get; set; }
    public Guid? OccasionId { get; set; }
    public Occasion? Occasion { get; set; }
    public DateTimeOffset StartDateUtc { get; set; }
    public DateTimeOffset? EndDateUtc { get; set; }
    public decimal? PlannedBudget { get; set; }
    public MarketingCampaignStatus Status { get; set; } = MarketingCampaignStatus.Planned;
    public Guid? OwnerId { get; set; }
    public string MemberIdsJson { get; set; } = "[]";
    public string AttachmentsJson { get; set; } = "[]";
    public string? ResultsSummary { get; set; }

    public ICollection<ContentPlanItem> ContentItems { get; set; } = [];
    public ICollection<ContentTask> Tasks { get; set; } = [];
}

public class ContentPlanItem : BaseAuditableEntity
{
    public string Title { get; set; } = string.Empty;
    public Guid? OccasionId { get; set; }
    public Occasion? Occasion { get; set; }
    public Guid? CampaignId { get; set; }
    public MarketingCampaign? Campaign { get; set; }
    public Guid? ContentTypeId { get; set; }
    public ContentTypeDefinition? ContentType { get; set; }
    public string Platform { get; set; } = "Instagram";
    public string? Brief { get; set; }
    public string? InitialIdea { get; set; }
    public string? DraftCopy { get; set; }
    public Guid? CreatorUserId { get; set; }
    public Guid? ApproverUserId { get; set; }
    public DateTimeOffset? ProductionStartUtc { get; set; }
    public DateTimeOffset? DueDateUtc { get; set; }
    public DateTimeOffset? PublishAtUtc { get; set; }
    public string? PublishedUrl { get; set; }
    public string AttachmentsJson { get; set; } = "[]";
    public ContentPriority Priority { get; set; } = ContentPriority.Medium;
    public ContentPlanStatus Status { get; set; } = ContentPlanStatus.Draft;
    public string? RevisionNote { get; set; }
    public DateTimeOffset? ApprovedAtUtc { get; set; }
    public Guid? ApprovedByUserId { get; set; }
    public DateTimeOffset? PublishedAtUtc { get; set; }

    public ICollection<ContentTask> Tasks { get; set; } = [];
}

public class ContentTask : BaseAuditableEntity
{
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public Guid? OccasionId { get; set; }
    public Occasion? Occasion { get; set; }
    public Guid? CampaignId { get; set; }
    public MarketingCampaign? Campaign { get; set; }
    public Guid? ContentPlanItemId { get; set; }
    public ContentPlanItem? ContentPlanItem { get; set; }
    public Guid? ParentTaskId { get; set; }
    public ContentTask? ParentTask { get; set; }
    public Guid? AssigneeUserId { get; set; }
    public string CollaboratorIdsJson { get; set; } = "[]";
    public string DependencyTaskIdsJson { get; set; } = "[]";
    public DateTimeOffset? StartDateUtc { get; set; }
    public DateTimeOffset? DueDateUtc { get; set; }
    public ContentPriority Priority { get; set; } = ContentPriority.Medium;
    public ContentTaskStatus Status { get; set; } = ContentTaskStatus.Todo;
    public int ProgressPercent { get; set; }
    public string AttachmentsJson { get; set; } = "[]";
    public string? Notes { get; set; }
    public DateTimeOffset? CompletedAtUtc { get; set; }

    public ICollection<ContentTask> Subtasks { get; set; } = [];
}

public class ContentSmsTemplate : BaseAuditableEntity
{
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public string Category { get; set; } = "Occasion";
    public bool IsActive { get; set; } = true;
}

public class ContentReminderRule : BaseAuditableEntity
{
    public string Name { get; set; } = string.Empty;
    public ReminderScopeType ScopeType { get; set; } = ReminderScopeType.Occasion;
    public Guid? OccasionId { get; set; }
    public Guid? CategoryId { get; set; }
    public Guid? CampaignId { get; set; }
    public Guid? TaskId { get; set; }
    public Guid? ContentPlanItemId { get; set; }
    public int DaysBefore { get; set; } = 3;
    public string SendTimeLocal { get; set; } = "10:00";
    public string RecipientUserIdsJson { get; set; } = "[]";
    public string CustomPhoneNumbersJson { get; set; } = "[]";
    public bool IncludeOwner { get; set; } = true;
    public bool IncludeCoOwners { get; set; }
    public Guid? TemplateId { get; set; }
    public ContentSmsTemplate? Template { get; set; }
    public bool RepeatIfIncomplete { get; set; }
    public int RepeatIntervalHours { get; set; } = 24;
    public bool IsActive { get; set; } = true;
}

public class ContentScheduledReminder : BaseAuditableEntity
{
    public Guid? RuleId { get; set; }
    public ContentReminderRule? Rule { get; set; }
    public ReminderTargetType TargetEntityType { get; set; }
    public Guid TargetEntityId { get; set; }
    public string TargetTitle { get; set; } = string.Empty;
    public string IdempotencyKey { get; set; } = string.Empty;
    public string RecipientPhone { get; set; } = string.Empty;
    public Guid? RecipientUserId { get; set; }
    public string? RecipientName { get; set; }
    public string RenderedMessage { get; set; } = string.Empty;
    public DateTimeOffset ScheduledForUtc { get; set; }
    public ScheduledReminderStatus Status { get; set; } = ScheduledReminderStatus.Pending;
    public int RetryCount { get; set; }
    public DateTimeOffset? NextRetryAtUtc { get; set; }
    public DateTimeOffset? LockedUntilUtc { get; set; }
    public DateTimeOffset? SentAtUtc { get; set; }
    public string? ProviderMessageId { get; set; }
    public Guid? SmsMessageId { get; set; }
    public string? LastError { get; set; }
}

public class ContentActivityLog : BaseAuditableEntity
{
    public string EntityType { get; set; } = string.Empty;
    public Guid EntityId { get; set; }
    public string EntityTitle { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string? FieldName { get; set; }
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
    public string? Note { get; set; }
    public Guid? ActorUserId { get; set; }
    public string ActorName { get; set; } = "سیستم";
}
