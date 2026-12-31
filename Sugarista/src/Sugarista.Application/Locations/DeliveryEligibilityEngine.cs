using System.Globalization;
using Sugarista.Domain.Entities;

namespace Sugarista.Application.Locations;

public sealed record DeliveryCartItemInput(
    Guid MenuItemId,
    Guid CategoryId,
    string PersianName,
    string CategoryName,
    int Quantity,
    decimal LineTotal);

public sealed record DeliveryDestinationInput(
    double? Latitude,
    double? Longitude,
    int? TehranZone,
    string? Neighborhood,
    string? FormattedAddress);

public sealed record DistanceMeasurement(
    decimal DistanceKm,
    int? DurationMinutes,
    string Source); // "NeshanMotorcycle" | "NeshanCar" | "Haversine" | "HaversineFallback"

public sealed record RestrictedCartItemDto(
    Guid MenuItemId,
    string PersianName,
    string CategoryName,
    string Reason);

public sealed record EvaluatedDeliveryMethodDto(
    Guid DeliveryMethodId,
    string PersianName,
    string EnglishName,
    string? Description,
    string FulfillmentType,
    bool RequiresAddress,
    bool RequiresCustomerLogin,
    bool IsEligible,
    decimal BaseFee,
    decimal ComputedFee,
    bool IsFreeDelivery,
    decimal? FreeDeliveryThreshold,
    decimal? FreeDeliveryRemaining,
    decimal RequiredMinOrderAmount,
    decimal? DistanceKm,
    int? EstimatedMinutesMin,
    int? EstimatedMinutesMax,
    string? DistanceSource,
    string? MatchedZoneLabel,
    string RestrictionMode,
    decimal? MaxRadiusKm,
    IReadOnlyList<int> AllowedTehranZones,
    string? IneligibleReasonCode,
    string? IneligibleMessage,
    IReadOnlyList<RestrictedCartItemDto> RestrictedItems,
    int DeliverableItemsCount,
    bool CanRemoveRestrictedItemsToUnlock);

