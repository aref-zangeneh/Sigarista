using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Sugarista.Application.Accounting.Services;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Customers.Services;
using Sugarista.Application.Discounts.Engine;
using Sugarista.Application.Discounts.Engine.Evaluators;
using Sugarista.Application.Orders.Commands.UpdateAdminOrder;
using Sugarista.Application.Orders.Queries.GetAdminOrders;
using Sugarista.Application.Pos;
using Sugarista.Application.Pos.Commands.AmendPaidPosOrder;
using Sugarista.Application.Pos.Commands.UpsertPosOrder;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;
using Sugarista.Infrastructure.Data;
using Sugarista.Infrastructure.Printing;
using System.Text.Json;

namespace Sugarista.Application.UnitTests.Pos;

public class PosLineComplimentaryTests
{
    private sealed class FakeDateTime : IDateTime
    {
        public DateTimeOffset UtcNow { get; set; } = new(2026, 12, 30, 11, 0, 0, TimeSpan.Zero);
    }

    private sealed class FakeCurrentUser : ICurrentUserService
    {
        private readonly HashSet<string> _permissions;

        public FakeCurrentUser(string userId, bool isSuperAdmin, IEnumerable<string>? permissions = null)
        {
            UserId = userId;
            IsSuperAdmin = isSuperAdmin;
            _permissions = new HashSet<string>(permissions ?? [], StringComparer.Ordinal);
        }

        public string? UserId { get; }
        public bool IsAuthenticated => !string.IsNullOrEmpty(UserId);
        public bool IsSuperAdmin { get; }
        public IReadOnlyCollection<string> Permissions => _permissions;
        public bool HasPermission(string permission) => IsSuperAdmin || _permissions.Contains(permission);
    }

    private sealed class NoopPrintJobService : IPrintJobService
    {
        public Task EnqueueOrderReceiptsAsync(Order order, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private static ApplicationDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"pos-line-comp-{Guid.NewGuid():N}", new InMemoryDatabaseRoot())
            .Options;
        return new ApplicationDbContext(options);
    }

    private static DiscountEngine BuildDiscountEngine(ApplicationDbContext db) =>
        new(
            db,
            [new AmountOffDiscountEvaluator(), new TieredCartDiscountEvaluator(), new BuyXGetYDiscountEvaluator()],
            NullLogger<DiscountEngine>.Instance);

    private static MenuItem BuildMenuItem(Guid categoryId, string persianName, string englishName, decimal price, string code) =>
        new(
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
            code,
            1,
            true,
            price);

    private static async Task<(MenuItem Espresso, MenuItem Cake, InventoryStock EspressoStock, InventoryStock CakeStock)> SeedScenarioAsync(
        ApplicationDbContext db)
    {
        db.SiteSettings.Add(new Domain.Entities.SiteSettings
        {
            WalletEnabled = true,
            WalletCashbackPercent = 0m,
            LoyaltyEnabled = false,
            StampCardEnabled = false,
        });

        var espressoIng = new Ingredient("دان قهوه", "Espresso Beans", "pieces", "", 1, true, "main", 25_000m);
        var cakeIng = new Ingredient("کیک هویج آماده", "Carrot Cake Base", "pieces", "", 2, true, "main", 40_000m);
        db.Ingredients.AddRange(espressoIng, cakeIng);

        var espressoStock = new InventoryStock(espressoIng.Id, minAlertQuantity: 0m);
        espressoStock.Restock(50m, "موجودی اولیه");
        var cakeStock = new InventoryStock(cakeIng.Id, minAlertQuantity: 0m);
        cakeStock.Restock(20m, "موجودی اولیه");
        db.InventoryStocks.AddRange(espressoStock, cakeStock);

        var category = new Category("cafe", "کافه", 1, true);
        db.Categories.Add(category);

        var espresso = BuildMenuItem(category.Id, "اسپرسو", "Espresso", 100_000m, "ES");
        var cake = BuildMenuItem(category.Id, "کیک هویج", "Carrot Cake", 180_000m, "CK");
        db.MenuItems.AddRange(espresso, cake);

        db.RecipeItems.Add(new RecipeItem(espresso.Id, espressoIng.Id, 1m));
        db.RecipeItems.Add(new RecipeItem(cake.Id, cakeIng.Id, 1m));

        await db.SaveChangesAsync();
        return (espresso, cake, espressoStock, cakeStock);
    }

