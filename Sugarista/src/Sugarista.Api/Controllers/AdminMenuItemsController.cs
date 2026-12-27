using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Sugarista.Api.Authorization;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.MenuItems.Bundles;
using Sugarista.Application.MenuItems.Bundles.Commands.ReplaceMenuItemBundle;
using Sugarista.Application.MenuItems.Bundles.Queries.GetMenuItemBundle;
using Sugarista.Application.MenuItems.Commands.ApplyMenuPricing;
using Sugarista.Application.MenuItems.Commands.DeleteMenuItem;
using Sugarista.Application.MenuItems.Commands.DuplicateMenuItem;
using Sugarista.Application.MenuItems.Commands.UpsertMenuItem;
using Sugarista.Application.MenuItems.OptionGroups;
using Sugarista.Application.MenuItems.OptionGroups.Commands.CopyMenuItemOptionGroups;
using Sugarista.Application.MenuItems.OptionGroups.Commands.ReplaceMenuItemOptionGroups;
using Sugarista.Application.MenuItems.OptionGroups.Queries.GetMenuItemOptionGroups;
using Sugarista.Application.MenuItems.Queries.GetAdminMenuItems;
using Sugarista.Application.MenuItems.Queries.GetAdminMenuItemOptions;
using Sugarista.Application.MenuItems.Queries.GetMenuItemPriceHistory;
using Sugarista.Application.MenuItems.Queries.GetMenuItemPricing;
using Sugarista.Application.Common.Models;
using Sugarista.Domain.Constants;

namespace Sugarista.Api.Controllers;

[Authorize]
[Route("api/admin/menu-items")]
public class AdminMenuItemsController : ApiControllerBase
{
    [HttpGet]
    [RequirePermission(AdminPermissions.MenuItems.View)]
    public async Task<ActionResult<PaginatedList<AdminMenuItemDto>>> Get(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        [FromQuery] string? search = null,
        [FromQuery] Guid? categoryId = null,
        [FromQuery] bool? isActive = null,
        [FromQuery] bool? isOrderable = null,
        [FromQuery] bool? showInPublicMenu = null,
        [FromQuery] bool? featured = null,
        [FromQuery] bool? isBundle = null,
        [FromQuery] string? stockState = null,
        [FromQuery] bool? hasSpecialOffer = null,
        [FromQuery] bool? hasImage = null,
        [FromQuery] bool? hasGallery = null,
        [FromQuery] bool? hasPriceHistory = null,
        [FromQuery] decimal? minPrice = null,
        [FromQuery] decimal? maxPrice = null,
        [FromQuery] decimal? minPurchasePrice = null,
        [FromQuery] decimal? maxPurchasePrice = null,
        [FromQuery] decimal? minTaxPercent = null,
        [FromQuery] decimal? maxTaxPercent = null,
        [FromQuery] int? minCalories = null,
        [FromQuery] int? maxCalories = null,
        [FromQuery] int? minPreparingMinutes = null,
        [FromQuery] int? maxPreparingMinutes = null,
        [FromQuery] int? minDisplayOrder = null,
        [FromQuery] int? maxDisplayOrder = null,
        [FromQuery] string? tag = null,
        [FromQuery] string? allergen = null,
        [FromQuery] string? badge = null,
        [FromQuery] string? volume = null,
        CancellationToken cancellationToken = default)
    {
        return Ok(await Mediator.Send(
            new GetAdminMenuItemsQuery(
                page,
                pageSize,
                search,
                categoryId,
                isActive,
                isOrderable,
                showInPublicMenu,
                featured,
                isBundle,
                stockState,
                hasSpecialOffer,
                hasImage,
                hasGallery,
                hasPriceHistory,
                minPrice,
                maxPrice,
                minPurchasePrice,
                maxPurchasePrice,
                minTaxPercent,
                maxTaxPercent,
                minCalories,
                maxCalories,
                minPreparingMinutes,
                maxPreparingMinutes,
                minDisplayOrder,
                maxDisplayOrder,
                tag,
                allergen,
                badge,
                volume),
            cancellationToken));
    }

    [HttpGet("filter-facets")]
    [RequirePermission(AdminPermissions.MenuItems.View)]
    public async Task<ActionResult<MenuItemFilterFacetsDto>> GetFilterFacets(
        CancellationToken cancellationToken = default)
    {
        return Ok(await Mediator.Send(new GetMenuItemFilterFacetsQuery(), cancellationToken));
    }