/// <summary>
/// Authoritative, deterministic delivery eligibility &amp; dynamic pricing engine.
/// Used identically for live /checkout previews AND server-side checkout validation.
/// </summary>
public static class DeliveryEligibilityEngine
{
    public static EvaluatedDeliveryMethodDto Evaluate(
        DeliveryMethod method,
        IReadOnlyList<DeliveryCartItemInput> cartItems,
        decimal cartSubtotal,
        DeliveryDestinationInput? destination,
        DistanceMeasurement? distance,
        bool hasCafeCoordinates,
        decimal globalDefaultRadiusKm,
        bool isCustomerAuthenticated)
    {
        var rules = DeliveryMethodRules.Parse(method.RulesJson, method.FulfillmentType);
        var effectiveMaxRadius = rules.MaxRadiusKm ?? globalDefaultRadiusKm;

        // 1. Evaluate per-item / per-category eligibility FIRST (always visible to customer!)
        var restrictedItems = new List<RestrictedCartItemDto>();
        var deliverableCount = 0;

        var categorySet = rules.CategoryIds.ToHashSet();
        var allowedItems = rules.AllowedMenuItemIds.ToHashSet();
        var blockedItems = rules.BlockedMenuItemIds.ToHashSet();

        foreach (var item in cartItems)
        {
            var (allowed, reason) = CheckItemAllowed(item, rules.CategoryRuleMode, categorySet, allowedItems, blockedItems, method.PersianName);
            if (allowed)
            {
                deliverableCount++;
            }
            else
            {
                restrictedItems.Add(new RestrictedCartItemDto(
                    item.MenuItemId,
                    item.PersianName,
                    item.CategoryName,
                    reason));
            }
        }

        // Deduplicate restricted items by MenuItemId for clean UI display
        var uniqueRestricted = restrictedItems
            .GroupBy(i => i.MenuItemId)
            .Select(g => g.First())
            .ToList();

        // Start with base fee, min order, and ETA
        decimal computedFee = method.DeliveryFee;
        decimal requiredMinOrder = rules.MinOrderAmount;
        int? etaMin = rules.EstimatedMinutesMin;
        int? etaMax = rules.EstimatedMinutesMax;
        string? matchedZoneLabel = null;
        string? reasonCode = null;
        string? reasonMessage = null;

        // 2. Pickup / DineIn methods do not need address or distance
        if (!method.RequiresAddress)
        {
            matchedZoneLabel = method.FulfillmentType == DeliveryFulfillmentType.Pickup
                ? "تحویل حضوری در کافه"
                : "سرو در سالن کافه";

            if (method.RequiresCustomerLogin && !isCustomerAuthenticated)
            {
                reasonCode = "LOGIN_REQUIRED";
                reasonMessage = "برای انتخاب این روش تحویل ابتدا با شماره موبایل خود وارد شوید.";
            }
            else if (uniqueRestricted.Count > 0)
            {
                reasonCode = "ITEMS_NOT_ALLOWED";
                reasonMessage = BuildItemsRestrictedMessage(uniqueRestricted, method.PersianName, rules.CustomerRestrictionMessage);
            }
            else if (requiredMinOrder > 0 && cartSubtotal < requiredMinOrder)
            {
                reasonCode = "BELOW_MIN_ORDER";
                reasonMessage = $"حداقل مبلغ سفارش برای «{method.PersianName}» برابر {FormatToman(requiredMinOrder)} تومان است.";
            }

            var (finalFee, isFree, freeRem) = ApplyFreeThreshold(computedFee, cartSubtotal, rules.FreeDeliveryThreshold);
            return BuildResult(
                method, rules, effectiveMaxRadius,
                isEligible: reasonCode is null,
                computedFee: finalFee,
                isFreeDelivery: isFree,
                freeRemaining: freeRem,
                requiredMinOrder: requiredMinOrder,
                distance: distance,
                etaMin: etaMin,
                etaMax: etaMax,
                matchedZoneLabel: matchedZoneLabel,
                reasonCode: reasonCode,
                reasonMessage: reasonMessage,
                restrictedItems: uniqueRestricted,
                deliverableCount: deliverableCount);
        }

        // 3. Courier / Postal methods
        if (method.RequiresCustomerLogin && !isCustomerAuthenticated)
        {
            reasonCode = "LOGIN_REQUIRED";
            reasonMessage = "برای ارسال با پیک و ثبت آدرس، لطفاً ابتدا با شماره موبایل خود وارد شوید.";
        }
        else if (destination is null || !destination.Latitude.HasValue || !destination.Longitude.HasValue)
        {
            reasonCode = "ADDRESS_REQUIRED";
            reasonMessage = "برای بررسی پوشش ارسال و محاسبه هزینه پیک، آدرس خود را روی نقشه انتخاب کنید.";
        }
        else if (!hasCafeCoordinates && rules.RestrictionMode is "Radius" or "Hybrid")
        {
            reasonCode = "CAFE_LOCATION_NOT_SET";
            reasonMessage = "موقعیت مکانی کافه در تنظیمات فروشگاه ثبت نشده است؛ لطفاً با کافه تماس بگیرید یا تحویل حضوری را انتخاب کنید.";
        }
        else
        {
            // Check Radius match
            var distanceKm = distance?.DistanceKm;
            var radiusEnabled = rules.RestrictionMode is "Radius" or "Hybrid";
            var radiusMatched = false;
            if (radiusEnabled && distanceKm.HasValue)
            {
                radiusMatched = distanceKm.Value <= effectiveMaxRadius && distanceKm.Value >= rules.MinRadiusKm;
            }

            // Check Tehran Zone (1..22) and Custom Areas (Polygon / Neighborhood) match
            var zonesEnabled = rules.RestrictionMode is "TehranZones" or "Hybrid";
            CustomDeliveryAreaRule? matchedCustomArea = null;
            TehranZoneRuleOverride? matchedZoneOverride = null;
            int? matchedTehranZone = null;

            if (zonesEnabled)
            {
                // 3a. Custom polygon or neighborhood area match (highest priority for pricing/label!)
                matchedCustomArea = FindMatchingCustomArea(rules.CustomAreas, destination);

                // 3b. Tehran 22 municipal district match
                if (destination.TehranZone.HasValue)
                {
                    var zoneNum = destination.TehranZone.Value;
                    var zoneOverride = rules.ZoneOverrides.FirstOrDefault(z => z.Zone == zoneNum);
                    var explicitlyDisabled = zoneOverride is not null && !zoneOverride.Enabled;
                    var inAllowedList = rules.AllowedTehranZones.Count > 0 && rules.AllowedTehranZones.Contains(zoneNum);
                    var enabledOverride = zoneOverride is not null && zoneOverride.Enabled;

                    if (!explicitlyDisabled && (inAllowedList || enabledOverride))
                    {
                        matchedTehranZone = zoneNum;
                        matchedZoneOverride = zoneOverride;
                    }
                }
            }

            var zoneOrAreaMatched = matchedCustomArea is not null || matchedTehranZone.HasValue;

            // Combine based on RestrictionMode + MatchStrategy
            var locationCovered = rules.RestrictionMode switch
            {
                "None" => true,
                "Radius" => radiusMatched,
                "TehranZones" => zoneOrAreaMatched,
                "Hybrid" => rules.MatchStrategy == "Both"
                    ? radiusMatched && zoneOrAreaMatched
                    : radiusMatched || zoneOrAreaMatched,
                _ => radiusMatched,
            };

            // Determine Pricing & Zone Label
            if (matchedCustomArea is not null)
            {
                if (matchedCustomArea.Fee.HasValue) computedFee = matchedCustomArea.Fee.Value;
                if (matchedCustomArea.MinOrderAmount.HasValue) requiredMinOrder = matchedCustomArea.MinOrderAmount.Value;
                if (matchedCustomArea.EstimatedMinutes.HasValue)
                {
                    etaMin = Math.Max(10, matchedCustomArea.EstimatedMinutes.Value - 10);
                    etaMax = matchedCustomArea.EstimatedMinutes.Value + 10;
                }
                matchedZoneLabel = matchedCustomArea.Name;
            }
            else if (matchedTehranZone.HasValue)
            {
                if (matchedZoneOverride?.Fee is not null) computedFee = matchedZoneOverride.Fee.Value;
                if (matchedZoneOverride?.MinOrderAmount is not null) requiredMinOrder = matchedZoneOverride.MinOrderAmount.Value;
                if (matchedZoneOverride?.EstimatedMinutes is not null)
                {
                    etaMin = Math.Max(10, matchedZoneOverride.EstimatedMinutes.Value - 10);
                    etaMax = matchedZoneOverride.EstimatedMinutes.Value + 10;
                }
                matchedZoneLabel = string.IsNullOrWhiteSpace(destination.Neighborhood)
                    ? $"منطقه {ToPersianDigits(matchedTehranZone.Value)} تهران"
                    : $"منطقه {ToPersianDigits(matchedTehranZone.Value)} تهران · {destination.Neighborhood}";
            }
            else if (distanceKm.HasValue)
            {
                matchedZoneLabel = $"فاصله {ToPersianDigits(distanceKm.Value.ToString("0.0", CultureInfo.InvariantCulture))} کیلومتر از کافه";
            }

            // Apply optional per-km extra fee when no fixed custom/zone override replaced it
            if (matchedCustomArea?.Fee is null &&
                matchedZoneOverride?.Fee is null &&
                rules.PerKmExtraFee > 0 &&
                distanceKm.HasValue &&
                distanceKm.Value > rules.BaseIncludedKm)
            {
                var extraKm = Math.Ceiling(distanceKm.Value - rules.BaseIncludedKm);
                computedFee += extraKm * rules.PerKmExtraFee;
            }

            // If Neshan gave real road duration, enrich ETA
            if (distance?.DurationMinutes is > 0)
            {
                etaMin = Math.Max(15, distance.DurationMinutes.Value + 10);
                etaMax = distance.DurationMinutes.Value + 25;
            }

            // Determine exact failure reason (priority: location -> items -> min order)
            if (!locationCovered)
            {
                if (rules.RestrictionMode == "Radius" || (rules.RestrictionMode == "Hybrid" && !radiusMatched && !zoneOrAreaMatched))
                {
                    reasonCode = rules.RestrictionMode == "TehranZones" ? "ZONE_NOT_COVERED" : "OUT_OF_RADIUS";
                    if (!string.IsNullOrWhiteSpace(rules.CustomerRestrictionMessage))
                    {
                        reasonMessage = rules.CustomerRestrictionMessage;
                    }
                    else if (distanceKm.HasValue && distanceKm.Value > effectiveMaxRadius)
                    {
                        reasonMessage =
                            $"فاصله آدرس شما ({ToPersianDigits(distanceKm.Value.ToString("0.0", CultureInfo.InvariantCulture))} کیلومتر) خارج از محدوده {ToPersianDigits(effectiveMaxRadius.ToString("0.#", CultureInfo.InvariantCulture))} کیلومتری «{method.PersianName}» است.";
                    }
                    else if (distanceKm.HasValue && distanceKm.Value < rules.MinRadiusKm)
                    {
                        reasonMessage =
                            $"این روش ارسال برای مسیرهای بیش از {ToPersianDigits(rules.MinRadiusKm.ToString("0.#", CultureInfo.InvariantCulture))} کیلومتر فعال است.";
                    }
                    else
                    {
                        reasonMessage = BuildZoneNotCoveredMessage(destination, rules, method.PersianName);
                    }
                }
                else
                {
                    reasonCode = "ZONE_NOT_COVERED";
                    reasonMessage = !string.IsNullOrWhiteSpace(rules.CustomerRestrictionMessage)
                        ? rules.CustomerRestrictionMessage
                        : BuildZoneNotCoveredMessage(destination, rules, method.PersianName);
                }
            }
            else if (uniqueRestricted.Count > 0)
            {
                reasonCode = "ITEMS_NOT_ALLOWED";
                reasonMessage = BuildItemsRestrictedMessage(uniqueRestricted, method.PersianName, rules.CustomerRestrictionMessage);
            }
            else if (requiredMinOrder > 0 && cartSubtotal < requiredMinOrder)
            {
                reasonCode = "BELOW_MIN_ORDER";
                var remaining = requiredMinOrder - cartSubtotal;
                reasonMessage =
                    $"حداقل مبلغ سفارش برای «{method.PersianName}» در محدوده شما {FormatToman(requiredMinOrder)} تومان است ({FormatToman(remaining)} تومان دیگر اضافه کنید).";
            }
        }

        var (finalCourierFee, isCourierFree, courierFreeRemaining) =
            ApplyFreeThreshold(computedFee, cartSubtotal, rules.FreeDeliveryThreshold);

        return BuildResult(
            method, rules, effectiveMaxRadius,
            isEligible: reasonCode is null,
            computedFee: finalCourierFee,
            isFreeDelivery: isCourierFree,
            freeRemaining: courierFreeRemaining,
            requiredMinOrder: requiredMinOrder,
            distance: distance,
            etaMin: etaMin,
            etaMax: etaMax,
            matchedZoneLabel: matchedZoneLabel,
            reasonCode: reasonCode,
            reasonMessage: reasonMessage,
            restrictedItems: uniqueRestricted,
            deliverableCount: deliverableCount);
    }

