using System.Text.Json;
using Sugarista.Application.Packaging.Services;
using Sugarista.Domain.Entities;

namespace Sugarista.Application.UnitTests;

public class SmartPackagingEngineTests
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    [Fact]
    public void ProductLevelAndOrderLevel_TwoCroissants_GeneratesBagsStickersAndKraftBag()
    {
        var croissantId = Guid.NewGuid();
        var bakeryCatId = Guid.NewGuid();
        var windowBagId = Guid.NewGuid();
        var stickerId = Guid.NewGuid();
        var kraftBagId = Guid.NewGuid();

        var catalog = new Dictionary<Guid, PackagingCatalogItemInfo>
        {
            [windowBagId] = new(windowBagId, "پاکت پنجره‌ای", "PKG-001", "pieces", 3000m, 5000m, true, "پاکت", true, true, true),
            [stickerId] = new(stickerId, "استیکر", "PKG-002", "pieces", 1000m, 0m, false, "استیکر", true, true, true),
            [kraftBagId] = new(kraftBagId, "پاکت کرافت بزرگ", "PKG-003", "pieces", 7000m, 12000m, true, "پاکت", true, true, true),
        };

        var assignments = new List<ProductPackagingAssignmentInput>
        {
            new(croissantId, windowBagId, 1m, null, true, true, true, true),
            new(croissantId, stickerId, 1m, null, false, true, true, true),
        };

        var kraftRule = new PackagingRule(
            name: "پاکت کرافت برای بیش از ۱ کروسان",
            ruleType: PackagingRuleType.OrderLevel,
            priority: 10,
            conditionsJson: JsonSerializer.Serialize(new PackagingRuleCondition(ServiceType: "TakeAway", MenuItemId: croissantId, MinMenuItemQuantity: 2), JsonOptions),
            actionsJson: JsonSerializer.Serialize(new[] { new PackagingRuleAction(kraftBagId, PackagingScope.Order, "Fixed", 1m, 1, false, "حمل بیش از یک کروسان") }, JsonOptions));

        var suggestions = SmartPackagingEngine.EvaluateSuggestions(
            "TakeAway",
            [new OrderItemPackagingInput(croissantId, bakeryCatId, "کروسان", 2)],
            assignments,
            [kraftRule],
            catalog);

        Assert.Equal(3, suggestions.Count);
        Assert.Equal(2m, suggestions.Single(s => s.IngredientId == windowBagId).SuggestedQuantity);
        Assert.Equal(2m, suggestions.Single(s => s.IngredientId == stickerId).SuggestedQuantity);
        Assert.Equal(1m, suggestions.Single(s => s.IngredientId == kraftBagId).SuggestedQuantity);

        var reconciled = SmartPackagingEngine.Reconcile(suggestions, null);
        var priced = SmartPackagingEngine.CalculatePricing(reconciled, catalog);

        // Window bags: 2*5000=10000 (cost 6000), Stickers: FREE charge 0 (cost 2000), Kraft: 1*12000=12000 (cost 7000)
        Assert.Equal(22000m, priced.TotalCustomerCharge);
        Assert.Equal(15000m, priced.TotalCost);
        Assert.Equal(7000m, priced.TotalMargin);
        Assert.Equal(1, priced.FreeLinesCount);
    }

    [Fact]
    public void Reconcile_PreservesManualAdminOverrideAndRemoval_WhenNewDrinkAdded()
    {
        var croissantId = Guid.NewGuid();
        var latteId = Guid.NewGuid();
        var bakeryCatId = Guid.NewGuid();
        var drinkCatId = Guid.NewGuid();
        var windowBagId = Guid.NewGuid();
        var kraftBagId = Guid.NewGuid();
        var holderId = Guid.NewGuid();
        var cutleryId = Guid.NewGuid();

        var catalog = new Dictionary<Guid, PackagingCatalogItemInfo>
        {
            [windowBagId] = new(windowBagId, "پاکت پنجره‌ای", "PKG-001", "pieces", 3000m, 5000m, true, "پاکت", true, true, true),
            [kraftBagId] = new(kraftBagId, "پاکت کرافت", "PKG-002", "pieces", 7000m, 10000m, true, "پاکت", true, true, true),
            [holderId] = new(holderId, "هولدر نوشیدنی", "PKG-003", "pieces", 4000m, 6000m, true, "هولدر", true, true, true),
            [cutleryId] = new(cutleryId, "پک کاتلری", "PKG-004", "pieces", 2500m, 4000m, true, "کاتلری", true, true, true),
        };

        var assignments = new List<ProductPackagingAssignmentInput>
        {
            new(croissantId, windowBagId, 1m, null, true, true, true, true),
        };

        var rules = new List<PackagingRule>
        {
            new("پاکت کرافت", PackagingRuleType.OrderLevel, 10,
                JsonSerializer.Serialize(new PackagingRuleCondition(ServiceType: "TakeAway", MenuItemId: croissantId, MinMenuItemQuantity: 2), JsonOptions),
                JsonSerializer.Serialize(new[] { new PackagingRuleAction(kraftBagId, PackagingScope.Order, "Fixed", 1m) }, JsonOptions)),
            new("هولدر نوشیدنی", PackagingRuleType.OrderLevel, 20,
                JsonSerializer.Serialize(new PackagingRuleCondition(ServiceType: "TakeAway", CategoryId: drinkCatId, MinCategoryQuantity: 1), JsonOptions),
                JsonSerializer.Serialize(new[] { new PackagingRuleAction(holderId, PackagingScope.Order, "PerNMatchingUnits", 1m, StepUnits: 2) }, JsonOptions)),
        };

        // Admin manually reduced window bags from 2 -> 1, removed kraft bag, and added 1 optional cutlery
        var existing = new List<ExistingOrderPackagingState>
        {
            new(windowBagId, PackagingScope.Product, OrderPackagingStatus.Modified, 2m, 1m, null, null, true, true, null, "بسته‌بندی کروسان", croissantId, null),
            new(kraftBagId, PackagingScope.Order, OrderPackagingStatus.Removed, 1m, 0m, null, null, true, true, rules[0].Id, "پاکت کرافت", croissantId, null),
            new(cutleryId, PackagingScope.Optional, OrderPackagingStatus.Accepted, 0m, 1m, null, null, false, true, null, "انتخاب دستی", null, null),
        };

        // Customer adds 3 lattes -> system recalculates
        var newSuggestions = SmartPackagingEngine.EvaluateSuggestions(
            "TakeAway",
            [
                new OrderItemPackagingInput(croissantId, bakeryCatId, "کروسان", 2),
                new OrderItemPackagingInput(latteId, drinkCatId, "لاته", 3),
            ],
            assignments,
            rules,
            catalog);

        var reconciled = SmartPackagingEngine.Reconcile(newSuggestions, existing, resetManualOverrides: false);

        // 1. Admin's manual edit on window bags (qty = 1) is preserved
        var winLine = reconciled.Single(x => x.IngredientId == windowBagId);
        Assert.Equal(1m, winLine.Quantity);
        Assert.Equal(2m, winLine.SuggestedQuantity);
        Assert.Equal(OrderPackagingStatus.Modified, winLine.Status);

        // 2. Admin's removal of kraft bag is preserved
        var kraftLine = reconciled.Single(x => x.IngredientId == kraftBagId);
        Assert.Equal(OrderPackagingStatus.Removed, kraftLine.Status);

        // 3. Admin's manually added optional cutlery is preserved
        Assert.Contains(reconciled, x => x.IngredientId == cutleryId && x.Quantity == 1m);

        // 4. New suggestion for 3 drinks -> Ceil(3/2) = 2 cup holders added automatically
        var holderLine = reconciled.Single(x => x.IngredientId == holderId);
        Assert.Equal(2m, holderLine.Quantity);
        Assert.Equal(OrderPackagingStatus.Suggested, holderLine.Status);

        // 5. Explicit reset restores system defaults
        var reset = SmartPackagingEngine.Reconcile(newSuggestions, existing, resetManualOverrides: true);
        Assert.Equal(2m, reset.Single(x => x.IngredientId == windowBagId).Quantity);
        Assert.Equal(1m, reset.Single(x => x.IngredientId == kraftBagId).Quantity);
    }

    [Fact]
    public void DineIn_DoesNotAutoApplyTakeAwayRulesOrAssignments()
    {
        var croissantId = Guid.NewGuid();
        var catId = Guid.NewGuid();
        var bagId = Guid.NewGuid();

        var catalog = new Dictionary<Guid, PackagingCatalogItemInfo>
        {
            [bagId] = new(bagId, "پاکت", "PKG-010", "pieces", 2000m, 4000m, true, "پاکت", true, true, true),
        };

        var assignments = new List<ProductPackagingAssignmentInput>
        {
            new(croissantId, bagId, 1m, null, true, true, true, ApplyOnTakeAwayOnly: true),
        };

        var rule = new PackagingRule(
            "Takeaway Only",
            PackagingRuleType.OrderLevel,
            10,
            JsonSerializer.Serialize(new PackagingRuleCondition(ServiceType: "TakeAway", MinTotalItems: 1), JsonOptions),
            JsonSerializer.Serialize(new[] { new PackagingRuleAction(bagId, PackagingScope.Order, "Fixed", 1m) }, JsonOptions));

        var suggestions = SmartPackagingEngine.EvaluateSuggestions(
            "DineIn",
            [new OrderItemPackagingInput(croissantId, catId, "کروسان", 2)],
            assignments,
            [rule],
            catalog);

        Assert.Empty(suggestions);
    }
}