    [Fact]
    public async Task UpsertPosOrder_WithComplimentaryLine_ZeroesOnlyThatLine_SavesReason_AndStillDeductsInventory()
    {
        await using var db = CreateDb();
        var clock = new FakeDateTime();
        var (espresso, cake, espressoStock, cakeStock) = await SeedScenarioAsync(db);
        var user = new FakeCurrentUser(Guid.NewGuid().ToString(), isSuperAdmin: true);

        var handler = new UpsertPosOrderCommandHandler(
            db,
            new AccountingService(db, clock),
            new NoopPrintJobService(),
            user,
            new LoyaltyService(db),
            BuildDiscountEngine(db));

        var result = await handler.Handle(
            new UpsertPosOrderCommand(
                OrderId: null,
                CustomerName: "علی رضایی",
                CustomerPhone: "09123334455",
                Note: null,
                ServiceType: "DineIn",
                SalonTableId: null,
                Items:
                [
                    new PosOrderLineRequest(espresso.Id, null, 2, []),
                    new PosOrderLineRequest(
                        cake.Id,
                        null,
                        1,
                        [],
                        IsComplimentary: true,
                        ComplimentaryReason: "هدیه تولد مشتری"),
                ],
                Action: "PayCard"),
            CancellationToken.None);

        Assert.Equal("Paid", result.Status);
        Assert.Equal(200_000m, result.TotalAmount);

        var savedOrder = await db.Orders
            .Include(o => o.Lines)
            .Include(o => o.Payments)
            .FirstAsync(o => o.Id == result.OrderId);

        var paidLine = savedOrder.Lines.Single(l => l.MenuItemId == espresso.Id);
        var compLine = savedOrder.Lines.Single(l => l.MenuItemId == cake.Id);

        Assert.False(paidLine.IsComplimentary);
        Assert.Equal(100_000m, paidLine.UnitPrice);
        Assert.Equal(200_000m, paidLine.LineTotal);
        Assert.Null(paidLine.OriginalUnitPrice);
        Assert.Null(paidLine.ComplimentaryReason);

        Assert.True(compLine.IsComplimentary);
        Assert.Equal(0m, compLine.UnitPrice);
        Assert.Equal(0m, compLine.LineTotal);
        Assert.Equal(180_000m, compLine.OriginalUnitPrice);
        Assert.Equal("هدیه تولد مشتری", compLine.ComplimentaryReason);

        // Both paid and complimentary items MUST deduct inventory accurately
        var freshEspressoStock = await db.InventoryStocks.FirstAsync(s => s.Id == espressoStock.Id);
        var freshCakeStock = await db.InventoryStocks.FirstAsync(s => s.Id == cakeStock.Id);
        Assert.Equal(48m, freshEspressoStock.CurrentQuantity);
        Assert.Equal(19m, freshCakeStock.CurrentQuantity);

        // Mappers expose complimentary fields for both POS and Admin Order History
        var posDetail = PosOrderMapper.ToDetail(savedOrder);
        var posSummary = PosOrderMapper.ToSummary(savedOrder);
        var adminDetail = AdminOrderMapper.ToDetail(savedOrder);

        Assert.Equal(1, posSummary.ComplimentaryLineCount);
        var mappedPosComp = posDetail.Lines.Single(l => l.MenuItemId == cake.Id);
        Assert.True(mappedPosComp.IsComplimentary);
        Assert.Equal(180_000m, mappedPosComp.OriginalUnitPrice);
        Assert.Equal("هدیه تولد مشتری", mappedPosComp.ComplimentaryReason);

        var mappedAdminComp = adminDetail.Lines.Single(l => l.MenuItemId == cake.Id);
        Assert.True(mappedAdminComp.IsComplimentary);
        Assert.Equal(180_000m, mappedAdminComp.OriginalUnitPrice);
        Assert.Equal("هدیه تولد مشتری", mappedAdminComp.ComplimentaryReason);
    }

