using Sugarista.Domain.Common;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Domain.Entities;

/// <summary>
/// Admin-only per-item packaging assignment (بسته‌بندی اختصاصی هر آیتم منو):
/// defines exact packaging components and quantities for a menu item so management
/// and accounting reports can break down exactly how much of an item's selling price
/// is raw ingredients vs. packaging cost. Never shown to public customers.
/// </summary>
public class MenuItemPackaging : BaseAuditableEntity
{
    private MenuItemPackaging()
    {
    }

    public MenuItemPackaging(
        Guid menuItemId,
        Guid ingredientId,
        decimal quantity,
        string? note = null,
        decimal? customerPriceOverride = null,
        bool isChargeable = true,
        bool isDefault = true,
        bool isActive = true,
        bool applyOnTakeAwayOnly = true,
        string? variantSizeKey = null,
        Guid? menuItemOptionId = null)
    {
        if (menuItemId == Guid.Empty)
        {
            throw new DomainException("آیتم منو الزامی است.");
        }

        if (ingredientId == Guid.Empty)
        {
            throw new DomainException("قلم بسته‌بندی الزامی است.");
        }

        if (quantity <= 0m)
        {
            throw new DomainException("تعداد/مقدار بسته‌بندی باید بزرگ‌تر از صفر باشد.");
        }

        if (customerPriceOverride is < 0m)
        {
            throw new DomainException("قیمت بسته‌بندی برای مشتری نمی‌تواند منفی باشد.");
        }

        MenuItemId = menuItemId;
        IngredientId = ingredientId;
        Quantity = Math.Round(quantity, 4, MidpointRounding.AwayFromZero);
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        CustomerPriceOverride = customerPriceOverride.HasValue
            ? Math.Round(customerPriceOverride.Value, 2, MidpointRounding.AwayFromZero)
            : null;
        IsChargeable = isChargeable;
        IsDefault = isDefault;
        IsActive = isActive;
        ApplyOnTakeAwayOnly = applyOnTakeAwayOnly;
        VariantSizeKey = NormalizeVariantSizeKey(variantSizeKey);
        MenuItemOptionId = menuItemOptionId is { } optId && optId != Guid.Empty ? optId : null;
    }

    public Guid MenuItemId { get; private set; }

    public MenuItem MenuItem { get; private set; } = null!;

    public Guid IngredientId { get; private set; }

    public Ingredient Ingredient { get; private set; } = null!;

    public decimal Quantity { get; private set; }

    public string? Note { get; private set; }

    /// <summary>Optional per-product customer price override (null uses PackagingCatalogProfile.CustomerPrice).</summary>
    public decimal? CustomerPriceOverride { get; private set; }

    /// <summary>When false, this product packaging is free to the customer (still tracks café UnitCost).</summary>
    public bool IsChargeable { get; private set; } = true;

    public bool IsDefault { get; private set; } = true;

    public bool IsActive { get; private set; } = true;

    public bool ApplyOnTakeAwayOnly { get; private set; } = true;

    /// <summary>Optional size variant key ("small", "medium", "large"). Null applies to all sizes.</summary>
    public string? VariantSizeKey { get; private set; }

    /// <summary>Optional MenuItemOption ID (e.g. "180ml" vs "220ml" water option). Null applies to all options.</summary>
    public Guid? MenuItemOptionId { get; private set; }

    public MenuItemOption? MenuItemOption { get; private set; }

    public void Update(
        decimal quantity,
        string? note = null,
        decimal? customerPriceOverride = null,
        bool isChargeable = true,
        bool isDefault = true,
        bool isActive = true,
        bool applyOnTakeAwayOnly = true,
        string? variantSizeKey = null,
        Guid? menuItemOptionId = null)
    {
        if (quantity <= 0m)
        {
            throw new DomainException("تعداد/مقدار بسته‌بندی باید بزرگ‌تر از صفر باشد.");
        }

        if (customerPriceOverride is < 0m)
        {
            throw new DomainException("قیمت بسته‌بندی برای مشتری نمی‌تواند منفی باشد.");
        }

        Quantity = Math.Round(quantity, 4, MidpointRounding.AwayFromZero);
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        CustomerPriceOverride = customerPriceOverride.HasValue
            ? Math.Round(customerPriceOverride.Value, 2, MidpointRounding.AwayFromZero)
            : null;
        IsChargeable = isChargeable;
        IsDefault = isDefault;
        IsActive = isActive;
        ApplyOnTakeAwayOnly = applyOnTakeAwayOnly;
        VariantSizeKey = NormalizeVariantSizeKey(variantSizeKey);
        MenuItemOptionId = menuItemOptionId is { } optId && optId != Guid.Empty ? optId : null;
    }

    private static string? NormalizeVariantSizeKey(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim().ToLowerInvariant();
        return trimmed is "small" or "medium" or "large" ? trimmed : trimmed;
    }
}
