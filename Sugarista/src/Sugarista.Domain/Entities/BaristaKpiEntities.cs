using Sugarista.Domain.Common;

namespace Sugarista.Domain.Entities;

public enum KpiRuleType
{
    Penalty = 0,
    Reward = 1,
}

public enum KpiCategory
{
    Discipline = 0,
    Quality = 1,
    Waste = 2,
    Sales = 3,
    Behavior = 4,
}

public enum KpiLogSource
{
    Manual = 0,
    AutoLate = 1,
    AutoChecklist = 2,
    AutoWaste = 3,
    AutoSales = 4,
}

public enum ShiftChecklistType
{
    OpeningDialIn = 0,
    ClosingBackflush = 1,
}

public enum StaffNotificationKind
{
    KpiReward = 0,
    KpiPenalty = 1,
    WeeklySummary = 2,
    ChecklistAlert = 3,
}

/// <summary>
/// Configurable KPI rule (penalty or reward) managed by SuperAdmin.
/// </summary>
public sealed class KpiRule : BaseAuditableEntity
{
    public string Title { get; private set; } = string.Empty;
    public KpiRuleType Type { get; private set; } = KpiRuleType.Penalty;
    public KpiCategory Category { get; private set; } = KpiCategory.Discipline;
    public int ScoreImpact { get; private set; }
    public decimal AmountImpact { get; private set; }
    public bool IsActive { get; private set; } = true;

    private KpiRule()
    {
    }

    public static KpiRule Create(
        string title,
        KpiRuleType type,
        KpiCategory category,
        int scoreImpact,
        decimal amountImpact,
        bool isActive = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        var normalizedScore = type == KpiRuleType.Penalty ? -Math.Abs(scoreImpact) : Math.Abs(scoreImpact);
        var normalizedAmount = Math.Abs(amountImpact);

        return new KpiRule
        {
            Title = title.Trim(),
            Type = type,
            Category = category,
            ScoreImpact = normalizedScore,
            AmountImpact = normalizedAmount,
            IsActive = isActive,
        };
    }

    public void Update(
        string title,
        KpiRuleType type,
        KpiCategory category,
        int scoreImpact,
        decimal amountImpact,
        bool isActive)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        Title = title.Trim();
        Type = type;
        Category = category;
        ScoreImpact = type == KpiRuleType.Penalty ? -Math.Abs(scoreImpact) : Math.Abs(scoreImpact);
        AmountImpact = Math.Abs(amountImpact);
        IsActive = isActive;
    }
}

/// <summary>
/// Singleton configuration row for Barista KPI &amp; Payroll calculation rules.
/// </summary>
public sealed class KpiSettings : BaseAuditableEntity
{
    public int BaseKpiScore { get; private set; } = 100;
    public decimal KpiBonusPoolPercent { get; private set; } = 15m;
    public decimal KpiBonusPoolFixedAmount { get; private set; } = 0m;
    public decimal MaxPenaltyCapPercent { get; private set; } = 15m;
    public int GracePeriodMinutes { get; private set; } = 10;
    public decimal AllowedWastePercent { get; private set; } = 4m;
    public int LatePenaltyScore { get; private set; } = -5;
    public decimal LatePenaltyAmount { get; private set; } = 0m;
    public int MissedChecklistPenaltyScore { get; private set; } = -5;
    public int LowWasteRewardScore { get; private set; } = 5;
    public int HighWastePenaltyScore { get; private set; } = -8;
    public decimal MonthlySalesTarget { get; private set; } = 0m;
    public decimal SalesExcessBonusPercent { get; private set; } = 2m;
    public decimal UpsellCommissionPercent { get; private set; } = 3m;
    public string UpsellCategoryIdsJson { get; private set; } = "[]";
    public bool NotifyBaristaBySms { get; private set; } = false;

    public static KpiSettings CreateDefault() => new();

    public void Update(
        int baseKpiScore,
        decimal kpiBonusPoolPercent,
        decimal kpiBonusPoolFixedAmount,
        decimal maxPenaltyCapPercent,
        int gracePeriodMinutes,
        decimal allowedWastePercent,
        int latePenaltyScore,
        decimal latePenaltyAmount,
        int missedChecklistPenaltyScore,
        int lowWasteRewardScore,
        int highWastePenaltyScore,
        decimal monthlySalesTarget,
        decimal salesExcessBonusPercent,
        decimal upsellCommissionPercent,
        string? upsellCategoryIdsJson,
        bool notifyBaristaBySms)
    {
        BaseKpiScore = Math.Clamp(baseKpiScore, 10, 1000);
        KpiBonusPoolPercent = Math.Clamp(kpiBonusPoolPercent, 0m, 100m);
        KpiBonusPoolFixedAmount = Math.Max(0m, kpiBonusPoolFixedAmount);
        MaxPenaltyCapPercent = Math.Clamp(maxPenaltyCapPercent, 0m, 100m);
        GracePeriodMinutes = Math.Clamp(gracePeriodMinutes, 0, 120);
        AllowedWastePercent = Math.Clamp(allowedWastePercent, 0m, 100m);
        LatePenaltyScore = -Math.Abs(latePenaltyScore);
        LatePenaltyAmount = Math.Max(0m, latePenaltyAmount);
        MissedChecklistPenaltyScore = -Math.Abs(missedChecklistPenaltyScore);
        LowWasteRewardScore = Math.Abs(lowWasteRewardScore);
        HighWastePenaltyScore = -Math.Abs(highWastePenaltyScore);
        MonthlySalesTarget = Math.Max(0m, monthlySalesTarget);
        SalesExcessBonusPercent = Math.Clamp(salesExcessBonusPercent, 0m, 50m);
        UpsellCommissionPercent = Math.Clamp(upsellCommissionPercent, 0m, 50m);
        UpsellCategoryIdsJson = string.IsNullOrWhiteSpace(upsellCategoryIdsJson) ? "[]" : upsellCategoryIdsJson.Trim();
        NotifyBaristaBySms = notifyBaristaBySms;
    }
}