    [Fact]
    public async Task UpsertPosOrder_WhenAllLinesComplimentaryWithoutReason_CompletesCleanlyAtZeroTotal()
    {
        await using var db = CreateDb();
        var clock = new FakeDateTime();
        var (espresso, _, espressoStock, _) = await SeedScenarioAsync(db);
        var user = new FakeCurrentUser(Guid.NewGuid().ToString(), isSuperAdmin: true);

        var handler = new UpsertPosOrderCommandHandler(
            db,
            new AccountingService(db, clock),
            new NoopPrintJobService(),
            user,
            new LoyaltyService(db),
            BuildDiscountEngine(db));

        var result = await handler.Handle(
            new UpsertPosOrderCommand(
                OrderId: null,
                CustomerName: null,
                CustomerPhone: null,
                Note: null,
                ServiceType: "TakeAway",
                SalonTableId: null,
                Items:
                [
                    new PosOrderLineRequest(
                        espresso.Id,
                        null,
                        1,
                        [],
                        IsComplimentary: true,
                        ComplimentaryReason: null),
                ],
                Action: "PayCash"),
            CancellationToken.None);

        Assert.Equal("Paid", result.Status);
        Assert.Equal(0m, result.TotalAmount);

        var savedOrder = await db.Orders.Include(o => o.Lines).FirstAsync(o => o.Id == result.OrderId);
        var line = Assert.Single(savedOrder.Lines);
        Assert.True(line.IsComplimentary);
        Assert.Null(line.ComplimentaryReason);
        Assert.Equal(100_000m, line.OriginalUnitPrice);
        Assert.Equal(0m, line.LineTotal);

        var freshStock = await db.InventoryStocks.FirstAsync(s => s.Id == espressoStock.Id);
        Assert.Equal(49m, freshStock.CurrentQuantity);
    }

