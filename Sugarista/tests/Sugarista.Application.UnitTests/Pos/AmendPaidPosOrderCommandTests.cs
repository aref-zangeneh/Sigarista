using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Sugarista.Application.Accounting.Services;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Customers.Services;
using Sugarista.Application.Discounts.Engine;
using Sugarista.Application.Discounts.Engine.Evaluators;
using Sugarista.Application.Pos;
using Sugarista.Application.Pos.Commands.AmendPaidPosOrder;
using Sugarista.Application.Pos.Commands.UpsertPosOrder;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;
using Sugarista.Domain.Exceptions;
using Sugarista.Infrastructure.Data;

namespace Sugarista.Application.UnitTests.Pos;

public class AmendPaidPosOrderCommandTests
{
    private sealed class FakeDateTime : IDateTime
    {
        public DateTimeOffset UtcNow { get; set; } = new(2026, 12, 26, 14, 0, 0, TimeSpan.Zero);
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

    private sealed class SpyPrintJobService : IPrintJobService
    {
        public List<Guid> EnqueuedOrderIds { get; } = [];

        public Task EnqueueOrderReceiptsAsync(Order order, CancellationToken cancellationToken)
        {
            EnqueuedOrderIds.Add(order.Id);
            return Task.CompletedTask;
        }
    }

    private sealed class NoopPrintJobService : IPrintJobService
    {
        public Task EnqueueOrderReceiptsAsync(Order order, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private static ApplicationDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"pos-amend-{Guid.NewGuid():N}", new InMemoryDatabaseRoot())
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

    private static async Task<(MenuItem Espresso, MenuItem Latte, MenuItem Mocha, Customer Customer, InventoryStock EspressoStock, InventoryStock LatteStock)> SeedScenarioAsync(
        ApplicationDbContext db,
        decimal walletBalance = 0m)
    {
        var settings = new Domain.Entities.SiteSettings
        {
            WalletEnabled = true,
            WalletCashbackPercent = 0m,
            LoyaltyEnabled = false,
            StampCardEnabled = false,
        };
        db.SiteSettings.Add(settings);

        var espressoIng = new Ingredient("دان اسپرسو", "Espresso Beans", "pieces", "", 1, true, "main", 20_000m);
        var latteIng = new Ingredient("شیر لاته", "Latte Milk", "pieces", "", 2, true, "main", 30_000m);
        db.Ingredients.AddRange(espressoIng, latteIng);

        var espressoStock = new InventoryStock(espressoIng.Id, minAlertQuantity: 0m);
        espressoStock.Restock(50m, "موجودی اولیه تست");
        var latteStock = new InventoryStock(latteIng.Id, minAlertQuantity: 0m);
        latteStock.Restock(50m, "موجودی اولیه تست");
        db.InventoryStocks.AddRange(espressoStock, latteStock);

        var category = new Category("coffee", "قهوه", 1, true);
        db.Categories.Add(category);

        var espresso = BuildMenuItem(category.Id, "اسپرسو", "Espresso", 100_000m, "ES");
        var latte = BuildMenuItem(category.Id, "لاته", "Latte", 150_000m, "LA");
        var mocha = BuildMenuItem(category.Id, "موکا", "Mocha", 100_000m, "MO");
        db.MenuItems.AddRange(espresso, latte, mocha);

        db.RecipeItems.Add(new RecipeItem(espresso.Id, espressoIng.Id, 1m));
        db.RecipeItems.Add(new RecipeItem(latte.Id, latteIng.Id, 1m));
        db.RecipeItems.Add(new RecipeItem(mocha.Id, espressoIng.Id, 1m));

        var customer = new Customer("سارا احمدی", "09121112233", "POS");
        db.Customers.Add(customer);
        if (walletBalance > 0m)
        {
            var wallet = new CustomerWallet(customer.Id);
            wallet.Credit(walletBalance);
            db.CustomerWallets.Add(wallet);
        }

        await db.SaveChangesAsync();
        return (espresso, latte, mocha, customer, espressoStock, latteStock);
    }

