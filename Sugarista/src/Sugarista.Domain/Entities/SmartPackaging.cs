using Sugarista.Domain.Common;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Domain.Entities;

public enum PackagingScope
{
    Product = 0,
    Order = 1,
    Optional = 2,
}

public enum OrderPackagingStatus
{
    Suggested = 0,
    Accepted = 1,
    Modified = 2,
    Removed = 3,
    Rejected = 4,
}

public enum PackagingRuleType
{
    OrderLevel = 0,
    OptionalSuggestion = 1,
    ProductCombination = 2,
}

/// <summary>
/// 1-to-1 Smart Packaging catalog profile extending an existing <see cref="Ingredient"/> (Kind == "packaging")
/// without altering any existing Ingredient columns. Separates café UnitCost from CustomerPrice,
/// controls chargeability, optional POS availability, and inventory deduction tracking.
/// </summary>
public class PackagingCatalogProfile : BaseAuditableEntity
{
    private PackagingCatalogProfile()
    {
    }

    public PackagingCatalogProfile(
        Guid ingredientId,
        string code,
        decimal customerPrice,
        bool isChargeable = true,
        string? category = null,
        bool inventoryTrackingEnabled = true,
        bool isOptionalAvailable = true,
        string? description = null)
    {
        if (ingredientId == Guid.Empty)
        {
            throw new DomainException("شناسه قلم بسته‌بندی الزامی است.");
        }

        IngredientId = ingredientId;
        Update(code, customerPrice, isChargeable, category, inventoryTrackingEnabled, isOptionalAvailable, description);
    }

    public Guid IngredientId { get; private set; }

    public Ingredient Ingredient { get; private set; } = null!;

    /// <summary>Unique searchable SKU/code for this packaging item (e.g. PKG-001).</summary>
    public string Code { get; private set; } = string.Empty;

    /// <summary>Customer-facing price per unit (Toman), independent of Ingredient.UnitCost.</summary>
    public decimal CustomerPrice { get; private set; }

    /// <summary>When false, customer pays 0 while café still tracks internal UnitCost.</summary>
    public bool IsChargeable { get; private set; } = true;

    public string? Category { get; private set; }

    public bool InventoryTrackingEnabled { get; private set; } = true;

    public bool IsOptionalAvailable { get; private set; } = true;

    public string? Description { get; private set; }

    public void Update(
        string code,
        decimal customerPrice,
        bool isChargeable,
        string? category,
        bool inventoryTrackingEnabled,
        bool isOptionalAvailable,
        string? description)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            throw new DomainException("کد یکتای بسته‌بندی الزامی است.");
        }

        if (customerPrice < 0m)
        {
            throw new DomainException("قیمت دریافتی از مشتری نمی‌تواند منفی باشد.");
        }

        Code = code.Trim().ToUpperInvariant();
        CustomerPrice = Math.Round(customerPrice, 2, MidpointRounding.AwayFromZero);
        IsChargeable = isChargeable;
        Category = string.IsNullOrWhiteSpace(category) ? null : category.Trim();
        InventoryTrackingEnabled = inventoryTrackingEnabled;
        IsOptionalAvailable = isOptionalAvailable;
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
    }
}

/// <summary>
/// Configurable packaging rule (Order-Level, Optional Suggestion, or Product Combination).
/// Produces packaging suggestions &amp; quantities only; pricing is computed independently by the Pricing Service.
/// </summary>
public class PackagingRule : BaseAuditableEntity
{
    private PackagingRule()
    {
    }

    public PackagingRule(
        string name,
        PackagingRuleType ruleType,
        int priority,
        string conditionsJson,
        string actionsJson,
        string? description = null,
        bool isActive = true,
        DateTimeOffset? effectiveFrom = null,
        DateTimeOffset? effectiveTo = null)
    {
        Update(name, ruleType, priority, conditionsJson, actionsJson, description, isActive, effectiveFrom, effectiveTo);
    }

