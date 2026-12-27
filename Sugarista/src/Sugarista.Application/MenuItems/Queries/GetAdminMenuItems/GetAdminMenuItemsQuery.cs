using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Common.Extensions;
using Sugarista.Application.Common.Models;
using Sugarista.Application.MenuItems.Bundles;

namespace Sugarista.Application.MenuItems.Queries.GetAdminMenuItems;

public record GetAdminMenuItemsQuery(
    int Page = 1,
    int PageSize = 25,
    string? Search = null,
    Guid? CategoryId = null,
    bool? IsActive = null,
    bool? IsOrderable = null,
    bool? ShowInPublicMenu = null,
    bool? Featured = null,
    bool? IsBundle = null,
    string? StockState = null,
    bool? HasSpecialOffer = null,
    bool? HasImage = null,
    bool? HasGallery = null,
    bool? HasPriceHistory = null,
    decimal? MinPrice = null,
    decimal? MaxPrice = null,
    decimal? MinPurchasePrice = null,
    decimal? MaxPurchasePrice = null,
    decimal? MinTaxPercent = null,
    decimal? MaxTaxPercent = null,
    int? MinCalories = null,
    int? MaxCalories = null,
    int? MinPreparingMinutes = null,
    int? MaxPreparingMinutes = null,
    int? MinDisplayOrder = null,
    int? MaxDisplayOrder = null,
    string? Tag = null,
    string? Allergen = null,
    string? Badge = null,
    string? Volume = null)
    : IRequest<PaginatedList<AdminMenuItemDto>>;

public record AdminMenuItemDto(
    Guid Id,
    Guid CategoryId,
    string CategoryName,
    string CategorySlug,
    string Name,
    string PersianName,
    string EnglishName,
    string Description,
    decimal Price,
    string? ImageUrl,
    IReadOnlyCollection<string> GalleryImageUrls,
    decimal? SpecialOfferPrice,
    decimal TaxPercent,
    bool IsOrderable,
    int? PreparingDurationMinutes,
    int? Calories,
    IReadOnlyCollection<string> Allergens,
    string? Volume,
    decimal? SmallPrice,
    decimal? SmallSpecialOfferPrice,
    string? SmallVolume,
    string? SmallName,
    decimal? MediumPrice,
    decimal? MediumSpecialOfferPrice,
    string? MediumVolume,
    string? MediumName,
    decimal? LargePrice,
    decimal? LargeSpecialOfferPrice,
    string? LargeVolume,
    string? LargeName,
    IReadOnlyCollection<string> Tags,
    string? Badge,
    bool Featured,
    string Accent,
    string ShortLabel,
    int DisplayOrder,
    bool IsActive,
    bool IsBundle = false,
    int BundleItemCount = 0,
    decimal? BundleRegularTotal = null,
    decimal? PurchasePrice = null,
    bool TrackInventory = false,
    decimal? StockQuantity = null,
    decimal? MinStockAlert = null,
    int PriceHistoryCount = 0,
    bool ShowInPublicMenu = true,
    bool CategoryShowInPublicMenu = true);

public class GetAdminMenuItemsQueryHandler : IRequestHandler<GetAdminMenuItemsQuery, PaginatedList<AdminMenuItemDto>>
{
    private readonly IApplicationDbContext _dbContext;