    private static (bool Allowed, string Reason) CheckItemAllowed(
        DeliveryCartItemInput item,
        string categoryRuleMode,
        HashSet<Guid> categoryIds,
        HashSet<Guid> allowedItemIds,
        HashSet<Guid> blockedItemIds,
        string methodName)
    {
        if (blockedItemIds.Contains(item.MenuItemId))
        {
            return (false, $"محصول «{item.PersianName}» در روش «{methodName}» قابل ارسال نیست.");
        }

        if (allowedItemIds.Contains(item.MenuItemId))
        {
            return (true, string.Empty);
        }

        if (categoryRuleMode == "AllowOnly")
        {
            if (categoryIds.Count == 0 || categoryIds.Contains(item.CategoryId))
            {
                return (true, string.Empty);
            }

            return (false, $"دسته «{item.CategoryName}» مشمول ارسال با «{methodName}» نیست.");
        }

        // AllowAllExcept
        if (categoryIds.Contains(item.CategoryId))
        {
            return (false, $"دسته «{item.CategoryName}» از طریق «{methodName}» ارسال نمی‌شود.");
        }

        return (true, string.Empty);
    }

    private static CustomDeliveryAreaRule? FindMatchingCustomArea(
        IReadOnlyList<CustomDeliveryAreaRule> customAreas,
        DeliveryDestinationInput destination)
    {
        if (customAreas.Count == 0)
        {
            return null;
        }

        var normNeighborhood = GeoMath.NormalizePersianText(destination.Neighborhood);
        var normAddress = GeoMath.NormalizePersianText(destination.FormattedAddress);

        foreach (var area in customAreas)
        {
            if (!area.Enabled) continue;

            if (area.Type == "polygon" &&
                destination.Latitude.HasValue &&
                destination.Longitude.HasValue &&
                GeoMath.IsPointInPolygon(destination.Latitude.Value, destination.Longitude.Value, area.Points))
            {
                return area;
            }

            if (area.Type == "neighborhood" && area.Keywords.Count > 0)
            {
                foreach (var kw in area.Keywords)
                {
                    var normKw = GeoMath.NormalizePersianText(kw);
                    if (string.IsNullOrEmpty(normKw)) continue;
                    if ((!string.IsNullOrEmpty(normNeighborhood) && normNeighborhood.Contains(normKw, StringComparison.Ordinal)) ||
                        (!string.IsNullOrEmpty(normAddress) && normAddress.Contains(normKw, StringComparison.Ordinal)))
                    {
                        return area;
                    }
                }
            }
        }

        return null;
    }

