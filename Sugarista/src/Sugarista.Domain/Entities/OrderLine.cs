using Sugarista.Domain.Common;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Domain.Entities;

public class OrderLine : BaseEntity
{
    private OrderLine()
    {
    }

    public OrderLine(
        Guid orderId,
        Guid menuItemId,
        string persianName,
        string englishName,
        string? sizeKey,
        string? sizeLabel,
        int quantity,
        decimal unitPrice,
        IReadOnlyCollection<string> modifierLabels,
        string? payerKey = null,
        string? payerLabel = null,
        string? baristaNote = null,
        decimal taxPercent = 0m,
        string? customizationJson = null,
        IReadOnlyCollection<string>? customDrinkSummary = null,
        IReadOnlyCollection<string>? optionLabels = null,
        string? optionsJson = null,
        string? bundleSnapshotJson = null,
        bool isComplimentary = false,
        string? complimentaryReason = null,
        decimal? originalUnitPrice = null,
        int complimentaryQuantity = 0)
    {
        if (orderId == Guid.Empty)
        {
            throw new DomainException("Order line order is required.");
        }

        if (menuItemId == Guid.Empty)
        {
            throw new DomainException("Order line menu item is required.");
        }

        if (string.IsNullOrWhiteSpace(persianName))
        {
            throw new DomainException("Order line Persian name is required.");
        }

        if (quantity <= 0)
        {
            throw new DomainException("Order line quantity must be greater than zero.");
        }

        if (unitPrice < 0)
        {
            throw new DomainException("Order line unit price must be greater than or equal to zero.");
        }

        if (originalUnitPrice.HasValue && originalUnitPrice.Value < 0)
        {
            throw new DomainException("Order line original unit price must be greater than or equal to zero.");
        }

        if (complimentaryQuantity < 0 || complimentaryQuantity > quantity)
        {
            throw new DomainException("تعداد آیتم رایگان نمی‌تواند منفی یا بیشتر از تعداد کل آیتم باشد.");
        }

        OrderId = orderId;
        MenuItemId = menuItemId;
        PersianName = persianName.Trim();
        EnglishName = englishName.Trim();
        SizeKey = string.IsNullOrWhiteSpace(sizeKey) ? null : sizeKey.Trim().ToLowerInvariant();
        SizeLabel = string.IsNullOrWhiteSpace(sizeLabel) ? null : sizeLabel.Trim();
        Quantity = quantity;

        var resolvedCompQty = complimentaryQuantity > 0
            ? complimentaryQuantity
            : (isComplimentary ? quantity : 0);

        if (resolvedCompQty > 0)
        {
            var baseCatalogPrice = originalUnitPrice ?? unitPrice;
            IsComplimentary = true;
            ComplimentaryQuantity = resolvedCompQty;
            OriginalUnitPrice = baseCatalogPrice;
            ComplimentaryReason = string.IsNullOrWhiteSpace(complimentaryReason) ? null : complimentaryReason.Trim();
            if (resolvedCompQty >= quantity)
            {
                UnitPrice = 0m;
                LineTotal = 0m;
            }
            else
            {
                UnitPrice = baseCatalogPrice;
                LineTotal = baseCatalogPrice * (quantity - resolvedCompQty);
            }
        }
        else
        {
            IsComplimentary = false;
            ComplimentaryQuantity = 0;
            OriginalUnitPrice = null;
            ComplimentaryReason = null;
            UnitPrice = unitPrice;
            LineTotal = unitPrice * quantity;
        }
        ModifierLabels = NormalizeList(modifierLabels);
        CustomDrinkSummary = NormalizeList(customDrinkSummary ?? []);
        OptionLabels = NormalizeList(optionLabels ?? []);
        OptionsJson = string.IsNullOrWhiteSpace(optionsJson) ? null : optionsJson;
        CustomizationJson = string.IsNullOrWhiteSpace(customizationJson) ? null : customizationJson;
        BundleSnapshotJson = string.IsNullOrWhiteSpace(bundleSnapshotJson) ? null : bundleSnapshotJson;
        AssignPayer(payerKey, payerLabel);
        BaristaNote = string.IsNullOrWhiteSpace(baristaNote) ? null : baristaNote.Trim();
        TaxPercent = taxPercent < 0 ? 0m : taxPercent;
        InventoryDeductedQuantity = 0;
    }

    public Guid OrderId { get; private set; }

    public Order Order { get; private set; } = null!;

    public Guid MenuItemId { get; private set; }

    public MenuItem MenuItem { get; private set; } = null!;

    public string PersianName { get; private set; } = string.Empty;

    public string EnglishName { get; private set; } = string.Empty;

    public string? SizeKey { get; private set; }

    public string? SizeLabel { get; private set; }

    public int Quantity { get; private set; }

    public decimal UnitPrice { get; private set; }

    public decimal LineTotal { get; private set; }

    /// <summary>Value-added tax percent applied on this line (snapshot of the item's tax at sale time).</summary>
    public decimal TaxPercent { get; private set; }

    public string[] ModifierLabels { get; private set; } = [];

    /// <summary>Short human readable labels of a custom drink (shown in carts and receipts).</summary>
    public string[] CustomDrinkSummary { get; private set; } = [];

    /// <summary>Human readable labels of the chosen per-item options (shown in carts and receipts).</summary>
    public string[] OptionLabels { get; private set; } = [];

    /// <summary>
    /// Immutable JSON snapshot of the validated per-item options (names, prices
    /// and exact ingredient usage). Null when the line has no options. The
    /// stored amounts keep inventory deduction/restore precise even after the
    /// admin later edits or deletes the option definitions.
    /// </summary>
    public string? OptionsJson { get; private set; }

