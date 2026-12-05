using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Sugarista.Api.Authorization;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.MenuItems.Services;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Api.Controllers;

/// <summary>
/// Admin-only per-item packaging cost assignment & financial breakdown report:
/// lets management assign exact packaging lines to each menu item and inspect
/// precisely how much of each product's selling price goes to raw ingredients vs. packaging.
/// </summary>
[Authorize]
[Route("api/admin/menu-items")]
public class AdminMenuItemPackagingController : ApiControllerBase
{
    private readonly IApplicationDbContext _dbContext;

    public AdminMenuItemPackagingController(IApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    [HttpGet("{menuItemId:guid}/packaging")]
    [RequireAnyPermission(AdminPermissions.MenuItems.View, AdminPermissions.Accounting.View)]
    public async Task<ActionResult<MenuItemPackagingDetailDto>> GetForMenuItem(
        Guid menuItemId,
        CancellationToken cancellationToken = default)
    {
        var item = await _dbContext.MenuItems
            .AsNoTracking()
            .Include(m => m.Category)
            .Include(m => m.RecipeItems)
            .ThenInclude(r => r.Ingredient)
            .FirstOrDefaultAsync(m => m.Id == menuItemId, cancellationToken);

        if (item is null)
        {
            return NotFound(new { message = "آیتم منو پیدا نشد." });
        }

        var lines = await _dbContext.MenuItemPackagings
            .AsNoTracking()
            .Include(p => p.Ingredient)
            .Where(p => p.MenuItemId == menuItemId)
            .OrderBy(p => p.Ingredient.DisplayOrder)
            .ThenBy(p => p.Ingredient.PersianName)
            .ToListAsync(cancellationToken);

        return Ok(BuildDetailDto(item, lines));
    }

    [HttpPut("{menuItemId:guid}/packaging")]
    [RequirePermission(AdminPermissions.MenuItems.Update)]
    public async Task<ActionResult<MenuItemPackagingDetailDto>> ReplaceForMenuItem(
        Guid menuItemId,
        [FromBody] ReplaceMenuItemPackagingRequest request,
        CancellationToken cancellationToken = default)
    {
        var item = await _dbContext.MenuItems
            .Include(m => m.Category)
            .Include(m => m.RecipeItems)
            .ThenInclude(r => r.Ingredient)
            .FirstOrDefaultAsync(m => m.Id == menuItemId, cancellationToken);

        if (item is null)
        {
            return NotFound(new { message = "آیتم منو پیدا نشد." });
        }

        var incoming = (request.Lines ?? [])
            .Where(l => l.IngredientId != Guid.Empty && l.Quantity > 0m)
            .GroupBy(l => l.IngredientId)
            .Select(g => new
            {
                IngredientId = g.Key,
                Quantity = g.Sum(x => x.Quantity),
                Note = g.Select(x => x.Note).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n))
            })
            .ToList();

        if (incoming.Count > 0)
        {
            var ids = incoming.Select(x => x.IngredientId).ToList();
            var packagingIngredients = await _dbContext.Ingredients
                .AsNoTracking()
                .Where(i => ids.Contains(i.Id))
                .ToDictionaryAsync(i => i.Id, cancellationToken);

            foreach (var line in incoming)
            {
                if (!packagingIngredients.TryGetValue(line.IngredientId, out var ing))
                {
                    return BadRequest(new { message = "یکی از اقلام بسته‌بندی انتخاب‌شده یافت نشد." });
                }

                if (!string.Equals(ing.Kind, "packaging", StringComparison.OrdinalIgnoreCase))
                {
                    return BadRequest(new { message = $"قلم «{ing.PersianName}» از نوع بسته‌بندی نیست." });
                }
            }
        }