    private static async Task<UpsertPosOrderResultDto> CreatePaidPosOrderAsync(
        ApplicationDbContext db,
        FakeCurrentUser user,
        FakeDateTime clock,
        MenuItem item,
        Customer customer,
        string action = "PayCash",
        int qty = 1)
    {
        var accounting = new AccountingService(db, clock);
        var handler = new UpsertPosOrderCommandHandler(
            db,
            accounting,
            new NoopPrintJobService(),
            user,
            new LoyaltyService(db),
            BuildDiscountEngine(db));

        return await handler.Handle(
            new UpsertPosOrderCommand(
                OrderId: null,
                CustomerName: customer.PersianName,
                CustomerPhone: customer.PhoneNumber,
                Note: null,
                ServiceType: "TakeAway",
                SalonTableId: null,
                Items: [new PosOrderLineRequest(item.Id, null, qty, [])],
                Action: action),
            CancellationToken.None);
    }

    [Fact]
    public async Task Upgrade_Paid_Order_Collects_Difference_Reconciles_Inventory_Accounting_And_Enqueues_Receipt()
    {
        await using var db = CreateDb();
        var clock = new FakeDateTime();
        var (espresso, latte, _, customer, espressoStock, latteStock) = await SeedScenarioAsync(db);
        var user = new FakeCurrentUser(
            Guid.NewGuid().ToString(),
            isSuperAdmin: false,
            [AdminPermissions.Pos.Create, AdminPermissions.Pos.Pay, AdminPermissions.Pos.Update]);
        var paid = await CreatePaidPosOrderAsync(db, user, clock, espresso, customer, action: "PayCash", qty: 1);

        // Initial stock: Espresso went 50 -> 49, Latte still 50
        Assert.Equal(49m, (await db.InventoryStocks.FirstAsync(s => s.Id == espressoStock.Id)).CurrentQuantity);
        Assert.Equal(50m, (await db.InventoryStocks.FirstAsync(s => s.Id == latteStock.Id)).CurrentQuantity);

        var spyPrint = new SpyPrintJobService();
        var accounting = new AccountingService(db, clock);
        var handler = new AmendPaidPosOrderCommandHandler(
            db,
            accounting,
            spyPrint,
            user,
            BuildDiscountEngine(db),
            clock);

        // Amend: replace Espresso (100k) with Latte (150k), collect +50k via Card
        clock.UtcNow = clock.UtcNow.AddMinutes(5);
        var result = await handler.Handle(
            new AmendPaidPosOrderCommand(
                OrderId: paid.OrderId,
                Items: [new PosOrderLineRequest(latte.Id, null, 1, [])],
                ServiceType: "TakeAway",
                CustomerName: customer.PersianName,
                CustomerPhone: customer.PhoneNumber,
                Note: "تغییر به لاته",
                SettlementMethod: "Card",
                Reason: "مشتری لاته خواست"),
            CancellationToken.None);

        Assert.Equal(100_000m, result.PreviousTotalAmount);
        Assert.Equal(150_000m, result.NewTotalAmount);
        Assert.Equal(50_000m, result.DifferenceAmount);
        Assert.Equal("Collect", result.Direction);
        Assert.Equal("Card", result.SettlementMethod);
        Assert.Equal("Split", result.PaymentMethod);
        Assert.Equal(2, result.PaymentLegs.Count);

        var updatedOrder = await db.Orders.Include(o => o.Lines).Include(o => o.Payments).FirstAsync(o => o.Id == paid.OrderId);
        Assert.Equal(OrderStatus.Paid, updatedOrder.Status);
        Assert.Equal(150_000m, updatedOrder.TotalAmount);
        Assert.Equal(150_000m, updatedOrder.AmountPaid);
        Assert.Single(updatedOrder.Lines);
        Assert.Equal(latte.Id, updatedOrder.Lines.First().MenuItemId);
        Assert.Contains("اصلاح سفارش", updatedOrder.ManagerNote ?? string.Empty);

        // Inventory restored for Espresso (49 -> 50) and deducted for Latte (50 -> 49)
        Assert.Equal(50m, (await db.InventoryStocks.FirstAsync(s => s.Id == espressoStock.Id)).CurrentQuantity);
        Assert.Equal(49m, (await db.InventoryStocks.FirstAsync(s => s.Id == latteStock.Id)).CurrentQuantity);

        // Accounting: balanced incremental journal entry posted for +50k Card & +10k COGS delta
        var entries = await db.JournalEntries.Include(e => e.Lines).Where(e => e.SourceId == paid.OrderId).ToListAsync();
        Assert.True(entries.Count >= 2);
        var amendmentEntry = entries.Single(e => e.Description.Contains("اصلاح سفارش"));
        Assert.Equal(amendmentEntry.Lines.Sum(l => l.Debit), amendmentEntry.Lines.Sum(l => l.Credit));
        Assert.Equal(60_000m, amendmentEntry.Lines.Sum(l => l.Debit)); // 50k revenue + 10k COGS delta

        // Receipt re-enqueued
        Assert.Contains(paid.OrderId, spyPrint.EnqueuedOrderIds);
    }

