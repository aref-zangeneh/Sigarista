using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Sugarista.Api.Authorization;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;

namespace Sugarista.Api.Controllers;

/// <summary>
/// Unified Cost Control &amp; True Product BOM (Bill of Materials) controller:
/// computes exact Dine-In vs. Take-Away cost &amp; profit per product combining:
/// 1. Recipes (Ingredients with All / DineInOnly / TakeAwayOnly scope) or PurchasePrice
/// 2. Side / Accompanying items (hidden or active MenuItems like side cookies / water, or Ingredients)
/// 3. Product-level Packagings (MenuItemPackagings synced with Smart Packaging)
/// </summary>
[Authorize]
[Route("api/admin/cost-control")]
public class AdminCostControlController : ApiControllerBase
{
    private readonly IApplicationDbContext _dbContext;
    private readonly ICurrentUserService _currentUserService;

    public AdminCostControlController(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUserService)
    {
        _dbContext = dbContext;
        _currentUserService = currentUserService;
    }

    [HttpGet("board")]
    [RequireAnyPermission(AdminPermissions.CostDashboard.View, AdminPermissions.MenuItems.View, AdminPermissions.Accounting.View)]
    public async Task<ActionResult<CostControlBoardDto>> GetBoard(CancellationToken cancellationToken = default)
    {
        var items = await _dbContext.MenuItems
            .AsNoTracking()
            .Include(m => m.Category)
            .OrderBy(m => m.Category.DisplayOrder)
            .ThenBy(m => m.DisplayOrder)
            .ThenBy(m => m.PersianName)
            .ToListAsync(cancellationToken);

        var allIngredients = await _dbContext.Ingredients
            .AsNoTracking()
            .OrderBy(i => i.DisplayOrder)
            .ThenBy(i => i.PersianName)
            .ToListAsync(cancellationToken);

        var allRecipes = await _dbContext.RecipeItems
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        var allPackagings = await _dbContext.MenuItemPackagings
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        var allSides = await _dbContext.MenuItemSideComponents
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        var ingMap = allIngredients.ToDictionary(i => i.Id);
        var recipesByMenu = allRecipes.GroupBy(r => r.MenuItemId).ToDictionary(g => g.Key, g => g.ToList());
        var packsByMenu = allPackagings.GroupBy(p => p.MenuItemId).ToDictionary(g => g.Key, g => g.ToList());
        var sidesByMenu = allSides.GroupBy(s => s.MenuItemId).ToDictionary(g => g.Key, g => g.ToList());

        // Pre-compute base unit cost of each MenuItem (for hidden side MenuItems like side cookie / bottled water)
        var baseMenuUnitCost = new Dictionary<Guid, decimal>(items.Count);
        foreach (var m in items)
        {
            var rCost = recipesByMenu.TryGetValue(m.Id, out var rLines)
                ? rLines.Sum(r => ingMap.TryGetValue(r.IngredientId, out var ing) ? r.Quantity * ing.UnitCost : 0m)
                : 0m;
            baseMenuUnitCost[m.Id] = Math.Round(
                rCost > 0m ? rCost : (m.PurchasePrice ?? 0m),
                2,
                MidpointRounding.AwayFromZero);
        }

        var rows = new List<CostControlItemRowDto>(items.Count);

        foreach (var m in items)
        {
            var sellingPrice = m.MediumPrice ?? m.SmallPrice ?? m.LargePrice ?? m.Price;
            var rLines = recipesByMenu.GetValueOrDefault(m.Id) ?? [];
            var pLines = (packsByMenu.GetValueOrDefault(m.Id) ?? []).Where(p => p.IsActive).ToList();
            var sLines = (sidesByMenu.GetValueOrDefault(m.Id) ?? []).Where(s => s.IsActive).ToList();

            decimal dineInRecipe = rLines
                .Where(r => r.ServiceScope is CostServiceScope.All or CostServiceScope.DineInOnly)
                .Sum(r => ingMap.TryGetValue(r.IngredientId, out var ing) ? r.Quantity * ing.UnitCost : 0m);
            decimal takeAwayRecipe = rLines
                .Where(r => r.ServiceScope is CostServiceScope.All or CostServiceScope.TakeAwayOnly)
                .Sum(r => ingMap.TryGetValue(r.IngredientId, out var ing) ? r.Quantity * ing.UnitCost : 0m);

            if (rLines.Count == 0 && m.PurchasePrice is > 0m)
            {
                dineInRecipe = m.PurchasePrice.Value;
                takeAwayRecipe = m.PurchasePrice.Value;
            }

            decimal dineInSide = 0m;
            decimal takeAwaySide = 0m;
            foreach (var side in sLines)
            {
                var unitCost = side.ComponentMenuItemId.HasValue
                    ? baseMenuUnitCost.GetValueOrDefault(side.ComponentMenuItemId.Value, 0m)
                    : (side.IngredientId.HasValue && ingMap.TryGetValue(side.IngredientId.Value, out var ing) ? ing.UnitCost : 0m);
                var lineCost = unitCost * side.Quantity;

                if (side.ServiceScope is CostServiceScope.All or CostServiceScope.DineInOnly)
                    dineInSide += lineCost;
                if (side.ServiceScope is CostServiceScope.All or CostServiceScope.TakeAwayOnly)
                    takeAwaySide += lineCost;
            }

            decimal dineInPack = ComputeBoardPackagingCost(pLines.Where(p => !p.ApplyOnTakeAwayOnly).ToList(), ingMap);
            decimal takeAwayPack = ComputeBoardPackagingCost(pLines, ingMap);

            var dineInTotal = Math.Round(dineInRecipe + dineInSide + dineInPack, 0, MidpointRounding.AwayFromZero);
            var takeAwayTotal = Math.Round(takeAwayRecipe + takeAwaySide + takeAwayPack, 0, MidpointRounding.AwayFromZero);
            var dineInProfit = Math.Round(sellingPrice - dineInTotal, 0, MidpointRounding.AwayFromZero);
            var takeAwayProfit = Math.Round(sellingPrice - takeAwayTotal, 0, MidpointRounding.AwayFromZero);
            var dineInMargin = sellingPrice > 0m ? Math.Round(dineInProfit * 100m / sellingPrice, 1) : 0m;
            var takeAwayMargin = sellingPrice > 0m ? Math.Round(takeAwayProfit * 100m / sellingPrice, 1) : 0m;

            var hasBom = rLines.Count > 0 || sLines.Count > 0 || pLines.Count > 0 || (m.PurchasePrice is > 0m);

            rows.Add(new CostControlItemRowDto(
                MenuItemId: m.Id,
                PersianName: m.PersianName,
                EnglishName: m.EnglishName,
                CategoryId: m.CategoryId,
                CategoryName: m.Category?.Name ?? "سایر",
                IsActive: m.IsActive,
                ShowInPublicMenu: m.ShowInPublicMenu && (m.Category == null || m.Category.ShowInPublicMenu),
                SellingPrice: sellingPrice,
                PurchasePrice: m.PurchasePrice,
                DineInRecipeCost: Math.Round(dineInRecipe, 0),
                DineInSideCost: Math.Round(dineInSide, 0),
                DineInPackagingCost: Math.Round(dineInPack, 0),
                DineInTotalCost: dineInTotal,
                DineInProfit: dineInProfit,
                DineInMarginPercent: dineInMargin,
                TakeAwayRecipeCost: Math.Round(takeAwayRecipe, 0),
                TakeAwaySideCost: Math.Round(takeAwaySide, 0),
                TakeAwayPackagingCost: Math.Round(takeAwayPack, 0),
                TakeAwayTotalCost: takeAwayTotal,
                TakeAwayProfit: takeAwayProfit,
                TakeAwayMarginPercent: takeAwayMargin,
                RecipeCount: rLines.Count,
                SideCount: sLines.Count,
                PackagingCount: pLines.Count,
                HasCostProfile: hasBom));
        }

        var profiled = rows.Where(r => r.HasCostProfile && r.SellingPrice > 0m && r.ShowInPublicMenu).ToList();
        var avgDineInMargin = profiled.Count > 0 ? Math.Round(profiled.Average(r => r.DineInMarginPercent), 1) : 0m;
        var avgTakeAwayMargin = profiled.Count > 0 ? Math.Round(profiled.Average(r => r.TakeAwayMarginPercent), 1) : 0m;
        var lowMarginCount = profiled.Count(r => r.TakeAwayMarginPercent < 40m || r.DineInMarginPercent < 40m);

        var pickerIngredients = allIngredients
            .Where(i => i.IsActive && !string.Equals(i.Kind, "packaging", StringComparison.OrdinalIgnoreCase))
            .Select(i => new CostPickerOptionDto(i.Id, i.PersianName, i.Unit, i.UnitCost, "ingredient", false))
            .ToList();

        var pickerPackagings = allIngredients
            .Where(i => i.IsActive && string.Equals(i.Kind, "packaging", StringComparison.OrdinalIgnoreCase))
            .Select(i => new CostPickerOptionDto(i.Id, i.PersianName, i.Unit, i.UnitCost, "packaging", false))
            .ToList();

        var pickerMenuItems = items
            .Select(m => new CostPickerOptionDto(
                m.Id,
                m.PersianName,
                "عدد",
                baseMenuUnitCost.GetValueOrDefault(m.Id, 0m),
                "menuItem",
                !(m.ShowInPublicMenu && (m.Category == null || m.Category.ShowInPublicMenu))))
            .ToList();

        return Ok(new CostControlBoardDto(
            TotalItems: rows.Count,
            ProfiledItemsCount: rows.Count(r => r.HasCostProfile),
            AvgDineInMarginPercent: avgDineInMargin,
            AvgTakeAwayMarginPercent: avgTakeAwayMargin,
            LowMarginItemsCount: lowMarginCount,
            Items: rows,
            IngredientOptions: pickerIngredients,
            PackagingOptions: pickerPackagings,
            MenuItemOptions: pickerMenuItems));
    }