    [Fact]
    public async Task AmendPaidPosOrder_MarkingItemComplimentary_RefundsDifferenceAndPreservesReason()
    {
        await using var db = CreateDb();
        var clock = new FakeDateTime();
        var (espresso, cake, _, _) = await SeedScenarioAsync(db);
        var user = new FakeCurrentUser(
            Guid.NewGuid().ToString(),
            isSuperAdmin: false,
            permissions: [AdminPermissions.Pos.Create, AdminPermissions.Pos.Update]);

        var accounting = new AccountingService(db, clock);
        var upsertHandler = new UpsertPosOrderCommandHandler(
            db,
            accounting,
            new NoopPrintJobService(),
            user,
            new LoyaltyService(db),
            BuildDiscountEngine(db));

        var created = await upsertHandler.Handle(
            new UpsertPosOrderCommand(
                OrderId: null,
                CustomerName: "مریم کریمی",
                CustomerPhone: "09127778899",
                Note: null,
                ServiceType: "DineIn",
                SalonTableId: null,
                Items:
                [
                    new PosOrderLineRequest(espresso.Id, null, 1, []),
                    new PosOrderLineRequest(cake.Id, null, 1, []),
                ],
                Action: "PayCard"),
            CancellationToken.None);

        Assert.Equal(280_000m, created.TotalAmount);

        var amendHandler = new AmendPaidPosOrderCommandHandler(
            db,
            accounting,
            new NoopPrintJobService(),
            user,
            BuildDiscountEngine(db),
            clock);

        var amended = await amendHandler.Handle(
            new AmendPaidPosOrderCommand(
                OrderId: created.OrderId,
                Items:
                [
                    new PosOrderLineRequest(espresso.Id, null, 1, []),
                    new PosOrderLineRequest(
                        cake.Id,
                        null,
                        1,
                        [],
                        IsComplimentary: true,
                        ComplimentaryReason: "جبران تاخیر سرو"),
                ],
                CustomerName: "مریم کریمی",
                CustomerPhone: "09127778899",
                Note: null,
                ManagerNote: null,
                ServiceType: "DineIn",
                SalonTableId: null,
                DeliveryMethodId: null,
                PersonalCup: false,
                ManualDiscountType: null,
                ManualDiscountValue: null,
                ManualDiscountReason: null,
                ManualExtraAmount: null,
                ManualExtraReason: null,
                ExcludedAutoDiscounts: null,
                SettlementMethod: "Cash",
                SettlementReference: null,
                Reason: "رایگان کردن کیک مشتری",
                AmendedByAdminUserId: null),
            CancellationToken.None);

        Assert.Equal(280_000m, amended.PreviousTotalAmount);
        Assert.Equal(100_000m, amended.NewTotalAmount);
        Assert.Equal(-180_000m, amended.DifferenceAmount);
        Assert.Equal("Refund", amended.Direction);

        var reloaded = await db.Orders.Include(o => o.Lines).FirstAsync(o => o.Id == created.OrderId);
        var compLine = reloaded.Lines.Single(l => l.MenuItemId == cake.Id);
        Assert.True(compLine.IsComplimentary);
        Assert.Equal(0m, compLine.UnitPrice);
        Assert.Equal(180_000m, compLine.OriginalUnitPrice);
        Assert.Equal("جبران تاخیر سرو", compLine.ComplimentaryReason);
    }

    [Fact]
    public async Task GetAdminOrders_ReturnsComplimentaryLineCount_AndFindsByComplimentaryReason()
    {
        await using var db = CreateDb();
        var clock = new FakeDateTime();
        var (espresso, cake, _, _) = await SeedScenarioAsync(db);
        var user = new FakeCurrentUser(Guid.NewGuid().ToString(), isSuperAdmin: true);

        var upsertHandler = new UpsertPosOrderCommandHandler(
            db,
            new AccountingService(db, clock),
            new NoopPrintJobService(),
            user,
            new LoyaltyService(db),
            BuildDiscountEngine(db));

        await upsertHandler.Handle(
            new UpsertPosOrderCommand(
                OrderId: null,
                CustomerName: "نیما",
                CustomerPhone: "09120001122",
                Note: null,
                ServiceType: "TakeAway",
                SalonTableId: null,
                Items:
                [
                    new PosOrderLineRequest(espresso.Id, null, 1, []),
                    new PosOrderLineRequest(
                        cake.Id,
                        null,
                        1,
                        [],
                        IsComplimentary: true,
                        ComplimentaryReason: "جبران خطای باریستا"),
                ],
                Action: "PayCash"),
            CancellationToken.None);

        var queryHandler = new GetAdminOrdersQueryHandler(db, user);
        var list = await queryHandler.Handle(
            new GetAdminOrdersQuery(Search: "خطای باریستا"),
            CancellationToken.None);

        var row = Assert.Single(list.Items);
        Assert.Equal(1, row.ComplimentaryLineCount);
        Assert.Equal(100_000m, row.TotalAmount);
    }

