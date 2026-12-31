using System.Text.Json;
using System.Text.Json.Serialization;
using Sugarista.Domain.Entities;

namespace Sugarista.Application.Locations;

/// <summary>
/// Rich, admin-managed delivery restriction &amp; pricing rules stored as JSON on <see cref="DeliveryMethod.RulesJson"/>.
/// Supports dual/hybrid restrictions: radius (km), 22 Tehran municipal zones with per-zone fee/min-order overrides,
/// custom neighborhood/polygon areas, and category + per-item eligibility rules.
/// </summary>
public sealed class DeliveryMethodRules
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>"None" | "Radius" | "TehranZones" | "Hybrid"</summary>
    public string RestrictionMode { get; set; } = "Radius";

    /// <summary>Used when RestrictionMode == "Hybrid": "Either" (radius OR zones/areas) or "Both" (radius AND zones/areas).</summary>
    public string MatchStrategy { get; set; } = "Either";

    /// <summary>Maximum allowed distance in km (null = fall back to SiteSettings.DefaultDeliveryRadiusKm when Radius/Hybrid is active).</summary>
    public decimal? MaxRadiusKm { get; set; } = 4.0m;

    /// <summary>Optional minimum distance in km (e.g. for long-range courier methods starting beyond 4 km).</summary>
    public decimal MinRadiusKm { get; set; }

    /// <summary>Minimum cart subtotal (Toman) required to use this method.</summary>
    public decimal MinOrderAmount { get; set; }

    /// <summary>Cart subtotal (Toman) above which delivery becomes free (null = disabled).</summary>
    public decimal? FreeDeliveryThreshold { get; set; }

    /// <summary>Optional extra Toman per km beyond <see cref="BaseIncludedKm"/>.</summary>
    public decimal PerKmExtraFee { get; set; }

    /// <summary>Kilometers covered by the base delivery fee before <see cref="PerKmExtraFee"/> applies.</summary>
    public decimal BaseIncludedKm { get; set; }

    public int? EstimatedMinutesMin { get; set; } = 25;

    public int? EstimatedMinutesMax { get; set; } = 50;

    /// <summary>"motorcycle" | "car" (overrides global vehicle type when set).</summary>
    public string? VehicleType { get; set; }

    /// <summary>Tehran municipal districts (1..22) allowed by this method when TehranZones or Hybrid is active.</summary>
    public List<int> AllowedTehranZones { get; set; } = [];

    /// <summary>Optional per-zone fee, minimum order, and ETA overrides for specific Tehran zones.</summary>
    public List<TehranZoneRuleOverride> ZoneOverrides { get; set; } = [];

    /// <summary>Optional custom neighborhood keyword or drawn map polygon areas with custom fee/min order.</summary>
    public List<CustomDeliveryAreaRule> CustomAreas { get; set; } = [];

    /// <summary>"AllowAllExcept" (default — block listed categories) or "AllowOnly" (only allow listed categories, e.g. Cakes &amp; Desserts).</summary>
    public string CategoryRuleMode { get; set; } = "AllowAllExcept";

    /// <summary>Category IDs referenced by <see cref="CategoryRuleMode"/>.</summary>
    public List<Guid> CategoryIds { get; set; } = [];

    /// <summary>Per-product allow exceptions (overrides a blocked category).</summary>
    public List<Guid> AllowedMenuItemIds { get; set; } = [];

    /// <summary>Per-product block exceptions (overrides an allowed category).</summary>
    public List<Guid> BlockedMenuItemIds { get; set; } = [];

    /// <summary>Optional custom Persian message shown to the customer when this method does not cover their address/cart.</summary>
    public string? CustomerRestrictionMessage { get; set; }

    public static DeliveryMethodRules Parse(string? json, DeliveryFulfillmentType fulfillmentType = DeliveryFulfillmentType.Courier)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return CreateDefault(fulfillmentType);
        }

        try
        {
            var parsed = JsonSerializer.Deserialize<DeliveryMethodRules>(json, JsonOptions);
            return parsed?.Normalize(fulfillmentType) ?? CreateDefault(fulfillmentType);
        }
        catch
        {
            return CreateDefault(fulfillmentType);
        }
    }

    public static DeliveryMethodRules CreateDefault(DeliveryFulfillmentType fulfillmentType)
    {
        if (fulfillmentType is DeliveryFulfillmentType.Pickup or DeliveryFulfillmentType.DineIn)
        {
            return new DeliveryMethodRules
            {
                RestrictionMode = "None",
                MaxRadiusKm = null,
                EstimatedMinutesMin = 10,
                EstimatedMinutesMax = 20,
            };
        }

        return new DeliveryMethodRules
        {
            RestrictionMode = "Radius",
            MatchStrategy = "Either",
            MaxRadiusKm = 4.0m,
            EstimatedMinutesMin = 25,
            EstimatedMinutesMax = 50,
            CategoryRuleMode = "AllowAllExcept",
        };
    }

    public DeliveryMethodRules Normalize(DeliveryFulfillmentType fulfillmentType = DeliveryFulfillmentType.Courier)
    {
        RestrictionMode = RestrictionMode?.Trim() switch
        {
            "None" or "Radius" or "TehranZones" or "Hybrid" => RestrictionMode.Trim(),
            _ => fulfillmentType is DeliveryFulfillmentType.Pickup or DeliveryFulfillmentType.DineIn ? "None" : "Radius",
        };

        MatchStrategy = string.Equals(MatchStrategy?.Trim(), "Both", StringComparison.OrdinalIgnoreCase)
            ? "Both"
            : "Either";

        CategoryRuleMode = string.Equals(CategoryRuleMode?.Trim(), "AllowOnly", StringComparison.OrdinalIgnoreCase)
            ? "AllowOnly"
            : "AllowAllExcept";

        if (MaxRadiusKm.HasValue && MaxRadiusKm.Value < 0) MaxRadiusKm = 0;
        if (MinRadiusKm < 0) MinRadiusKm = 0;
        if (MinOrderAmount < 0) MinOrderAmount = 0;
        if (FreeDeliveryThreshold.HasValue && FreeDeliveryThreshold.Value <= 0) FreeDeliveryThreshold = null;
        if (PerKmExtraFee < 0) PerKmExtraFee = 0;
        if (BaseIncludedKm < 0) BaseIncludedKm = 0;

        AllowedTehranZones = (AllowedTehranZones ?? [])
            .Where(z => z >= 1 && z <= 22)
            .Distinct()
            .OrderBy(z => z)
            .ToList();

        ZoneOverrides = (ZoneOverrides ?? [])
            .Where(z => z is not null && z.Zone >= 1 && z.Zone <= 22)
            .GroupBy(z => z.Zone)
            .Select(g => g.First())
            .OrderBy(z => z.Zone)
            .ToList();

        CustomAreas = (CustomAreas ?? [])
            .Where(a => a is not null && !string.IsNullOrWhiteSpace(a.Name))
            .Select(a =>
            {
                a.Id = string.IsNullOrWhiteSpace(a.Id) ? Guid.NewGuid().ToString("N")[..10] : a.Id.Trim();
                a.Name = a.Name.Trim();
                a.Type = string.Equals(a.Type?.Trim(), "polygon", StringComparison.OrdinalIgnoreCase)
                    ? "polygon"
                    : "neighborhood";
                a.Keywords = (a.Keywords ?? [])
                    .Where(k => !string.IsNullOrWhiteSpace(k))
                    .Select(k => k.Trim())
                    .Distinct()
                    .ToList();
                a.Points = (a.Points ?? [])
                    .Where(p => p is not null && p.Lat >= -90 && p.Lat <= 90 && p.Lng >= -180 && p.Lng <= 180)
                    .ToList();
                return a;
            })
            .ToList();

        CategoryIds = (CategoryIds ?? []).Where(id => id != Guid.Empty).Distinct().ToList();
        AllowedMenuItemIds = (AllowedMenuItemIds ?? []).Where(id => id != Guid.Empty).Distinct().ToList();
        BlockedMenuItemIds = (BlockedMenuItemIds ?? []).Where(id => id != Guid.Empty).Distinct().ToList();
        CustomerRestrictionMessage = string.IsNullOrWhiteSpace(CustomerRestrictionMessage)
            ? null
            : CustomerRestrictionMessage.Trim();

        VehicleType = VehicleType?.Trim().ToLowerInvariant() switch
        {
            "car" => "car",
            "motorcycle" => "motorcycle",
            _ => null,
        };

        return this;
    }

    public string Serialize() => JsonSerializer.Serialize(this, JsonOptions);
}

