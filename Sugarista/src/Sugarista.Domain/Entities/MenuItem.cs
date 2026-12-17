using Sugarista.Domain.Common;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Domain.Entities;

public class MenuItem : BaseAuditableEntity
{
    private const string DefaultAccent = "linear-gradient(135deg, #5b3425, #8a5339)";

    public MenuItem()
    {
    }

    public MenuItem(
        Guid categoryId,
        string persianName,
        string englishName,
        string description,
        string? imageUrl,
        IEnumerable<string> galleryImageUrls,
        decimal? specialOfferPrice,
        decimal taxPercent,
        bool isOrderable,
        int? preparingDurationMinutes,
        int? calories,
        IEnumerable<string> allergens,
        string? volume,
        decimal? smallPrice,
        decimal? smallSpecialOfferPrice,
        string? smallVolume,
        string? smallName,
        decimal? mediumPrice,
        decimal? mediumSpecialOfferPrice,
        string? mediumVolume,
        string? mediumName,
        decimal? largePrice,
        decimal? largeSpecialOfferPrice,
        string? largeVolume,
        string? largeName,
        IEnumerable<string> tags,
        string? badge,
        bool featured,
        string accent,
        string shortLabel,
        int displayOrder,
        bool isActive = true,
        decimal? price = null)
    {
        Update(
            categoryId,
            persianName,
            englishName,
            description,
            imageUrl,
            galleryImageUrls,
            specialOfferPrice,
            taxPercent,
            isOrderable,
            preparingDurationMinutes,
            calories,
            allergens,
            volume,
            smallPrice,
            smallSpecialOfferPrice,
            smallVolume,
            smallName,
            mediumPrice,
            mediumSpecialOfferPrice,
            mediumVolume,
            mediumName,
            largePrice,
            largeSpecialOfferPrice,
            largeVolume,
            largeName,
            tags,
            badge,
            featured,
            accent,
            shortLabel,
            displayOrder,
            isActive,
            price);
    }

    public Guid CategoryId { get; private set; }

    public Category Category { get; private set; } = null!;

    public string Name { get; private set; } = string.Empty;

    public string PersianName { get; private set; } = string.Empty;

    public string EnglishName { get; private set; } = string.Empty;

    public string Description { get; private set; } = string.Empty;

    public decimal Price { get; private set; }

    /// <summary>
    /// Optional direct purchase / wholesale cost per unit (e.g. for ready-made cakes &amp; desserts
    /// bought from a supplier at 100,000 Toman and sold at 200,000 Toman). Used for profit margin
    /// calculation, price-trend logging, and COGS fallback when no recipe lines are defined.
    /// </summary>
    public decimal? PurchasePrice { get; private set; }

    public string? ImageUrl { get; private set; }

    public string[] GalleryImageUrls { get; private set; } = [];

    public decimal? SpecialOfferPrice { get; private set; }

    public decimal TaxPercent { get; private set; }

    public bool IsOrderable { get; private set; } = true;

    public int? PreparingDurationMinutes { get; private set; }

    public int? Calories { get; private set; }

    public string[] Allergens { get; private set; } = [];

    public string? Volume { get; private set; }

    public decimal? SmallPrice { get; private set; }

    public decimal? SmallSpecialOfferPrice { get; private set; }

    public string? SmallVolume { get; private set; }

    /// <summary>Admin-defined display name for the small size (e.g. "مینیلو"); null falls back to "کوچک".</summary>
    public string? SmallName { get; private set; }

    public decimal? MediumPrice { get; private set; }

    public decimal? MediumSpecialOfferPrice { get; private set; }

    public string? MediumVolume { get; private set; }

    /// <summary>Admin-defined display name for the medium size; null falls back to "متوسط".</summary>
    public string? MediumName { get; private set; }

    public decimal? LargePrice { get; private set; }

    public decimal? LargeSpecialOfferPrice { get; private set; }

    public string? LargeVolume { get; private set; }

    /// <summary>Admin-defined display name for the large size; null falls back to "بزرگ".</summary>
    public string? LargeName { get; private set; }

    public string[] Tags { get; private set; } = [];

    public string? Badge { get; private set; }

    public bool Featured { get; private set; }

    public string Accent { get; private set; } = string.Empty;

    public string ShortLabel { get; private set; } = string.Empty;

    public int DisplayOrder { get; private set; }

    public bool IsActive { get; private set; } = true;

    /// <summary>
    /// When false, the item is hidden from the customer-facing digital menu
    /// while remaining fully available and orderable in POS (as long as <see cref="IsActive"/> is true).
    /// </summary>
    public bool ShowInPublicMenu { get; private set; } = true;

    /// <summary>
    /// True when this menu item is a curated bundle/combo composed of one or more
    /// standalone <see cref="MenuItemBundleItem"/> components sold together at a special bundle price.
    /// </summary>
    public bool IsBundle { get; private set; }

