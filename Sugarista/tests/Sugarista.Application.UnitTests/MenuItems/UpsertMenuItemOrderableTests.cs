using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.MenuItems.Commands.UpsertMenuItem;
using Sugarista.Application.UnitTests.AdminUsers;
using Sugarista.Domain.Entities;

namespace Sugarista.Application.UnitTests.MenuItems;

public class UpsertMenuItemOrderableTests
{
    private sealed class NoopImageStore : IImageFileStore
    {
        public Task<string> SaveImageAsync(UploadedImageFile image, CancellationToken cancellationToken = default) =>
            Task.FromResult("/api/files/images/noop.webp");

        public Task DeleteImageAsync(IEnumerable<string> imageUrls, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    private static UpsertMenuItemCommand Command(
        Guid categoryId,
        Guid? id = null,
        string name = "اسپرسو",
        bool isOrderable = true,
        decimal? price = null,
        decimal? specialOfferPrice = null)
    {
        return new UpsertMenuItemCommand(
            Id: id,
            CategoryId: categoryId,
            PersianName: name,
            EnglishName: name,
            Description: "",
            ImageUrl: null,
            GalleryImageUrls: [],
            SpecialOfferPrice: specialOfferPrice,
            TaxPercent: 0,
            IsOrderable: isOrderable,
            PreparingDurationMinutes: null,
            Calories: null,
            Allergens: [],
            Volume: null,
            SmallPrice: null,
            SmallSpecialOfferPrice: null,
            SmallVolume: null,
            SmallName: null,
            MediumPrice: null,
            MediumSpecialOfferPrice: null,
            MediumVolume: null,
            MediumName: null,
            LargePrice: null,
            LargeSpecialOfferPrice: null,
            LargeVolume: null,
            LargeName: null,
            Tags: [],
            Badge: null,
            Featured: false,
            Accent: "",
            ShortLabel: "",
            DisplayOrder: 0,
            IsActive: true,
            Price: price);
    }

    [Fact]
    public async Task Update_TogglesOrderableOnPricedItem_AndPersists()
    {
        using var database = new AdminTestDatabase();
        await using var db = database.CreateContext();
        var category = new Category("coffee", "قهوه", 1);
        db.Categories.Add(category);
        await db.SaveChangesAsync();

        var handler = new UpsertMenuItemCommandHandler(db, new NoopImageStore(), new FakeCurrentUserService());
        var itemId = await handler.Handle(Command(category.Id, name: "لاته", price: 150_000m), CancellationToken.None);

        await handler.Handle(Command(category.Id, itemId, name: "لاته", isOrderable: false, price: 150_000m), CancellationToken.None);
        await using (var verifyOff = database.CreateContext())
        {
            Assert.False((await verifyOff.MenuItems.SingleAsync(item => item.Id == itemId)).IsOrderable);
        }

        await handler.Handle(Command(category.Id, itemId, name: "لاته", isOrderable: true, price: 150_000m), CancellationToken.None);
        await using (var verifyOn = database.CreateContext())
        {
            Assert.True((await verifyOn.MenuItems.SingleAsync(item => item.Id == itemId)).IsOrderable);
        }
    }

    [Fact]
    public async Task SpecialOfferOnlyItem_CanBeMadeOrderable()
    {
        using var database = new AdminTestDatabase();
        await using var db = database.CreateContext();
        var category = new Category("desserts", "دسر", 1);
        db.Categories.Add(category);
        await db.SaveChangesAsync();

        var handler = new UpsertMenuItemCommandHandler(db, new NoopImageStore(), new FakeCurrentUserService());
        var itemId = await handler.Handle(
            Command(category.Id, name: "پیشنهاد ویژه", isOrderable: false, specialOfferPrice: 90_000m),
            CancellationToken.None);

        await handler.Handle(
            Command(category.Id, itemId, name: "پیشنهاد ویژه", isOrderable: true, specialOfferPrice: 90_000m),
            CancellationToken.None);

        await using var verify = database.CreateContext();
        var saved = await verify.MenuItems.SingleAsync(item => item.Id == itemId);
        Assert.Equal(0m, saved.Price);
        Assert.Equal(90_000m, saved.SpecialOfferPrice);
        Assert.True(saved.IsOrderable);
    }

    [Fact]
    public async Task UnpricedItem_CannotStayOrderable()
    {
        using var database = new AdminTestDatabase();
        await using var db = database.CreateContext();
        var category = new Category("drafts", "پیش‌نویس", 1);
        db.Categories.Add(category);
        await db.SaveChangesAsync();

        var handler = new UpsertMenuItemCommandHandler(db, new NoopImageStore(), new FakeCurrentUserService());
        var itemId = await handler.Handle(
            Command(category.Id, name: "بدون قیمت", isOrderable: true),
            CancellationToken.None);

        await using var verify = database.CreateContext();
        var saved = await verify.MenuItems.SingleAsync(item => item.Id == itemId);
        Assert.False(saved.IsOrderable);
    }
}