    [Fact]
    public async Task UpsertPosOrder_WithPartialComplimentaryQuantity_BillsOnlyRemainingUnits_DeductsFullInventory_AndBuildsThermalReceipt()
    {
        await using var db = CreateDb();
        var clock = new FakeDateTime();
        var (espresso, _, espressoStock, _) = await SeedScenarioAsync(db);
        var user = new FakeCurrentUser(Guid.NewGuid().ToString(), isSuperAdmin: true);
        var printService = new ReceiptPrintJobService(db, NullLogger<ReceiptPrintJobService>.Instance);

        var handler = new UpsertPosOrderCommandHandler(
            db,
            new AccountingService(db, clock),
            printService,
            user,
            new LoyaltyService(db),
            BuildDiscountEngine(db));

        // 6 × Espresso @ 100,000 Toman, with 2 complimentary → 4 billed (400,000), 2 free (−200,000)
        var result = await handler.Handle(
            new UpsertPosOrderCommand(
                OrderId: null,
                CustomerName: "سارا محمدی",
                CustomerPhone: "09129998877",
                Note: null,
                ServiceType: "DineIn",
                SalonTableId: null,
                Items:
                [
                    new PosOrderLineRequest(
                        espresso.Id,
                        null,
                        6,
                        [],
                        IsComplimentary: true,
                        ComplimentaryReason: "هدیه مشتری",
                        ComplimentaryQuantity: 2),
                ],
                Action: "PayCard"),
            CancellationToken.None);

        Assert.Equal("Paid", result.Status);
        Assert.Equal(400_000m, result.TotalAmount);

        var savedOrder = await db.Orders
            .Include(o => o.Lines)
            .FirstAsync(o => o.Id == result.OrderId);
        var line = Assert.Single(savedOrder.Lines);

        Assert.True(line.IsComplimentary);
        Assert.Equal(6, line.Quantity);
        Assert.Equal(2, line.ComplimentaryQuantity);
        Assert.Equal(2, line.EffectiveComplimentaryQuantity);
        Assert.Equal(4, line.BillableQuantity);
        Assert.Equal(100_000m, line.OriginalUnitPrice);
        Assert.Equal(100_000m, line.UnitPrice);
        Assert.Equal(400_000m, line.LineTotal);
        Assert.Equal("هدیه مشتری", line.ComplimentaryReason);

        // Inventory MUST deduct ALL 6 physical units (not just 4 billable units)
        var freshStock = await db.InventoryStocks.FirstAsync(s => s.Id == espressoStock.Id);
        Assert.Equal(44m, freshStock.CurrentQuantity);

        // POS & Admin mappers expose ComplimentaryQuantity = 2
        var posDetail = PosOrderMapper.ToDetail(savedOrder);
        var adminDetail = AdminOrderMapper.ToDetail(savedOrder);
        Assert.Equal(2, Assert.Single(posDetail.Lines).ComplimentaryQuantity);
        Assert.Equal(2, Assert.Single(adminDetail.Lines).ComplimentaryQuantity);

        // Thermal print job payload clearly shows 6 total, 2 free, 4 billed, 400,000 paid, 600,000 original, 200,000 savings
        var customerJob = await db.PrintJobs
            .FirstAsync(j => j.OrderId == savedOrder.Id && j.CopyType == PrintJobCopyType.Customer);
        using var doc = JsonDocument.Parse(customerJob.PayloadJson);
        var itemEl = doc.RootElement.GetProperty("items")[0];
        Assert.Equal(6, itemEl.GetProperty("quantity").GetInt32());
        Assert.Equal(2, itemEl.GetProperty("complimentaryQuantity").GetInt32());
        Assert.Equal(4, itemEl.GetProperty("billableQuantity").GetInt32());
        Assert.True(itemEl.GetProperty("isComplimentary").GetBoolean());
        Assert.Equal("۴۰۰٬۰۰۰", itemEl.GetProperty("totalLabel").GetString());
        Assert.Equal("۶۰۰٬۰۰۰", itemEl.GetProperty("originalTotalLabel").GetString());
        Assert.Equal("۲۰۰٬۰۰۰", itemEl.GetProperty("complimentaryAmountLabel").GetString());
        Assert.Equal("هدیه مشتری", itemEl.GetProperty("complimentaryReason").GetString());
    }