    /// <summary>
    /// Profit margin percentage the manager wants applied on top of the computed
    /// ingredient/packaging cost when auto pricing runs. Null = no preference set.
    /// </summary>
    public decimal? MarkupPercent { get; private set; }

    public string? RecipeDescription { get; private set; }

    public ICollection<RecipeItem> RecipeItems { get; private set; } = [];

    public ICollection<MenuItemBundleItem> BundleItems { get; private set; } = [];

    public void SetIsBundle(bool isBundle)
    {
        IsBundle = isBundle;
    }

    public void SetShowInPublicMenu(bool showInPublicMenu)
    {
        ShowInPublicMenu = showInPublicMenu;
    }

    public void SetPurchasePrice(decimal? purchasePrice)
    {
        if (purchasePrice is { } value && value < 0)
        {
            throw new DomainException("قیمت خرید آیتم نمی‌تواند منفی باشد.");
        }

        PurchasePrice = purchasePrice;
    }

    public void ApplyQuickPricingAndAvailability(
        decimal? price,
        decimal? specialOfferPrice,
        decimal? purchasePrice,
        decimal? smallPrice,
        decimal? smallSpecialOfferPrice,
        decimal? mediumPrice,
        decimal? mediumSpecialOfferPrice,
        decimal? largePrice,
        decimal? largeSpecialOfferPrice,
        bool? isActive,
        bool? isOrderable)
    {
        ValidateOptionalMoney(price, "Price");
        ValidateOptionalMoney(specialOfferPrice, "Special offer price");
        ValidateOptionalMoney(smallPrice, "Small price");
        ValidateOptionalMoney(smallSpecialOfferPrice, "Small special offer price");
        ValidateOptionalMoney(mediumPrice, "Medium price");
        ValidateOptionalMoney(mediumSpecialOfferPrice, "Medium special offer price");
        ValidateOptionalMoney(largePrice, "Large price");
        ValidateOptionalMoney(largeSpecialOfferPrice, "Large special offer price");

        if (purchasePrice is { } pCost && pCost < 0)
        {
            throw new DomainException("قیمت خرید آیتم نمی‌تواند منفی باشد.");
        }

        SmallPrice = smallPrice;
        SmallSpecialOfferPrice = smallSpecialOfferPrice;
        MediumPrice = mediumPrice;
        MediumSpecialOfferPrice = mediumSpecialOfferPrice;
        LargePrice = largePrice;
        LargeSpecialOfferPrice = largeSpecialOfferPrice;

        var hasSizePrice = smallPrice.HasValue || mediumPrice.HasValue || largePrice.HasValue;
        Price = price is > 0 ? price.Value : (mediumPrice ?? smallPrice ?? largePrice ?? 0m);
        SpecialOfferPrice = specialOfferPrice ?? mediumSpecialOfferPrice ?? smallSpecialOfferPrice ?? largeSpecialOfferPrice;
        PurchasePrice = purchasePrice;

        if (isActive.HasValue)
        {
            IsActive = isActive.Value;
        }

        var hasAnyPrice = hasSizePrice || Price > 0 || SpecialOfferPrice is > 0;
        if (isOrderable.HasValue)
        {
            IsOrderable = isOrderable.Value && hasAnyPrice;
        }
        else if (!hasAnyPrice)
        {
            IsOrderable = false;
        }
    }

    public void SetMarkupPercent(decimal? markupPercent)
    {
        if (markupPercent is { } value && value < 0)
        {
            throw new DomainException("Menu item markup percent must be greater than or equal to zero.");
        }

        MarkupPercent = markupPercent;
    }

    public void UpdateRecipeDescription(string? recipeDescription)
    {
        RecipeDescription = string.IsNullOrWhiteSpace(recipeDescription) ? null : recipeDescription.Trim();
    }

