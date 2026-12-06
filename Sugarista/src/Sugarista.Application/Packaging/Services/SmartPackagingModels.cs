using Sugarista.Domain.Entities;

namespace Sugarista.Application.Packaging.Services;

public sealed record PackagingRuleCondition(
    string? ServiceType = null,          // "TakeAway" | "DineIn" | null (any)
    int? MinTotalItems = null,
    int? MaxTotalItems = null,
    Guid? MenuItemId = null,
    int? MinMenuItemQuantity = null,
    Guid? CategoryId = null,
    int? MinCategoryQuantity = null,
    IReadOnlyList<Guid>? RequiredMenuItemIds = null);

public sealed record PackagingRuleAction(
    Guid IngredientId,
    PackagingScope Scope = PackagingScope.Order,
    string QuantityMode = "Fixed",       // "Fixed" | "PerMatchingUnit" | "PerNMatchingUnits" | "PerOrderItem"
    decimal QuantityValue = 1m,
    int StepUnits = 1,
    bool IsOptional = false,
    string? Reason = null);

public sealed record OrderItemPackagingInput(
    Guid MenuItemId,
    Guid CategoryId,
    string ItemName,
    int Quantity,
    string? SizeKey = null,
    string? SizeLabel = null,
    IReadOnlyCollection<Guid>? OptionIds = null);

public sealed record ProductPackagingAssignmentInput(
    Guid MenuItemId,
    Guid IngredientId,
    decimal QuantityPerUnit,
    decimal? CustomerPriceOverride,
    bool IsChargeable,
    bool IsDefault,
    bool IsActive,
    bool ApplyOnTakeAwayOnly,
    string? Note = null,
    string? VariantSizeKey = null,
    Guid? MenuItemOptionId = null,
    string? VariantDisplayLabel = null);

public sealed record PackagingCatalogItemInfo(
    Guid IngredientId,
    string Name,
    string? Code,
    string Unit,
    decimal UnitCost,
    decimal CustomerPrice,
    bool IsChargeable,
    string? Category,
    bool InventoryTrackingEnabled,
    bool IsOptionalAvailable,
    bool IsActive);

public sealed record PackagingSuggestionItem(
    Guid IngredientId,
    PackagingScope Scope,
    decimal SuggestedQuantity,
    Guid? SourceRuleId,
    string? SourceReason,
    Guid? RelatedMenuItemId,
    decimal? CustomerPriceOverride,
    bool? IsChargeableOverride);

public sealed record ExistingOrderPackagingState(
    Guid IngredientId,
    PackagingScope Scope,
    OrderPackagingStatus Status,
    decimal SuggestedQuantity,
    decimal Quantity,
    decimal? ManualUnitPriceOverride,
    bool? IsChargeableOverride,
    bool IsSystemGenerated,
    bool IsManuallyModified,
    Guid? SourceRuleId,
    string? SourceReason,
    Guid? RelatedMenuItemId,
    string? Note);

public sealed record PricedOrderPackagingLine(
    Guid IngredientId,
    string PackagingName,
    string? PackagingCode,
    string Unit,
    PackagingScope Scope,
    OrderPackagingStatus Status,
    decimal SuggestedQuantity,
    decimal Quantity,
    decimal UnitCostSnapshot,
    decimal UnitCustomerPriceSnapshot,
    decimal TotalCost,
    decimal TotalCustomerCharge,
    decimal Margin,
    bool IsChargeable,
    bool IsSystemGenerated,
    bool IsManuallyModified,
    Guid? SourceRuleId,
    string? SourceReason,
    Guid? RelatedMenuItemId,
    string? Note);

public sealed record OrderPackagingCalculationResult(
    IReadOnlyList<PricedOrderPackagingLine> Lines,
    decimal TotalCustomerCharge,
    decimal TotalCost,
    decimal TotalMargin,
    int ActiveLinesCount,
    int FreeLinesCount);