    public GetAdminMenuItemsQueryHandler(IApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<PaginatedList<AdminMenuItemDto>> Handle(GetAdminMenuItemsQuery request, CancellationToken cancellationToken)
    {
        var pagination = new PaginationQuery(request.Page, request.PageSize, request.Search);

        var query = _dbContext.MenuItems.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(pagination.Search))
        {
            var search = pagination.Search.Trim().ToLowerInvariant();
            query = query.Where(item =>
                item.Name.ToLower().Contains(search) ||
                item.PersianName.ToLower().Contains(search) ||
                item.EnglishName.ToLower().Contains(search) ||
                item.Description.ToLower().Contains(search) ||
                item.Category.Name.ToLower().Contains(search) ||
                (item.Badge != null && item.Badge.ToLower().Contains(search)));
        }

        if (request.CategoryId is { } categoryId && categoryId != Guid.Empty)
        {
            query = query.Where(item => item.CategoryId == categoryId);
        }

        if (request.IsActive is { } isActive)
        {
            query = query.Where(item => item.IsActive == isActive);
        }

        if (request.IsOrderable is { } isOrderable)
        {
            query = query.Where(item => item.IsOrderable == isOrderable);
        }

        if (request.ShowInPublicMenu is { } showInPublicMenu)
        {
            query = showInPublicMenu
                ? query.Where(item => item.ShowInPublicMenu && item.Category.ShowInPublicMenu)
                : query.Where(item => !item.ShowInPublicMenu || !item.Category.ShowInPublicMenu);
        }

        if (request.Featured is { } featured)
        {
            query = query.Where(item => item.Featured == featured);
        }

        if (request.IsBundle is { } isBundle)
        {
            query = query.Where(item => item.IsBundle == isBundle);
        }

        if (request.HasSpecialOffer is { } hasSpecialOffer)
        {
            query = hasSpecialOffer
                ? query.Where(item =>
                    item.SpecialOfferPrice != null ||
                    item.SmallSpecialOfferPrice != null ||
                    item.MediumSpecialOfferPrice != null ||
                    item.LargeSpecialOfferPrice != null)
                : query.Where(item =>
                    item.SpecialOfferPrice == null &&
                    item.SmallSpecialOfferPrice == null &&
                    item.MediumSpecialOfferPrice == null &&
                    item.LargeSpecialOfferPrice == null);
        }

        if (request.HasImage is { } hasImage)
        {
            query = hasImage
                ? query.Where(item => item.ImageUrl != null && item.ImageUrl != string.Empty)
                : query.Where(item => item.ImageUrl == null || item.ImageUrl == string.Empty);
        }

        if (request.HasGallery is { } hasGallery)
        {
            query = hasGallery
                ? query.Where(item => item.GalleryImageUrls.Length > 0)
                : query.Where(item => item.GalleryImageUrls.Length == 0);
        }

        if (request.HasPriceHistory is { } hasPriceHistory)
        {
            query = hasPriceHistory
                ? query.Where(item => _dbContext.MenuItemPriceHistories.Any(history => history.MenuItemId == item.Id))
                : query.Where(item => !_dbContext.MenuItemPriceHistories.Any(history => history.MenuItemId == item.Id));
        }

        if (!string.IsNullOrWhiteSpace(request.StockState))
        {
            var stockState = request.StockState.Trim().ToLowerInvariant();
            query = stockState switch
            {
                "tracked" => query.Where(item =>
                    _dbContext.MenuItemStocks.Any(stock => stock.MenuItemId == item.Id)),
                "untracked" => query.Where(item =>
                    !_dbContext.MenuItemStocks.Any(stock => stock.MenuItemId == item.Id)),
                "out" => query.Where(item =>
                    _dbContext.MenuItemStocks.Any(stock =>
                        stock.MenuItemId == item.Id && stock.CurrentQuantity <= 0)),
                "low" => query.Where(item =>
                    _dbContext.MenuItemStocks.Any(stock =>
                        stock.MenuItemId == item.Id &&
                        stock.CurrentQuantity > 0 &&
                        stock.CurrentQuantity <= stock.MinAlertQuantity)),
                "ok" => query.Where(item =>
                    _dbContext.MenuItemStocks.Any(stock =>
                        stock.MenuItemId == item.Id &&
                        stock.CurrentQuantity > stock.MinAlertQuantity)),
                _ => query,
            };
        }

        if (request.MinPrice is { } minPrice)
        {
            query = query.Where(item => item.Price >= minPrice);
        }

        if (request.MaxPrice is { } maxPrice)
        {
            query = query.Where(item => item.Price <= maxPrice);
        }

        if (request.MinPurchasePrice is { } minPurchasePrice)
        {
            query = query.Where(item =>
                item.PurchasePrice != null && item.PurchasePrice >= minPurchasePrice);
        }

        if (request.MaxPurchasePrice is { } maxPurchasePrice)
        {
            query = query.Where(item =>
                item.PurchasePrice != null && item.PurchasePrice <= maxPurchasePrice);
        }

        if (request.MinTaxPercent is { } minTaxPercent)
        {
            query = query.Where(item => item.TaxPercent >= minTaxPercent);
        }

        if (request.MaxTaxPercent is { } maxTaxPercent)
        {
            query = query.Where(item => item.TaxPercent <= maxTaxPercent);
        }

        if (request.MinCalories is { } minCalories)
        {
            query = query.Where(item =>
                item.Calories != null && item.Calories >= minCalories);
        }

        if (request.MaxCalories is { } maxCalories)
        {
            query = query.Where(item =>
                item.Calories != null && item.Calories <= maxCalories);
        }

        if (request.MinPreparingMinutes is { } minPreparingMinutes)
        {
            query = query.Where(item =>
                item.PreparingDurationMinutes != null &&
                item.PreparingDurationMinutes >= minPreparingMinutes);
        }

        if (request.MaxPreparingMinutes is { } maxPreparingMinutes)
        {
            query = query.Where(item =>
                item.PreparingDurationMinutes != null &&
                item.PreparingDurationMinutes <= maxPreparingMinutes);
        }

        if (request.MinDisplayOrder is { } minDisplayOrder)
        {
            query = query.Where(item => item.DisplayOrder >= minDisplayOrder);
        }

        if (request.MaxDisplayOrder is { } maxDisplayOrder)
        {
            query = query.Where(item => item.DisplayOrder <= maxDisplayOrder);
        }

        if (!string.IsNullOrWhiteSpace(request.Tag))
        {
            var tag = request.Tag.Trim();
            query = query.Where(item => item.Tags.Contains(tag));
        }

        if (!string.IsNullOrWhiteSpace(request.Allergen))
        {
            var allergen = request.Allergen.Trim();
            query = query.Where(item => item.Allergens.Contains(allergen));
        }

        if (!string.IsNullOrWhiteSpace(request.Badge))
        {
            var badge = request.Badge.Trim().ToLowerInvariant();
            query = query.Where(item =>
                item.Badge != null && item.Badge.ToLower().Contains(badge));
        }

        if (!string.IsNullOrWhiteSpace(request.Volume))
        {
            var volume = request.Volume.Trim().ToLowerInvariant();
            query = query.Where(item =>
                (item.Volume != null && item.Volume.ToLower().Contains(volume)) ||
                (item.SmallVolume != null && item.SmallVolume.ToLower().Contains(volume)) ||
                (item.MediumVolume != null && item.MediumVolume.ToLower().Contains(volume)) ||
                (item.LargeVolume != null && item.LargeVolume.ToLower().Contains(volume)));
        }

        var pageResult = await query
            .OrderBy(item => item.Category.DisplayOrder)
            .ThenBy(item => item.DisplayOrder)
            .ThenBy(item => item.Name)
            .Select(item => new AdminMenuItemDto(
                item.Id,
                item.CategoryId,
                item.Category.Name,
                item.Category.Slug,
                item.Name,
                item.PersianName,
                item.EnglishName,
                item.Description,
                item.Price,
                item.ImageUrl,
                item.GalleryImageUrls,
                item.SpecialOfferPrice,
                item.TaxPercent,
                item.IsOrderable,
                item.PreparingDurationMinutes,
                item.Calories,
                item.Allergens,
                item.Volume,
                item.SmallPrice,
                item.SmallSpecialOfferPrice,
                item.SmallVolume,
                item.SmallName,
                item.MediumPrice,
                item.MediumSpecialOfferPrice,
                item.MediumVolume,
                item.MediumName,
                item.LargePrice,
                item.LargeSpecialOfferPrice,
                item.LargeVolume,
                item.LargeName,
                item.Tags,
                item.Badge,
                item.Featured,
                item.Accent,
                item.ShortLabel,
                item.DisplayOrder,
                item.IsActive,
                item.IsBundle,
                0,
                null,
                item.PurchasePrice,
                false,
                null,
                null,
                0,
                item.ShowInPublicMenu,
                item.Category.ShowInPublicMenu))
            .ToPaginatedListAsync(pagination, cancellationToken);

        var pageItemIds = pageResult.Items.Select(item => item.Id).ToList();
        if (pageItemIds.Count == 0)
        {
            return pageResult;
        }

        var stocksByItem = await _dbContext.MenuItemStocks
            .AsNoTracking()
            .Where(s => pageItemIds.Contains(s.MenuItemId))
            .ToDictionaryAsync(s => s.MenuItemId, cancellationToken);

        var historyCountByItem = await _dbContext.MenuItemPriceHistories
            .AsNoTracking()
            .Where(h => pageItemIds.Contains(h.MenuItemId))
            .GroupBy(h => h.MenuItemId)
            .Select(g => new { MenuItemId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.MenuItemId, x => x.Count, cancellationToken);

        var bundleIds = pageResult.Items
            .Where(item => item.IsBundle)
            .Select(item => item.Id)
            .ToList();

        var linesByBundle = new Dictionary<Guid, List<Sugarista.Domain.Entities.MenuItemBundleItem>>();
        if (bundleIds.Count > 0)
        {
            var bundleLines = await _dbContext.MenuItemBundleItems
                .AsNoTracking()
                .Include(b => b.ComponentMenuItem)
                .Where(b => bundleIds.Contains(b.BundleMenuItemId))
                .ToListAsync(cancellationToken);

            linesByBundle = bundleLines
                .GroupBy(b => b.BundleMenuItemId)
                .ToDictionary(g => g.Key, g => g.ToList());
        }

        var enriched = pageResult.Items
            .Select(item =>
            {
                var hasStock = stocksByItem.TryGetValue(item.Id, out var stock);
                var historyCount = historyCountByItem.GetValueOrDefault(item.Id, 0);

                var updated = item with
                {
                    TrackInventory = hasStock,
                    StockQuantity = hasStock ? stock!.CurrentQuantity : null,
                    MinStockAlert = hasStock ? stock!.MinAlertQuantity : null,
                    PriceHistoryCount = historyCount
                };

                if (!item.IsBundle || !linesByBundle.TryGetValue(item.Id, out var lines))
                {
                    return updated;
                }

                var regularTotal = lines.Sum(entry =>
                {
                    if (entry.ComponentMenuItem is null) return 0m;
                    var (_, _, unitPrice) = BundlePricingService.ResolveComponentUnitPrice(entry.ComponentMenuItem, entry.SizeKey);
                    return unitPrice * entry.Quantity;
                });

                return updated with
                {
                    BundleItemCount = lines.Sum(l => l.Quantity),
                    BundleRegularTotal = regularTotal
                };
            })
            .ToArray();

        return new PaginatedList<AdminMenuItemDto>(enriched, pageResult.TotalCount, pageResult.Page, pageResult.PageSize);
    }
}