    private static (decimal FinalFee, bool IsFree, decimal? RemainingForFree) ApplyFreeThreshold(
        decimal fee,
        decimal subtotal,
        decimal? threshold)
    {
        if (!threshold.HasValue || threshold.Value <= 0 || fee <= 0)
        {
            return (fee, fee <= 0, null);
        }

        if (subtotal >= threshold.Value)
        {
            return (0m, true, 0m);
        }

        return (fee, false, Math.Max(0m, threshold.Value - subtotal));
    }

    private static string BuildItemsRestrictedMessage(
        IReadOnlyList<RestrictedCartItemDto> restricted,
        string methodName,
        string? customMessage)
    {
        if (!string.IsNullOrWhiteSpace(customMessage))
        {
            return customMessage;
        }

        var names = string.Join("، ", restricted.Take(3).Select(i => $"«{i.PersianName}»"));
        var extra = restricted.Count > 3 ? $" و {ToPersianDigits(restricted.Count - 3)} مورد دیگر" : string.Empty;
        return $"{names}{extra} در روش «{methodName}» قابل ارسال نیستند. می‌توانید این اقلام را حذف کنید یا تحویل حضوری را انتخاب نمایید.";
    }

    private static string BuildZoneNotCoveredMessage(
        DeliveryDestinationInput destination,
        DeliveryMethodRules rules,
        string methodName)
    {
        if (destination.TehranZone.HasValue)
        {
            return $"منطقه {ToPersianDigits(destination.TehranZone.Value)} تهران در محدوده پوشش «{methodName}» قرار ندارد.";
        }

        if (rules.AllowedTehranZones.Count > 0)
        {
            return $"محدوده آدرس انتخاب‌شده در مناطق تحت پوشش «{methodName}» قرار ندارد. لطفاً پین نقشه را دقیق‌تر انتخاب کنید یا منطقه تهران را مشخص نمایید.";
        }

        return $"آدرس انتخاب‌شده خارج از محدوده تحت پوشش «{methodName}» است.";
    }

