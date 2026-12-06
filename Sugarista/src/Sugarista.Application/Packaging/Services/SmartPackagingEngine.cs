using System.Text.Json;
using Sugarista.Domain.Entities;

namespace Sugarista.Application.Packaging.Services;

/// <summary>
/// Pure, deterministic Smart Packaging engine separating:
/// 1. Rule &amp; Product-Level Suggestion Evaluation (quantities &amp; reasons only)
/// 2. State Reconciliation (preserves manual admin overrides across recalculations)
/// 3. Independent Pricing Calculation (UnitCost vs. UnitCustomerPrice snapshots &amp; margin)
/// </summary>
public static class SmartPackagingEngine
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    /// <summary>
    /// Evaluates product-level assignments and priority-ordered rules to generate packaging suggestions.
    /// Does NOT compute prices.
    /// </summary>
    public static IReadOnlyList<PackagingSuggestionItem> EvaluateSuggestions(
        string serviceType,
        IReadOnlyCollection<OrderItemPackagingInput> orderItems,
        IReadOnlyCollection<ProductPackagingAssignmentInput> productAssignments,
        IReadOnlyCollection<PackagingRule> rules,
        IReadOnlyDictionary<Guid, PackagingCatalogItemInfo> catalogById,
        DateTimeOffset? utcNow = null)
    {
        var now = utcNow ?? DateTimeOffset.UtcNow;
        var isTakeAway = string.Equals(serviceType, "TakeAway", StringComparison.OrdinalIgnoreCase);
        var validItems = orderItems.Where(i => i.Quantity > 0).ToList();
        if (validItems.Count == 0)
        {
            return Array.Empty<PackagingSuggestionItem>();
        }

        // Key: (IngredientId, Scope) — guarantees no duplicate identical packaging lines in the same scope.
        var suggestions = new Dictionary<(Guid IngredientId, PackagingScope Scope), PackagingSuggestionItem>();

        // 1. Product-Level Packaging (scales proportionally by each product's quantity)
        var assignmentsByMenu = productAssignments
            .Where(a => a.IsActive && a.QuantityPerUnit > 0m)
            .GroupBy(a => a.MenuItemId)
            .ToDictionary(g => g.Key, g => g.ToList());

        foreach (var item in validItems)
        {
            if (!assignmentsByMenu.TryGetValue(item.MenuItemId, out var lines))
            {
                continue;
            }

            foreach (var assignment in lines)
            {
                if (assignment.ApplyOnTakeAwayOnly && !isTakeAway)
                {
                    continue;
                }

                // Size-specific packaging filter (e.g. Small 180ml vs Medium 220ml)
                if (!string.IsNullOrWhiteSpace(assignment.VariantSizeKey) &&
                    !string.Equals(item.SizeKey, assignment.VariantSizeKey, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                // Option-specific packaging filter (e.g. Option "180ml" vs Option "220ml")
                if (assignment.MenuItemOptionId.HasValue &&
                    (item.OptionIds is null || !item.OptionIds.Contains(assignment.MenuItemOptionId.Value)))
                {
                    continue;
                }

                if (!catalogById.TryGetValue(assignment.IngredientId, out var catalogItem) || !catalogItem.IsActive)
                {
                    continue;
                }

                var qty = Math.Round(assignment.QuantityPerUnit * item.Quantity, 4, MidpointRounding.AwayFromZero);
                if (qty <= 0m) continue;

                var key = (assignment.IngredientId, PackagingScope.Product);
                var variantSuffix = !string.IsNullOrWhiteSpace(assignment.VariantDisplayLabel)
                    ? $" [{assignment.VariantDisplayLabel}]"
                    : !string.IsNullOrWhiteSpace(item.SizeLabel) && !string.IsNullOrWhiteSpace(assignment.VariantSizeKey)
                        ? $" [{item.SizeLabel}]"
                        : string.Empty;
                var reasonPart = $"بسته‌بندی {item.ItemName}{variantSuffix} (×{item.Quantity})";

                if (suggestions.TryGetValue(key, out var existing))
                {
                    var combinedReason = string.IsNullOrWhiteSpace(existing.SourceReason)
                        ? reasonPart
                        : $"{existing.SourceReason} + {reasonPart}";
                    suggestions[key] = existing with
                    {
                        SuggestedQuantity = Math.Round(existing.SuggestedQuantity + qty, 4, MidpointRounding.AwayFromZero),
                        SourceReason = combinedReason.Length > 290 ? combinedReason[..290] : combinedReason
                    };
                }
                else
                {
                    suggestions[key] = new PackagingSuggestionItem(
                        IngredientId: assignment.IngredientId,
                        Scope: PackagingScope.Product,
                        SuggestedQuantity: qty,
                        SourceRuleId: null,
                        SourceReason: reasonPart,
                        RelatedMenuItemId: item.MenuItemId,
                        CustomerPriceOverride: assignment.CustomerPriceOverride,
                        IsChargeableOverride: assignment.IsChargeable);
                }
            }
        }

        // 2. Order-Level & Optional Rules (sorted by Priority ASC, executed once per rule ID)
        var totalItemsQty = validItems.Sum(i => i.Quantity);
        var qtyByMenuItem = validItems.GroupBy(i => i.MenuItemId).ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));
        var qtyByCategory = validItems.GroupBy(i => i.CategoryId).ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));
        var executedRuleIds = new HashSet<Guid>();

        foreach (var rule in rules.Where(r => r.IsEffectiveAt(now)).OrderBy(r => r.Priority).ThenBy(r => r.Name))
        {
            if (!executedRuleIds.Add(rule.Id))
            {
                continue;
            }

            var condition = ParseCondition(rule.ConditionsJson);
            var actions = ParseActions(rule.ActionsJson);
            if (actions.Count == 0)
            {
                continue;
            }

            if (!MatchesCondition(condition, serviceType, totalItemsQty, qtyByMenuItem, qtyByCategory, out var matchingUnits))
            {
                continue;
            }

            foreach (var action in actions)
            {
                if (action.IngredientId == Guid.Empty) continue;
                if (!catalogById.TryGetValue(action.IngredientId, out var catalogItem) || !catalogItem.IsActive)
                {
                    continue;
                }

                var resolvedQty = ComputeActionQuantity(action, matchingUnits, totalItemsQty);
                if (resolvedQty <= 0m) continue;

                var scope = action.IsOptional ? PackagingScope.Optional : action.Scope;
                var key = (action.IngredientId, scope);

                // Higher-priority rule wins (already sorted ascending) to prevent duplicate stacking
                if (!suggestions.ContainsKey(key))
                {
                    suggestions[key] = new PackagingSuggestionItem(
                        IngredientId: action.IngredientId,
                        Scope: scope,
                        SuggestedQuantity: resolvedQty,
                        SourceRuleId: rule.Id,
                        SourceReason: string.IsNullOrWhiteSpace(action.Reason) ? $"قانون: {rule.Name}" : action.Reason.Trim(),
                        RelatedMenuItemId: condition.MenuItemId,
                        CustomerPriceOverride: null,
                        IsChargeableOverride: null);
                }
            }
        }

        return suggestions.Values
            .OrderBy(s => s.Scope)
            .ThenBy(s => catalogById.TryGetValue(s.IngredientId, out var c) ? c.Name : string.Empty)
            .ToList();
    }

    /// <summary>
    /// Reconciles fresh system suggestions with existing order packaging state,
    /// preserving manual admin edits, removals, and optional additions unless resetManualOverrides == true.
    /// </summary>
    public static IReadOnlyList<ExistingOrderPackagingState> Reconcile(
        IReadOnlyList<PackagingSuggestionItem> freshSuggestions,
        IReadOnlyCollection<ExistingOrderPackagingState>? existingLines,
        bool resetManualOverrides = false)
    {
        var currentList = resetManualOverrides || existingLines is null
            ? new List<ExistingOrderPackagingState>()
            : existingLines.ToList();

        var existingByKey = currentList
            .GroupBy(x => (x.IngredientId, x.Scope))
            .ToDictionary(g => g.Key, g => g.Last());

        var result = new List<ExistingOrderPackagingState>();
        var matchedKeys = new HashSet<(Guid, PackagingScope)>();

        foreach (var sug in freshSuggestions)
        {
            var key = (sug.IngredientId, sug.Scope);
            matchedKeys.Add(key);

            if (existingByKey.TryGetValue(key, out var existing))
            {
                // Preserve admin's explicit removal/rejection
                if (existing.Status is OrderPackagingStatus.Removed or OrderPackagingStatus.Rejected)
                {
                    result.Add(existing with
                    {
                        SuggestedQuantity = sug.SuggestedQuantity,
                        SourceRuleId = sug.SourceRuleId ?? existing.SourceRuleId,
                        SourceReason = sug.SourceReason ?? existing.SourceReason
                    });
                    continue;
                }

                // Preserve admin's manual quantity/price override while refreshing SuggestedQuantity
                if (existing.IsManuallyModified || existing.Status == OrderPackagingStatus.Modified)
                {
                    result.Add(existing with
                    {
                        SuggestedQuantity = sug.SuggestedQuantity,
                        SourceRuleId = sug.SourceRuleId ?? existing.SourceRuleId,
                        SourceReason = sug.SourceReason ?? existing.SourceReason
                    });
                    continue;
                }

                // Unmodified system line: update smoothly to new suggested quantity
                result.Add(existing with
                {
                    SuggestedQuantity = sug.SuggestedQuantity,
                    Quantity = sug.SuggestedQuantity,
                    ManualUnitPriceOverride = existing.ManualUnitPriceOverride ?? sug.CustomerPriceOverride,
                    IsChargeableOverride = existing.IsChargeableOverride ?? sug.IsChargeableOverride,
                    SourceRuleId = sug.SourceRuleId,
                    SourceReason = sug.SourceReason,
                    RelatedMenuItemId = sug.RelatedMenuItemId
                });
            }
            else
            {
                // Brand-new system suggestion
                result.Add(new ExistingOrderPackagingState(
                    IngredientId: sug.IngredientId,
                    Scope: sug.Scope,
                    Status: OrderPackagingStatus.Suggested,
                    SuggestedQuantity: sug.SuggestedQuantity,
                    Quantity: sug.SuggestedQuantity,
                    ManualUnitPriceOverride: sug.CustomerPriceOverride,
                    IsChargeableOverride: sug.IsChargeableOverride,
                    IsSystemGenerated: true,
                    IsManuallyModified: false,
                    SourceRuleId: sug.SourceRuleId,
                    SourceReason: sug.SourceReason,
                    RelatedMenuItemId: sug.RelatedMenuItemId,
                    Note: null));
            }
        }

        // Preserve any manually added (Optional / non-system) lines that are not in freshSuggestions
        foreach (var existing in currentList)
        {
            var key = (existing.IngredientId, existing.Scope);
            if (matchedKeys.Contains(key)) continue;

            if (!existing.IsSystemGenerated || existing.Scope == PackagingScope.Optional)
            {
                if (existing.Status is not (OrderPackagingStatus.Removed or OrderPackagingStatus.Rejected) && existing.Quantity > 0m)
                {
                    result.Add(existing);
                }
            }
            // Expired unmodified system lines are naturally dropped when their triggering products are removed
        }

        return result;
    }

    /// <summary>
    /// Independent Pricing Engine: computes UnitCostSnapshot, UnitCustomerPriceSnapshot,
    /// TotalCost, TotalCustomerCharge, and PackagingMargin for every reconciled line.
    /// </summary>
    public static OrderPackagingCalculationResult CalculatePricing(
        IReadOnlyCollection<ExistingOrderPackagingState> lines,
        IReadOnlyDictionary<Guid, PackagingCatalogItemInfo> catalogById)
    {
        var pricedLines = new List<PricedOrderPackagingLine>(lines.Count);

        foreach (var line in lines)
        {
            catalogById.TryGetValue(line.IngredientId, out var catalog);
            var name = catalog?.Name ?? "بسته‌بندی";
            var code = catalog?.Code;
            var unit = catalog?.Unit ?? "pieces";
            var unitCost = Math.Round(Math.Max(0m, catalog?.UnitCost ?? 0m), 2, MidpointRounding.AwayFromZero);
            var defaultCustomerPrice = catalog?.CustomerPrice ?? unitCost;
            var unitCustomerPrice = Math.Round(
                Math.Max(0m, line.ManualUnitPriceOverride ?? defaultCustomerPrice),
                2,
                MidpointRounding.AwayFromZero);
            var isChargeable = line.IsChargeableOverride ?? (catalog?.IsChargeable ?? true);

            var isActive = line.Status is OrderPackagingStatus.Suggested or OrderPackagingStatus.Accepted or OrderPackagingStatus.Modified
                && line.Quantity > 0m;

            var totalCost = isActive
                ? Math.Round(line.Quantity * unitCost, 2, MidpointRounding.AwayFromZero)
                : 0m;
            var totalCharge = isActive && isChargeable
                ? Math.Round(line.Quantity * unitCustomerPrice, 2, MidpointRounding.AwayFromZero)
                : 0m;
            var margin = Math.Round(totalCharge - totalCost, 2, MidpointRounding.AwayFromZero);

            pricedLines.Add(new PricedOrderPackagingLine(
                IngredientId: line.IngredientId,
                PackagingName: name,
                PackagingCode: code,
                Unit: unit,
                Scope: line.Scope,
                Status: line.Status,
                SuggestedQuantity: line.SuggestedQuantity,
                Quantity: isActive ? line.Quantity : 0m,
                UnitCostSnapshot: unitCost,
                UnitCustomerPriceSnapshot: unitCustomerPrice,
                TotalCost: totalCost,
                TotalCustomerCharge: totalCharge,
                Margin: margin,
                IsChargeable: isChargeable,
                IsSystemGenerated: line.IsSystemGenerated,
                IsManuallyModified: line.IsManuallyModified,
                SourceRuleId: line.SourceRuleId,
                SourceReason: line.SourceReason,
                RelatedMenuItemId: line.RelatedMenuItemId,
                Note: line.Note));
        }

        var activeLines = pricedLines.Where(l =>
            l.Status is OrderPackagingStatus.Suggested or OrderPackagingStatus.Accepted or OrderPackagingStatus.Modified
            && l.Quantity > 0m).ToList();

        var totalCustomerCharge = Math.Round(activeLines.Sum(l => l.TotalCustomerCharge), 2, MidpointRounding.AwayFromZero);
        var totalCostSum = Math.Round(activeLines.Sum(l => l.TotalCost), 2, MidpointRounding.AwayFromZero);
        var totalMargin = Math.Round(totalCustomerCharge - totalCostSum, 2, MidpointRounding.AwayFromZero);
        var freeLinesCount = activeLines.Count(l => !l.IsChargeable || l.TotalCustomerCharge <= 0m);

        return new OrderPackagingCalculationResult(
            Lines: pricedLines,
            TotalCustomerCharge: totalCustomerCharge,
            TotalCost: totalCostSum,
            TotalMargin: totalMargin,
            ActiveLinesCount: activeLines.Count,
            FreeLinesCount: freeLinesCount);
    }

    private static bool MatchesCondition(
        PackagingRuleCondition condition,
        string serviceType,
        int totalItemsQty,
        IReadOnlyDictionary<Guid, int> qtyByMenuItem,
        IReadOnlyDictionary<Guid, int> qtyByCategory,
        out int matchingUnits)
    {
        matchingUnits = totalItemsQty;

        if (!string.IsNullOrWhiteSpace(condition.ServiceType) &&
            !string.Equals(condition.ServiceType, serviceType, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (condition.MinTotalItems.HasValue && totalItemsQty < condition.MinTotalItems.Value)
        {
            return false;
        }

        if (condition.MaxTotalItems.HasValue && totalItemsQty > condition.MaxTotalItems.Value)
        {
            return false;
        }

        if (condition.MenuItemId.HasValue)
        {
            var itemQty = qtyByMenuItem.GetValueOrDefault(condition.MenuItemId.Value, 0);
            var minRequired = Math.Max(1, condition.MinMenuItemQuantity ?? 1);
            if (itemQty < minRequired)
            {
                return false;
            }

            matchingUnits = itemQty;
        }

        if (condition.CategoryId.HasValue)
        {
            var catQty = qtyByCategory.GetValueOrDefault(condition.CategoryId.Value, 0);
            var minRequired = Math.Max(1, condition.MinCategoryQuantity ?? 1);
            if (catQty < minRequired)
            {
                return false;
            }

            matchingUnits = condition.MenuItemId.HasValue ? Math.Min(matchingUnits, catQty) : catQty;
        }

        if (condition.RequiredMenuItemIds is { Count: > 0 })
        {
            foreach (var reqId in condition.RequiredMenuItemIds)
            {
                if (qtyByMenuItem.GetValueOrDefault(reqId, 0) <= 0)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static decimal ComputeActionQuantity(PackagingRuleAction action, int matchingUnits, int totalOrderItems)
    {
        var baseVal = Math.Max(0m, action.QuantityValue);
        if (baseVal <= 0m) return 0m;

        return (action.QuantityMode ?? "Fixed").Trim() switch
        {
            "PerMatchingUnit" => Math.Round(baseVal * Math.Max(1, matchingUnits), 4, MidpointRounding.AwayFromZero),
            "PerOrderItem" => Math.Round(baseVal * Math.Max(1, totalOrderItems), 4, MidpointRounding.AwayFromZero),
            "PerNMatchingUnits" => Math.Round(
                baseVal * Math.Ceiling(Math.Max(1, matchingUnits) / (decimal)Math.Max(1, action.StepUnits)),
                4,
                MidpointRounding.AwayFromZero),
            _ => Math.Round(baseVal, 4, MidpointRounding.AwayFromZero)
        };
    }

    public static PackagingRuleCondition ParseCondition(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new PackagingRuleCondition();
        try
        {
            return JsonSerializer.Deserialize<PackagingRuleCondition>(json, JsonOptions) ?? new PackagingRuleCondition();
        }
        catch
        {
            return new PackagingRuleCondition();
        }
    }

    public static IReadOnlyList<PackagingRuleAction> ParseActions(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return Array.Empty<PackagingRuleAction>();
        var trimmed = json.Trim();
        try
        {
            if (trimmed.StartsWith('['))
            {
                return JsonSerializer.Deserialize<List<PackagingRuleAction>>(trimmed, JsonOptions) ?? [];
            }

            var single = JsonSerializer.Deserialize<PackagingRuleAction>(trimmed, JsonOptions);
            return single is not null ? [single] : [];
        }
        catch
        {
            return Array.Empty<PackagingRuleAction>();
        }
    }
}