    [HttpGet("{menuItemId:guid}/price-history")]
    [RequirePermission(AdminPermissions.MenuItems.View)]
    public async Task<ActionResult<MenuItemPriceHistoryResponseDto>> GetPriceHistory(
        Guid menuItemId,
        CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(new GetMenuItemPriceHistoryQuery(menuItemId), cancellationToken));
    }

    [HttpGet("{menuItemId:guid}/option-groups")]
    [RequirePermission(AdminPermissions.MenuItems.View)]
    public async Task<ActionResult<MenuItemOptionGroupsDto>> GetOptionGroups(
        Guid menuItemId,
        CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(new GetMenuItemOptionGroupsQuery(menuItemId), cancellationToken));
    }

    [HttpPut("{menuItemId:guid}/option-groups")]
    [RequirePermission(AdminPermissions.MenuItems.Update)]
    public async Task<IActionResult> ReplaceOptionGroups(
        Guid menuItemId,
        [FromBody] ReplaceMenuItemOptionGroupsCommand command,
        CancellationToken cancellationToken)
    {
        await Mediator.Send(command with { MenuItemId = menuItemId }, cancellationToken);
        return NoContent();
    }

    [HttpPost("option-groups/copy")]
    [RequirePermission(AdminPermissions.MenuItems.Update)]
    public async Task<ActionResult<CopyOptionGroupsResultDto>> CopyOptionGroups(
        [FromBody] CopyMenuItemOptionGroupsCommand command,
        CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(command, cancellationToken));
    }

    [HttpGet("{menuItemId:guid}/bundle-items")]
    [RequirePermission(AdminPermissions.MenuItems.View)]
    public async Task<ActionResult<AdminMenuItemBundleDto>> GetBundleItems(
        Guid menuItemId,
        CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(new GetMenuItemBundleQuery(menuItemId), cancellationToken));
    }

    [HttpPut("{menuItemId:guid}/bundle-items")]
    [RequirePermission(AdminPermissions.MenuItems.Update)]
    public async Task<ActionResult<AdminMenuItemBundleDto>> ReplaceBundleItems(
        Guid menuItemId,
        [FromBody] ReplaceMenuItemBundleCommand command,
        CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(command with { MenuItemId = menuItemId }, cancellationToken));
    }
    [HttpGet("pricing")]
    [RequirePermission(AdminPermissions.MenuItems.View)]
    public async Task<ActionResult<IReadOnlyCollection<MenuItemPricingDto>>> GetPricing(CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(new GetMenuItemPricingQuery(), cancellationToken));
    }

    [HttpPost("apply-pricing")]
    [RequirePermission(AdminPermissions.MenuItems.Update)]
    public async Task<ActionResult<IReadOnlyList<Guid>>> ApplyPricing(
        [FromBody] ApplyMenuPricingCommand command,
        CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(command, cancellationToken));
    }

    [HttpPatch("{id:guid}/inline-price")]
    [RequirePermission(AdminPermissions.MenuItems.Update)]
    public async Task<IActionResult> UpdateInlinePrice(
        Guid id,
        [FromBody] InlineMenuItemPriceRequest request,
        [FromServices] Sugarista.Application.Common.Interfaces.IApplicationDbContext dbContext,
        [FromServices] Sugarista.Application.Common.Interfaces.ICurrentUserService currentUserService,
        CancellationToken cancellationToken)
    {
        var item = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(
            dbContext.MenuItems,
            x => x.Id == id,
            cancellationToken);
        if (item is null)
        {
            return NotFound(new { message = "آیتم منو پیدا نشد." });
        }

        var previousSalePrice = item.Price;
        var previousPurchasePrice = item.PurchasePrice;

        var hasSizes = item.SmallPrice.HasValue || item.MediumPrice.HasValue || item.LargePrice.HasValue;
        var nextSmall = request.SmallPrice ?? item.SmallPrice;
        var nextMedium = request.MediumPrice ?? item.MediumPrice;
        var nextLarge = request.LargePrice ?? item.LargePrice;
        var nextPrice = hasSizes
            ? (nextMedium ?? nextSmall ?? nextLarge ?? request.Price ?? item.Price)
            : (request.Price ?? item.Price);
        var nextPurchase = request.PurchasePrice.HasValue ? request.PurchasePrice : item.PurchasePrice;

        item.ApplyQuickPricingAndAvailability(
            price: nextPrice,
            specialOfferPrice: item.SpecialOfferPrice,
            purchasePrice: nextPurchase,
            smallPrice: nextSmall,
            smallSpecialOfferPrice: item.SmallSpecialOfferPrice,
            mediumPrice: nextMedium,
            mediumSpecialOfferPrice: item.MediumSpecialOfferPrice,
            largePrice: nextLarge,
            largeSpecialOfferPrice: item.LargeSpecialOfferPrice,
            isActive: null,
            isOrderable: null);

        if (request.MarkupPercent.HasValue)
        {
            item.SetMarkupPercent(request.MarkupPercent.Value);
        }

        if (item.Price != previousSalePrice || item.PurchasePrice != previousPurchasePrice)
        {
            dbContext.MenuItemPriceHistories.Add(
                Sugarista.Domain.Entities.MenuItemPriceHistory.Create(
                    item.Id,
                    previousPurchasePrice,
                    item.PurchasePrice,
                    previousSalePrice,
                    item.Price,
                    Sugarista.Domain.Entities.MenuItemPriceHistory.SourceManualEdit,
                    "ویرایش سریع قیمت از جدول قیمت‌گذاری",
                    currentUserService.UserId));
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        return Ok(new
        {
            item.Id,
            item.Price,
            item.SmallPrice,
            item.MediumPrice,
            item.LargePrice,
            item.PurchasePrice,
            item.MarkupPercent
        });
    }

    public sealed record InlineMenuItemPriceRequest(
        decimal? Price = null,
        decimal? SmallPrice = null,
        decimal? MediumPrice = null,
        decimal? LargePrice = null,
        decimal? PurchasePrice = null,
        decimal? MarkupPercent = null);

    [HttpGet("options")]
    [RequireAnyPermission(
        AdminPermissions.MenuItems.View,
        AdminPermissions.Recipes.View,
        AdminPermissions.Production.View,
        AdminPermissions.RecordSale.View,
        AdminPermissions.ProductWiki.View,
        AdminPermissions.DrinkBuilder.View)]
    public async Task<ActionResult<IReadOnlyCollection<global::Sugarista.Application.MenuItems.Queries.GetAdminMenuItemOptions.AdminMenuItemOptionDto>>> GetOptions(CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(new GetAdminMenuItemOptionsQuery(), cancellationToken));
    }
    [HttpPost]
    [RequirePermission(AdminPermissions.MenuItems.Create)]
    public async Task<ActionResult<Guid>> Create([FromBody] UpsertMenuItemCommand command, CancellationToken cancellationToken)
    {
        var itemId = await Mediator.Send(command with { Id = null }, cancellationToken);
        return Ok(itemId);
    }

    [HttpPut("{id:guid}")]
    [RequirePermission(AdminPermissions.MenuItems.Update)]
    public async Task<ActionResult<Guid>> Update(Guid id, [FromBody] UpsertMenuItemCommand command, CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(command with { Id = id }, cancellationToken));
    }

    [HttpPost("{id:guid}/duplicate")]
    [RequirePermission(AdminPermissions.MenuItems.Create)]
    public async Task<ActionResult<DuplicateMenuItemResultDto>> Duplicate(
        Guid id,
        CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(new DuplicateMenuItemCommand(id), cancellationToken));
    }

    [HttpDelete("{id:guid}")]
    [RequirePermission(AdminPermissions.MenuItems.Delete)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        await Mediator.Send(new DeleteMenuItemCommand(id), cancellationToken);
        return NoContent();
    }

    public sealed record PublicMenuVisibilitySettingsDto(bool HideUnavailableItemsInPublicMenu);

    [HttpGet("public-visibility-settings")]
    [RequireAnyPermission(AdminPermissions.MenuItems.View, AdminPermissions.SiteSettings.View)]
    public async Task<ActionResult<PublicMenuVisibilitySettingsDto>> GetPublicVisibilitySettings(
        [FromServices] IApplicationDbContext dbContext,
        CancellationToken cancellationToken)
    {
        var hideUnavailable = await dbContext.SiteSettings
            .AsNoTracking()
            .Select(s => (bool?)s.HideUnavailableItemsInPublicMenu)
            .FirstOrDefaultAsync(cancellationToken) ?? false;

        return Ok(new PublicMenuVisibilitySettingsDto(hideUnavailable));
    }

    [HttpPut("public-visibility-settings")]
    [RequireAnyPermission(AdminPermissions.MenuItems.Update, AdminPermissions.SiteSettings.Update)]
    public async Task<ActionResult<PublicMenuVisibilitySettingsDto>> UpdatePublicVisibilitySettings(
        [FromServices] IApplicationDbContext dbContext,
        [FromBody] PublicMenuVisibilitySettingsDto request,
        CancellationToken cancellationToken)
    {
        var settings = await dbContext.SiteSettings
            .OrderBy(s => s.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (settings is null)
        {
            settings = new Sugarista.Domain.Entities.SiteSettings();
            dbContext.SiteSettings.Add(settings);
        }

        settings.HideUnavailableItemsInPublicMenu = request.HideUnavailableItemsInPublicMenu;
        await dbContext.SaveChangesAsync(cancellationToken);

        return Ok(new PublicMenuVisibilitySettingsDto(settings.HideUnavailableItemsInPublicMenu));
    }
}