    [HttpGet("items/{menuItemId:guid}/bom")]
    [RequireAnyPermission(AdminPermissions.CostDashboard.View, AdminPermissions.MenuItems.View)]
    public async Task<ActionResult<ProductBomDetailDto>> GetItemBom(
        Guid menuItemId,
        CancellationToken cancellationToken = default)
    {
        var item = await _dbContext.MenuItems
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.Id == menuItemId, cancellationToken);
        if (item is null) return NotFound(new { message = "آیتم منو پیدا نشد." });

        var recipes = await _dbContext.RecipeItems
            .AsNoTracking()
            .Where(r => r.MenuItemId == menuItemId)
            .Select(r => new BomRecipeLineDto(r.IngredientId, r.Quantity, r.ServiceScope.ToString(), r.PreparationNote, r.ShowToCustomer))
            .ToListAsync(cancellationToken);

        var sides = await _dbContext.MenuItemSideComponents
            .AsNoTracking()
            .Where(s => s.MenuItemId == menuItemId)
            .Select(s => new BomSideLineDto(
                s.ComponentMenuItemId.HasValue ? "menuItem" : "ingredient",
                s.ComponentMenuItemId ?? s.IngredientId ?? Guid.Empty,
                s.Quantity,
                s.ServiceScope.ToString(),
                s.Note,
                s.IsActive))
            .ToListAsync(cancellationToken);