    /// <summary>
    /// Immutable JSON snapshot of a validated custom drink (profile, components,
    /// amounts and prices). Null for regular lines.
    /// </summary>
    public string? CustomizationJson { get; private set; }

    /// <summary>
    /// Immutable JSON snapshot of a bundle's components (component IDs, names, sizes,
    /// quantities, and real standalone prices at sale time). Null for regular lines.
    /// Keeps barista receipts, customer receipts, and inventory deductions/restorations
    /// accurate even if the admin later edits or deletes the bundle definition.
    /// </summary>
    public string? BundleSnapshotJson { get; private set; }

    public void SetBundleSnapshot(string? bundleSnapshotJson)
    {
        BundleSnapshotJson = string.IsNullOrWhiteSpace(bundleSnapshotJson) ? null : bundleSnapshotJson;
    }

    public string? PayerKey { get; private set; }

    public string? PayerLabel { get; private set; }

    public int InventoryDeductedQuantity { get; private set; }

    public string? BaristaNote { get; private set; }

    /// <summary>True when all or part of this item line was zero-priced (complimentary/free) for the customer in POS.</summary>
    public bool IsComplimentary { get; private set; }

    /// <summary>Number of complimentary (free) units on this line (0..Quantity). Supports partial comps such as 2 free out of 6.</summary>
    public int ComplimentaryQuantity { get; private set; }

    /// <summary>Effective complimentary unit count, backward-compatible with legacy full-comp rows where ComplimentaryQuantity is 0.</summary>
    public int EffectiveComplimentaryQuantity =>
        ComplimentaryQuantity > 0
            ? Math.Min(ComplimentaryQuantity, Quantity)
            : (IsComplimentary ? Quantity : 0);

    /// <summary>Billable (paid) units on this line: Quantity - EffectiveComplimentaryQuantity.</summary>
    public int BillableQuantity => Math.Max(0, Quantity - EffectiveComplimentaryQuantity);

    /// <summary>Optional cashier/admin reason explaining why this line was given free of charge.</summary>
    public string? ComplimentaryReason { get; private set; }

    /// <summary>Snapshot of the original catalog unit price before zeroing out a complimentary line.</summary>
    public decimal? OriginalUnitPrice { get; private set; }

    public void MarkAsComplimentary(decimal originalUnitPrice, string? reason = null, int? complimentaryQuantity = null)
    {
        if (originalUnitPrice < 0)
        {
            throw new DomainException("Order line original unit price must be greater than or equal to zero.");
        }

        var compQty = complimentaryQuantity ?? Quantity;
        if (compQty <= 0 || compQty > Quantity)
        {
            throw new DomainException("تعداد آیتم رایگان باید بین ۱ تا تعداد کل آیتم باشد.");
        }

        IsComplimentary = true;
        ComplimentaryQuantity = compQty;
        OriginalUnitPrice = originalUnitPrice;
        ComplimentaryReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (compQty >= Quantity)
        {
            UnitPrice = 0m;
            LineTotal = 0m;
        }
        else
        {
            UnitPrice = originalUnitPrice;
            LineTotal = originalUnitPrice * (Quantity - compQty);
        }
    }

    public void ClearComplimentary(decimal unitPrice)
    {
        if (unitPrice < 0)
        {
            throw new DomainException("Order line unit price must be greater than or equal to zero.");
        }

        IsComplimentary = false;
        ComplimentaryQuantity = 0;
        OriginalUnitPrice = null;
        ComplimentaryReason = null;
        UnitPrice = unitPrice;
        LineTotal = unitPrice * Quantity;
    }

    public void UpdateBaristaNote(string? baristaNote)
    {
        BaristaNote = string.IsNullOrWhiteSpace(baristaNote) ? null : baristaNote.Trim();
    }

    public void AssignPayer(string? payerKey, string? payerLabel)
    {
        PayerKey = string.IsNullOrWhiteSpace(payerKey) ? null : payerKey.Trim().ToLowerInvariant();
        PayerLabel = string.IsNullOrWhiteSpace(payerLabel)
            ? PayerKey
            : payerLabel.Trim();
    }

    public void UpdateQuantity(int quantity)
    {
        if (quantity <= 0)
        {
            throw new DomainException("Order line quantity must be greater than zero.");
        }

        var prevComp = EffectiveComplimentaryQuantity;
        Quantity = quantity;
        if (prevComp > 0)
        {
            ComplimentaryQuantity = Math.Min(prevComp, quantity);
            var basePrice = OriginalUnitPrice ?? UnitPrice;
            if (ComplimentaryQuantity >= quantity)
            {
                UnitPrice = 0m;
                LineTotal = 0m;
            }
            else
            {
                UnitPrice = basePrice;
                LineTotal = basePrice * (quantity - ComplimentaryQuantity);
            }
        }
        else
        {
            LineTotal = UnitPrice * quantity;
        }
    }

    public void UpdateUnitPrice(decimal unitPrice)
    {
        if (unitPrice < 0)
        {
            throw new DomainException("Order line unit price must be greater than or equal to zero.");
        }

        UnitPrice = unitPrice;
        LineTotal = unitPrice * BillableQuantity;
    }

    public void MarkInventoryDeducted(int quantity)
    {
        if (quantity < 0 || quantity > Quantity)
        {
            throw new DomainException("Invalid inventory deducted quantity.");
        }

        InventoryDeductedQuantity = quantity;
    }

    public void ResetInventoryDeduction()
    {
        InventoryDeductedQuantity = 0;
    }

    private static string[] NormalizeList(IReadOnlyCollection<string> values)
    {
        return values
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}
