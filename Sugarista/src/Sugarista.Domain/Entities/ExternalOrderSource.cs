using Sugarista.Domain.Common;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Domain.Entities;

/// <summary>
/// External sales channel / delivery platform (e.g. SnappFood, TapsiFood) with its own
/// POS visual theme color, commission &amp; fee rules, item catalog, and isolated accounting ledger.
/// </summary>
public class ExternalOrderSource : BaseAuditableEntity
{
    private ExternalOrderSource()
    {
    }

    public ExternalOrderSource(
        string name,
        string slug,
        string themeColor,
        decimal commissionPercent,
        decimal fixedFeePerOrder = 0m,
        decimal taxPercent = 0m,
        decimal defaultPackagingFee = 0m,
        int settlementDays = 7,
        bool deductInventory = false,
        string? description = null,
        int displayOrder = 0,
        bool isActive = true,
        bool syncPricesWithStore = false)
    {
        Update(
            name,
            slug,
            themeColor,
            commissionPercent,
            fixedFeePerOrder,
            taxPercent,
            defaultPackagingFee,
            settlementDays,
            deductInventory,
            description,
            displayOrder,
            isActive,
            syncPricesWithStore);
    }

    public string Name { get; private set; } = string.Empty;

    public string Slug { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    /// <summary>Primary hex color used to theme this source's dedicated POS screen (e.g. #FF00A6).</summary>
    public string ThemeColor { get; private set; } = "#FF00A6";

    /// <summary>Platform commission percentage on gross order items (0..100).</summary>
    public decimal CommissionPercent { get; private set; }

    /// <summary>Optional fixed Toman fee charged by the platform per order.</summary>
    public decimal FixedFeePerOrder { get; private set; }

    /// <summary>Optional tax percentage on commission or order (0..100).</summary>
    public decimal TaxPercent { get; private set; }

    /// <summary>Default packaging fee added to orders in this source's POS (editable per order).</summary>
    public decimal DefaultPackagingFee { get; private set; }

    /// <summary>Expected platform payout cycle in days (informational for receivables tracking).</summary>
    public int SettlementDays { get; private set; } = 7;

    /// <summary>When true, registering an order in this source also deducts recipe/item inventory (non-blocking).</summary>
    public bool DeductInventory { get; private set; }

    /// <summary>
    /// When true, all assigned items automatically mirror the live café MenuItem.Price (price-parity mode,
    /// e.g. SnappFood contracts requiring identical store prices while platform &amp; delivery fees are deducted from the total order).
    /// </summary>
    public bool SyncPricesWithStore { get; private set; }

    public int DisplayOrder { get; private set; }

    public bool IsActive { get; private set; } = true;

    public ICollection<ExternalOrderSourceItem> Items { get; private set; } = [];

    public ICollection<ExternalOrder> Orders { get; private set; } = [];

    public ICollection<ExternalSourceSettlement> Settlements { get; private set; } = [];

    public void Update(
        string name,
        string slug,
        string themeColor,
        decimal commissionPercent,
        decimal fixedFeePerOrder,
        decimal taxPercent,
        decimal defaultPackagingFee,
        int settlementDays,
        bool deductInventory,
        string? description,
        int displayOrder,
        bool isActive,
        bool syncPricesWithStore = false)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new DomainException("نام منبع سفارش الزامی است.");
        }

        if (commissionPercent < 0m || commissionPercent > 100m)
        {
            throw new DomainException("درصد کارمزد باید بین ۰ تا ۱۰۰ باشد.");
        }

        if (fixedFeePerOrder < 0m || defaultPackagingFee < 0m)
        {
            throw new DomainException("مبالغ کارمزد ثابت و بسته‌بندی نمی‌تواند منفی باشد.");
        }

        if (taxPercent < 0m || taxPercent > 100m)
        {
            throw new DomainException("درصد مالیات باید بین ۰ تا ۱۰۰ باشد.");
        }

        Name = name.Trim();
        Slug = string.IsNullOrWhiteSpace(slug)
            ? Name.ToLowerInvariant().Replace(' ', '-')
            : slug.Trim().ToLowerInvariant();
        ThemeColor = NormalizeHexColor(themeColor);
        CommissionPercent = Math.Round(commissionPercent, 2, MidpointRounding.AwayFromZero);
        FixedFeePerOrder = Math.Round(fixedFeePerOrder, 2, MidpointRounding.AwayFromZero);
        TaxPercent = Math.Round(taxPercent, 2, MidpointRounding.AwayFromZero);
        DefaultPackagingFee = Math.Round(defaultPackagingFee, 2, MidpointRounding.AwayFromZero);
        SettlementDays = Math.Clamp(settlementDays, 0, 365);
        DeductInventory = deductInventory;
        SyncPricesWithStore = syncPricesWithStore;
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        DisplayOrder = Math.Max(0, displayOrder);
        IsActive = isActive;
    }

    private static string NormalizeHexColor(string? value)
    {
        var trimmed = (value ?? string.Empty).Trim();
        if (trimmed.Length is 4 or 7 && trimmed.StartsWith('#'))
        {
            return trimmed.ToUpperInvariant();
        }

        return "#FF00A6";
    }
}

