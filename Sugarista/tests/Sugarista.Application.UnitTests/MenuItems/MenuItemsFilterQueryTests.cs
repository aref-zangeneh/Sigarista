using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Sugarista.Application.MenuItems.Queries.GetAdminMenuItems;
using Sugarista.Domain.Entities;
using Sugarista.Infrastructure.Data;

namespace Sugarista.Application.UnitTests.MenuItems;

public sealed class MenuItemsFilterQueryTests : IDisposable
{
    private readonly string _databaseName = $"sugarista-menu-filter-tests-{Guid.NewGuid():N}";
    private readonly InMemoryDatabaseRoot _root = new();

    private ApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(_databaseName, _root)
            .Options;

        return new ApplicationDbContext(options);
    }

    public void Dispose()
    {
        using var context = CreateContext();
        context.Database.EnsureDeleted();
    }

    [Fact]
    public async Task Handle_AppliesEveryMenuAttributeFilter()
    {
        using var context = CreateContext();
        var drinks = new Category("drinks", "نوشیدنی‌ها", 1);
        var desserts = new Category("desserts", "دسرها", 2);
        context.Categories.AddRange(drinks, desserts);

        var espresso = CreateItem(
            drinks,
            "اسپرسو",
            price: 150_000m,
            calories: 5,
            preparing: 5,
            featured: true,
            tags: ["قهوه", "پرفروش"],
            allergens: ["کافئین"],
            badge: "پیشنهاد باریستا",
            volume: "120",
            imageUrl: "/api/files/images/espresso.webp");

        var cheesecake = CreateItem(
            desserts,
            "چیزکیک",
            price: 320_000m,
            calories: 420,
            preparing: 15,
            featured: false,
            galleryImageUrls: ["/api/files/images/cheesecake-1.webp"]);
        cheesecake.SetPurchasePrice(180_000m);
        cheesecake.SetShowInPublicMenu(false);

        context.MenuItems.AddRange(espresso, cheesecake);
        await context.SaveChangesAsync();

        var espressoStock = new MenuItemStock(espresso.Id, 5);
        espressoStock.SetStock(2, 5); // low stock
        var cheesecakeStock = new MenuItemStock(cheesecake.Id, 3);
        cheesecakeStock.SetStock(0, 3); // out of stock
        context.MenuItemStocks.AddRange(espressoStock, cheesecakeStock);

        context.MenuItemPriceHistories.Add(MenuItemPriceHistory.Create(
            espresso.Id, null, null, null, 150_000m));
        await context.SaveChangesAsync();

        var handler = new GetAdminMenuItemsQueryHandler(context);

        async Task<int> CountAsync(GetAdminMenuItemsQuery query) =>
            (await handler.Handle(query, CancellationToken.None)).TotalCount;

        Assert.Equal(1, await CountAsync(new GetAdminMenuItemsQuery(CategoryId: drinks.Id)));
        Assert.Equal(1, await CountAsync(new GetAdminMenuItemsQuery(Tag: "پرفروش")));
        Assert.Equal(1, await CountAsync(new GetAdminMenuItemsQuery(Allergen: "کافئین")));
        Assert.Equal(1, await CountAsync(new GetAdminMenuItemsQuery(Badge: "باریستا")));
        Assert.Equal(1, await CountAsync(new GetAdminMenuItemsQuery(Volume: "120")));
        Assert.Equal(1, await CountAsync(new GetAdminMenuItemsQuery(MinPrice: 200_000m)));
        Assert.Equal(1, await CountAsync(new GetAdminMenuItemsQuery(MaxPrice: 200_000m)));
        Assert.Equal(1, await CountAsync(new GetAdminMenuItemsQuery(MinPurchasePrice: 100_000m)));
        Assert.Equal(1, await CountAsync(new GetAdminMenuItemsQuery(MinCalories: 300)));
        Assert.Equal(1, await CountAsync(new GetAdminMenuItemsQuery(MaxPreparingMinutes: 8)));
        Assert.Equal(1, await CountAsync(new GetAdminMenuItemsQuery(HasImage: true)));
        Assert.Equal(1, await CountAsync(new GetAdminMenuItemsQuery(HasGallery: true)));
        Assert.Equal(1, await CountAsync(new GetAdminMenuItemsQuery(ShowInPublicMenu: false)));
        Assert.Equal(1, await CountAsync(new GetAdminMenuItemsQuery(Featured: true)));
        Assert.Equal(1, await CountAsync(new GetAdminMenuItemsQuery(HasPriceHistory: true)));
        Assert.Equal(1, await CountAsync(new GetAdminMenuItemsQuery(StockState: "low")));
        Assert.Equal(1, await CountAsync(new GetAdminMenuItemsQuery(StockState: "out")));
        Assert.Equal(1, await CountAsync(new GetAdminMenuItemsQuery(Search: "دسر")));
    }

    private static MenuItem CreateItem(
        Category category,
        string persianName,
        decimal price,
        int? calories = 100,
        int? preparing = 5,
        bool featured = false,
        IEnumerable<string>? tags = null,
        IEnumerable<string>? allergens = null,
        IEnumerable<string>? galleryImageUrls = null,
        string? badge = null,
        string? volume = null,
        string? imageUrl = null)
    {
        return new MenuItem(
            categoryId: category.Id,
            persianName: persianName,
            englishName: persianName,
            description: string.Empty,
            imageUrl: imageUrl,
            galleryImageUrls: galleryImageUrls ?? [],
            specialOfferPrice: null,
            taxPercent: 9m,
            isOrderable: true,
            preparingDurationMinutes: preparing,
            calories: calories,
            allergens: allergens ?? [],
            volume: volume,
            smallPrice: null,
            smallSpecialOfferPrice: null,
            smallVolume: null,
            smallName: null,
            mediumPrice: null,
            mediumSpecialOfferPrice: null,
            mediumVolume: null,
            mediumName: null,
            largePrice: null,
            largeSpecialOfferPrice: null,
            largeVolume: null,
            largeName: null,
            tags: tags ?? [],
            badge: badge,
            featured: featured,
            accent: "#5b3425",
            shortLabel: "ب",
            displayOrder: 0,
            isActive: true,
            price: price);
    }
}
