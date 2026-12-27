using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Sugarista.Application.Accounting.Services;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Customers.Services;
using Sugarista.Application.Discounts.Engine;
using Sugarista.Application.Discounts.Engine.Evaluators;
using Sugarista.Application.Pos.Commands.UpsertPosOrder;
using Sugarista.Application.Pos.Queries.PreviewPosAutoDiscounts;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;
using Sugarista.Domain.Exceptions;
using Sugarista.Infrastructure.Data;

namespace Sugarista.Application.UnitTests.Pos;

public class PosAutoDiscountExclusionTests
{
    private sealed class FakeDateTime : IDateTime
    {
        public DateTimeOffset UtcNow { get; set; } = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);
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
            .UseInMemoryDatabase($"pos-auto-disc-{Guid.NewGuid():N}", new InMemoryDatabaseRoot())
            .Options;
        return new ApplicationDbContext(options);
    }

    private static DiscountEngine BuildDiscountEngine(ApplicationDbContext db) =>
        new(
            db,
            [new AmountOffDiscountEvaluator(), new TieredCartDiscountEvaluator(), new BuyXGetYDiscountEvaluator()],
            NullLogger<DiscountEngine>.Instance);

    private static async Task<(MenuItem Item, Customer Customer, Discount AutoCampaign, StampCardReward StampReward)> SeedRichAutoDiscountScenarioAsync(
        ApplicationDbContext db)
    {
        var settings = new Domain.Entities.SiteSettings
        {
            MembershipTiersEnabled = true,
            BirthdayDiscountEnabled = true,
            BirthdayDiscountMode = BirthdayDiscountMode.Automatic,
            BirthdayDiscountPercent = 15m,
            BirthdayDiscountWindowDays = 3,
            StampCardEnabled = true,
            StampCardOrdersPerCard = 5,
            StampCardRewardPercent = 20m,
            StampCardRewardValidityDays = 30,
        };
        db.SiteSettings.Add(settings);

        var category = new Category("espresso", "اسپرسو", 1, true);
        db.Categories.Add(category);

        var item = new MenuItem(
            category.Id,
            "لاته ویژه",
            "Special Latte",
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
            "لا",
            1,
            true,
            200_000m);
        db.MenuItems.Add(item);

        var tier = new MembershipTier("طلایی", "سطح طلایی", 0m, 10m, displayOrder: 1, isEnabled: true);
        db.MembershipTiers.Add(tier);

        var group = new CustomerGroup(
            "همکاران VIP",
            "همکاران ویژه",
            5m,
            CustomerGroupApprovalMethod.Manual,
            null,
            membershipValidityDays: 0,
            displayOrder: 1,
            isEnabled: true);
        db.CustomerGroups.Add(group);

        var customer = new Customer("مریم حسینی", "09123334455", "POS");
        customer.SetMembershipTier(tier.Id);
        customer.SetDateOfBirth(DateOnly.FromDateTime(DateTime.UtcNow.AddYears(-25)));
        db.Customers.Add(customer);

        db.CustomerGroupMemberships.Add(new CustomerGroupMembership(
            customer.Id,
            group.Id,
            CustomerGroupMembershipSource.Manual,
            validityDays: 0));

        // Active unspent stamp card reward ready to auto-apply
        var stampReward = new StampCardReward(
            customer.Id,
            1,
            "STAMP-TEST-1",
            20m,
            DateTimeOffset.UtcNow.AddDays(30));
        db.StampCardRewards.Add(stampReward);

        // Active automatic POS campaign (Code == null, 10% off order)
        var autoCampaign = new Discount(
            name: "تخفیف خودکار صبحگاهی",
            description: "تخفیف خودکار بدون کد",
            code: null,
            type: DiscountType.AmountOff,
            valueKind: DiscountValueKind.Percentage,
            value: 10m,
            maxDiscountAmount: null,
            minCartAmount: 0m,
            startsAt: null,
            endsAt: null,
            isActive: true,
            priority: 1,
            isStackable: true,
            maxTotalUses: null,
            maxUsesPerCustomer: null,
            appliesTo: DiscountAppliesTo.Order,
            customerGroup: DiscountCustomerGroup.All);
        db.Discounts.Add(autoCampaign);

        // Code-only discount (must NOT appear in auto-campaign preview)
        var codeDiscount = new Discount(
            name: "تخفیف با کد اختصاصی",
            description: "فقط با کد",
            code: "SECRET25",
            type: DiscountType.AmountOff,
            valueKind: DiscountValueKind.Percentage,
            value: 25m,
            maxDiscountAmount: null,
            minCartAmount: 0m,
            startsAt: null,
            endsAt: null,
            isActive: true,
            priority: 1,
            isStackable: true,
            maxTotalUses: null,
            maxUsesPerCustomer: null,
            appliesTo: DiscountAppliesTo.Order,
            customerGroup: DiscountCustomerGroup.All);
        db.Discounts.Add(codeDiscount);

        await db.SaveChangesAsync();
        return (item, customer, autoCampaign, stampReward);
    }

    private static UpsertPosOrderCommandHandler BuildHandler(ApplicationDbContext db, ICurrentUserService user)
    {
        var clock = new FakeDateTime();
        return new UpsertPosOrderCommandHandler(
            db,
            new AccountingService(db, clock),
            new NoopPrintJobService(),
            user,
            new LoyaltyService(db),
            BuildDiscountEngine(db));
    }

    [Fact]
    public async Task UpsertPosOrder_AdminExcludesAllAutoDiscounts_KeepsFullPriceAndPreservesStampReward()
    {
        await using var db = CreateDb();
        var (item, customer, autoCampaign, stampReward) = await SeedRichAutoDiscountScenarioAsync(db);
        var admin = new FakeCurrentUser("admin-1", isSuperAdmin: true);
        var handler = BuildHandler(db, admin);

        var result = await handler.Handle(
            new UpsertPosOrderCommand(
                OrderId: null,
                CustomerName: customer.PersianName,
                CustomerPhone: customer.PhoneNumber,
                Note: null,
                ServiceType: "DineIn",
                SalonTableId: null,
                Items: [new PosOrderLineRequest(item.Id, null, 1, [])],
                Action: "PayCash",
                ExcludedAutoDiscounts:
                [
                    PosAutoDiscountExclusions.Stamp,
                    PosAutoDiscountExclusions.Tier,
                    PosAutoDiscountExclusions.Birthday,
                    PosAutoDiscountExclusions.Group,
                    PosAutoDiscountExclusions.ForCampaign(autoCampaign.Id),
                ]),
            CancellationToken.None);

        Assert.Equal(200_000m, result.TotalAmount);
        Assert.Equal(0m, result.DiscountTotal);

        var orderDiscounts = await db.OrderDiscounts.Where(d => d.OrderId == result.OrderId).ToListAsync();
        Assert.Empty(orderDiscounts);

        // Crucial: customer's stamp reward MUST remain unspent because admin excluded it!
        var refreshedReward = await db.StampCardRewards.FirstAsync(r => r.Id == stampReward.Id);
        Assert.False(refreshedReward.IsRedeemed);
    }

    [Fact]
    public async Task UpsertPosOrder_AdminExcludesOnlyTierBirthdayAndCampaign_AppliesRemainingGroupDiscount()
    {
        await using var db = CreateDb();
        var (item, customer, autoCampaign, _) = await SeedRichAutoDiscountScenarioAsync(db);
        var manager = new FakeCurrentUser(
            "mgr-1",
            isSuperAdmin: false,
            permissions: [AdminPermissions.Pos.Create, AdminPermissions.Pos.Pay, AdminPermissions.Pos.ApplyManualDiscount]);
        var handler = BuildHandler(db, manager);

        var result = await handler.Handle(
            new UpsertPosOrderCommand(
                OrderId: null,
                CustomerName: customer.PersianName,
                CustomerPhone: customer.PhoneNumber,
                Note: null,
                ServiceType: "DineIn",
                SalonTableId: null,
                Items: [new PosOrderLineRequest(item.Id, null, 1, [])],
                Action: "Hold",
                ExcludedAutoDiscounts:
                [
                    PosAutoDiscountExclusions.Tier,
                    PosAutoDiscountExclusions.Birthday,
                    PosAutoDiscountExclusions.ForCampaign(autoCampaign.Id),
                ]),
            CancellationToken.None);

        // Only 5% Customer Group discount (10,000) should apply; Tier (10%), Birthday (15%), and AutoCampaign (10%) excluded
        Assert.Equal(10_000m, result.DiscountTotal);
        Assert.Equal(190_000m, result.TotalAmount);

        var applied = await db.OrderDiscounts.Where(d => d.OrderId == result.OrderId).ToListAsync();
        Assert.Single(applied);
        Assert.Equal(OrderDiscountKind.Group, applied[0].Kind);
    }

    [Fact]
    public async Task UpsertPosOrder_CashierWithoutDiscountPermission_CannotExcludeAutoDiscounts()
    {
        await using var db = CreateDb();
        var (item, customer, _, _) = await SeedRichAutoDiscountScenarioAsync(db);
        var cashier = new FakeCurrentUser(
            "barista-1",
            isSuperAdmin: false,
            permissions: [AdminPermissions.Pos.Create, AdminPermissions.Pos.Pay]);
        var handler = BuildHandler(db, cashier);

        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(
            new UpsertPosOrderCommand(
                OrderId: null,
                CustomerName: customer.PersianName,
                CustomerPhone: customer.PhoneNumber,
                Note: null,
                ServiceType: "DineIn",
                SalonTableId: null,
                Items: [new PosOrderLineRequest(item.Id, null, 1, [])],
                Action: "PayCash",
                ExcludedAutoDiscounts: [PosAutoDiscountExclusions.Tier]),
            CancellationToken.None));
    }

    [Fact]
    public async Task PreviewPosAutoDiscounts_ReturnsActiveAutoCampaignsAndIgnoresCodeOnlyCoupons()
    {
        await using var db = CreateDb();
        var (item, customer, autoCampaign, _) = await SeedRichAutoDiscountScenarioAsync(db);
        var handler = new PreviewPosAutoDiscountsQueryHandler(db, BuildDiscountEngine(db));

        var preview = await handler.Handle(
            new PreviewPosAutoDiscountsQuery(
                Items: [new PosAutoDiscountLineInput(item.Id, null, 1, 200_000m)],
                DeliveryFee: 0m,
                CustomerId: customer.Id),
            CancellationToken.None);

        Assert.Single(preview);
        Assert.Equal(autoCampaign.Id, preview[0].DiscountId);
        Assert.Equal(PosAutoDiscountExclusions.ForCampaign(autoCampaign.Id), preview[0].Key);
        Assert.Equal(20_000m, preview[0].Amount);
    }
}