    public void Update(
        Guid categoryId,
        string persianName,
        string englishName,
        string description,
        string? imageUrl,
        IEnumerable<string> galleryImageUrls,
        decimal? specialOfferPrice,
        decimal taxPercent,
        bool isOrderable,
        int? preparingDurationMinutes,
        int? calories,
        IEnumerable<string> allergens,
        string? volume,
        decimal? smallPrice,
        decimal? smallSpecialOfferPrice,
        string? smallVolume,
        string? smallName,
        decimal? mediumPrice,
        decimal? mediumSpecialOfferPrice,
        string? mediumVolume,
        string? mediumName,
        decimal? largePrice,
        decimal? largeSpecialOfferPrice,
        string? largeVolume,
        string? largeName,
        IEnumerable<string> tags,
        string? badge,
        bool featured,
        string accent,
        string shortLabel,
        int displayOrder,
        bool isActive,
        decimal? price = null)
    {
        if (categoryId == Guid.Empty)
        {
            throw new DomainException("Menu item category is required.");
        }

        if (string.IsNullOrWhiteSpace(persianName))
        {
            throw new DomainException("Menu item Persian name is required.");
        }

        ValidateTextLength(smallName, "Small size name", 60);
        ValidateTextLength(mediumName, "Medium size name", 60);
        ValidateTextLength(largeName, "Large size name", 60);

        ValidateTextLength(englishName, "English name", 200);
        ValidateTextLength(description, "Description", 1000);

        ValidateOptionalMoney(specialOfferPrice, "Special offer price");
        ValidateOptionalMoney(smallPrice, "Small price");
        ValidateOptionalMoney(smallSpecialOfferPrice, "Small special offer price");
        ValidateOptionalMoney(mediumPrice, "Medium price");
        ValidateOptionalMoney(mediumSpecialOfferPrice, "Medium special offer price");
        ValidateOptionalMoney(largePrice, "Large price");
        ValidateOptionalMoney(largeSpecialOfferPrice, "Large special offer price");

        if (taxPercent < 0)
        {
            throw new DomainException("Menu item tax percent must be greater than or equal to zero.");
        }

        if (preparingDurationMinutes < 0)
        {
            throw new DomainException("Preparing duration must be greater than or equal to zero.");
        }

        if (calories < 0)
        {
            throw new DomainException("Calories must be greater than or equal to zero.");
        }

        var hasSizePrice = smallPrice.HasValue || mediumPrice.HasValue || largePrice.HasValue;
        var effectiveSpecialOfferPrice = specialOfferPrice ?? mediumSpecialOfferPrice ?? smallSpecialOfferPrice ?? largeSpecialOfferPrice;

        // A price is optional at definition time (an item can be drafted with
        // just a name and priced later) — but an item without any usable price
        // must never be orderable, otherwise it could be ordered for free.
        // A positive special-offer price is a usable price too (OrderPricing
        // falls back to SpecialOfferPrice when no regular price is present).
        var hasAnyPrice = hasSizePrice || price is > 0 || effectiveSpecialOfferPrice is > 0;

        CategoryId = categoryId;
        PersianName = persianName.Trim();
        EnglishName = englishName.Trim();
        Name = PersianName;
        Description = description.Trim();
        ImageUrl = NormalizeOptionalText(imageUrl);
        GalleryImageUrls = NormalizeList(galleryImageUrls);
        SmallPrice = smallPrice;
        SmallSpecialOfferPrice = smallSpecialOfferPrice;
        SmallVolume = NormalizeOptionalText(smallVolume);
        SmallName = NormalizeOptionalText(smallName);
        MediumPrice = mediumPrice;
        MediumSpecialOfferPrice = mediumSpecialOfferPrice;
        MediumVolume = NormalizeOptionalText(mediumVolume);
        MediumName = NormalizeOptionalText(mediumName);
        LargePrice = largePrice;
        LargeSpecialOfferPrice = largeSpecialOfferPrice;
        LargeVolume = NormalizeOptionalText(largeVolume);
        LargeName = NormalizeOptionalText(largeName);
        // Base price wins when provided (variant-less items like espresso);
        // otherwise it is derived from the priced sizes like before.
        Price = price is > 0 ? price.Value : (mediumPrice ?? smallPrice ?? largePrice ?? 0);
        SpecialOfferPrice = effectiveSpecialOfferPrice;
        TaxPercent = taxPercent;
        IsOrderable = isOrderable && hasAnyPrice;
        PreparingDurationMinutes = preparingDurationMinutes;
        Calories = calories;
        Allergens = NormalizeList(allergens);
        Volume = NormalizeOptionalText(volume);
        Tags = NormalizeList(tags);
        Badge = string.IsNullOrWhiteSpace(badge) ? null : badge.Trim();
        Featured = featured;
        Accent = string.IsNullOrWhiteSpace(accent) ? DefaultAccent : accent.Trim();
        ShortLabel = string.IsNullOrWhiteSpace(shortLabel) ? PersianName[..Math.Min(2, PersianName.Length)] : shortLabel.Trim();
        DisplayOrder = displayOrder;
        IsActive = isActive;
    }

    private static void ValidateOptionalMoney(decimal? value, string fieldName)
    {
        if (value < 0)
        {
            throw new DomainException($"{fieldName} must be greater than or equal to zero.");
        }
    }

    private static void ValidateTextLength(string? value, string fieldName, int maxLength)
    {
        string? trimmed = NormalizeOptionalText(value);
        if (trimmed is { Length: > 0 } text && text.Length > maxLength)
        {
            throw new DomainException($"{fieldName} must not exceed {maxLength} characters.");
        }
    }

    private static string? NormalizeOptionalText(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private static string[] NormalizeList(IEnumerable<string> values)
    {
        return values
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}