    public string Name { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    public PackagingRuleType RuleType { get; private set; } = PackagingRuleType.OrderLevel;

    public int Priority { get; private set; } = 100;

    public bool IsActive { get; private set; } = true;

    public DateTimeOffset? EffectiveFrom { get; private set; }

    public DateTimeOffset? EffectiveTo { get; private set; }

    public string ConditionsJson { get; private set; } = "{}";

    public string ActionsJson { get; private set; } = "{}";

    public void Update(
        string name,
        PackagingRuleType ruleType,
        int priority,
        string conditionsJson,
        string actionsJson,
        string? description,
        bool isActive,
        DateTimeOffset? effectiveFrom,
        DateTimeOffset? effectiveTo)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new DomainException("نام قانون بسته‌بندی الزامی است.");
        }

        if (effectiveFrom.HasValue && effectiveTo.HasValue && effectiveTo.Value < effectiveFrom.Value)
        {
            throw new DomainException("تاریخ پایان اعتبار قانون نمی‌تواند قبل از تاریخ شروع باشد.");
        }

        Name = name.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        RuleType = ruleType;
        Priority = Math.Clamp(priority, 0, 10000);
        ConditionsJson = string.IsNullOrWhiteSpace(conditionsJson) ? "{}" : conditionsJson.Trim();
        ActionsJson = string.IsNullOrWhiteSpace(actionsJson) ? "{}" : actionsJson.Trim();
        IsActive = isActive;
        EffectiveFrom = effectiveFrom?.ToUniversalTime();
        EffectiveTo = effectiveTo?.ToUniversalTime();
    }

    public bool IsEffectiveAt(DateTimeOffset utcNow)
    {
        if (!IsActive) return false;
        if (EffectiveFrom.HasValue && utcNow < EffectiveFrom.Value) return false;
        if (EffectiveTo.HasValue && utcNow > EffectiveTo.Value) return false;
        return true;
    }
}

/// <summary>
/// Immutable financial snapshot of one packaging line attached to an <see cref="Order"/>.
/// Preserves exact UnitCostSnapshot, UnitCustomerPriceSnapshot, TotalCost, TotalCustomerCharge,
/// system vs. manual status, and idempotent inventory deduction state.
/// </summary>
public class OrderPackaging : BaseAuditableEntity
{
    private OrderPackaging()
    {
    }

    public OrderPackaging(
        Guid orderId,
        Guid ingredientId,
        string packagingNameSnapshot,
        string? packagingCodeSnapshot,
        PackagingScope scope,
        OrderPackagingStatus status,
        decimal suggestedQuantity,
        decimal quantity,
        decimal unitCostSnapshot,
        decimal unitCustomerPriceSnapshot,
        bool isChargeable,
        bool isSystemGenerated,
        bool isManuallyModified,
        Guid? sourceRuleId = null,
        string? sourceReason = null,
        Guid? relatedMenuItemId = null,
        string? note = null)
    {
        if (orderId == Guid.Empty)
        {
            throw new DomainException("شناسه سفارش الزامی است.");
        }

        if (ingredientId == Guid.Empty)
        {
            throw new DomainException("شناسه قلم بسته‌بندی الزامی است.");
        }

        OrderId = orderId;
        IngredientId = ingredientId;
        PackagingNameSnapshot = string.IsNullOrWhiteSpace(packagingNameSnapshot) ? "بسته‌بندی" : packagingNameSnapshot.Trim();
        PackagingCodeSnapshot = string.IsNullOrWhiteSpace(packagingCodeSnapshot) ? null : packagingCodeSnapshot.Trim();
        Scope = scope;
        Status = status;
        SuggestedQuantity = Math.Round(Math.Max(0m, suggestedQuantity), 4, MidpointRounding.AwayFromZero);
        Quantity = Math.Round(Math.Max(0m, quantity), 4, MidpointRounding.AwayFromZero);
        UnitCostSnapshot = Math.Round(Math.Max(0m, unitCostSnapshot), 2, MidpointRounding.AwayFromZero);
        UnitCustomerPriceSnapshot = Math.Round(Math.Max(0m, unitCustomerPriceSnapshot), 2, MidpointRounding.AwayFromZero);
        IsChargeable = isChargeable;
        IsSystemGenerated = isSystemGenerated;
        IsManuallyModified = isManuallyModified;
        SourceRuleId = sourceRuleId;
        SourceReason = string.IsNullOrWhiteSpace(sourceReason) ? null : sourceReason.Trim();
        RelatedMenuItemId = relatedMenuItemId;
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        RecalculateTotals();
    }

