using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Domain.Entities;

namespace Sugarista.Api.Controllers;

/// <summary>
/// Read-only service-to-service endpoint exposing true product BOM/COGS costs
/// for the Sugarista Smart Pricing app. Protected by <see cref="Auth.PricingSyncKeyMiddleware"/>
/// (<c>X-Pricing-Key</c> header). Contains zero customer, order, or admin PII data.
/// </summary>
[AllowAnonymous]
[ApiController]
[Route("api/pricing-sync")]
[EnableRateLimiting("checkout")]
public class PricingSyncController : ControllerBase
{
    private readonly IApplicationDbContext _dbContext;

    public PricingSyncController(IApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    [HttpGet("costs")]
    public async Task<ActionResult<PricingSyncCostsResponseDto>> GetCosts(
        [FromQuery] bool includeHidden = false,
        CancellationToken cancellationToken = default)
    {
        var query = _dbContext.MenuItems
            .AsNoTracking()
            .Include(m => m.Category)
            .AsQueryable();

        if (!includeHidden)
        {
            query = query.Where(m => m.ShowInPublicMenu && m.Category.ShowInPublicMenu);
        }

        var items = await query
            .OrderBy(m => m.Category.DisplayOrder)
            .ThenBy(m => m.DisplayOrder)
            .ThenBy(m => m.PersianName)
            .ToListAsync(cancellationToken);

        var allIngredients = await _dbContext.Ingredients
            .AsNoTracking()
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

        // Pre-compute base unit cost of every MenuItem (including hidden side components)
        var allMenuItemsForBase = includeHidden
            ? items
            : await _dbContext.MenuItems.AsNoTracking().ToListAsync(cancellationToken);

        var baseMenuUnitCost = new Dictionary<Guid, decimal>(allMenuItemsForBase.Count);
        foreach (var m in allMenuItemsForBase)
        {
            var rCost = recipesByMenu.TryGetValue(m.Id, out var rLines)
                ? rLines.Sum(r => ingMap.TryGetValue(r.IngredientId, out var ing) ? r.Quantity * ing.UnitCost : 0m)
                : 0m;
            baseMenuUnitCost[m.Id] = Math.Round(
                rCost > 0m ? rCost : (m.PurchasePrice ?? 0m),
                2,
                MidpointRounding.AwayFromZero);
        }

        var rows = new List<PricingSyncItemDto>(items.Count);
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

            var dineInPack = ComputePackagingCost(pLines.Where(p => !p.ApplyOnTakeAwayOnly).ToList(), ingMap);
            var takeAwayPack = ComputePackagingCost(pLines, ingMap);

            var dineInTotal = Math.Round(dineInRecipe + dineInSide + dineInPack, 0, MidpointRounding.AwayFromZero);
            var takeAwayTotal = Math.Round(takeAwayRecipe + takeAwaySide + takeAwayPack, 0, MidpointRounding.AwayFromZero);
            var hasCostProfile = rLines.Count > 0 || sLines.Count > 0 || pLines.Count > 0 || (m.PurchasePrice is > 0m);

            rows.Add(new PricingSyncItemDto(
                MenuItemId: m.Id,
                Name: m.PersianName,
                EnglishName: m.EnglishName,
                CategoryName: m.Category?.Name ?? "سایر",
                IsActive: m.IsActive,
                ShowInPublicMenu: m.ShowInPublicMenu && (m.Category == null || m.Category.ShowInPublicMenu),
                Currency: "TOMAN",
                SellingPrice: Math.Round(sellingPrice, 0, MidpointRounding.AwayFromZero),
                PurchasePrice: m.PurchasePrice.HasValue ? Math.Round(m.PurchasePrice.Value, 0, MidpointRounding.AwayFromZero) : null,
                DineInTotalCost: dineInTotal,
                DineInRecipeCost: Math.Round(dineInRecipe, 0, MidpointRounding.AwayFromZero),
                DineInSideCost: Math.Round(dineInSide, 0, MidpointRounding.AwayFromZero),
                DineInPackagingCost: Math.Round(dineInPack, 0, MidpointRounding.AwayFromZero),
                TakeAwayTotalCost: takeAwayTotal,
                TakeAwayRecipeCost: Math.Round(takeAwayRecipe, 0, MidpointRounding.AwayFromZero),
                TakeAwaySideCost: Math.Round(takeAwaySide, 0, MidpointRounding.AwayFromZero),
                TakeAwayPackagingCost: Math.Round(takeAwayPack, 0, MidpointRounding.AwayFromZero),
                HasCostProfile: hasCostProfile));
        }

        return Ok(new PricingSyncCostsResponseDto(
            GeneratedAtUtc: DateTime.UtcNow,
            Currency: "TOMAN",
            TotalItems: rows.Count,
            ProfiledItemsCount: rows.Count(r => r.HasCostProfile),
            Items: rows));
    }

    private static decimal ComputePackagingCost(
        IReadOnlyList<MenuItemPackaging> lines,
        IReadOnlyDictionary<Guid, Ingredient> ingMap)
    {
        if (lines.Count == 0) return 0m;

        decimal LineCost(MenuItemPackaging p) =>
            ingMap.TryGetValue(p.IngredientId, out var ing) ? p.Quantity * ing.UnitCost : 0m;

        var generalCost = lines
            .Where(p => string.IsNullOrWhiteSpace(p.VariantSizeKey) && !p.MenuItemOptionId.HasValue)
            .Sum(LineCost);

        var sizeGroups = lines
            .Where(p => !string.IsNullOrWhiteSpace(p.VariantSizeKey) && !p.MenuItemOptionId.HasValue)
            .GroupBy(p => p.VariantSizeKey!.Trim().ToLowerInvariant())
            .Select(g => g.Sum(LineCost))
            .ToList();
        var sizeCost = sizeGroups.Count > 0 ? sizeGroups.Max() : 0m;

        var optionGroups = lines
            .Where(p => p.MenuItemOptionId.HasValue)
            .GroupBy(p => p.MenuItemOptionId!.Value)
            .Select(g => g.Sum(LineCost))
            .ToList();
        var optionCost = optionGroups.Count > 0 ? optionGroups.Max() : 0m;

        return generalCost + sizeCost + optionCost;
    }
}

public record PricingSyncCostsResponseDto(
    DateTime GeneratedAtUtc,
    string Currency,
    int TotalItems,
    int ProfiledItemsCount,
    IReadOnlyList<PricingSyncItemDto> Items);

public record PricingSyncItemDto(
    Guid MenuItemId,
    string Name,
    string? EnglishName,
    string CategoryName,
    bool IsActive,
    bool ShowInPublicMenu,
    string Currency,
    decimal SellingPrice,
    decimal? PurchasePrice,
    decimal DineInTotalCost,
    decimal DineInRecipeCost,
    decimal DineInSideCost,
    decimal DineInPackagingCost,
    decimal TakeAwayTotalCost,
    decimal TakeAwayRecipeCost,
    decimal TakeAwaySideCost,
    decimal TakeAwayPackagingCost,
    bool HasCostProfile);