public sealed class TehranZoneRuleOverride
{
    public int Zone { get; set; }

    public bool Enabled { get; set; } = true;

    /// <summary>Custom delivery fee for this Tehran zone (null = use method's base delivery fee).</summary>
    public decimal? Fee { get; set; }

    /// <summary>Custom minimum order amount for this Tehran zone (null = use method's base minOrderAmount).</summary>
    public decimal? MinOrderAmount { get; set; }

    /// <summary>Optional estimated delivery minutes for this zone.</summary>
    public int? EstimatedMinutes { get; set; }
}

public sealed class CustomDeliveryAreaRule
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>"neighborhood" (matches Neshan neighbourhood / formatted address) or "polygon" (ray-casting coordinates).</summary>
    public string Type { get; set; } = "neighborhood";

    public bool Enabled { get; set; } = true;

    public List<string> Keywords { get; set; } = [];

    public List<GeoPoint> Points { get; set; } = [];

    public decimal? Fee { get; set; }

    public decimal? MinOrderAmount { get; set; }

    public int? EstimatedMinutes { get; set; }
}

/// <summary>Immutable address snapshot stored on an <see cref="Order"/> at checkout time.</summary>
public sealed record OrderAddressSnapshot(
    Guid? AddressId,
    string Title,
    string RecipientName,
    string RecipientPhone,
    string Province,
    string City,
    int? TehranZone,
    string? Neighborhood,
    string FormattedAddress,
    string? Plaque,
    string? Unit,
    string? PostalCode,
    string? Notes,
    double? Latitude,
    double? Longitude)
{
    public static OrderAddressSnapshot FromEntity(CustomerAddress address) => new(
        address.Id,
        address.Title,
        address.RecipientName,
        address.RecipientPhone,
        address.Province,
        address.City,
        address.TehranZone,
        address.Neighborhood,
        address.FormattedAddress,
        address.Plaque,
        address.Unit,
        address.PostalCode,
        address.Notes,
        address.Latitude,
        address.Longitude);

    public string ToJson() => JsonSerializer.Serialize(this, DeliveryMethodRules.JsonOptions);

    public static OrderAddressSnapshot? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            return JsonSerializer.Deserialize<OrderAddressSnapshot>(json, DeliveryMethodRules.JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    public string ToShortDisplayString()
    {
        var parts = new List<string> { FormattedAddress };
        if (!string.IsNullOrWhiteSpace(Plaque)) parts.Add($"پلاک {Plaque}");
        if (!string.IsNullOrWhiteSpace(Unit)) parts.Add($"واحد {Unit}");
        return string.Join("، ", parts);
    }
}
