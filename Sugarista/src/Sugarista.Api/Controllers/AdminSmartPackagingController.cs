using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Sugarista.Api.Authorization;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Packaging.Services;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Api.Controllers;

[Authorize]
[Route("api/admin/smart-packaging")]
public class AdminSmartPackagingController : ApiControllerBase
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private readonly IApplicationDbContext _dbContext;

    public AdminSmartPackagingController(IApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    // ═══════════════════════════════════════════════════════════════════════
    // 1. PACKAGING CATALOG
    // ═══════════════════════════════════════════════════════════════════════

    [HttpGet("catalog")]
    [RequireAnyPermission(AdminPermissions.Pos.View, AdminPermissions.MenuItems.View, AdminPermissions.Ingredients.View, AdminPermissions.DeliveryMethods.View)]
    public async Task<ActionResult<IReadOnlyList<PackagingCatalogDto>>> GetCatalog(
        [FromQuery] bool includeInactive = true,
        CancellationToken cancellationToken = default)
    {
        var query = _dbContext.Ingredients
            .AsNoTracking()
            .Where(i => i.Kind.ToLower() == "packaging");

        if (!includeInactive)
        {
            query = query.Where(i => i.IsActive);
        }

        var ingredients = await query
            .OrderBy(i => i.DisplayOrder)
            .ThenBy(i => i.PersianName)
            .ToListAsync(cancellationToken);

        var ids = ingredients.Select(i => i.Id).ToList();
        var profiles = await _dbContext.PackagingCatalogProfiles
            .AsNoTracking()
            .Where(p => ids.Contains(p.IngredientId))
            .ToDictionaryAsync(p => p.IngredientId, cancellationToken);

        var stocks = await _dbContext.InventoryStocks
            .AsNoTracking()
            .Where(s => ids.Contains(s.IngredientId))
            .ToDictionaryAsync(s => s.IngredientId, cancellationToken);

        var orderUsageCounts = await _dbContext.OrderPackagings
            .AsNoTracking()
            .Where(op => ids.Contains(op.IngredientId))
            .GroupBy(op => op.IngredientId)
            .Select(g => new { IngredientId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.IngredientId, x => x.Count, cancellationToken);

        var productUsageCounts = await _dbContext.MenuItemPackagings
            .AsNoTracking()
            .Where(mp => ids.Contains(mp.IngredientId))
            .GroupBy(mp => mp.IngredientId)
            .Select(g => new { IngredientId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.IngredientId, x => x.Count, cancellationToken);

        var result = ingredients.Select((ing, idx) =>
        {
            profiles.TryGetValue(ing.Id, out var profile);
            stocks.TryGetValue(ing.Id, out var stock);
            var code = profile?.Code ?? $"PKG-{idx + 1:D3}";
            var customerPrice = profile?.CustomerPrice ?? ing.UnitCost;
            var isChargeable = profile?.IsChargeable ?? true;
            var marginPerUnit = (isChargeable ? customerPrice : 0m) - ing.UnitCost;

            return new PackagingCatalogDto(
                IngredientId: ing.Id,
                Name: ing.PersianName,
                EnglishName: ing.EnglishName,
                Code: code,
                Unit: ing.Unit,
                UnitCost: ing.UnitCost,
                CustomerPrice: customerPrice,
                IsChargeable: isChargeable,
                MarginPerUnit: Math.Round(marginPerUnit, 2, MidpointRounding.AwayFromZero),
                Category: profile?.Category ?? "عمومی",
                Description: profile?.Description ?? ing.Description,
                InventoryTrackingEnabled: profile?.InventoryTrackingEnabled ?? true,
                IsOptionalAvailable: profile?.IsOptionalAvailable ?? true,
                IsActive: ing.IsActive,
                CurrentStock: stock?.CurrentQuantity ?? 0m,
                MinAlertQuantity: stock?.MinAlertQuantity ?? 0m,
                OrderUsageCount: orderUsageCounts.GetValueOrDefault(ing.Id, 0),
                ProductUsageCount: productUsageCounts.GetValueOrDefault(ing.Id, 0),
                HasProfile: profile is not null);
        }).ToList();

        return Ok(result);
    }

    [HttpPost("catalog")]
    [RequireAnyPermission(AdminPermissions.MenuItems.Update, AdminPermissions.Ingredients.Create, AdminPermissions.DeliveryMethods.Create)]
    public async Task<ActionResult<PackagingCatalogDto>> CreateCatalogItem(
        [FromBody] UpsertPackagingCatalogRequest request,
        CancellationToken cancellationToken = default)
    {
        // If linking an existing packaging item from Ingredients, reuse it without duplicating!
        if (request.ExistingIngredientId.HasValue && request.ExistingIngredientId.Value != Guid.Empty)
        {
            var existingIng = await _dbContext.Ingredients
                .FirstOrDefaultAsync(i => i.Id == request.ExistingIngredientId.Value && i.Kind.ToLower() == "packaging", cancellationToken);
            if (existingIng is null)
            {
                return NotFound(new { message = "قلم بسته‌بندی انتخاب‌شده در مواد اولیه پیدا نشد." });
            }

            var linkedCode = await ResolveUniqueCodeAsync(request.Code, existingIng.Id, cancellationToken);
            var resolvedName = string.IsNullOrWhiteSpace(request.Name) ? existingIng.PersianName : request.Name.Trim();
            existingIng.Update(
                persianName: resolvedName,
                englishName: string.IsNullOrWhiteSpace(request.EnglishName) ? existingIng.EnglishName : request.EnglishName.Trim(),
                unit: string.IsNullOrWhiteSpace(request.Unit) ? existingIng.Unit : request.Unit.Trim(),
                description: request.Description?.Trim() ?? existingIng.Description,
                displayOrder: existingIng.DisplayOrder,
                isActive: request.IsActive,
                inventoryLocation: existingIng.InventoryLocation,
                unitCost: Math.Max(0m, request.UnitCost),
                kind: "packaging");

            var existingProfile = await _dbContext.PackagingCatalogProfiles
                .FirstOrDefaultAsync(p => p.IngredientId == existingIng.Id, cancellationToken);
            if (existingProfile is null)
            {
                existingProfile = new PackagingCatalogProfile(
                    existingIng.Id,
                    linkedCode,
                    Math.Max(0m, request.CustomerPrice),
                    request.IsChargeable,
                    request.Category,
                    request.InventoryTrackingEnabled,
                    request.IsOptionalAvailable,
                    request.Description);
                _dbContext.PackagingCatalogProfiles.Add(existingProfile);
            }
            else
            {
                existingProfile.Update(
                    linkedCode,
                    Math.Max(0m, request.CustomerPrice),
                    request.IsChargeable,
                    request.Category,
                    request.InventoryTrackingEnabled,
                    request.IsOptionalAvailable,
                    request.Description);
            }

            var stock = await _dbContext.InventoryStocks
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.IngredientId == existingIng.Id, cancellationToken);

            await _dbContext.SaveChangesAsync(cancellationToken);

            return Ok(new PackagingCatalogDto(
                existingIng.Id,
                existingIng.PersianName,
                existingIng.EnglishName,
                existingProfile.Code,
                existingIng.Unit,
                existingIng.UnitCost,
                existingProfile.CustomerPrice,
                existingProfile.IsChargeable,
                (existingProfile.IsChargeable ? existingProfile.CustomerPrice : 0m) - existingIng.UnitCost,
                existingProfile.Category ?? "عمومی",
                existingProfile.Description,
                existingProfile.InventoryTrackingEnabled,
                existingProfile.IsOptionalAvailable,
                existingIng.IsActive,
                stock?.CurrentQuantity ?? 0m,
                stock?.MinAlertQuantity ?? 0m,
                0,
                0,
                HasProfile: true));
        }

        if (string.IsNullOrWhiteSpace(request.Name))
        {
            throw new DomainException("نام قلم بسته‌بندی الزامی است.");
        }

        var code = await ResolveUniqueCodeAsync(request.Code, null, cancellationToken);
        var englishName = string.IsNullOrWhiteSpace(request.EnglishName) ? code : request.EnglishName.Trim();
        var unit = string.IsNullOrWhiteSpace(request.Unit) ? "pieces" : request.Unit.Trim();

        var ingredient = new Ingredient(
            persianName: request.Name.Trim(),
            englishName: englishName,
            unit: unit,
            description: request.Description?.Trim() ?? string.Empty,
            displayOrder: 0,
            isActive: request.IsActive,
            inventoryLocation: "main",
            unitCost: Math.Max(0m, request.UnitCost),
            kind: "packaging");

        _dbContext.Ingredients.Add(ingredient);

        var profile = new PackagingCatalogProfile(
            ingredientId: ingredient.Id,
            code: code,
            customerPrice: Math.Max(0m, request.CustomerPrice),
            isChargeable: request.IsChargeable,
            category: request.Category,
            inventoryTrackingEnabled: request.InventoryTrackingEnabled,
            isOptionalAvailable: request.IsOptionalAvailable,
            description: request.Description);

        _dbContext.PackagingCatalogProfiles.Add(profile);
        _dbContext.InventoryStocks.Add(new InventoryStock(ingredient.Id, Math.Max(0m, request.MinAlertQuantity)));

        await _dbContext.SaveChangesAsync(cancellationToken);

        return Ok(new PackagingCatalogDto(
            ingredient.Id,
            ingredient.PersianName,
            ingredient.EnglishName,
            profile.Code,
            ingredient.Unit,
            ingredient.UnitCost,
            profile.CustomerPrice,
            profile.IsChargeable,
            (profile.IsChargeable ? profile.CustomerPrice : 0m) - ingredient.UnitCost,
            profile.Category ?? "عمومی",
            profile.Description,
            profile.InventoryTrackingEnabled,
            profile.IsOptionalAvailable,
            ingredient.IsActive,
            0m,
            Math.Max(0m, request.MinAlertQuantity),
            0,
            0,
            HasProfile: true));
    }

    [HttpPut("catalog/{ingredientId:guid}")]
    [RequireAnyPermission(AdminPermissions.MenuItems.Update, AdminPermissions.Ingredients.Update, AdminPermissions.DeliveryMethods.Update)]
    public async Task<IActionResult> UpdateCatalogItem(
        Guid ingredientId,
        [FromBody] UpsertPackagingCatalogRequest request,
        CancellationToken cancellationToken = default)
    {
        var ingredient = await _dbContext.Ingredients
            .FirstOrDefaultAsync(i => i.Id == ingredientId && i.Kind == "packaging", cancellationToken);
        if (ingredient is null)
        {
            return NotFound(new { message = "قلم بسته‌بندی پیدا نشد." });
        }

        var code = await ResolveUniqueCodeAsync(request.Code, ingredientId, cancellationToken);
        var englishName = string.IsNullOrWhiteSpace(request.EnglishName) ? ingredient.EnglishName : request.EnglishName.Trim();
        var unit = string.IsNullOrWhiteSpace(request.Unit) ? ingredient.Unit : request.Unit.Trim();

        ingredient.Update(
            persianName: request.Name.Trim(),
            englishName: englishName,
            unit: unit,
            description: request.Description?.Trim() ?? ingredient.Description,
            displayOrder: ingredient.DisplayOrder,
            isActive: request.IsActive,
            inventoryLocation: ingredient.InventoryLocation,
            unitCost: Math.Max(0m, request.UnitCost),
            kind: "packaging");

        var profile = await _dbContext.PackagingCatalogProfiles
            .FirstOrDefaultAsync(p => p.IngredientId == ingredientId, cancellationToken);

        if (profile is null)
        {
            _dbContext.PackagingCatalogProfiles.Add(new PackagingCatalogProfile(
                ingredientId,
                code,
                Math.Max(0m, request.CustomerPrice),
                request.IsChargeable,
                request.Category,
                request.InventoryTrackingEnabled,
                request.IsOptionalAvailable,
                request.Description));
        }
        else
        {
            profile.Update(
                code,
                Math.Max(0m, request.CustomerPrice),
                request.IsChargeable,
                request.Category,
                request.InventoryTrackingEnabled,
                request.IsOptionalAvailable,
                request.Description);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpDelete("catalog/{ingredientId:guid}")]
    [RequireAnyPermission(AdminPermissions.MenuItems.Update, AdminPermissions.Ingredients.Delete, AdminPermissions.DeliveryMethods.Delete)]
    public async Task<IActionResult> DeactivateOrDeleteCatalogItem(
        Guid ingredientId,
        CancellationToken cancellationToken = default)
    {
        var ingredient = await _dbContext.Ingredients
            .FirstOrDefaultAsync(i => i.Id == ingredientId && i.Kind == "packaging", cancellationToken);
        if (ingredient is null)
        {
            return NotFound(new { message = "قلم بسته‌بندی پیدا نشد." });
        }

        var usedInOrders = await _dbContext.OrderPackagings.AnyAsync(x => x.IngredientId == ingredientId, cancellationToken);
        var usedInProducts = await _dbContext.MenuItemPackagings.AnyAsync(x => x.IngredientId == ingredientId, cancellationToken);
        var usedInDelivery = await _dbContext.DeliveryMethodPackagings.AnyAsync(x => x.IngredientId == ingredientId, cancellationToken);

        if (usedInOrders || usedInProducts || usedInDelivery)
        {
            // Soft deactivate only — physical delete of historically used packaging items is strictly forbidden
            ingredient.Update(
                ingredient.PersianName,
                ingredient.EnglishName,
                ingredient.Unit,
                ingredient.Description,
                ingredient.DisplayOrder,
                isActive: false,
                ingredient.InventoryLocation,
                ingredient.UnitCost,
                ingredient.Kind);
            await _dbContext.SaveChangesAsync(cancellationToken);
            return Ok(new { deactivated = true, message = "این قلم در سفارش‌ها یا محصولات استفاده شده است؛ برای حفظ تاریخچه فقط غیرفعال شد." });
        }

        var profile = await _dbContext.PackagingCatalogProfiles.FirstOrDefaultAsync(p => p.IngredientId == ingredientId, cancellationToken);
        if (profile is not null) _dbContext.PackagingCatalogProfiles.Remove(profile);
        _dbContext.Ingredients.Remove(ingredient);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return Ok(new { deactivated = false, message = "قلم بسته‌بندی حذف شد." });
    }

    // ═══════════════════════════════════════════════════════════════════════
    // 2. PRODUCT-LEVEL PACKAGING ASSIGNMENTS
    // ═══════════════════════════════════════════════════════════════════════

    [HttpGet("product-assignments")]
    [RequireAnyPermission(AdminPermissions.MenuItems.View, AdminPermissions.Pos.View)]
    public async Task<ActionResult<IReadOnlyList<ProductPackagingGroupDto>>> GetProductAssignments(
        CancellationToken cancellationToken = default)
    {
        var items = await _dbContext.MenuItems
            .AsNoTracking()
            .Include(m => m.Category)
            .OrderBy(m => m.Category.DisplayOrder)
            .ThenBy(m => m.DisplayOrder)
            .ThenBy(m => m.PersianName)
            .ToListAsync(cancellationToken);

        var allAssignments = await _dbContext.MenuItemPackagings
            .AsNoTracking()
            .Include(p => p.Ingredient)
            .Include(p => p.MenuItemOption)
                .ThenInclude(o => o!.Group)
            .ToListAsync(cancellationToken);

        var allOptionGroups = await _dbContext.MenuItemOptionGroups
            .AsNoTracking()
            .Include(g => g.Options)
            .OrderBy(g => g.DisplayOrder)
            .ToListAsync(cancellationToken);

        var optionGroupsByMenu = allOptionGroups
            .GroupBy(g => g.MenuItemId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var profiles = await _dbContext.PackagingCatalogProfiles
            .AsNoTracking()
            .ToDictionaryAsync(p => p.IngredientId, cancellationToken);

        var byMenu = allAssignments.GroupBy(p => p.MenuItemId).ToDictionary(g => g.Key, g => g.ToList());

        var result = items.Select(m =>
        {
            var lines = byMenu.TryGetValue(m.Id, out var list) ? list : [];
            var availableVariants = BuildVariantChoices(m, optionGroupsByMenu.GetValueOrDefault(m.Id) ?? []);
            return new ProductPackagingGroupDto(
                MenuItemId: m.Id,
                PersianName: m.PersianName,
                CategoryId: m.CategoryId,
                CategoryName: m.Category?.Name ?? "سایر",
                Price: m.Price,
                IsActive: m.IsActive,
                AvailableVariants: availableVariants,
                Lines: lines.Select(l =>
                {
                    profiles.TryGetValue(l.IngredientId, out var prof);
                    var unitCost = l.Ingredient?.UnitCost ?? 0m;
                    var catalogPrice = prof?.CustomerPrice ?? unitCost;
                    var effectivePrice = l.CustomerPriceOverride ?? catalogPrice;
                    return new ProductPackagingLineDto(
                        Id: l.Id,
                        IngredientId: l.IngredientId,
                        PackagingName: l.Ingredient?.PersianName ?? "بسته‌بندی",
                        Quantity: l.Quantity,
                        UnitCost: unitCost,
                        CatalogCustomerPrice: catalogPrice,
                        CustomerPriceOverride: l.CustomerPriceOverride,
                        EffectiveCustomerPrice: l.IsChargeable ? effectivePrice : 0m,
                        IsChargeable: l.IsChargeable,
                        IsDefault: l.IsDefault,
                        IsActive: l.IsActive,
                        ApplyOnTakeAwayOnly: l.ApplyOnTakeAwayOnly,
                        Note: l.Note,
                        VariantSizeKey: l.VariantSizeKey,
                        MenuItemOptionId: l.MenuItemOptionId,
                        VariantLabel: ResolveVariantLabel(m, l.VariantSizeKey, l.MenuItemOption));
                }).ToList());
        }).ToList();

        return Ok(result);
    }

    private static IReadOnlyList<ProductVariantChoiceDto> BuildVariantChoices(
        MenuItem item,
        IReadOnlyList<MenuItemOptionGroup> groups)
    {
        var choices = new List<ProductVariantChoiceDto>();
        if (item.SmallPrice.HasValue)
        {
            var name = !string.IsNullOrWhiteSpace(item.SmallName) ? item.SmallName : "کوچک";
            var vol = !string.IsNullOrWhiteSpace(item.SmallVolume) ? $" ({item.SmallVolume})" : string.Empty;
            choices.Add(new ProductVariantChoiceDto("size", "small", null, $"سایز: {name}{vol}"));
        }
        if (item.MediumPrice.HasValue)
        {
            var name = !string.IsNullOrWhiteSpace(item.MediumName) ? item.MediumName : "متوسط";
            var vol = !string.IsNullOrWhiteSpace(item.MediumVolume) ? $" ({item.MediumVolume})" : string.Empty;
            choices.Add(new ProductVariantChoiceDto("size", "medium", null, $"سایز: {name}{vol}"));
        }
        if (item.LargePrice.HasValue)
        {
            var name = !string.IsNullOrWhiteSpace(item.LargeName) ? item.LargeName : "بزرگ";
            var vol = !string.IsNullOrWhiteSpace(item.LargeVolume) ? $" ({item.LargeVolume})" : string.Empty;
            choices.Add(new ProductVariantChoiceDto("size", "large", null, $"سایز: {name}{vol}"));
        }

        foreach (var group in groups)
        {
            foreach (var opt in group.Options.Where(o => o.IsActive).OrderBy(o => o.DisplayOrder))
            {
                choices.Add(new ProductVariantChoiceDto(
                    "option",
                    null,
                    opt.Id,
                    $"آپشن: {group.PersianName} ← {opt.PersianName}"));
            }
        }

        return choices;
    }

    private static string? ResolveVariantLabel(MenuItem? item, string? sizeKey, MenuItemOption? option)
    {
        if (option is not null)
        {
            return option.Group is not null ? $"{option.Group.PersianName}: {option.PersianName}" : option.PersianName;
        }
        if (string.IsNullOrWhiteSpace(sizeKey))
        {
            return null;
        }
        var key = sizeKey.Trim().ToLowerInvariant();
        if (key == "small")
        {
            var name = !string.IsNullOrWhiteSpace(item?.SmallName) ? item!.SmallName : "کوچک";
            return !string.IsNullOrWhiteSpace(item?.SmallVolume) ? $"{name} ({item!.SmallVolume})" : name;
        }
        if (key == "medium")
        {
            var name = !string.IsNullOrWhiteSpace(item?.MediumName) ? item!.MediumName : "متوسط";
            return !string.IsNullOrWhiteSpace(item?.MediumVolume) ? $"{name} ({item!.MediumVolume})" : name;
        }
        if (key == "large")
        {
            var name = !string.IsNullOrWhiteSpace(item?.LargeName) ? item!.LargeName : "بزرگ";
            return !string.IsNullOrWhiteSpace(item?.LargeVolume) ? $"{name} ({item!.LargeVolume})" : name;
        }
        return sizeKey;
    }

    [HttpPut("product-assignments/{menuItemId:guid}")]
    [RequirePermission(AdminPermissions.MenuItems.Update)]
    public async Task<IActionResult> ReplaceProductAssignments(
        Guid menuItemId,
        [FromBody] ReplaceSmartProductPackagingRequest request,
        CancellationToken cancellationToken = default)
    {
        var menuExists = await _dbContext.MenuItems.AnyAsync(m => m.Id == menuItemId, cancellationToken);
        if (!menuExists)
        {
            return NotFound(new { message = "آیتم منو پیدا نشد." });
        }

        var incoming = (request.Lines ?? [])
            .Where(l => l.IngredientId != Guid.Empty && l.Quantity > 0m)
            .GroupBy(l => (l.IngredientId, (l.VariantSizeKey ?? string.Empty).Trim().ToLowerInvariant(), l.MenuItemOptionId))
            .Select(g => g.Last())
            .ToList();

        var existing = await _dbContext.MenuItemPackagings
            .Where(p => p.MenuItemId == menuItemId)
            .ToListAsync(cancellationToken);

        _dbContext.MenuItemPackagings.RemoveRange(existing);

        foreach (var line in incoming)
        {
            _dbContext.MenuItemPackagings.Add(new MenuItemPackaging(
                menuItemId: menuItemId,
                ingredientId: line.IngredientId,
                quantity: line.Quantity,
                note: line.Note,
                customerPriceOverride: line.CustomerPriceOverride,
                isChargeable: line.IsChargeable,
                isDefault: line.IsDefault,
                isActive: line.IsActive,
                applyOnTakeAwayOnly: line.ApplyOnTakeAwayOnly,
                variantSizeKey: line.VariantSizeKey,
                menuItemOptionId: line.MenuItemOptionId));
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    // ═══════════════════════════════════════════════════════════════════════
    // 3. SMART PACKAGING RULES ENGINE CRUD
    // ═══════════════════════════════════════════════════════════════════════

    [HttpGet("rules")]
    [RequireAnyPermission(AdminPermissions.Pos.View, AdminPermissions.MenuItems.View, AdminPermissions.DeliveryMethods.View)]
    public async Task<ActionResult<IReadOnlyList<PackagingRuleDto>>> GetRules(
        CancellationToken cancellationToken = default)
    {
        var rules = await _dbContext.PackagingRules
            .AsNoTracking()
            .OrderBy(r => r.Priority)
            .ThenBy(r => r.Name)
            .ToListAsync(cancellationToken);

        var result = rules.Select(r => new PackagingRuleDto(
            r.Id,
            r.Name,
            r.Description,
            r.RuleType.ToString(),
            r.Priority,
            r.IsActive,
            r.EffectiveFrom,
            r.EffectiveTo,
            SmartPackagingEngine.ParseCondition(r.ConditionsJson),
            SmartPackagingEngine.ParseActions(r.ActionsJson))).ToList();

        return Ok(result);
    }

    [HttpPost("rules")]
    [RequireAnyPermission(AdminPermissions.MenuItems.Update, AdminPermissions.DeliveryMethods.Update)]
    public async Task<ActionResult<PackagingRuleDto>> CreateRule(
        [FromBody] UpsertPackagingRuleRequest request,
        CancellationToken cancellationToken = default)
    {
        var ruleType = Enum.TryParse<PackagingRuleType>(request.RuleType, true, out var parsed)
            ? parsed
            : PackagingRuleType.OrderLevel;

        var rule = new PackagingRule(
            name: request.Name,
            ruleType: ruleType,
            priority: request.Priority,
            conditionsJson: JsonSerializer.Serialize(request.Condition ?? new PackagingRuleCondition(), JsonOptions),
            actionsJson: JsonSerializer.Serialize(request.Actions ?? [], JsonOptions),
            description: request.Description,
            isActive: request.IsActive,
            effectiveFrom: request.EffectiveFrom,
            effectiveTo: request.EffectiveTo);

        _dbContext.PackagingRules.Add(rule);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Ok(new PackagingRuleDto(
            rule.Id,
            rule.Name,
            rule.Description,
            rule.RuleType.ToString(),
            rule.Priority,
            rule.IsActive,
            rule.EffectiveFrom,
            rule.EffectiveTo,
            SmartPackagingEngine.ParseCondition(rule.ConditionsJson),
            SmartPackagingEngine.ParseActions(rule.ActionsJson)));
    }

    [HttpPut("rules/{id:guid}")]
    [RequireAnyPermission(AdminPermissions.MenuItems.Update, AdminPermissions.DeliveryMethods.Update)]
    public async Task<IActionResult> UpdateRule(
        Guid id,
        [FromBody] UpsertPackagingRuleRequest request,
        CancellationToken cancellationToken = default)
    {
        var rule = await _dbContext.PackagingRules.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (rule is null) return NotFound(new { message = "قانون بسته‌بندی پیدا نشد." });

        var ruleType = Enum.TryParse<PackagingRuleType>(request.RuleType, true, out var parsed)
            ? parsed
            : PackagingRuleType.OrderLevel;

        rule.Update(
            name: request.Name,
            ruleType: ruleType,
            priority: request.Priority,
            conditionsJson: JsonSerializer.Serialize(request.Condition ?? new PackagingRuleCondition(), JsonOptions),
            actionsJson: JsonSerializer.Serialize(request.Actions ?? [], JsonOptions),
            description: request.Description,
            isActive: request.IsActive,
            effectiveFrom: request.EffectiveFrom,
            effectiveTo: request.EffectiveTo);

        await _dbContext.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpDelete("rules/{id:guid}")]
    [RequireAnyPermission(AdminPermissions.MenuItems.Update, AdminPermissions.DeliveryMethods.Delete)]
    public async Task<IActionResult> DeleteRule(Guid id, CancellationToken cancellationToken = default)
    {
        var rule = await _dbContext.PackagingRules.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (rule is null) return NotFound(new { message = "قانون بسته‌بندی پیدا نشد." });
        _dbContext.PackagingRules.Remove(rule);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    // ═══════════════════════════════════════════════════════════════════════
    // 4. LIVE POS EVALUATION & RECONCILIATION (FAST, READ-ONLY, ZERO N+1)
    // ═══════════════════════════════════════════════════════════════════════

    [HttpPost("evaluate")]
    [RequireAnyPermission(AdminPermissions.Pos.View, AdminPermissions.Orders.View)]
    public async Task<ActionResult<OrderPackagingCalculationResult>> EvaluateForOrder(
        [FromBody] EvaluateOrderPackagingRequest request,
        CancellationToken cancellationToken = default)
    {
        var incomingItems = (request.Items ?? []).Where(i => i.MenuItemId != Guid.Empty && i.Quantity > 0).ToList();
        var menuIds = incomingItems.Select(i => i.MenuItemId).Distinct().ToList();

        var menuLookup = menuIds.Count > 0
            ? await _dbContext.MenuItems
                .AsNoTracking()
                .Where(m => menuIds.Contains(m.Id))
                .ToDictionaryAsync(m => m.Id, cancellationToken)
            : new Dictionary<Guid, MenuItem>();

        var orderItemInputs = incomingItems
            .Where(i => menuLookup.ContainsKey(i.MenuItemId))
            .Select(i =>
            {
                var m = menuLookup[i.MenuItemId];
                return new OrderItemPackagingInput(
                    i.MenuItemId,
                    m.CategoryId,
                    m.PersianName,
                    i.Quantity,
                    i.SizeKey,
                    i.SizeLabel,
                    i.OptionIds);
            })
            .ToList();

        var rawAssignments = menuIds.Count > 0
            ? await _dbContext.MenuItemPackagings
                .AsNoTracking()
                .Include(p => p.MenuItemOption)
                    .ThenInclude(o => o!.Group)
                .Where(p => menuIds.Contains(p.MenuItemId) && p.IsActive)
                .ToListAsync(cancellationToken)
            : [];

        var productAssignments = rawAssignments
            .Select(p =>
            {
                menuLookup.TryGetValue(p.MenuItemId, out var menuEntity);
                return new ProductPackagingAssignmentInput(
                    p.MenuItemId,
                    p.IngredientId,
                    p.Quantity,
                    p.CustomerPriceOverride,
                    p.IsChargeable,
                    p.IsDefault,
                    p.IsActive,
                    p.ApplyOnTakeAwayOnly,
                    p.Note,
                    p.VariantSizeKey,
                    p.MenuItemOptionId,
                    ResolveVariantLabel(menuEntity, p.VariantSizeKey, p.MenuItemOption));
            })
            .ToList();

        var rules = await _dbContext.PackagingRules
            .AsNoTracking()
            .Where(r => r.IsActive)
            .OrderBy(r => r.Priority)
            .ToListAsync(cancellationToken);

        var ingredients = await _dbContext.Ingredients
            .AsNoTracking()
            .Where(i => i.Kind == "packaging")
            .ToListAsync(cancellationToken);

        var profiles = await _dbContext.PackagingCatalogProfiles
            .AsNoTracking()
            .ToDictionaryAsync(p => p.IngredientId, cancellationToken);

        var catalogById = ingredients.ToDictionary(
            i => i.Id,
            i =>
            {
                profiles.TryGetValue(i.Id, out var p);
                return new PackagingCatalogItemInfo(
                    i.Id,
                    i.PersianName,
                    p?.Code,
                    i.Unit,
                    i.UnitCost,
                    p?.CustomerPrice ?? i.UnitCost,
                    p?.IsChargeable ?? true,
                    p?.Category,
                    p?.InventoryTrackingEnabled ?? true,
                    p?.IsOptionalAvailable ?? true,
                    i.IsActive);
            });

        var freshSuggestions = SmartPackagingEngine.EvaluateSuggestions(
            request.ServiceType ?? "TakeAway",
            orderItemInputs,
            productAssignments,
            rules,
            catalogById);

        var existingStates = (request.ExistingLines ?? [])
            .Select(l =>
            {
                var scope = Enum.TryParse<PackagingScope>(l.Scope, true, out var s) ? s : PackagingScope.Order;
                var status = Enum.TryParse<OrderPackagingStatus>(l.Status, true, out var st) ? st : OrderPackagingStatus.Suggested;
                return new ExistingOrderPackagingState(
                    l.IngredientId,
                    scope,
                    status,
                    l.SuggestedQuantity,
                    l.Quantity,
                    l.ManualUnitPriceOverride,
                    l.IsChargeableOverride,
                    l.IsSystemGenerated,
                    l.IsManuallyModified,
                    l.SourceRuleId,
                    l.SourceReason,
                    l.RelatedMenuItemId,
                    l.Note);
            })
            .ToList();

        var reconciled = SmartPackagingEngine.Reconcile(freshSuggestions, existingStates, request.ResetManualOverrides);
        var priced = SmartPackagingEngine.CalculatePricing(reconciled, catalogById);

        return Ok(priced);
    }

    [HttpGet("orders/{orderId:guid}")]
    [RequireAnyPermission(AdminPermissions.Pos.View, AdminPermissions.Orders.View)]
    public async Task<ActionResult<IReadOnlyList<OrderPackagingSnapshotDto>>> GetOrderPackagings(
        Guid orderId,
        CancellationToken cancellationToken = default)
    {
        var lines = await _dbContext.OrderPackagings
            .AsNoTracking()
            .Where(x => x.OrderId == orderId)
            .OrderBy(x => x.Scope)
            .ThenBy(x => x.PackagingNameSnapshot)
            .Select(x => new OrderPackagingSnapshotDto(
                x.Id,
                x.IngredientId,
                x.PackagingNameSnapshot,
                x.PackagingCodeSnapshot,
                x.Scope.ToString(),
                x.Status.ToString(),
                x.SuggestedQuantity,
                x.Quantity,
                x.UnitCostSnapshot,
                x.UnitCustomerPriceSnapshot,
                x.TotalCost,
                x.TotalCustomerCharge,
                x.IsChargeable,
                x.IsSystemGenerated,
                x.IsManuallyModified,
                x.SourceReason,
                x.Note,
                x.InventoryDeducted))
            .ToListAsync(cancellationToken);

        return Ok(lines);
    }

    // ═══════════════════════════════════════════════════════════════════════
    // 5. ANALYTICS & AUDIT LOG
    // ═══════════════════════════════════════════════════════════════════════

    [HttpGet("analytics")]
    [RequireAnyPermission(AdminPermissions.Orders.View, AdminPermissions.Accounting.View, AdminPermissions.Dashboard.View)]
    public async Task<ActionResult<SmartPackagingAnalyticsDto>> GetAnalytics(
        [FromQuery] DateTimeOffset? from,
        [FromQuery] DateTimeOffset? to,
        CancellationToken cancellationToken = default)
    {
        var query = _dbContext.OrderPackagings.AsNoTracking().AsQueryable();
        if (from.HasValue)
        {
            var fromUtc = from.Value.ToUniversalTime();
            query = query.Where(x => x.CreatedAt >= fromUtc);
        }

        if (to.HasValue)
        {
            var toUtc = to.Value.ToUniversalTime();
            query = query.Where(x => x.CreatedAt <= toUtc);
        }

        var rows = await query.ToListAsync(cancellationToken);
        var activeRows = rows.Where(x => x.IsActiveInOrder).ToList();
        var removedRows = rows.Where(x => x.Status is OrderPackagingStatus.Removed or OrderPackagingStatus.Rejected).ToList();
        var freeRows = activeRows.Where(x => !x.IsChargeable || x.TotalCustomerCharge <= 0m).ToList();
        var systemRows = rows.Where(x => x.IsSystemGenerated).ToList();
        var overriddenRows = systemRows.Where(x => x.IsManuallyModified || x.Status is OrderPackagingStatus.Removed or OrderPackagingStatus.Rejected).ToList();

        var totalCost = Math.Round(activeRows.Sum(x => x.TotalCost), 2, MidpointRounding.AwayFromZero);
        var totalRevenue = Math.Round(activeRows.Sum(x => x.TotalCustomerCharge), 2, MidpointRounding.AwayFromZero);
        var netMargin = Math.Round(totalRevenue - totalCost, 2, MidpointRounding.AwayFromZero);
        var freeCost = Math.Round(freeRows.Sum(x => x.TotalCost), 2, MidpointRounding.AwayFromZero);
        var overrideRate = systemRows.Count > 0 ? Math.Round(overriddenRows.Count * 100m / systemRows.Count, 1) : 0m;

        var byItem = activeRows
            .GroupBy(x => new { x.IngredientId, x.PackagingNameSnapshot })
            .Select(g => new PackagingUsageByItemDto(
                g.Key.IngredientId,
                g.Key.PackagingNameSnapshot,
                Math.Round(g.Sum(x => x.Quantity), 2),
                g.Select(x => x.OrderId).Distinct().Count(),
                Math.Round(g.Sum(x => x.TotalCost), 2),
                Math.Round(g.Sum(x => x.TotalCustomerCharge), 2),
                Math.Round(g.Sum(x => x.TotalCustomerCharge - x.TotalCost), 2),
                g.Count(x => !x.IsChargeable || x.TotalCustomerCharge <= 0m)))
            .OrderByDescending(x => x.TotalQuantity)
            .ToList();

        var auditQuery = _dbContext.OrderPackagingAuditLogs.AsNoTracking().AsQueryable();
        if (from.HasValue) auditQuery = auditQuery.Where(x => x.ChangedAt >= from.Value.ToUniversalTime());
        if (to.HasValue) auditQuery = auditQuery.Where(x => x.ChangedAt <= to.Value.ToUniversalTime());

        var recentAudits = await auditQuery
            .OrderByDescending(x => x.ChangedAt)
            .Take(120)
            .Select(x => new OrderPackagingAuditDto(
                x.Id,
                x.OrderId,
                x.PackagingName,
                x.Action,
                x.OldQuantity,
                x.NewQuantity,
                x.OldPrice,
                x.NewPrice,
                x.Source,
                x.ChangedBy,
                x.ChangedAt,
                x.Reason))
            .ToListAsync(cancellationToken);

        return Ok(new SmartPackagingAnalyticsDto(
            OrdersWithPackagingCount: activeRows.Select(x => x.OrderId).Distinct().Count(),
            TotalUnitsConsumed: Math.Round(activeRows.Sum(x => x.Quantity), 2),
            TotalCafeCost: totalCost,
            TotalCustomerRevenue: totalRevenue,
            NetPackagingMargin: netMargin,
            FreeItemsCount: freeRows.Count,
            FreeItemsCost: freeCost,
            RemovedByAdminCount: removedRows.Count,
            SystemOverrideRatePercent: overrideRate,
            UsageByItem: byItem,
            RecentAuditLogs: recentAudits));
    }

    private async Task<string> ResolveUniqueCodeAsync(string? rawCode, Guid? excludeIngredientId, CancellationToken cancellationToken)
    {
        var baseCode = string.IsNullOrWhiteSpace(rawCode)
            ? $"PKG-{DateTime.UtcNow:MMddHHmm}"
            : rawCode.Trim().ToUpperInvariant();

        var candidate = baseCode;
        var suffix = 2;
        while (await _dbContext.PackagingCatalogProfiles.AnyAsync(
            p => p.Code == candidate && (!excludeIngredientId.HasValue || p.IngredientId != excludeIngredientId.Value),
            cancellationToken))
        {
            candidate = $"{baseCode}-{suffix++}";
        }

        return candidate;
    }

    // ── Request / Response DTOs ─────────────────────────────────────────────
    public sealed record PackagingCatalogDto(
        Guid IngredientId,
        string Name,
        string EnglishName,
        string Code,
        string Unit,
        decimal UnitCost,
        decimal CustomerPrice,
        bool IsChargeable,
        decimal MarginPerUnit,
        string Category,
        string? Description,
        bool InventoryTrackingEnabled,
        bool IsOptionalAvailable,
        bool IsActive,
        decimal CurrentStock,
        decimal MinAlertQuantity,
        int OrderUsageCount,
        int ProductUsageCount,
        bool HasProfile = false);

    public sealed record UpsertPackagingCatalogRequest(
        string Name,
        string? EnglishName,
        string? Code,
        string? Unit,
        decimal UnitCost,
        decimal CustomerPrice,
        bool IsChargeable = true,
        string? Category = null,
        string? Description = null,
        bool InventoryTrackingEnabled = true,
        bool IsOptionalAvailable = true,
        bool IsActive = true,
        decimal MinAlertQuantity = 0m,
        Guid? ExistingIngredientId = null);

    public sealed record ProductVariantChoiceDto(
        string Kind,
        string? VariantSizeKey,
        Guid? MenuItemOptionId,
        string Label);

    public sealed record ProductPackagingLineDto(
        Guid Id,
        Guid IngredientId,
        string PackagingName,
        decimal Quantity,
        decimal UnitCost,
        decimal CatalogCustomerPrice,
        decimal? CustomerPriceOverride,
        decimal EffectiveCustomerPrice,
        bool IsChargeable,
        bool IsDefault,
        bool IsActive,
        bool ApplyOnTakeAwayOnly,
        string? Note,
        string? VariantSizeKey = null,
        Guid? MenuItemOptionId = null,
        string? VariantLabel = null);

    public sealed record ProductPackagingGroupDto(
        Guid MenuItemId,
        string PersianName,
        Guid CategoryId,
        string CategoryName,
        decimal Price,
        bool IsActive,
        IReadOnlyList<ProductVariantChoiceDto> AvailableVariants,
        IReadOnlyList<ProductPackagingLineDto> Lines);

    public sealed record SmartProductPackagingLineInput(
        Guid IngredientId,
        decimal Quantity,
        decimal? CustomerPriceOverride = null,
        bool IsChargeable = true,
        bool IsDefault = true,
        bool IsActive = true,
        bool ApplyOnTakeAwayOnly = true,
        string? Note = null,
        string? VariantSizeKey = null,
        Guid? MenuItemOptionId = null);

    public sealed record ReplaceSmartProductPackagingRequest(
        IReadOnlyList<SmartProductPackagingLineInput> Lines);

    public sealed record PackagingRuleDto(
        Guid Id,
        string Name,
        string? Description,
        string RuleType,
        int Priority,
        bool IsActive,
        DateTimeOffset? EffectiveFrom,
        DateTimeOffset? EffectiveTo,
        PackagingRuleCondition Condition,
        IReadOnlyList<PackagingRuleAction> Actions);

    public sealed record UpsertPackagingRuleRequest(
        string Name,
        string? Description,
        string RuleType,
        int Priority,
        bool IsActive,
        DateTimeOffset? EffectiveFrom,
        DateTimeOffset? EffectiveTo,
        PackagingRuleCondition? Condition,
        IReadOnlyList<PackagingRuleAction>? Actions);

    public sealed record EvaluateOrderItemInput(
        Guid MenuItemId,
        int Quantity,
        string? SizeKey = null,
        string? SizeLabel = null,
        IReadOnlyList<Guid>? OptionIds = null);

    public sealed record EvaluateExistingPackagingInput(
        Guid IngredientId,
        string Scope,
        string Status,
        decimal SuggestedQuantity,
        decimal Quantity,
        decimal? ManualUnitPriceOverride = null,
        bool? IsChargeableOverride = null,
        bool IsSystemGenerated = true,
        bool IsManuallyModified = false,
        Guid? SourceRuleId = null,
        string? SourceReason = null,
        Guid? RelatedMenuItemId = null,
        string? Note = null);

    public sealed record EvaluateOrderPackagingRequest(
        string? ServiceType,
        IReadOnlyList<EvaluateOrderItemInput> Items,
        IReadOnlyList<EvaluateExistingPackagingInput>? ExistingLines = null,
        bool ResetManualOverrides = false);

    public sealed record OrderPackagingSnapshotDto(
        Guid Id,
        Guid IngredientId,
        string PackagingName,
        string? PackagingCode,
        string Scope,
        string Status,
        decimal SuggestedQuantity,
        decimal Quantity,
        decimal UnitCostSnapshot,
        decimal UnitCustomerPriceSnapshot,
        decimal TotalCost,
        decimal TotalCustomerCharge,
        bool IsChargeable,
        bool IsSystemGenerated,
        bool IsManuallyModified,
        string? SourceReason,
        string? Note,
        bool InventoryDeducted);

    public sealed record PackagingUsageByItemDto(
        Guid IngredientId,
        string PackagingName,
        decimal TotalQuantity,
        int OrderCount,
        decimal TotalCafeCost,
        decimal TotalCustomerRevenue,
        decimal NetMargin,
        int FreeCount);

    public sealed record OrderPackagingAuditDto(
        Guid Id,
        Guid OrderId,
        string PackagingName,
        string Action,
        decimal? OldQuantity,
        decimal? NewQuantity,
        decimal? OldPrice,
        decimal? NewPrice,
        string Source,
        string? ChangedBy,
        DateTimeOffset ChangedAt,
        string? Reason);

    public sealed record SmartPackagingAnalyticsDto(
        int OrdersWithPackagingCount,
        decimal TotalUnitsConsumed,
        decimal TotalCafeCost,
        decimal TotalCustomerRevenue,
        decimal NetPackagingMargin,
        int FreeItemsCount,
        decimal FreeItemsCost,
        int RemovedByAdminCount,
        decimal SystemOverrideRatePercent,
        IReadOnlyList<PackagingUsageByItemDto> UsageByItem,
        IReadOnlyList<OrderPackagingAuditDto> RecentAuditLogs);
}
