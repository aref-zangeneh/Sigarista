using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Sugarista.Application.Categories.Commands.UpsertCategory;
using Sugarista.Application.Categories.Queries.GetAdminCategories;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Menu.Queries.GetPublicMenu;
using Sugarista.Application.MenuItems.Queries.GetAdminMenuItems;
using Sugarista.Domain.Entities;
using Sugarista.Infrastructure.Data;

namespace Sugarista.Application.UnitTests.Categories;

public class CategoryPublicMenuVisibilityTests
{
    private sealed class FakeOriginProvider : IPublicOriginProvider
    {
        public string PublicOrigin => "https://sugarista.ir";
    }

    private static ApplicationDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"cat-visibility-{Guid.NewGuid():N}", new InMemoryDatabaseRoot())
            .Options;
        return new ApplicationDbContext(options);
    }

    private static MenuItem BuildItem(Guid categoryId, string persianName, string englishName, decimal price, bool showInPublicMenu = true)
    {
        var item = new MenuItem(
            categoryId,
            persianName,
            englishName,
            "",
            null,
            [],
            null,
            0m,
            true,
            5,
            null,
            [],
            null,
            null, null, null, null,
            null, null, null, null,
            null, null, null, null,
            [],
            null,
            false,
            "",
            "IT",
            1,
            true,
            price);
        item.SetShowInPublicMenu(showInPublicMenu);
        return item;
    }

    [Fact]
    public async Task PosOnlyCategory_IsHiddenInPublicMenu_WithAllItsItems_ButVisibleInPos()
    {
        await using var db = CreateDb();
        var publicCat = new Category("coffee", "قهوه", 1, isActive: true, imageUrl: null, showInPublicMenu: true);
        var posOnlyCat = new Category("pos-extras", "موارد ویژه صندوق", 2, isActive: true, imageUrl: null, showInPublicMenu: false);
        var inactiveCat = new Category("archived", "آرشیو", 3, isActive: false, imageUrl: null, showInPublicMenu: true);
        db.Categories.AddRange(publicCat, posOnlyCat, inactiveCat);

        var espresso = BuildItem(publicCat.Id, "اسپرسو", "Espresso", 100_000m, showInPublicMenu: true);
        var posExtra = BuildItem(posOnlyCat.Id, "شات اضافه ویژه", "POS Extra Shot", 40_000m, showInPublicMenu: true);
        var archivedItem = BuildItem(inactiveCat.Id, "آیتم آرشیوی", "Archived", 50_000m, showInPublicMenu: true);
        db.MenuItems.AddRange(espresso, posExtra, archivedItem);
        await db.SaveChangesAsync();

        var handler = new GetPublicMenuQueryHandler(db);

        // Customer digital menu (IncludeHiddenFromPublicMenu = false)
        var publicMenu = await handler.Handle(new GetPublicMenuQuery(IncludeHiddenFromPublicMenu: false), CancellationToken.None);
        Assert.Single(publicMenu.Categories);
        Assert.Equal("coffee", publicMenu.Categories.First().Slug);
        Assert.Single(publicMenu.Items);
        Assert.Equal(espresso.Id, publicMenu.Items.First().Id);

        // POS menu (IncludeHiddenFromPublicMenu = true)
        var posMenu = await handler.Handle(new GetPublicMenuQuery(IncludeHiddenFromPublicMenu: true), CancellationToken.None);
        Assert.Equal(2, posMenu.Categories.Count);
        Assert.Contains(posMenu.Categories, c => c.Slug == "coffee");
        Assert.Contains(posMenu.Categories, c => c.Slug == "pos-extras");
        Assert.DoesNotContain(posMenu.Categories, c => c.Slug == "archived");

        Assert.Equal(2, posMenu.Items.Count);
        Assert.Contains(posMenu.Items, i => i.Id == espresso.Id);
        Assert.Contains(posMenu.Items, i => i.Id == posExtra.Id);
        Assert.DoesNotContain(posMenu.Items, i => i.Id == archivedItem.Id);
    }

    [Fact]
    public async Task UpsertCategoryCommand_Persists_And_Toggles_ShowInPublicMenu()
    {
        await using var db = CreateDb();
        var handler = new UpsertCategoryCommandHandler(db, new FakeOriginProvider());

        // Create POS-only category
        var id = await handler.Handle(
            new UpsertCategoryCommand(null, "staff-pos", "فروش داخلی صندوق", 10, true, null, ShowInPublicMenu: false),
            CancellationToken.None);

        var created = await db.Categories.FirstAsync(c => c.Id == id);
        Assert.True(created.IsActive);
        Assert.False(created.ShowInPublicMenu);

        // Toggle back to public
        await handler.Handle(
            new UpsertCategoryCommand(id, "staff-pos", "فروش داخلی صندوق", 10, true, null, ShowInPublicMenu: true),
            CancellationToken.None);

        var updated = await db.Categories.FirstAsync(c => c.Id == id);
        Assert.True(updated.ShowInPublicMenu);
    }

    [Fact]
    public async Task AdminQueries_Expose_And_Filter_Category_ShowInPublicMenu()
    {
        await using var db = CreateDb();
        var publicCat = new Category("drinks", "نوشیدنی", 1, isActive: true, imageUrl: null, showInPublicMenu: true);
        var posOnlyCat = new Category("internal-pos", "اقلام صندوق", 2, isActive: true, imageUrl: null, showInPublicMenu: false);
        db.Categories.AddRange(publicCat, posOnlyCat);

        var publicItem = BuildItem(publicCat.Id, "لاته", "Latte", 140_000m, showInPublicMenu: true);
        var catHiddenItem = BuildItem(posOnlyCat.Id, "کیسه کاغذی", "Paper Bag", 15_000m, showInPublicMenu: true);
        db.MenuItems.AddRange(publicItem, catHiddenItem);
        await db.SaveChangesAsync();

        var catHandler = new GetAdminCategoriesQueryHandler(db);
        var posOnlyCats = await catHandler.Handle(new GetAdminCategoriesQuery(IsActive: true, ShowInPublicMenu: false), CancellationToken.None);
        Assert.Single(posOnlyCats.Items);
        Assert.Equal(posOnlyCat.Id, posOnlyCats.Items.First().Id);
        Assert.False(posOnlyCats.Items.First().ShowInPublicMenu);

        var itemHandler = new GetAdminMenuItemsQueryHandler(db);
        var visibleItems = await itemHandler.Handle(new GetAdminMenuItemsQuery(ShowInPublicMenu: true), CancellationToken.None);
        Assert.Single(visibleItems.Items);
        Assert.Equal(publicItem.Id, visibleItems.Items.First().Id);
        Assert.True(visibleItems.Items.First().CategoryShowInPublicMenu);

        var hiddenItems = await itemHandler.Handle(new GetAdminMenuItemsQuery(ShowInPublicMenu: false), CancellationToken.None);
        Assert.Single(hiddenItems.Items);
        Assert.Equal(catHiddenItem.Id, hiddenItems.Items.First().Id);
        Assert.False(hiddenItems.Items.First().CategoryShowInPublicMenu);
    }

    [Fact]
    public async Task HideUnavailableItemsInPublicMenu_HidesOutOfStockAndNonOrderable_OnlyInPublicMenu_NotInPos()
    {
        await using var db = CreateDb();
        var settings = new Domain.Entities.SiteSettings
        {
            HideUnavailableItemsInPublicMenu = true,
        };
        db.SiteSettings.Add(settings);

        var cat = new Category("desserts", "دسرها", 1, isActive: true, imageUrl: null, showInPublicMenu: true);
        db.Categories.Add(cat);

        var available = BuildItem(cat.Id, "کیک شکلاتی", "Choc Cake", 150_000m, showInPublicMenu: true);
        var manuallyUnavailable = new MenuItem(
            cat.Id, "تارت توت‌فرنگی", "Berry Tart", "", null, [], null, 0m,
            isOrderable: false, 5, null, [], null,
            null, null, null, null, null, null, null, null, null, null, null, null,
            [], null, false, "", "BT", 2, true, 160_000m);
        var outOfStock = BuildItem(cat.Id, "چیزکیک", "Cheesecake", 180_000m, showInPublicMenu: true);
        db.MenuItems.AddRange(available, manuallyUnavailable, outOfStock);

        var zeroStock = new MenuItemStock(outOfStock.Id, minAlertQuantity: 1m);
        db.MenuItemStocks.Add(zeroStock);
        await db.SaveChangesAsync();

        var handler = new GetPublicMenuQueryHandler(db);

        // Customer digital menu (IncludeHiddenFromPublicMenu = false): ONLY available item is returned
        var publicMenu = await handler.Handle(new GetPublicMenuQuery(IncludeHiddenFromPublicMenu: false), CancellationToken.None);
        Assert.Single(publicMenu.Items);
        Assert.Equal(available.Id, publicMenu.Items.First().Id);

        // POS menu (IncludeHiddenFromPublicMenu = true): ALL 3 items remain visible!
        var posMenu = await handler.Handle(new GetPublicMenuQuery(IncludeHiddenFromPublicMenu: true), CancellationToken.None);
        Assert.Equal(3, posMenu.Items.Count);
        Assert.Contains(posMenu.Items, i => i.Id == available.Id && i.IsOrderable);
        Assert.Contains(posMenu.Items, i => i.Id == manuallyUnavailable.Id && !i.IsOrderable);
        Assert.Contains(posMenu.Items, i => i.Id == outOfStock.Id && !i.IsOrderable);

        // Turn toggle OFF -> Customer digital menu shows all 3 items again
        settings.HideUnavailableItemsInPublicMenu = false;
        await db.SaveChangesAsync();

        var publicMenuWhenOff = await handler.Handle(new GetPublicMenuQuery(IncludeHiddenFromPublicMenu: false), CancellationToken.None);
        Assert.Equal(3, publicMenuWhenOff.Items.Count);
    }
}
