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

    public MenuItemPackaging(Guid menuItemId, Guid ingredientId, decimal quantity, string? note = null)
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

        MenuItemId = menuItemId;
        IngredientId = ingredientId;
        Quantity = Math.Round(quantity, 4, MidpointRounding.AwayFromZero);
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
    }

    public Guid MenuItemId { get; private set; }

    public MenuItem MenuItem { get; private set; } = null!;

    public Guid IngredientId { get; private set; }

    public Ingredient Ingredient { get; private set; } = null!;

    public decimal Quantity { get; private set; }

    public string? Note { get; private set; }

    public void Update(decimal quantity, string? note = null)
    {
        if (quantity <= 0m)
        {
            throw new DomainException("تعداد/مقدار بسته‌بندی باید بزرگ‌تر از صفر باشد.");
        }

        Quantity = Math.Round(quantity, 4, MidpointRounding.AwayFromZero);
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
    }
}