    [Fact]
    public async Task Downgrade_Paid_Order_Refunds_To_Customer_Wallet_And_Posts_Balanced_Reversal()
    {
        await using var db = CreateDb();
        var clock = new FakeDateTime();
        var (espresso, latte, _, customer, _, _) = await SeedScenarioAsync(db, walletBalance: 10_000m);
        var user = new FakeCurrentUser(Guid.NewGuid().ToString(), isSuperAdmin: true);
        var paid = await CreatePaidPosOrderAsync(db, user, clock, latte, customer, action: "PayCard", qty: 1);

        var accounting = new AccountingService(db, clock);
        var handler = new AmendPaidPosOrderCommandHandler(
            db,
            accounting,
            new SpyPrintJobService(),
            user,
            BuildDiscountEngine(db),
            clock);

        // Downgrade: Latte (150k) -> Espresso (100k), refund 50k to Wallet
        var result = await handler.Handle(
            new AmendPaidPosOrderCommand(
                OrderId: paid.OrderId,
                Items: [new PosOrderLineRequest(espresso.Id, null, 1, [])],
                ServiceType: "TakeAway",
                CustomerName: customer.PersianName,
                CustomerPhone: customer.PhoneNumber,
                SettlementMethod: "Wallet",
                Reason: "تعویض به اسپرسو"),
            CancellationToken.None);

        Assert.Equal(150_000m, result.PreviousTotalAmount);
        Assert.Equal(100_000m, result.NewTotalAmount);
        Assert.Equal(-50_000m, result.DifferenceAmount);
        Assert.Equal("Refund", result.Direction);
        Assert.Equal("Wallet", result.SettlementMethod);

        // Wallet credited: 10k + 50k = 60k
        var refreshedWallet = await db.CustomerWallets.FirstAsync(w => w.CustomerId == customer.Id);
        Assert.Equal(60_000m, refreshedWallet.Balance);
        var walletTx = await db.WalletTransactions.Where(t => t.WalletId == refreshedWallet.Id).OrderByDescending(t => t.CreatedAt).FirstAsync();
        Assert.Equal(WalletTransactionType.Refund, walletTx.Type);
        Assert.Equal(50_000m, walletTx.Amount);

        var updatedOrder = await db.Orders.FirstAsync(o => o.Id == paid.OrderId);
        Assert.Equal(100_000m, updatedOrder.TotalAmount);
        Assert.Equal(100_000m, updatedOrder.AmountPaid);
    }

    [Fact]
    public async Task Downgrade_Paid_Order_Refunds_To_Cash_And_Posts_Balanced_Journal()
    {
        await using var db = CreateDb();
        var clock = new FakeDateTime();
        var (espresso, latte, _, customer, _, _) = await SeedScenarioAsync(db);
        var user = new FakeCurrentUser(Guid.NewGuid().ToString(), isSuperAdmin: true);
        var paid = await CreatePaidPosOrderAsync(db, user, clock, latte, customer, action: "PayCash", qty: 1);

        var accounting = new AccountingService(db, clock);
        var handler = new AmendPaidPosOrderCommandHandler(
            db,
            accounting,
            new SpyPrintJobService(),
            user,
            BuildDiscountEngine(db),
            clock);

        var result = await handler.Handle(
            new AmendPaidPosOrderCommand(
                OrderId: paid.OrderId,
                Items: [new PosOrderLineRequest(espresso.Id, null, 1, [])],
                ServiceType: "TakeAway",
                CustomerName: customer.PersianName,
                CustomerPhone: customer.PhoneNumber,
                SettlementMethod: "Cash",
                Reason: "استرداد نقدی مابه‌التفاوت"),
            CancellationToken.None);

        Assert.Equal(-50_000m, result.DifferenceAmount);
        Assert.Equal("Refund", result.Direction);

        var entries = await db.JournalEntries.Include(e => e.Lines).Where(e => e.SourceId == paid.OrderId).ToListAsync();
        var amendmentEntry = entries.Single(e => e.Description.Contains("اصلاح سفارش"));
        Assert.Equal(amendmentEntry.Lines.Sum(l => l.Debit), amendmentEntry.Lines.Sum(l => l.Credit));
        Assert.Equal(60_000m, amendmentEntry.Lines.Sum(l => l.Debit)); // 50k revenue reversal + 10k COGS reversal
    }