        var packagings = await _dbContext.MenuItemPackagings
            .AsNoTracking()
            .Where(p => p.MenuItemId == menuItemId)
            .Select(p => new BomPackagingLineDto(
                p.IngredientId,
                p.Quantity,
                p.ApplyOnTakeAwayOnly,
                p.IsChargeable,
                p.CustomerPriceOverride,
                p.Note,
                p.IsActive,
                p.VariantSizeKey,
                p.MenuItemOptionId))
            .ToListAsync(cancellationToken);

        var optionGroups = await _dbContext.MenuItemOptionGroups
            .AsNoTracking()
            .Include(g => g.Options)
            .Where(g => g.MenuItemId == menuItemId)
            .OrderBy(g => g.DisplayOrder)
            .ToListAsync(cancellationToken);

        var availableVariants = BuildBomVariantChoices(item, optionGroups);

        return Ok(new ProductBomDetailDto(
            item.Id,
            item.PersianName,
            item.Price,
            item.PurchasePrice,
            recipes,
            sides,
            packagings,
            availableVariants));
    }

    private static decimal ComputeBoardPackagingCost(
        IReadOnlyList<MenuItemPackaging> lines,
        IReadOnlyDictionary<Guid, Ingredient> ingMap)
    {
        if (lines.Count == 0) return 0m;

        decimal LineCost(MenuItemPackaging p) =>
            ingMap.TryGetValue(p.IngredientId, out var ing) ? p.Quantity * ing.UnitCost : 0m;

        // General packagings always apply to every unit
        var generalCost = lines
            .Where(p => string.IsNullOrWhiteSpace(p.VariantSizeKey) && !p.MenuItemOptionId.HasValue)
            .Sum(LineCost);

        // Size-specific packagings are mutually exclusive per unit (e.g. 180ml cup vs 220ml cup) — take max, never sum both!
        var sizeGroups = lines
            .Where(p => !string.IsNullOrWhiteSpace(p.VariantSizeKey) && !p.MenuItemOptionId.HasValue)
            .GroupBy(p => p.VariantSizeKey!.Trim().ToLowerInvariant())
            .Select(g => g.Sum(LineCost))
            .ToList();
        var sizeCost = sizeGroups.Count > 0 ? sizeGroups.Max() : 0m;

        // Option-specific packagings (e.g. 180ml option vs 220ml option) — take max single option cost
        var optionGroups = lines
            .Where(p => p.MenuItemOptionId.HasValue)
            .GroupBy(p => p.MenuItemOptionId!.Value)
            .Select(g => g.Sum(LineCost))
            .ToList();
        var optionCost = optionGroups.Count > 0 ? optionGroups.Max() : 0m;

        return generalCost + sizeCost + optionCost;
    }

    private static IReadOnlyList<BomVariantChoiceDto> BuildBomVariantChoices(
        MenuItem item,
        IReadOnlyList<MenuItemOptionGroup> groups)
    {
        var list = new List<BomVariantChoiceDto>();
        if (item.SmallPrice.HasValue)
        {
            var name = !string.IsNullOrWhiteSpace(item.SmallName) ? item.SmallName : "کوچک";
            var vol = !string.IsNullOrWhiteSpace(item.SmallVolume) ? $" ({item.SmallVolume})" : string.Empty;
            list.Add(new BomVariantChoiceDto("size", "small", null, $"سایز: {name}{vol}", item.SmallPrice.Value, 0m));
        }
        if (item.MediumPrice.HasValue)
        {
            var name = !string.IsNullOrWhiteSpace(item.MediumName) ? item.MediumName : "متوسط";
            var vol = !string.IsNullOrWhiteSpace(item.MediumVolume) ? $" ({item.MediumVolume})" : string.Empty;
            list.Add(new BomVariantChoiceDto("size", "medium", null, $"سایز: {name}{vol}", item.MediumPrice.Value, 0m));
        }
        if (item.LargePrice.HasValue)
        {
            var name = !string.IsNullOrWhiteSpace(item.LargeName) ? item.LargeName : "بزرگ";
            var vol = !string.IsNullOrWhiteSpace(item.LargeVolume) ? $" ({item.LargeVolume})" : string.Empty;
            list.Add(new BomVariantChoiceDto("size", "large", null, $"سایز: {name}{vol}", item.LargePrice.Value, 0m));
        }

        foreach (var g in groups)
        {
            foreach (var opt in g.Options.Where(o => o.IsActive).OrderBy(o => o.DisplayOrder))
            {
                list.Add(new BomVariantChoiceDto(
                    "option",
                    null,
                    opt.Id,
                    $"آپشن: {g.PersianName} ← {opt.PersianName}",
                    null,
                    opt.PriceDelta));
            }
        }

        return list;
    }

    [HttpPut("items/{menuItemId:guid}/bom")]
    [RequireAnyPermission(AdminPermissions.CostDashboard.Update, AdminPermissions.MenuItems.Update)]
    public async Task<IActionResult> SaveItemBom(
        Guid menuItemId,
        [FromBody] SaveProductBomRequest request,
        CancellationToken cancellationToken = default)
    {
        var item = await _dbContext.MenuItems
            .FirstOrDefaultAsync(m => m.Id == menuItemId, cancellationToken);
        if (item is null) return NotFound(new { message = "آیتم منو پیدا نشد." });

        // 1. Update SellingPrice / PurchasePrice if edited
        var prevSale = item.Price;
        var prevPurchase = item.PurchasePrice;
        var nextSale = request.SellingPrice is > 0m ? request.SellingPrice.Value : item.Price;
        var nextPurchase = request.PurchasePrice;

        if (nextSale != prevSale || nextPurchase != prevPurchase)
        {
            item.ApplyQuickPricingAndAvailability(
                price: nextSale,
                specialOfferPrice: item.SpecialOfferPrice,
                purchasePrice: nextPurchase,
                smallPrice: item.SmallPrice,
                smallSpecialOfferPrice: item.SmallSpecialOfferPrice,
                mediumPrice: item.MediumPrice,
                mediumSpecialOfferPrice: item.MediumSpecialOfferPrice,
                largePrice: item.LargePrice,
                largeSpecialOfferPrice: item.LargeSpecialOfferPrice,
                isActive: null,
                isOrderable: null);

            _dbContext.MenuItemPriceHistories.Add(
                MenuItemPriceHistory.Create(
                    item.Id,
                    prevPurchase,
                    item.PurchasePrice,
                    prevSale,
                    item.Price,
                    MenuItemPriceHistory.SourceManualEdit,
                    "بروزرسانی از صفحه کاست کنترل و شناسنامه بهای تمام‌شده",
                    _currentUserService.UserId));
        }

        // 2. Replace RecipeItems (preserving ServiceScope)
        var existingRecipes = await _dbContext.RecipeItems
            .Where(r => r.MenuItemId == menuItemId)
            .ToListAsync(cancellationToken);
        _dbContext.RecipeItems.RemoveRange(existingRecipes);

        foreach (var r in (request.Recipes ?? []).Where(x => x.IngredientId != Guid.Empty && x.Quantity > 0m))
        {
            var scope = Enum.TryParse<CostServiceScope>(r.ServiceScope, true, out var parsed)
                ? parsed
                : CostServiceScope.All;
            _dbContext.RecipeItems.Add(new RecipeItem(
                menuItemId,
                r.IngredientId,
                r.Quantity,
                r.PreparationNote,
                r.ShowToCustomer,
                scope));
        }

        // 3. Replace MenuItemSideComponents
        var existingSides = await _dbContext.MenuItemSideComponents
            .Where(s => s.MenuItemId == menuItemId)
            .ToListAsync(cancellationToken);
        _dbContext.MenuItemSideComponents.RemoveRange(existingSides);

        foreach (var s in (request.Sides ?? []).Where(x => x.TargetId != Guid.Empty && x.Quantity > 0m))
        {
            var scope = Enum.TryParse<CostServiceScope>(s.ServiceScope, true, out var parsed)
                ? parsed
                : CostServiceScope.All;
            var isMenuItem = string.Equals(s.TargetType, "menuItem", StringComparison.OrdinalIgnoreCase);
            if (isMenuItem && s.TargetId == menuItemId) continue;

            _dbContext.MenuItemSideComponents.Add(new MenuItemSideComponent(
                menuItemId: menuItemId,
                componentMenuItemId: isMenuItem ? s.TargetId : null,
                ingredientId: isMenuItem ? null : s.TargetId,
                quantity: s.Quantity,
                serviceScope: scope,
                note: s.Note,
                isActive: s.IsActive));
        }

        // 4. Replace MenuItemPackagings
        var existingPacks = await _dbContext.MenuItemPackagings
            .Where(p => p.MenuItemId == menuItemId)
            .ToListAsync(cancellationToken);
        _dbContext.MenuItemPackagings.RemoveRange(existingPacks);

        foreach (var p in (request.Packagings ?? [])
            .Where(x => x.IngredientId != Guid.Empty && x.Quantity > 0m)
            .GroupBy(x => (x.IngredientId, (x.VariantSizeKey ?? string.Empty).Trim().ToLowerInvariant(), x.MenuItemOptionId))
            .Select(g => g.Last()))
        {
            _dbContext.MenuItemPackagings.Add(new MenuItemPackaging(
                menuItemId: menuItemId,
                ingredientId: p.IngredientId,
                quantity: p.Quantity,
                note: p.Note,
                customerPriceOverride: p.CustomerPriceOverride,
                isChargeable: p.IsChargeable,
                isDefault: true,
                isActive: p.IsActive,
                applyOnTakeAwayOnly: p.ApplyOnTakeAwayOnly,
                variantSizeKey: p.VariantSizeKey,
                menuItemOptionId: p.MenuItemOptionId));
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    public sealed record CostPickerOptionDto(
        Guid Id,
        string Name,
        string Unit,
        decimal UnitCost,
        string Kind,
        bool IsHiddenInPublicMenu);

    public sealed record CostControlItemRowDto(
        Guid MenuItemId,
        string PersianName,
        string EnglishName,
        Guid CategoryId,
        string CategoryName,
        bool IsActive,
        bool ShowInPublicMenu,
        decimal SellingPrice,
        decimal? PurchasePrice,
        decimal DineInRecipeCost,
        decimal DineInSideCost,
        decimal DineInPackagingCost,
        decimal DineInTotalCost,
        decimal DineInProfit,
        decimal DineInMarginPercent,
        decimal TakeAwayRecipeCost,
        decimal TakeAwaySideCost,
        decimal TakeAwayPackagingCost,
        decimal TakeAwayTotalCost,
        decimal TakeAwayProfit,
        decimal TakeAwayMarginPercent,
        int RecipeCount,
        int SideCount,
        int PackagingCount,
        bool HasCostProfile);

    public sealed record CostControlBoardDto(
        int TotalItems,
        int ProfiledItemsCount,
        decimal AvgDineInMarginPercent,
        decimal AvgTakeAwayMarginPercent,
        int LowMarginItemsCount,
        IReadOnlyList<CostControlItemRowDto> Items,
        IReadOnlyList<CostPickerOptionDto> IngredientOptions,
        IReadOnlyList<CostPickerOptionDto> PackagingOptions,
        IReadOnlyList<CostPickerOptionDto> MenuItemOptions);

    public sealed record BomRecipeLineDto(
        Guid IngredientId,
        decimal Quantity,
        string ServiceScope = "All",
        string? PreparationNote = null,
        bool ShowToCustomer = true);

    public sealed record BomSideLineDto(
        string TargetType,
        Guid TargetId,
        decimal Quantity,
        string ServiceScope = "All",
        string? Note = null,
        bool IsActive = true);

    public sealed record BomPackagingLineDto(
        Guid IngredientId,
        decimal Quantity,
        bool ApplyOnTakeAwayOnly = true,
        bool IsChargeable = true,
        decimal? CustomerPriceOverride = null,
        string? Note = null,
        bool IsActive = true,
        string? VariantSizeKey = null,
        Guid? MenuItemOptionId = null);

    public sealed record BomVariantChoiceDto(
        string Kind,
        string? VariantSizeKey,
        Guid? MenuItemOptionId,
        string Label,
        decimal? SellingPrice = null,
        decimal PriceDelta = 0m);

    public sealed record ProductBomDetailDto(
        Guid MenuItemId,
        string PersianName,
        decimal SellingPrice,
        decimal? PurchasePrice,
        IReadOnlyList<BomRecipeLineDto> Recipes,
        IReadOnlyList<BomSideLineDto> Sides,
        IReadOnlyList<BomPackagingLineDto> Packagings,
        IReadOnlyList<BomVariantChoiceDto>? AvailableVariants = null);

    public sealed record SaveProductBomRequest(
        decimal? SellingPrice,
        decimal? PurchasePrice,
        IReadOnlyList<BomRecipeLineDto>? Recipes,
        IReadOnlyList<BomSideLineDto>? Sides,
        IReadOnlyList<BomPackagingLineDto>? Packagings);
}