    public Guid OrderId { get; private set; }

    public Order Order { get; private set; } = null!;

    public Guid IngredientId { get; private set; }

    public Ingredient Ingredient { get; private set; } = null!;

    public string PackagingNameSnapshot { get; private set; } = string.Empty;

    public string? PackagingCodeSnapshot { get; private set; }

    public PackagingScope Scope { get; private set; }

    public OrderPackagingStatus Status { get; private set; }

    public decimal SuggestedQuantity { get; private set; }

    public decimal Quantity { get; private set; }

    public decimal UnitCostSnapshot { get; private set; }

    public decimal UnitCustomerPriceSnapshot { get; private set; }

    public decimal TotalCost { get; private set; }

    public decimal TotalCustomerCharge { get; private set; }

    public bool IsChargeable { get; private set; }

    public bool IsSystemGenerated { get; private set; }

    public bool IsManuallyModified { get; private set; }

    public Guid? SourceRuleId { get; private set; }

    public string? SourceReason { get; private set; }

    public Guid? RelatedMenuItemId { get; private set; }

    public string? Note { get; private set; }

    /// <summary>Idempotency guard preventing duplicate stock deduction for this line.</summary>
    public bool InventoryDeducted { get; private set; }

    public bool IsActiveInOrder =>
        Status is OrderPackagingStatus.Suggested or OrderPackagingStatus.Accepted or OrderPackagingStatus.Modified
        && Quantity > 0m;

    public void RecalculateTotals()
    {
        if (!IsActiveInOrder)
        {
            TotalCost = 0m;
            TotalCustomerCharge = 0m;
            return;
        }

        TotalCost = Math.Round(Quantity * UnitCostSnapshot, 2, MidpointRounding.AwayFromZero);
        TotalCustomerCharge = IsChargeable
            ? Math.Round(Quantity * UnitCustomerPriceSnapshot, 2, MidpointRounding.AwayFromZero)
            : 0m;
    }

    public void MarkInventoryDeducted(bool deducted) => InventoryDeducted = deducted;
}

/// <summary>
/// Permanent audit trail of every packaging decision &amp; override on an order.
/// Deliberately has NO cascade-delete FK to Orders so historical audit data is never lost.
/// </summary>
public class OrderPackagingAuditLog : BaseEntity
{
    private OrderPackagingAuditLog()
    {
    }

    public OrderPackagingAuditLog(
        Guid orderId,
        Guid? ingredientId,
        string packagingName,
        string action,
        decimal? oldQuantity,
        decimal? newQuantity,
        decimal? oldPrice,
        decimal? newPrice,
        string source,
        string? changedBy,
        string? reason = null)
    {
        OrderId = orderId;
        IngredientId = ingredientId;
        PackagingName = string.IsNullOrWhiteSpace(packagingName) ? "بسته‌بندی" : packagingName.Trim();
        Action = action.Trim();
        OldQuantity = oldQuantity;
        NewQuantity = newQuantity;
        OldPrice = oldPrice;
        NewPrice = newPrice;
        Source = string.IsNullOrWhiteSpace(source) ? "System" : source.Trim();
        ChangedBy = string.IsNullOrWhiteSpace(changedBy) ? null : changedBy.Trim();
        ChangedAt = DateTimeOffset.UtcNow;
        Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
    }

    public Guid OrderId { get; private set; }

    public Guid? IngredientId { get; private set; }

    public string PackagingName { get; private set; } = string.Empty;

    public string Action { get; private set; } = string.Empty;

    public decimal? OldQuantity { get; private set; }

    public decimal? NewQuantity { get; private set; }

    public decimal? OldPrice { get; private set; }

    public decimal? NewPrice { get; private set; }

    public string Source { get; private set; } = "System";

    public string? ChangedBy { get; private set; }

    public DateTimeOffset ChangedAt { get; private set; }

    public string? Reason { get; private set; }
}