    [Fact]
    public async Task Equal_Value_Swap_Succeeds_Without_SettlementMethod()
    {
        await using var db = CreateDb();
        var clock = new FakeDateTime();
        var (espresso, _, mocha, customer, _, _) = await SeedScenarioAsync(db);
        var user = new FakeCurrentUser(Guid.NewGuid().ToString(), isSuperAdmin: true);
        var paid = await CreatePaidPosOrderAsync(db, user, clock, espresso, customer, action: "PayCash", qty: 1);

        var accounting = new AccountingService(db, clock);
        var handler = new AmendPaidPosOrderCommandHandler(
            db,
            accounting,
            new SpyPrintJobService(),
            user,
            BuildDiscountEngine(db),
            clock);

        var result = await handler.Handle(
            new AmendPaidPosOrderCommand(
                OrderId: paid.OrderId,
                Items: [new PosOrderLineRequest(mocha.Id, null, 1, [])],
                ServiceType: "TakeAway",
                CustomerName: customer.PersianName,
                CustomerPhone: customer.PhoneNumber,
                SettlementMethod: null,
                Reason: "تعویض هم‌قیمت"),
            CancellationToken.None);

        Assert.Equal(0m, result.DifferenceAmount);
        Assert.Equal("Even", result.Direction);
        Assert.Null(result.SettlementMethod);
        Assert.Equal(100_000m, result.NewTotalAmount);
    }

    [Fact]
    public async Task Upgrade_With_Insufficient_Wallet_Balance_Throws_DomainException()
    {
        await using var db = CreateDb();
        var clock = new FakeDateTime();
        var (espresso, latte, _, customer, _, _) = await SeedScenarioAsync(db, walletBalance: 10_000m);
        var user = new FakeCurrentUser(Guid.NewGuid().ToString(), isSuperAdmin: true);
        var paid = await CreatePaidPosOrderAsync(db, user, clock, espresso, customer, action: "PayCash", qty: 1);

        var accounting = new AccountingService(db, clock);
        var handler = new AmendPaidPosOrderCommandHandler(
            db,
            accounting,
            new SpyPrintJobService(),
            user,
            BuildDiscountEngine(db),
            clock);

        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(
            new AmendPaidPosOrderCommand(
                OrderId: paid.OrderId,
                Items: [new PosOrderLineRequest(latte.Id, null, 1, [])],
                ServiceType: "TakeAway",
                CustomerName: customer.PersianName,
                CustomerPhone: customer.PhoneNumber,
                SettlementMethod: "Wallet"),
            CancellationToken.None));
    }

    [Fact]
    public async Task Unauthorized_User_Cannot_Amend_Paid_Order()
    {
        await using var db = CreateDb();
        var clock = new FakeDateTime();
        var (espresso, latte, _, customer, _, _) = await SeedScenarioAsync(db);
        var adminUser = new FakeCurrentUser(Guid.NewGuid().ToString(), isSuperAdmin: true);
        var paid = await CreatePaidPosOrderAsync(db, adminUser, clock, espresso, customer, action: "PayCash", qty: 1);

        var readOnlyUser = new FakeCurrentUser(Guid.NewGuid().ToString(), isSuperAdmin: false, [AdminPermissions.Pos.View]);
        var accounting = new AccountingService(db, clock);
        var handler = new AmendPaidPosOrderCommandHandler(
            db,
            accounting,
            new SpyPrintJobService(),
            readOnlyUser,
            BuildDiscountEngine(db),
            clock);

        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(
            new AmendPaidPosOrderCommand(
                OrderId: paid.OrderId,
                Items: [new PosOrderLineRequest(latte.Id, null, 1, [])],
                ServiceType: "TakeAway",
                CustomerName: customer.PersianName,
                CustomerPhone: customer.PhoneNumber,
                SettlementMethod: "Cash"),
            CancellationToken.None));
    }
}