/// <summary>
/// Individual KPI event (reward or penalty) attributed to an employee.
/// Immutable audit trail: SuperAdmin can override/cancel with mandatory reason.
/// </summary>
public sealed class KpiLogEntry : BaseAuditableEntity
{
    public Guid EmployeeId { get; private set; }
    public Employee? Employee { get; private set; }
    public Guid? RuleId { get; private set; }
    public KpiRuleType Type { get; private set; }
    public KpiCategory Category { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public int ScoreImpact { get; private set; }
    public decimal AmountImpact { get; private set; }
    public DateOnly OccurredDate { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public string? AttachmentUrl { get; private set; }
    public KpiLogSource Source { get; private set; } = KpiLogSource.Manual;
    public string? ReferenceKey { get; private set; }
    public Guid? RecordedByAdminUserId { get; private set; }
    public string RecordedByName { get; private set; } = "سیستم";
    public bool IsOverridden { get; private set; }
    public string? OverrideReason { get; private set; }
    public string? OverriddenByName { get; private set; }
    public DateTimeOffset? OverriddenAtUtc { get; private set; }

    private KpiLogEntry()
    {
    }

    public static KpiLogEntry Create(
        Guid employeeId,
        Guid? ruleId,
        KpiRuleType type,
        KpiCategory category,
        string title,
        int scoreImpact,
        decimal amountImpact,
        DateOnly occurredDate,
        string reason,
        string? attachmentUrl,
        KpiLogSource source,
        string? referenceKey,
        Guid? recordedByAdminUserId,
        string recordedByName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        return new KpiLogEntry
        {
            EmployeeId = employeeId,
            RuleId = ruleId,
            Type = type,
            Category = category,
            Title = title.Trim(),
            ScoreImpact = type == KpiRuleType.Penalty ? -Math.Abs(scoreImpact) : Math.Abs(scoreImpact),
            AmountImpact = Math.Abs(amountImpact),
            OccurredDate = occurredDate,
            Reason = reason.Trim(),
            AttachmentUrl = string.IsNullOrWhiteSpace(attachmentUrl) ? null : attachmentUrl.Trim(),
            Source = source,
            ReferenceKey = string.IsNullOrWhiteSpace(referenceKey) ? null : referenceKey.Trim(),
            RecordedByAdminUserId = recordedByAdminUserId,
            RecordedByName = string.IsNullOrWhiteSpace(recordedByName) ? "سیستم" : recordedByName.Trim(),
        };
    }

    public void Override(string overrideReason, string adminName, DateTimeOffset utcNow)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(overrideReason);
        IsOverridden = true;
        OverrideReason = overrideReason.Trim();
        OverriddenByName = string.IsNullOrWhiteSpace(adminName) ? "ادمین کل" : adminName.Trim();
        OverriddenAtUtc = utcNow.ToUniversalTime();
    }

    public void Restore(string adminName, DateTimeOffset utcNow)
    {
        IsOverridden = false;
        OverrideReason = $"بازگردانی توسط {adminName}";
        OverriddenByName = adminName;
        OverriddenAtUtc = utcNow.ToUniversalTime();
    }

    public void AdminEdit(
        string title,
        KpiRuleType type,
        KpiCategory category,
        int scoreImpact,
        decimal amountImpact,
        DateOnly occurredDate,
        string reason,
        string? attachmentUrl,
        string adminName,
        DateTimeOffset utcNow)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        Title = title.Trim();
        Type = type;
        Category = category;
        ScoreImpact = type == KpiRuleType.Penalty ? -Math.Abs(scoreImpact) : Math.Abs(scoreImpact);
        AmountImpact = Math.Abs(amountImpact);
        OccurredDate = occurredDate;
        Reason = reason.Trim();
        AttachmentUrl = string.IsNullOrWhiteSpace(attachmentUrl) ? null : attachmentUrl.Trim();
        OverrideReason = $"ویرایش دستی توسط {adminName}";
        OverriddenByName = adminName;
        OverriddenAtUtc = utcNow.ToUniversalTime();
    }
}