    private static EvaluatedDeliveryMethodDto BuildResult(
        DeliveryMethod method,
        DeliveryMethodRules rules,
        decimal effectiveMaxRadius,
        bool isEligible,
        decimal computedFee,
        bool isFreeDelivery,
        decimal? freeRemaining,
        decimal requiredMinOrder,
        DistanceMeasurement? distance,
        int? etaMin,
        int? etaMax,
        string? matchedZoneLabel,
        string? reasonCode,
        string? reasonMessage,
        IReadOnlyList<RestrictedCartItemDto> restrictedItems,
        int deliverableCount)
    {
        var canUnlockByRemoving = reasonCode == "ITEMS_NOT_ALLOWED" && deliverableCount > 0;
        return new EvaluatedDeliveryMethodDto(
            DeliveryMethodId: method.Id,
            PersianName: method.PersianName,
            EnglishName: method.EnglishName,
            Description: method.Description,
            FulfillmentType: method.FulfillmentType.ToString(),
            RequiresAddress: method.RequiresAddress,
            RequiresCustomerLogin: method.RequiresCustomerLogin,
            IsEligible: isEligible,
            BaseFee: method.DeliveryFee,
            ComputedFee: computedFee,
            IsFreeDelivery: isFreeDelivery,
            FreeDeliveryThreshold: rules.FreeDeliveryThreshold,
            FreeDeliveryRemaining: freeRemaining,
            RequiredMinOrderAmount: requiredMinOrder,
            DistanceKm: distance?.DistanceKm,
            EstimatedMinutesMin: etaMin,
            EstimatedMinutesMax: etaMax,
            DistanceSource: distance?.Source,
            MatchedZoneLabel: matchedZoneLabel,
            RestrictionMode: rules.RestrictionMode,
            MaxRadiusKm: rules.RestrictionMode is "Radius" or "Hybrid" ? effectiveMaxRadius : null,
            AllowedTehranZones: rules.AllowedTehranZones,
            IneligibleReasonCode: reasonCode,
            IneligibleMessage: reasonMessage,
            RestrictedItems: restrictedItems,
            DeliverableItemsCount: deliverableCount,
            CanRemoveRestrictedItemsToUnlock: canUnlockByRemoving);
    }

    private static string FormatToman(decimal value)
        => ToPersianDigits(Math.Round(value, 0, MidpointRounding.AwayFromZero).ToString("N0", CultureInfo.InvariantCulture));

    private static string ToPersianDigits(object input)
    {
        var s = input.ToString() ?? string.Empty;
        return s
            .Replace('0', '۰').Replace('1', '۱').Replace('2', '۲').Replace('3', '۳').Replace('4', '۴')
            .Replace('5', '۵').Replace('6', '۶').Replace('7', '۷').Replace('8', '۸').Replace('9', '۹');
    }
}