        try
        {
            var existing = await _dbContext.MenuItemPackagings
                .Where(p => p.MenuItemId == menuItemId)
                .ToListAsync(cancellationToken);

            if (existing.Count > 0)
            {
                _dbContext.MenuItemPackagings.RemoveRange(existing);
            }

            foreach (var line in incoming)
            {
                _dbContext.MenuItemPackagings.Add(
                    new MenuItemPackaging(menuItemId, line.IngredientId, line.Quantity, line.Note));
            }

            await _dbContext.SaveChangesAsync(cancellationToken);

            var saved = await _dbContext.MenuItemPackagings
                .AsNoTracking()
                .Include(p => p.Ingredient)
                .Where(p => p.MenuItemId == menuItemId)
                .OrderBy(p => p.Ingredient.DisplayOrder)
                .ThenBy(p => p.Ingredient.PersianName)
                .ToListAsync(cancellationToken);

            return Ok(BuildDetailDto(item, saved));
        }
        catch (DomainException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("packaging-report")]
    [RequireAnyPermission(AdminPermissions.MenuItems.View, AdminPermissions.Accounting.View)]
    public async Task<ActionResult<MenuItemPackagingReportDto>> GetPackagingReport(
        CancellationToken cancellationToken = default)
    {
        var items = await _dbContext.MenuItems
            .AsNoTracking()
            .Include(m => m.Category)
            .Include(m => m.RecipeItems)
            .ThenInclude(r => r.Ingredient)
            .OrderBy(m => m.DisplayOrder)
            .ThenBy(m => m.PersianName)
            .ToListAsync(cancellationToken);

        var allPackagings = await _dbContext.MenuItemPackagings
            .AsNoTracking()
            .Include(p => p.Ingredient)
            .OrderBy(p => p.Ingredient.DisplayOrder)
            .ThenBy(p => p.Ingredient.PersianName)
            .ToListAsync(cancellationToken);

        var byMenuItem = allPackagings
            .GroupBy(p => p.MenuItemId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var rows = items
            .Select(item => BuildDetailDto(item, byMenuItem.TryGetValue(item.Id, out var list) ? list : []))
            .ToList();

        var assignedRows = rows.Where(r => r.Lines.Count > 0).ToList();
        var avgShareOfPrice = assignedRows.Count > 0
            ? Math.Round(assignedRows.Average(r => r.PackagingPercentOfPrice), 2, MidpointRounding.AwayFromZero)
            : 0m;
        var highest = assignedRows
            .OrderByDescending(r => r.PackagingCost)
            .FirstOrDefault();

        return Ok(new MenuItemPackagingReportDto(
            TotalMenuItems: rows.Count,
            ItemsWithPackagingCount: assignedRows.Count,
            AveragePackagingSharePercent: avgShareOfPrice,
            HighestPackagingItemName: highest?.PersianName ?? string.Empty,
            HighestPackagingCost: highest?.PackagingCost ?? 0m,
            Items: rows));
    }

    private static MenuItemPackagingDetailDto BuildDetailDto(MenuItem item, IReadOnlyList<MenuItemPackaging> packagings)
    {
        var sellingPrice = item.MediumPrice ?? item.SmallPrice ?? item.LargePrice ?? item.SpecialOfferPrice ?? item.Price;
        var recipeCost = MenuPricingService.ComputeCostPerServing(item);
        var ingredientCost = Math.Round(
            recipeCost > 0m ? recipeCost : (item.PurchasePrice ?? 0m),
            2,
            MidpointRounding.AwayFromZero);

        var lineDtos = packagings
            .Select(p =>
            {
                var unitCost = p.Ingredient?.UnitCost ?? 0m;
                var lineCost = Math.Round(p.Quantity * unitCost, 2, MidpointRounding.AwayFromZero);
                return new MenuItemPackagingLineDto(
                    Id: p.Id,
                    IngredientId: p.IngredientId,
                    PersianName: p.Ingredient?.PersianName ?? string.Empty,
                    Unit: p.Ingredient?.Unit ?? "pieces",
                    UnitCost: unitCost,
                    Quantity: p.Quantity,
                    LineCost: lineCost,
                    Note: p.Note);
            })
            .ToList();

        var packagingCost = Math.Round(lineDtos.Sum(l => l.LineCost), 2, MidpointRounding.AwayFromZero);
        var totalCost = Math.Round(ingredientCost + packagingCost, 2, MidpointRounding.AwayFromZero);
        var grossProfit = Math.Round(sellingPrice - totalCost, 2, MidpointRounding.AwayFromZero);

        var packagingPctOfPrice = sellingPrice > 0m
            ? Math.Round(packagingCost / sellingPrice * 100m, 2, MidpointRounding.AwayFromZero)
            : 0m;
        var ingredientPctOfPrice = sellingPrice > 0m
            ? Math.Round(ingredientCost / sellingPrice * 100m, 2, MidpointRounding.AwayFromZero)
            : 0m;
        var packagingPctOfCost = totalCost > 0m
            ? Math.Round(packagingCost / totalCost * 100m, 2, MidpointRounding.AwayFromZero)
            : 0m;
        var grossMarginPct = sellingPrice > 0m
            ? Math.Round(grossProfit / sellingPrice * 100m, 2, MidpointRounding.AwayFromZero)
            : 0m;

        return new MenuItemPackagingDetailDto(
            MenuItemId: item.Id,
            PersianName: item.PersianName,
            CategoryName: item.Category?.Name ?? string.Empty,
            IsActive: item.IsActive,
            SellingPrice: sellingPrice,
            IngredientCost: ingredientCost,
            PackagingCost: packagingCost,
            TotalCost: totalCost,
            GrossProfit: grossProfit,
            PackagingPercentOfPrice: packagingPctOfPrice,
            IngredientPercentOfPrice: ingredientPctOfPrice,
            PackagingPercentOfCost: packagingPctOfCost,
            GrossMarginPercent: grossMarginPct,
            Lines: lineDtos);
    }
}

public record ReplaceMenuItemPackagingRequest(
    IReadOnlyList<MenuItemPackagingLineInput> Lines);

public record MenuItemPackagingLineInput(
    Guid IngredientId,
    decimal Quantity,
    string? Note = null);

public record MenuItemPackagingLineDto(
    Guid Id,
    Guid IngredientId,
    string PersianName,
    string Unit,
    decimal UnitCost,
    decimal Quantity,
    decimal LineCost,
    string? Note);

public record MenuItemPackagingDetailDto(
    Guid MenuItemId,
    string PersianName,
    string CategoryName,
    bool IsActive,
    decimal SellingPrice,
    decimal IngredientCost,
    decimal PackagingCost,
    decimal TotalCost,
    decimal GrossProfit,
    decimal PackagingPercentOfPrice,
    decimal IngredientPercentOfPrice,
    decimal PackagingPercentOfCost,
    decimal GrossMarginPercent,
    IReadOnlyList<MenuItemPackagingLineDto> Lines);

public record MenuItemPackagingReportDto(
    int TotalMenuItems,
    int ItemsWithPackagingCount,
    decimal AveragePackagingSharePercent,
    string HighestPackagingItemName,
    decimal HighestPackagingCost,
    IReadOnlyList<MenuItemPackagingDetailDto> Items);