/// <summary>
/// Daily shift checklist (Opening Dial-in / Closing Backflush) with optional photo proof.
/// </summary>
public sealed class ShiftChecklistLog : BaseAuditableEntity
{
    public Guid EmployeeId { get; private set; }
    public Employee? Employee { get; private set; }
    public DateOnly WorkDate { get; private set; }
    public ShiftChecklistType ChecklistType { get; private set; }
    public string ItemsJson { get; private set; } = "[]";
    public bool IsCompleted { get; private set; }
    public DateTimeOffset? CompletedAtUtc { get; private set; }
    public string? PhotoUrl { get; private set; }
    public string? Note { get; private set; }
    public Guid? SubmittedByAdminUserId { get; private set; }

    private ShiftChecklistLog()
    {
    }

    public static ShiftChecklistLog Create(
        Guid employeeId,
        DateOnly workDate,
        ShiftChecklistType checklistType,
        string itemsJson,
        bool isCompleted,
        string? photoUrl,
        string? note,
        Guid? submittedByAdminUserId,
        DateTimeOffset utcNow)
    {
        return new ShiftChecklistLog
        {
            EmployeeId = employeeId,
            WorkDate = workDate,
            ChecklistType = checklistType,
            ItemsJson = string.IsNullOrWhiteSpace(itemsJson) ? "[]" : itemsJson.Trim(),
            IsCompleted = isCompleted,
            CompletedAtUtc = isCompleted ? utcNow.ToUniversalTime() : null,
            PhotoUrl = string.IsNullOrWhiteSpace(photoUrl) ? null : photoUrl.Trim(),
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
            SubmittedByAdminUserId = submittedByAdminUserId,
        };
    }

    public void UpdateSubmission(string itemsJson, bool isCompleted, string? photoUrl, string? note, DateTimeOffset utcNow)
    {
        ItemsJson = string.IsNullOrWhiteSpace(itemsJson) ? "[]" : itemsJson.Trim();
        IsCompleted = isCompleted;
        CompletedAtUtc = isCompleted ? (CompletedAtUtc ?? utcNow.ToUniversalTime()) : null;
        if (!string.IsNullOrWhiteSpace(photoUrl))
        {
            PhotoUrl = photoUrl.Trim();
        }
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
    }
}

/// <summary>
/// Daily waste record for milk, coffee beans, and bar ingredients.
/// </summary>
public sealed class DailyWasteLog : BaseAuditableEntity
{
    public Guid? EmployeeId { get; private set; }
    public Employee? Employee { get; private set; }
    public Guid IngredientId { get; private set; }
    public Ingredient? Ingredient { get; private set; }
    public DateOnly WorkDate { get; private set; }
    public decimal Quantity { get; private set; }
    public string Unit { get; private set; } = string.Empty;
    public decimal EstimatedCost { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public Guid? RecordedByAdminUserId { get; private set; }
    public string RecordedByName { get; private set; } = string.Empty;

    private DailyWasteLog()
    {
    }

    public static DailyWasteLog Create(
        Guid? employeeId,
        Guid ingredientId,
        DateOnly workDate,
        decimal quantity,
        string unit,
        decimal estimatedCost,
        string reason,
        Guid? recordedByAdminUserId,
        string recordedByName)
    {
        if (quantity <= 0) throw new ArgumentOutOfRangeException(nameof(quantity));
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        return new DailyWasteLog
        {
            EmployeeId = employeeId,
            IngredientId = ingredientId,
            WorkDate = workDate,
            Quantity = quantity,
            Unit = string.IsNullOrWhiteSpace(unit) ? "واحد" : unit.Trim(),
            EstimatedCost = Math.Max(0m, estimatedCost),
            Reason = reason.Trim(),
            RecordedByAdminUserId = recordedByAdminUserId,
            RecordedByName = string.IsNullOrWhiteSpace(recordedByName) ? "سیستم" : recordedByName.Trim(),
        };
    }
}

/// <summary>
/// Transparency notification sent to an employee (in-app + optional SMS).
/// </summary>
public sealed class StaffNotification : BaseAuditableEntity
{
    public Guid EmployeeId { get; private set; }
    public Employee? Employee { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string Message { get; private set; } = string.Empty;
    public StaffNotificationKind Kind { get; private set; }
    public bool IsRead { get; private set; }
    public bool SmsDispatched { get; private set; }

    private StaffNotification()
    {
    }

    public static StaffNotification Create(
        Guid employeeId,
        string title,
        string message,
        StaffNotificationKind kind,
        bool smsDispatched = false)
    {
        return new StaffNotification
        {
            EmployeeId = employeeId,
            Title = title.Trim(),
            Message = message.Trim(),
            Kind = kind,
            IsRead = false,
            SmsDispatched = smsDispatched,
        };
    }

    public void MarkRead() => IsRead = true;
}
