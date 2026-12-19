using Sugarista.Domain.Common;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Domain.Entities;

public enum HrKpiKind
{
    Kpi = 0,
    Fine = 1,
    Reward = 2
}

/// <summary>
/// Admin-defined KPI / fine / reward item (شاخص ارزیابی، جریمه یا پاداش).
/// The admin chooses per item whether assigned staff may see it on their
/// self-service HR page. Definitions are never hard-deleted while entries exist.
/// </summary>
public class HrKpiDefinition : BaseAuditableEntity
{
    private HrKpiDefinition()
    {
    }

    public HrKpiDefinition(
        string title,
        string? description,
        HrKpiKind kind,
        string? unit,
        decimal? targetValue,
        bool isVisibleToEmployee,
        bool isActive,
        int sortOrder)
    {
        Update(title, description, kind, unit, targetValue, isVisibleToEmployee, isActive, sortOrder);
    }

    public string Title { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    public HrKpiKind Kind { get; private set; }

    /// <summary>Display unit such as «امتیاز»، «تومان» or «تعداد».</summary>
    public string? Unit { get; private set; }

    /// <summary>Optional monthly target for KPI-type items.</summary>
    public decimal? TargetValue { get; private set; }

    /// <summary>Whether staff see this item (and its records) in their own HR page.</summary>
    public bool IsVisibleToEmployee { get; private set; } = true;

    public bool IsActive { get; private set; } = true;

    public int SortOrder { get; private set; }

    public ICollection<HrKpiEntry> Entries { get; private set; } = [];

    public void Update(
        string title,
        string? description,
        HrKpiKind kind,
        string? unit,
        decimal? targetValue,
        bool isVisibleToEmployee,
        bool isActive,
        int sortOrder)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new DomainException("عنوان مورد KPI الزامی است.");
        }

        if (targetValue is < 0)
        {
            throw new DomainException("مقدار هدف نمی‌تواند منفی باشد.");
        }

        var trimmedTitle = title.Trim();
        Title = trimmedTitle.Length > 160 ? trimmedTitle[..160] : trimmedTitle;

        if (string.IsNullOrWhiteSpace(description))
        {
            Description = null;
        }
        else
        {
            var trimmedDescription = description.Trim();
            Description = trimmedDescription.Length > 800 ? trimmedDescription[..800] : trimmedDescription;
        }

        Kind = kind;
        Unit = string.IsNullOrWhiteSpace(unit) ? null : unit.Trim()[..Math.Min(unit.Trim().Length, 50)];
        TargetValue = targetValue;
        IsVisibleToEmployee = isVisibleToEmployee;
        IsActive = isActive;
        SortOrder = sortOrder;
    }

    public void SetActive(bool isActive) => IsActive = isActive;
}
