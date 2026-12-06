using Sugarista.Domain.Common;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Domain.Entities;

/// <summary>
/// Controls in which service channel a recipe line, side item, or packaging item is consumed.
/// </summary>
public enum CostServiceScope
{
    All = 0,
    DineInOnly = 1,
    TakeAwayOnly = 2,
}

/// <summary>
/// Represents an accompanying / side item served with a <see cref="MenuItem"/>
/// (e.g. a complimentary side cookie, mini bottled water, napkin, or hidden menu item)
/// whose cost must be included in the parent product's exact COGS and profitability per channel (Dine-In vs Take-Away).
/// </summary>
public class MenuItemSideComponent : BaseAuditableEntity
{
    private MenuItemSideComponent()
    {
    }

    public MenuItemSideComponent(
        Guid menuItemId,
        Guid? componentMenuItemId,
        Guid? ingredientId,
        decimal quantity,
        CostServiceScope serviceScope = CostServiceScope.All,
        string? note = null,
        bool isActive = true)
    {
        if (menuItemId == Guid.Empty)
        {
            throw new DomainException("آیتم منوی اصلی الزامی است.");
        }

        if (!componentMenuItemId.HasValue && !ingredientId.HasValue)
        {
            throw new DomainException("باید یک آیتم منو (مخفی/عادی) یا ماده اولیه به‌عنوان قلم همراه انتخاب شود.");
        }

        if (componentMenuItemId.HasValue && componentMenuItemId.Value == menuItemId)
        {
            throw new DomainException("یک محصول نمی‌تواند به‌عنوان قلم همراه خودش انتخاب شود.");
        }

        if (quantity <= 0m)
        {
            throw new DomainException("مقدار قلم همراه باید بزرگ‌تر از صفر باشد.");
        }

        MenuItemId = menuItemId;
        ComponentMenuItemId = componentMenuItemId;
        IngredientId = componentMenuItemId.HasValue ? null : ingredientId;
        Quantity = Math.Round(quantity, 4, MidpointRounding.AwayFromZero);
        ServiceScope = serviceScope;
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        IsActive = isActive;
    }

    public Guid MenuItemId { get; private set; }

    public MenuItem MenuItem { get; private set; } = null!;

    /// <summary>Optional link to another MenuItem (e.g. a hidden side cookie or bottled water).</summary>
    public Guid? ComponentMenuItemId { get; private set; }

    public MenuItem? ComponentMenuItem { get; private set; }

    /// <summary>Optional link to an Ingredient/packaging item when not linked to a MenuItem.</summary>
    public Guid? IngredientId { get; private set; }

    public Ingredient? Ingredient { get; private set; }

    public decimal Quantity { get; private set; }

    public CostServiceScope ServiceScope { get; private set; } = CostServiceScope.All;

    public string? Note { get; private set; }

    public bool IsActive { get; private set; } = true;
}
