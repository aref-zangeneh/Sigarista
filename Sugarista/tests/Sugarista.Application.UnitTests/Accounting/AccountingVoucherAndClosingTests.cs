using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Sugarista.Application.Accounting.Queries.GetAccountLedger;
using Sugarista.Application.Accounting.Queries.GetClosedPeriods;
using Sugarista.Application.Accounting.Queries.ListAccounts;
using Sugarista.Application.Accounting.Services;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;
using Sugarista.Domain.Exceptions;
using Sugarista.Infrastructure.Data;

namespace Sugarista.Application.UnitTests.Accounting;

public class AccountingVoucherAndClosingTests
{
    private sealed class FakeDateTime : IDateTime
    {
        public DateTimeOffset UtcNow { get; set; } = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);
    }

    private static (ApplicationDbContext Db, AccountingService Service) CreateSut()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"acct-test-{Guid.NewGuid():N}", new InMemoryDatabaseRoot())
            .Options;
        var db = new ApplicationDbContext(options);
        var service = new AccountingService(db, new FakeDateTime());
        return (db, service);
    }

    [Fact]
    public async Task PostManualJournalEntry_ShouldAffectCashAndExpenseBalancesAccurately()
    {
        var (db, service) = CreateSut();
        await service.EnsureAccountsSeededAsync();

        var cash = await db.Accounts.FirstAsync(a => a.Code == AccountingAccountCodes.Cash);
        var capital = await db.Accounts.FirstAsync(a => a.Code == AccountingAccountCodes.PartnerCapital);
        var expense = await db.Accounts.FirstAsync(a => a.Code == AccountingAccountCodes.OperatingExpense);

        // Initial cash injection: DR Cash 5,000,000 / CR Capital 5,000,000
        await service.PostManualJournalEntryAsync(
            new DateOnly(2026, 12, 1),
            "سرمایه اولیه صندوق",
            [
                new ManualJournalLineInput(cash.Id, 5_000_000m, 0m, "واریز سرمایه به صندوق"),
                new ManualJournalLineInput(capital.Id, 0m, 5_000_000m, "ثبت سرمایه"),
            ]);

        // Cafe expense paid from cash: DR Expense 1,200,000 / CR Cash 1,200,000
        await service.PostManualJournalEntryAsync(
            new DateOnly(2026, 12, 5),
            "خرید لوازم مصرفی و اجاره",
            [
                new ManualJournalLineInput(expense.Id, 1_200_000m, 0m, "هزینه جاری کافه"),
                new ManualJournalLineInput(cash.Id, 0m, 1_200_000m, "پرداخت نقدی از صندوق"),
            ]);

        var accounts = await new ListAccountsQueryHandler(db, service)
            .Handle(new ListAccountsQuery(), CancellationToken.None);

        Assert.Equal(3_800_000m, accounts.First(a => a.Code == AccountingAccountCodes.Cash).Balance);
        Assert.Equal(1_200_000m, accounts.First(a => a.Code == AccountingAccountCodes.OperatingExpense).Balance);
        Assert.Equal(5_000_000m, accounts.First(a => a.Code == AccountingAccountCodes.PartnerCapital).Balance);

        var ledger = await new GetAccountLedgerQueryHandler(db)
            .Handle(new GetAccountLedgerQuery(cash.Id), CancellationToken.None);

        Assert.Equal(2, ledger.Lines.Count);
        Assert.Equal(5_000_000m, ledger.Lines.First().RunningBalance);
        Assert.Equal(3_800_000m, ledger.ClosingBalance);
    }

    [Fact]
    public async Task PostManualJournalEntry_WhenUnbalanced_ShouldThrowDomainException()
    {
        var (db, service) = CreateSut();
        await service.EnsureAccountsSeededAsync();

        var cash = await db.Accounts.FirstAsync(a => a.Code == AccountingAccountCodes.Cash);
        var expense = await db.Accounts.FirstAsync(a => a.Code == AccountingAccountCodes.OperatingExpense);

        await Assert.ThrowsAsync<DomainException>(() =>
            service.PostManualJournalEntryAsync(
                new DateOnly(2026, 12, 5),
                "سند ناتراز",
                [
                    new ManualJournalLineInput(expense.Id, 500_000m, 0m),
                    new ManualJournalLineInput(cash.Id, 0m, 400_000m),
                ]));
    }

    [Fact]
    public async Task ReverseJournalEntry_ShouldRestoreBalancesAndPreventDoubleReversal()
    {
        var (db, service) = CreateSut();
        await service.EnsureAccountsSeededAsync();

        var cash = await db.Accounts.FirstAsync(a => a.Code == AccountingAccountCodes.Cash);
        var expense = await db.Accounts.FirstAsync(a => a.Code == AccountingAccountCodes.OperatingExpense);

        var entryId = await service.PostManualJournalEntryAsync(
            new DateOnly(2026, 12, 5),
            "هزینه اشتباه",
            [
                new ManualJournalLineInput(expense.Id, 750_000m, 0m),
                new ManualJournalLineInput(cash.Id, 0m, 750_000m),
            ]);

        await service.ReverseJournalEntryAsync(entryId, new DateOnly(2026, 12, 6), "اصلاح اشتباه");

        var accounts = await new ListAccountsQueryHandler(db, service)
            .Handle(new ListAccountsQuery(), CancellationToken.None);

        Assert.Equal(0m, accounts.First(a => a.Code == AccountingAccountCodes.Cash).Balance);
        Assert.Equal(0m, accounts.First(a => a.Code == AccountingAccountCodes.OperatingExpense).Balance);

        // Second reversal of same entry must be blocked
        await Assert.ThrowsAsync<DomainException>(() =>
            service.ReverseJournalEntryAsync(entryId, new DateOnly(2026, 12, 7), "معکوس دوم"));
    }

    [Fact]
    public async Task CloseAccountingPeriod_ShouldTransferNetProfitToRetainedEarningsAndLockPeriod()
    {
        var (db, service) = CreateSut();
        await service.EnsureAccountsSeededAsync();

        var cash = await db.Accounts.FirstAsync(a => a.Code == AccountingAccountCodes.Cash);
        var revenue = await db.Accounts.FirstAsync(a => a.Code == AccountingAccountCodes.SalesRevenue);
        var expense = await db.Accounts.FirstAsync(a => a.Code == AccountingAccountCodes.OperatingExpense);

        // Revenue = 10,000,000
        await service.PostManualJournalEntryAsync(
            new DateOnly(2026, 11, 10),
            "فروش ماهانه",
            [
                new ManualJournalLineInput(cash.Id, 10_000_000m, 0m),
                new ManualJournalLineInput(revenue.Id, 0m, 10_000_000m),
            ]);

        // Expense = 3,500,000
        await service.PostManualExpenseAsync(new DateOnly(2026, 11, 15), 3_500_000m, "هزینه آب و برق", paidFromCash: true);

        var closeResult = await service.CloseAccountingPeriodAsync(
            new DateOnly(2026, 11, 1),
            new DateOnly(2026, 11, 30),
            "بستن حساب نوامبر");

        Assert.Equal(10_000_000m, closeResult.TotalRevenue);
        Assert.Equal(3_500_000m, closeResult.TotalExpenses);
        Assert.Equal(6_500_000m, closeResult.NetProfit);

        var accounts = await new ListAccountsQueryHandler(db, service)
            .Handle(new ListAccountsQuery(), CancellationToken.None);

        // P&L accounts zeroed out; net profit transferred to RetainedEarnings (3200); Cash stays untouched!
        Assert.Equal(0m, accounts.First(a => a.Code == AccountingAccountCodes.SalesRevenue).Balance);
        Assert.Equal(0m, accounts.First(a => a.Code == AccountingAccountCodes.OperatingExpense).Balance);
        Assert.Equal(6_500_000m, accounts.First(a => a.Code == AccountingAccountCodes.RetainedEarnings).Balance);
        Assert.Equal(6_500_000m, accounts.First(a => a.Code == AccountingAccountCodes.Cash).Balance);

        // Posting into closed period must fail for both manual voucher and manual expense
        await Assert.ThrowsAsync<DomainException>(() =>
            service.PostManualExpenseAsync(new DateOnly(2026, 11, 20), 100_000m, "هزینه در ماه بسته", paidFromCash: true));

        await Assert.ThrowsAsync<DomainException>(() =>
            service.PostManualJournalEntryAsync(
                new DateOnly(2026, 11, 25),
                "سند در ماه بسته",
                [
                    new ManualJournalLineInput(expense.Id, 100_000m, 0m),
                    new ManualJournalLineInput(cash.Id, 0m, 100_000m),
                ]));

        // Closing same period twice must fail
        await Assert.ThrowsAsync<DomainException>(() =>
            service.CloseAccountingPeriodAsync(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), "تکرار"));

        // Closed periods query shows the closing entry cleanly
        var closedPeriods = await new GetClosedPeriodsQueryHandler(db)
            .Handle(new GetClosedPeriodsQuery(), CancellationToken.None);
        Assert.Single(closedPeriods);
        Assert.Equal(6_500_000m, closedPeriods.First().NetProfitTransferred);
        Assert.False(closedPeriods.First().IsReversed);

        // Reversing the closing entry reopens the period cleanly
        await service.ReverseJournalEntryAsync(closeResult.JournalEntryId, new DateOnly(2026, 11, 30), "بازگشایی برای اصلاح");
        await service.PostManualExpenseAsync(new DateOnly(2026, 11, 28), 200_000m, "هزینه اصلاحی پس از بازگشایی", paidFromCash: true);

        var accountsAfterReopen = await new ListAccountsQueryHandler(db, service)
            .Handle(new ListAccountsQuery(), CancellationToken.None);
        Assert.Equal(6_300_000m, accountsAfterReopen.First(a => a.Code == AccountingAccountCodes.Cash).Balance);
    }
}
