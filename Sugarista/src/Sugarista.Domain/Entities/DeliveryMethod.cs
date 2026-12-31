using Sugarista.Domain.Common;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Domain.Entities;

public enum DeliveryFulfillmentType
{
    Courier = 0,
    Pickup = 1,
    DineIn = 2,
    Postal = 3,
}

public class DeliveryMethod : BaseAuditableEntity
{
    private readonly List<DeliveryMethodPackaging> _packagings = [];

    public DeliveryMethod()
    {
    }

    public DeliveryMethod(
        string persianName,
        string englishName,
        decimal deliveryFee,
        string? description,
        int displayOrder,
        bool isActive,
        DeliveryFulfillmentType fulfillmentType = DeliveryFulfillmentType.Courier,
        bool isAvailableOnline = true,
        bool requiresAddress = true,
        bool requiresCustomerLogin = true,
        string? rulesJson = null)
    {
        ApplyBasicFields(
            persianName,
            englishName,
            deliveryFee,
            description,
            displayOrder,
            isActive,
            fulfillmentType,
            isAvailableOnline,
            requiresAddress,
            requiresCustomerLogin,
            rulesJson);
    }

    public string PersianName { get; private set; } = string.Empty;

    public string EnglishName { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    /// <summary>Base delivery/service fee (Toman) charged on top of the order total for this method.</summary>
    public decimal DeliveryFee { get; private set; }

    public int DisplayOrder { get; private set; }

    public bool IsActive { get; private set; } = true;

    public DeliveryFulfillmentType FulfillmentType { get; private set; } = DeliveryFulfillmentType.Courier;

    /// <summary>When true, customers can choose this delivery method on the public /checkout page.</summary>
    public bool IsAvailableOnline { get; private set; } = true;

    /// <summary>When true, selecting this method requires a shipping address &amp; map coordinates.</summary>
    public bool RequiresAddress { get; private set; } = true;

    /// <summary>When true, the customer must sign in via OTP before placing an order with this method.</summary>
    public bool RequiresCustomerLogin { get; private set; } = true;

    /// <summary>Serialized DeliveryMethodRules JSON (radius, 22 Tehran zones, custom areas, category/item rules, min order, free threshold).</summary>
    public string? RulesJson { get; private set; }

    public IReadOnlyCollection<DeliveryMethodPackaging> Packagings => _packagings.AsReadOnly();

    public void Update(
        string persianName,
        string englishName,
        decimal deliveryFee,
        string? description,
        int displayOrder,
        bool isActive,
        DeliveryFulfillmentType fulfillmentType = DeliveryFulfillmentType.Courier,
        bool isAvailableOnline = true,
        bool requiresAddress = true,
        bool requiresCustomerLogin = true,
        string? rulesJson = null)
    {
        ApplyBasicFields(
            persianName,
            englishName,
            deliveryFee,
            description,
            displayOrder,
            isActive,
            fulfillmentType,
            isAvailableOnline,
            requiresAddress,
            requiresCustomerLogin,
            rulesJson);
    }

    private void ApplyBasicFields(
        string persianName,
        string englishName,
        decimal deliveryFee,
        string? description,
        int displayOrder,
        bool isActive,
        DeliveryFulfillmentType fulfillmentType,
        bool isAvailableOnline,
        bool requiresAddress,
        bool requiresCustomerLogin,
        string? rulesJson)
    {
        if (string.IsNullOrWhiteSpace(persianName))
        {
            throw new DomainException("Delivery method persian name is required.");
        }

        if (string.IsNullOrWhiteSpace(englishName))
        {
            throw new DomainException("Delivery method english name is required.");
        }

        if (deliveryFee < 0)
        {
            throw new DomainException("Delivery fee cannot be negative.");
        }

        PersianName = persianName.Trim();
        EnglishName = englishName.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        DeliveryFee = deliveryFee;
        DisplayOrder = displayOrder;
        IsActive = isActive;
        FulfillmentType = fulfillmentType;
        IsAvailableOnline = isAvailableOnline;
        RequiresAddress = fulfillmentType is DeliveryFulfillmentType.Pickup or DeliveryFulfillmentType.DineIn
            ? false
            : requiresAddress;
        RequiresCustomerLogin = requiresCustomerLogin;
        RulesJson = string.IsNullOrWhiteSpace(rulesJson) ? null : rulesJson.Trim();
    }
}