    [Fact]
    public async Task AmendPaidPosOrder_MakingTwoOfSixUnitsComplimentary_RefundsExactComplimentarySlice()
    {
        await using var db = CreateDb();
        var clock = new FakeDateTime();
        var (espresso, _, _, _) = await SeedScenarioAsync(db);
        var user = new FakeCurrentUser(
            Guid.NewGuid().ToString(),
            isSuperAdmin: false,
            permissions: [AdminPermissions.Pos.Create, AdminPermissions.Pos.Update]);

        var accounting = new AccountingService(db, clock);
        var upsertHandler = new UpsertPosOrderCommandHandler(
            db,
            accounting,
            new NoopPrintJobService(),
            user,
            new LoyaltyService(db),
            BuildDiscountEngine(db));

        var created = await upsertHandler.Handle(
            new UpsertPosOrderCommand(
                OrderId: null,
                CustomerName: "رضا",
                CustomerPhone: "09124445566",
                Note: null,
                ServiceType: "DineIn",
                SalonTableId: null,
                Items: [new PosOrderLineRequest(espresso.Id, null, 6, [])],
                Action: "PayCard"),
            CancellationToken.None);

        Assert.Equal(600_000m, created.TotalAmount);

        var amendHandler = new AmendPaidPosOrderCommandHandler(
            db,
            accounting,
            new NoopPrintJobService(),
            user,
            BuildDiscountEngine(db),
            clock);

        var amended = await amendHandler.Handle(
            new AmendPaidPosOrderCommand(
                OrderId: created.OrderId,
                Items:
                [
                    new PosOrderLineRequest(
                        espresso.Id,
                        null,
                        6,
                        [],
                        IsComplimentary: true,
                        ComplimentaryReason: "مهمان مجموعه",
                        ComplimentaryQuantity: 2),
                ],
                CustomerName: "رضا",
                CustomerPhone: "09124445566",
                Note: null,
                ManagerNote: null,
                ServiceType: "DineIn",
                SalonTableId: null,
                DeliveryMethodId: null,
                PersonalCup: false,
                ManualDiscountType: null,
                ManualDiscountValue: null,
                ManualDiscountReason: null,
                ManualExtraAmount: null,
                ManualExtraReason: null,
                ExcludedAutoDiscounts: null,
                SettlementMethod: "Cash",
                SettlementReference: null,
                Reason: "۲ عدد از ۶ عدد رایگان شد",
                AmendedByAdminUserId: null),
            CancellationToken.None);

        Assert.Equal(600_000m, amended.PreviousTotalAmount);
        Assert.Equal(400_000m, amended.NewTotalAmount);
        Assert.Equal(-200_000m, amended.DifferenceAmount);
        Assert.Equal("Refund", amended.Direction);

        var reloaded = await db.Orders.Include(o => o.Lines).FirstAsync(o => o.Id == created.OrderId);
        var line = Assert.Single(reloaded.Lines);
        Assert.Equal(2, line.ComplimentaryQuantity);
        Assert.Equal(4, line.BillableQuantity);
        Assert.Equal(400_000m, line.LineTotal);
    }

    [Fact]
    public void UpsertPosOrderValidator_RejectsComplimentaryQuantityExceedingLineQuantity()
    {
        var validator = new UpsertPosOrderCommandValidator();
        var invalid = validator.Validate(
            new UpsertPosOrderCommand(
                OrderId: null,
                CustomerName: null,
                CustomerPhone: null,
                Note: null,
                ServiceType: "TakeAway",
                SalonTableId: null,
                Items:
                [
                    new PosOrderLineRequest(
                        Guid.NewGuid(),
                        null,
                        6,
                        [],
                        IsComplimentary: true,
                        ComplimentaryReason: null,
                        ComplimentaryQuantity: 7),
                ],
                Action: "PayCash"));

        Assert.False(invalid.IsValid);
    }
}