/// <summary>
/// Links a <see cref="MenuItem"/> into an <see cref="ExternalOrderSource"/> with its own
/// platform-specific selling price and optional display name.
/// </summary>
public class ExternalOrderSourceItem : BaseAuditableEntity
{
    private ExternalOrderSourceItem()
    {
    }

    public ExternalOrderSourceItem(
        Guid sourceId,
        Guid menuItemId,
        decimal sourcePrice,
        string? customName = null,
        bool isAvailable = true,
        int displayOrder = 0)
    {
        SourceId = sourceId;
        MenuItemId = menuItemId;
        Update(sourcePrice, customName, isAvailable, displayOrder);
    }

    public Guid SourceId { get; private set; }

    public ExternalOrderSource Source { get; private set; } = null!;

    public Guid MenuItemId { get; private set; }

    public MenuItem MenuItem { get; private set; } = null!;

    /// <summary>Selling price of this item on the external platform (Toman).</summary>
    public decimal SourcePrice { get; private set; }

    /// <summary>Optional platform-specific display name; null uses MenuItem.PersianName.</summary>
    public string? CustomName { get; private set; }

    public bool IsAvailable { get; private set; } = true;

    public int DisplayOrder { get; private set; }

    public void Update(decimal sourcePrice, string? customName, bool isAvailable, int displayOrder)
    {
        if (sourcePrice < 0m)
        {
            throw new DomainException("قیمت فروش در منبع نمی‌تواند منفی باشد.");
        }

        SourcePrice = Math.Round(sourcePrice, 2, MidpointRounding.AwayFromZero);
        CustomName = string.IsNullOrWhiteSpace(customName) ? null : customName.Trim();
        IsAvailable = isAvailable;
        DisplayOrder = Math.Max(0, displayOrder);
    }
}

/// <summary>
/// Isolated order record registered through an <see cref="ExternalOrderSource"/>.
/// Keeps external platform accounting completely separate from the café's core Orders/JournalEntries,
/// while snapshotting exact commission, COGS, net receivable, and real net profit for reporting.
/// </summary>
public class ExternalOrder : BaseAuditableEntity
{
    private ExternalOrder()
    {
    }

    public ExternalOrder(
        Guid sourceId,
        string? externalReferenceCode,
        DateTimeOffset orderedAt,
        string? customerName,
        string? customerPhone,
        decimal subtotalAmount,
        decimal packagingFee,
        decimal discountAmount,
        decimal commissionPercentSnapshot,
        decimal commissionAmount,
        decimal fixedFeeAmount,
        decimal taxAmount,
        decimal totalCogs,
        string? note = null)
    {
        SourceId = sourceId;
        ExternalReferenceCode = string.IsNullOrWhiteSpace(externalReferenceCode) ? null : externalReferenceCode.Trim();
        OrderedAt = orderedAt;
        CustomerName = string.IsNullOrWhiteSpace(customerName) ? null : customerName.Trim();
        CustomerPhone = string.IsNullOrWhiteSpace(customerPhone) ? null : customerPhone.Trim();
        SubtotalAmount = Math.Round(Math.Max(0m, subtotalAmount), 2, MidpointRounding.AwayFromZero);
        PackagingFee = Math.Round(Math.Max(0m, packagingFee), 2, MidpointRounding.AwayFromZero);
        DiscountAmount = Math.Round(Math.Max(0m, discountAmount), 2, MidpointRounding.AwayFromZero);
        GrossAmount = Math.Round(Math.Max(0m, SubtotalAmount + PackagingFee - DiscountAmount), 2, MidpointRounding.AwayFromZero);
        CommissionPercentSnapshot = Math.Round(Math.Clamp(commissionPercentSnapshot, 0m, 100m), 2, MidpointRounding.AwayFromZero);
        CommissionAmount = Math.Round(Math.Max(0m, commissionAmount), 2, MidpointRounding.AwayFromZero);
        FixedFeeAmount = Math.Round(Math.Max(0m, fixedFeeAmount), 2, MidpointRounding.AwayFromZero);
        TaxAmount = Math.Round(Math.Max(0m, taxAmount), 2, MidpointRounding.AwayFromZero);
        NetReceivableAmount = Math.Round(GrossAmount - CommissionAmount - FixedFeeAmount - TaxAmount, 2, MidpointRounding.AwayFromZero);
        TotalCogs = Math.Round(Math.Max(0m, totalCogs), 2, MidpointRounding.AwayFromZero);
        NetProfitAmount = Math.Round(NetReceivableAmount - TotalCogs, 2, MidpointRounding.AwayFromZero);
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
    }

