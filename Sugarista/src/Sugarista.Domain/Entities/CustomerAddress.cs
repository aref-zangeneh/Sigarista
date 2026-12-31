using Sugarista.Domain.Common;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Domain.Entities;

public enum CustomerAddressKind
{
    Both = 0,
    Shipping = 1,
    Billing = 2,
}

/// <summary>
/// Saved shipping and/or billing address belonging to a unified customer profile,
/// enriched with Neshan coordinates, Tehran municipal district (1..22), and neighborhood.
/// </summary>
public class CustomerAddress : BaseAuditableEntity
{
    public CustomerAddress()
    {
    }

    public CustomerAddress(
        Guid customerId,
        string title,
        CustomerAddressKind addressKind,
        string recipientName,
        string recipientPhone,
        string formattedAddress,
        double? latitude = null,
        double? longitude = null,
        string? province = null,
        string? city = null,
        int? tehranZone = null,
        string? neighborhood = null,
        string? plaque = null,
        string? unit = null,
        string? postalCode = null,
        string? notes = null,
        bool? inTrafficZone = null,
        bool? inOddEvenZone = null,
        bool isDefaultShipping = false,
        bool isDefaultBilling = false)
    {
        if (customerId == Guid.Empty)
        {
            throw new DomainException("شناسه مشتری الزامی است.");
        }

        CustomerId = customerId;
        IsActive = true;
        Update(
            title,
            addressKind,
            recipientName,
            recipientPhone,
            formattedAddress,
            latitude,
            longitude,
            province,
            city,
            tehranZone,
            neighborhood,
            plaque,
            unit,
            postalCode,
            notes,
            inTrafficZone,
            inOddEvenZone);
        IsDefaultShipping = isDefaultShipping;
        IsDefaultBilling = isDefaultBilling;
    }

    public Guid CustomerId { get; private set; }

    public Customer Customer { get; private set; } = null!;

    /// <summary>Short label such as «منزل»، «محل کار»، «دفتر».</summary>
    public string Title { get; private set; } = string.Empty;

    public CustomerAddressKind AddressKind { get; private set; } = CustomerAddressKind.Both;

    public string RecipientName { get; private set; } = string.Empty;

    public string RecipientPhone { get; private set; } = string.Empty;

    public string Province { get; private set; } = "تهران";

    public string City { get; private set; } = "تهران";

    /// <summary>Tehran municipal district number (1..22), auto-detected from Neshan or chosen manually.</summary>
    public int? TehranZone { get; private set; }

    public string? Neighborhood { get; private set; }

    public string FormattedAddress { get; private set; } = string.Empty;

    public string? Plaque { get; private set; }

    public string? Unit { get; private set; }

    public string? PostalCode { get; private set; }

    public string? Notes { get; private set; }

    public double? Latitude { get; private set; }

    public double? Longitude { get; private set; }

    public bool? InTrafficZone { get; private set; }

    public bool? InOddEvenZone { get; private set; }

    public bool IsDefaultShipping { get; private set; }

    public bool IsDefaultBilling { get; private set; }

    public bool IsActive { get; private set; } = true;

    public void Update(
        string title,
        CustomerAddressKind addressKind,
        string recipientName,
        string recipientPhone,
        string formattedAddress,
        double? latitude,
        double? longitude,
        string? province,
        string? city,
        int? tehranZone,
        string? neighborhood,
        string? plaque,
        string? unit,
        string? postalCode,
        string? notes,
        bool? inTrafficZone,
        bool? inOddEvenZone)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new DomainException("عنوان آدرس الزامی است (مثلاً منزل یا محل کار).");
        }

        if (string.IsNullOrWhiteSpace(recipientName))
        {
            throw new DomainException("نام گیرنده الزامی است.");
        }

        if (string.IsNullOrWhiteSpace(recipientPhone))
        {
            throw new DomainException("شماره تماس گیرنده الزامی است.");
        }

        if (string.IsNullOrWhiteSpace(formattedAddress))
        {
            throw new DomainException("متن آدرس کامل الزامی است.");
        }

        if (tehranZone.HasValue && (tehranZone.Value < 1 || tehranZone.Value > 22))
        {
            throw new DomainException("شماره منطقه شهرداری تهران باید بین ۱ تا ۲۲ باشد.");
        }

        if (latitude.HasValue && (latitude.Value < -90 || latitude.Value > 90))
        {
            throw new DomainException("عرض جغرافیایی معتبر نیست.");
        }

        if (longitude.HasValue && (longitude.Value < -180 || longitude.Value > 180))
        {
            throw new DomainException("طول جغرافیایی معتبر نیست.");
        }

        Title = title.Trim();
        AddressKind = addressKind;
        RecipientName = recipientName.Trim();
        RecipientPhone = recipientPhone.Trim();
        FormattedAddress = formattedAddress.Trim();
        Latitude = latitude;
        Longitude = longitude;
        Province = string.IsNullOrWhiteSpace(province) ? "تهران" : province.Trim();
        City = string.IsNullOrWhiteSpace(city) ? "تهران" : city.Trim();
        TehranZone = tehranZone;
        Neighborhood = string.IsNullOrWhiteSpace(neighborhood) ? null : neighborhood.Trim();
        Plaque = string.IsNullOrWhiteSpace(plaque) ? null : plaque.Trim();
        Unit = string.IsNullOrWhiteSpace(unit) ? null : unit.Trim();
        PostalCode = string.IsNullOrWhiteSpace(postalCode) ? null : postalCode.Trim();
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        InTrafficZone = inTrafficZone;
        InOddEvenZone = inOddEvenZone;
    }

    public void SetDefaultShipping(bool isDefault) => IsDefaultShipping = isDefault;

    public void SetDefaultBilling(bool isDefault) => IsDefaultBilling = isDefault;

    public void Deactivate()
    {
        IsActive = false;
        IsDefaultShipping = false;
        IsDefaultBilling = false;
    }
}
