using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Common.Interfaces;

namespace Sugarista.Application.MenuItems.Queries.GetAdminMenuItems;

/// <summary>
/// Distinct values and numeric ranges used to build the menu-item table filter
/// panel. Keeping this in one query avoids the admin panel guessing tag,
/// allergen, badge or volume values from the current page only.
/// </summary>
public record GetMenuItemFilterFacetsQuery : IRequest<MenuItemFilterFacetsDto>;

public record MenuItemFilterFacetsDto(
    IReadOnlyCollection<string> Tags,
    IReadOnlyCollection<string> Allergens,
    IReadOnlyCollection<string> Badges,
    IReadOnlyCollection<string> Volumes,
    decimal MinPrice,
    decimal MaxPrice,
    decimal MinTaxPercent,
    decimal MaxTaxPercent,
    decimal? MinPurchasePrice,
    decimal? MaxPurchasePrice,
    int? MinCalories,
    int? MaxCalories,
    int? MinPreparingMinutes,
    int? MaxPreparingMinutes,
    int MinDisplayOrder,
    int MaxDisplayOrder);

public class GetMenuItemFilterFacetsQueryHandler
    : IRequestHandler<GetMenuItemFilterFacetsQuery, MenuItemFilterFacetsDto>
{
    private readonly IApplicationDbContext _dbContext;

    public GetMenuItemFilterFacetsQueryHandler(IApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<MenuItemFilterFacetsDto> Handle(
        GetMenuItemFilterFacetsQuery request,
        CancellationToken cancellationToken)
    {
        var items = _dbContext.MenuItems.AsNoTracking();

        var tags = await items
            .SelectMany(item => item.Tags)
            .Where(tag => tag != string.Empty)
            .Distinct()
            .OrderBy(tag => tag)
            .ToListAsync(cancellationToken);

        var allergens = await items
            .SelectMany(item => item.Allergens)
            .Where(allergen => allergen != string.Empty)
            .Distinct()
            .OrderBy(allergen => allergen)
            .ToListAsync(cancellationToken);

        var badges = await items
            .Where(item => item.Badge != null && item.Badge != string.Empty)
            .Select(item => item.Badge!)
            .Distinct()
            .OrderBy(badge => badge)
            .ToListAsync(cancellationToken);

        var mainVolumes = await items
            .Where(item => item.Volume != null && item.Volume != string.Empty)
            .Select(item => item.Volume!)
            .Distinct()
            .ToListAsync(cancellationToken);
        var smallVolumes = await items
            .Where(item => item.SmallVolume != null && item.SmallVolume != string.Empty)
            .Select(item => item.SmallVolume!)
            .Distinct()
            .ToListAsync(cancellationToken);
        var mediumVolumes = await items
            .Where(item => item.MediumVolume != null && item.MediumVolume != string.Empty)
            .Select(item => item.MediumVolume!)
            .Distinct()
            .ToListAsync(cancellationToken);
        var largeVolumes = await items
            .Where(item => item.LargeVolume != null && item.LargeVolume != string.Empty)
            .Select(item => item.LargeVolume!)
            .Distinct()
            .ToListAsync(cancellationToken);

        var volumes = mainVolumes
            .Concat(smallVolumes)
            .Concat(mediumVolumes)
            .Concat(largeVolumes)
            .Where(volume => volume != string.Empty)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(volume => volume)
            .ToList();

        var minPrice = await items.MinAsync(item => (decimal?)item.Price, cancellationToken) ?? 0m;
        var maxPrice = await items.MaxAsync(item => (decimal?)item.Price, cancellationToken) ?? 0m;
        var minTax = await items.MinAsync(item => (decimal?)item.TaxPercent, cancellationToken) ?? 0m;
        var maxTax = await items.MaxAsync(item => (decimal?)item.TaxPercent, cancellationToken) ?? 0m;
        var minPurchasePrice = await items
            .Where(item => item.PurchasePrice != null)
            .MinAsync(item => item.PurchasePrice, cancellationToken);
        var maxPurchasePrice = await items
            .Where(item => item.PurchasePrice != null)
            .MaxAsync(item => item.PurchasePrice, cancellationToken);
        var minCalories = await items
            .Where(item => item.Calories != null)
            .MinAsync(item => item.Calories, cancellationToken);
        var maxCalories = await items
            .Where(item => item.Calories != null)
            .MaxAsync(item => item.Calories, cancellationToken);
        var minPreparing = await items
            .Where(item => item.PreparingDurationMinutes != null)
            .MinAsync(item => item.PreparingDurationMinutes, cancellationToken);
        var maxPreparing = await items
            .Where(item => item.PreparingDurationMinutes != null)
            .MaxAsync(item => item.PreparingDurationMinutes, cancellationToken);
        var minDisplayOrder = await items.MinAsync(item => (int?)item.DisplayOrder, cancellationToken) ?? 0;
        var maxDisplayOrder = await items.MaxAsync(item => (int?)item.DisplayOrder, cancellationToken) ?? 0;

        return new MenuItemFilterFacetsDto(
            tags,
            allergens,
            badges,
            volumes,
            minPrice,
            maxPrice,
            minTax,
            maxTax,
            minPurchasePrice,
            maxPurchasePrice,
            minCalories,
            maxCalories,
            minPreparing,
            maxPreparing,
            minDisplayOrder,
            maxDisplayOrder);
    }
}