    public Guid SourceId { get; private set; }

    public ExternalOrderSource Source { get; private set; } = null!;

    /// <summary>Optional order code from the external platform (e.g. SnappFood order number).</summary>
    public string? ExternalReferenceCode { get; private set; }

    public DateTimeOffset OrderedAt { get; private set; }

    public string? CustomerName { get; private set; }

    public string? CustomerPhone { get; private set; }

    public decimal SubtotalAmount { get; private set; }

    public decimal PackagingFee { get; private set; }

    public decimal DiscountAmount { get; private set; }

    /// <summary>Gross customer-facing order total (Subtotal + Packaging - Discount).</summary>
    public decimal GrossAmount { get; private set; }

    public decimal CommissionPercentSnapshot { get; private set; }

    public decimal CommissionAmount { get; private set; }

    public decimal FixedFeeAmount { get; private set; }

    public decimal TaxAmount { get; private set; }

    /// <summary>Net amount the external platform owes the café (Gross - Commission - FixedFee - Tax).</summary>
    public decimal NetReceivableAmount { get; private set; }

    /// <summary>Total cost of goods sold (recipe/purchase cost + packaging cost) at order time.</summary>
    public decimal TotalCogs { get; private set; }

    /// <summary>Exact net café profit (NetReceivableAmount - TotalCogs).</summary>
    public decimal NetProfitAmount { get; private set; }

    public string? Note { get; private set; }

    public ICollection<ExternalOrderLine> Lines { get; private set; } = [];
}

public class ExternalOrderLine : BaseEntity
{
    private ExternalOrderLine()
    {
    }

    public ExternalOrderLine(
        Guid externalOrderId,
        Guid? menuItemId,
        string itemName,
        int quantity,
        decimal unitPrice,
        decimal unitCogs)
    {
        ExternalOrderId = externalOrderId;
        MenuItemId = menuItemId;
        ItemName = itemName.Trim();
        Quantity = Math.Max(1, quantity);
        UnitPrice = Math.Round(Math.Max(0m, unitPrice), 2, MidpointRounding.AwayFromZero);
        LineTotal = Math.Round(UnitPrice * Quantity, 2, MidpointRounding.AwayFromZero);
        UnitCogs = Math.Round(Math.Max(0m, unitCogs), 2, MidpointRounding.AwayFromZero);
        LineCogs = Math.Round(UnitCogs * Quantity, 2, MidpointRounding.AwayFromZero);
    }

    public Guid ExternalOrderId { get; private set; }

    public ExternalOrder ExternalOrder { get; private set; } = null!;

    public Guid? MenuItemId { get; private set; }

    public MenuItem? MenuItem { get; private set; }

    public string ItemName { get; private set; } = string.Empty;

    public int Quantity { get; private set; }

    public decimal UnitPrice { get; private set; }

    public decimal LineTotal { get; private set; }

    public decimal UnitCogs { get; private set; }

    public decimal LineCogs { get; private set; }
}

/// <summary>
/// Records a payout/settlement received from an external platform (e.g. SnappFood weekly bank deposit),
/// enabling exact receivable balance tracking per source.
/// </summary>
public class ExternalSourceSettlement : BaseAuditableEntity
{
    private ExternalSourceSettlement()
    {
    }

    public ExternalSourceSettlement(
        Guid sourceId,
        decimal amount,
        DateTimeOffset settledAt,
        string? referenceCode = null,
        string? note = null)
    {
        if (amount <= 0m)
        {
            throw new DomainException("مبلغ تسویه باید بزرگ‌تر از صفر باشد.");
        }

        SourceId = sourceId;
        Amount = Math.Round(amount, 2, MidpointRounding.AwayFromZero);
        SettledAt = settledAt;
        ReferenceCode = string.IsNullOrWhiteSpace(referenceCode) ? null : referenceCode.Trim();
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
    }

    public Guid SourceId { get; private set; }

    public ExternalOrderSource Source { get; private set; } = null!;

    public decimal Amount { get; private set; }

    public DateTimeOffset SettledAt { get; private set; }

    public string? ReferenceCode { get; private set; }

    public string? Note { get; private set; }
}
