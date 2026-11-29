using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Domain.UnitTests;

public class WasteAccountingTests
{
    [Fact]
    public void WasteAndSpoilageAccount_IsRegisteredInSeedAccountsAsExpense()
    {
        Assert.Equal("5040", AccountingAccountCodes.WasteAndSpoilageExpense);
        Assert.Contains(
            AccountingAccountCodes.SeedAccounts,
            a => a.Code == "5040" && a.Type == AccountType.Expense);
    }

    [Fact]
    public void JournalSourceType_PreservesExistingEnumOrdinalsForProductionSafety()
    {
        Assert.Equal(0, (int)JournalSourceType.Manual);
        Assert.Equal(1, (int)JournalSourceType.OrderPayment);
        Assert.Equal(2, (int)JournalSourceType.InventoryPurchase);
        Assert.Equal(3, (int)JournalSourceType.PartnerCapital);
        Assert.Equal(4, (int)JournalSourceType.PartnerWithdrawal);
        Assert.Equal(5, (int)JournalSourceType.ProfitDistribution);
        Assert.Equal(6, (int)JournalSourceType.OperatingExpense);
        Assert.Equal(7, (int)JournalSourceType.AffiliateCommission);
        Assert.Equal(8, (int)JournalSourceType.AffiliatePayout);
        Assert.Equal(9, (int)JournalSourceType.InventoryWaste);
    }

    [Fact]
    public void WasteJournalEntry_DebitWasteAndCreditInventory_IsBalanced()
    {
        var wasteAccount = new Account(AccountingAccountCodes.WasteAndSpoilageExpense, "Waste & Spoilage Loss", "ضایعات، فساد و انقضا (Waste)", AccountType.Expense, isSystem: true);
        var inventoryAccount = new Account(AccountingAccountCodes.Inventory, "Inventory", "موجودی کالا", AccountType.Asset, isSystem: true);

        const decimal quantity = 3m;
        const decimal unitCost = 85_000m;
        var totalLoss = quantity * unitCost;

        var entry = new JournalEntry(
            "JE-20261129-0001",
            new DateOnly(2026, 11, 29),
            JournalSourceType.InventoryWaste,
            "ضایعات / فساد: کروسان کره‌ای × 3",
            Guid.NewGuid());

        entry.AddLine(new JournalLine(entry.Id, wasteAccount.Id, totalLoss, 0m, "هزینه ضایعات (Waste)"));
        entry.AddLine(new JournalLine(entry.Id, inventoryAccount.Id, 0m, totalLoss, "کاهش موجودی بابت ضایعات"));

        entry.ValidateBalanced();
        Assert.Equal(255_000m, entry.Lines.Sum(l => l.Debit));
        Assert.Equal(255_000m, entry.Lines.Sum(l => l.Credit));
    }

    [Fact]
    public void WasteJournalEntry_ImbalancedLines_ThrowsDomainException()
    {
        var entry = new JournalEntry(
            "JE-20261129-0002",
            new DateOnly(2026, 11, 29),
            JournalSourceType.InventoryWaste,
            "Imbalanced waste");

        entry.AddLine(new JournalLine(entry.Id, Guid.NewGuid(), debit: 100_000m, credit: 0m));
        entry.AddLine(new JournalLine(entry.Id, Guid.NewGuid(), debit: 0m, credit: 50_000m));

        Assert.Throws<DomainException>(() => entry.ValidateBalanced());
    }
}
