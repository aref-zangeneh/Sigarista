using Sugarista.Domain.Common;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Domain.Entities;

public enum PackagingCalculationMode
{
    PerOrder = 0,
    PerItem = 1,
}

/// <summary>
/// One packaging line of a delivery method's disposable set: every order served with
/// this delivery method automatically consumes QuantityPerOrder units of the packaging item
/// (either once per order or multiplied by total item quantity when CalculationMode == PerItem).
/// </summary>
public class DeliveryMethodPackaging : BaseAuditableEntity
{
    private DeliveryMethodPackaging()
    {
    }

    public DeliveryMethodPackaging(
        Guid deliveryMethodId,
        Guid ingredientId,
        decimal quantityPerOrder,
        PackagingCalculationMode calculationMode = PackagingCalculationMode.PerOrder)
    {
        if (deliveryMethodId == Guid.Empty)
        {
            throw new DomainException("Delivery method is required.");
        }

        if (ingredientId == Guid.Empty)
        {
            throw new DomainException("Packaging item is required.");
        }

        if (quantityPerOrder <= 0)
        {
            throw new DomainException("Packaging quantity per order must be greater than zero.");
        }

        DeliveryMethodId = deliveryMethodId;
        IngredientId = ingredientId;
        QuantityPerOrder = quantityPerOrder;
        CalculationMode = calculationMode;
    }

    public Guid DeliveryMethodId { get; private set; }

    public DeliveryMethod DeliveryMethod { get; private set; } = null!;

    public Guid IngredientId { get; private set; }

    public Ingredient Ingredient { get; private set; } = null!;

    public decimal QuantityPerOrder { get; private set; }

    public PackagingCalculationMode CalculationMode { get; private set; } = PackagingCalculationMode.PerOrder;

    public decimal ResolveQuantity(int totalOrderItemQuantity) =>
        CalculationMode == PackagingCalculationMode.PerItem
            ? QuantityPerOrder * Math.Max(1, totalOrderItemQuantity)
            : QuantityPerOrder;

    public void UpdateQuantity(decimal quantityPerOrder, PackagingCalculationMode? calculationMode = null)
    {
        if (quantityPerOrder <= 0)
        {
            throw new DomainException("Packaging quantity per order must be greater than zero.");
        }

        QuantityPerOrder = quantityPerOrder;
        if (calculationMode.HasValue)
        {
            CalculationMode = calculationMode.Value;
        }
    }
}
