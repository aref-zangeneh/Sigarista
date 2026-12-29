using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Sugarista.Application.Discounts.Reports;
using Sugarista.Application.Discounts.Security;
using Sugarista.Domain.Entities;
using Sugarista.Domain.Exceptions;
using Sugarista.Infrastructure.Data;

namespace Sugarista.Application.UnitTests;

public class DiscountSecurityAndReportingTests
{
    private static Order CreateOrder(decimal unitPrice = 200_000m, int quantity = 1)
    {
        var order = new Order(
            "SG-PHASE6",
            "مهمان آزمایشی",
            "09120000000",
            null,
            totalAmount: 1m,
            paymentAuthority: "authority",
            SplitBillMode.Single);

        order.AddLine(new OrderLine(
            order.Id,
            Guid.NewGuid(),
            "لاته",
            "Latte",
            null,
            null,
            quantity,
            unitPrice,
            []));

        order.RecalculateTotal();
        return order;
    }

    [Fact]
    public void SplitByCategory_ShouldPreserveExactAmountAfterRounding()
    {
        var rows = OrderDiscountTracker.SplitByCategory(
            100m,
            [
                new DiscountScopeAmount(Guid.NewGuid(), 1m),
                new DiscountScopeAmount(Guid.NewGuid(), 1m),
                new DiscountScopeAmount(Guid.NewGuid(), 1m),
            ]);

        Assert.Equal(3, rows.Count);
        Assert.Equal(100m, rows.Sum(row => row.Amount));
    }

    [Fact]
    public void Tracker_ShouldStackBenefitsAndClampAtDailyCap()
    {
        var order = CreateOrder(unitPrice: 300_000m);
        var tracker = new OrderDiscountTracker(order, Guid.NewGuid(), remainingCap: 100_000m);

        var first = tracker.Apply(OrderDiscountKind.Group, "گروه ویژه", 60_000m);
        var second = tracker.Apply(OrderDiscountKind.Cup, "لیوان شخصی", 60_000m);
        var third = tracker.Apply(OrderDiscountKind.Birthday, "هدیهٔ تولد", 10_000m);

        Assert.Equal(60_000m, first);
        Assert.Equal(40_000m, second);
        Assert.Equal(0m, third);
        Assert.Equal(100_000m, tracker.AppliedTotal);
        Assert.Equal(0m, tracker.RemainingCap);
        Assert.Equal(200_000m, order.TotalAmount);
        Assert.Equal(100_000m, order.DiscountTotal);
        Assert.Equal(2, order.Discounts.Count);
        Assert.All(order.Discounts, discount => Assert.True(discount.Amount > 0));
    }

    [Fact]
    public void Tracker_ShouldNeverApplyMoreThanOrderTotal()
    {
        var order = CreateOrder(unitPrice: 50_000m);
        var tracker = new OrderDiscountTracker(order, Guid.NewGuid(), remainingCap: null);

        var applied = tracker.Apply(OrderDiscountKind.Code, "کد بزرگ", 500_000m);

        Assert.Equal(50_000m, applied);
        Assert.Equal(0m, order.TotalAmount);
        Assert.Equal(50_000m, order.DiscountTotal);
    }

    [Fact]
    public void DailyCapRange_ShouldCoverTehranLocalDay()
    {
        var now = new DateTimeOffset(2026, 11, 4, 20, 0, 0, TimeSpan.Zero); // 23:30 Tehran
        var (start, end) = DiscountDailyCapService.GetLocalDayRange(now, "Asia/Tehran");

        Assert.Equal(new DateTimeOffset(2026, 11, 3, 20, 30, 0, TimeSpan.Zero), start);
        Assert.Equal(new DateTimeOffset(2026, 11, 4, 20, 30, 0, TimeSpan.Zero), end);
    }

    [Fact]
    public void DiscountExpiry_ShouldBeEvaluatedAtTheMomentOfPayment()
    {
        var expiresAt = new DateTimeOffset(2026, 11, 4, 12, 0, 0, TimeSpan.Zero);
        var discount = new Discount(
            "کد زمان‌دار",
            null,
            "NOW10",
            DiscountType.AmountOff,
            DiscountValueKind.Percentage,
            10m,
            null,
            0m,
            null,
            expiresAt,
            true,
            0,
            true,
            null,
            null,
            DiscountAppliesTo.Order,
            DiscountCustomerGroup.All);

        Assert.True(discount.IsLive(expiresAt.AddSeconds(-1)));
        Assert.False(discount.IsLive(expiresAt.AddSeconds(1)));
    }

    [Fact]
    public void OrderDiscount_ShouldRejectNegativeAmount()
    {
        Assert.Throws<DomainException>(() => new OrderDiscount(
            Guid.NewGuid(),
            Guid.NewGuid(),
            OrderDiscountKind.Code,
            "کد",
            -1m));
    }

    [Fact]
    public void ReportSchedule_ShouldFireOncePerPeriod()
    {
        var schedule = new ReportSchedule(
            "گزارش هفتگی",
            "discount-report",
            ReportFrequency.Weekly,
            hour: 9,
            recipientEmails: "owner@example.com",
            dayOfWeek: 6);

        var due = new DateTimeOffset(2026, 11, 7, 9, 5, 0, TimeSpan.FromHours(3.5)); // Saturday
        Assert.True(schedule.IsDue(due));

        schedule.MarkRun(due);
        Assert.False(schedule.IsDue(due));

        var nextWeek = due.AddDays(7);
        Assert.True(schedule.IsDue(nextWeek));
    }

    [Fact]
    public void ReportSchedule_ShouldParseRecipientsAndRejectEmptyEmail()
    {
        var schedule = new ReportSchedule(
            "گزارش روزانه",
            "discount-report",
            ReportFrequency.Daily,
            hour: 8,
            recipientEmails: "a@example.com, b@example.com; c@example.com");

        Assert.Equal(3, schedule.Recipients().Count);

        Assert.Throws<DomainException>(() => new ReportSchedule(
            "بدون ایمیل",
            "discount-report",
            ReportFrequency.Daily,
            hour: 8,
            recipientEmails: "  "));
    }

    [Fact]
    public void ReportColumns_ShouldFallBackToAllWhenSelectionIsEmpty()
    {
        var columns = DiscountReportColumns.Normalize([]);
        Assert.Equal(DiscountReportColumns.All.Count, columns.Count);
    }

    private static ApplicationDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"discount-sec-{Guid.NewGuid():N}", new InMemoryDatabaseRoot())
            .Options;
        return new ApplicationDbContext(options);
    }

    [Fact]
    public void NormalizeIdentifier_ShouldConvertPersianDigitsToAscii()
    {
        Assert.Equal("09123456789", DiscountAbuseGuard.NormalizeIdentifier("۰۹۱۲-۳۴۵-۶۷۸۹"));
        Assert.Equal("09123456789", DiscountAbuseGuard.NormalizeIdentifier("٠٩١٢٣٤٥٦٧٨٩"));
    }

    [Fact]
    public void NormalizeLookupIdentifier_ShouldPreserveIpAndNormalizePhone()
    {
        var (ip, isIp) = DiscountAbuseGuard.NormalizeLookupIdentifier("203.0.113.10");
        Assert.True(isIp);
        Assert.Equal("203.0.113.10", ip);

        var (ipv6, isIpv6) = DiscountAbuseGuard.NormalizeLookupIdentifier("::1");
        Assert.True(isIpv6);
        Assert.Equal("::1", ipv6);

        var (phone, isPhoneIp) = DiscountAbuseGuard.NormalizeLookupIdentifier("۰۹۱۲ ۱۲۳ ۴۵۶۷");
        Assert.False(isPhoneIp);
        Assert.Equal("09121234567", phone);
    }

    [Fact]
    public async Task EnsureAllowedAsync_ShouldLockOutAnonymousIpAfterMaxFailures()
    {
        await using var db = CreateDb();
        var settings = new Sugarista.Domain.Entities.SiteSettings
        {
            DiscountAbuseProtectionEnabled = true,
            DiscountMaxFailedAttempts = 2,
            DiscountLockoutMinutes = 15,
        };

        await DiscountAbuseGuard.RecordFailureAsync(db, settings, null, "BAD1", "203.0.113.10");
        await DiscountAbuseGuard.RecordFailureAsync(db, settings, null, "BAD2", "203.0.113.10");

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            DiscountAbuseGuard.EnsureAllowedAsync(db, settings, null, "203.0.113.10"));
        Assert.Contains("تلاش‌های ناموفق", ex.Message);

        // Different IP should still be allowed
        await DiscountAbuseGuard.EnsureAllowedAsync(db, settings, null, "203.0.113.20");
    }

    [Fact]
    public async Task BlacklistAndAttemptsHandlers_ShouldHandleIpAndPreventCrossKindCollision()
    {
        await using var db = CreateDb();
        var addHandler = new AddDiscountBlacklistEntryCommandHandler(db);

        // Reject invalid IP
        await Assert.ThrowsAsync<DomainException>(() =>
            addHandler.Handle(new AddDiscountBlacklistEntryCommand("IpAddress", "not-an-ip"), CancellationToken.None));

        // Add Persian-digit phone -> stored normalized as ASCII
        var phoneId = await addHandler.Handle(
            new AddDiscountBlacklistEntryCommand("Phone", "۰۹۱۲۰۰۰۰۰۰۰", "سوءاستفاده"),
            CancellationToken.None);
        Assert.NotEqual(Guid.Empty, phoneId);

        var storedPhone = await db.BlacklistEntries.SingleAsync(x => x.Id == phoneId);
        Assert.Equal("09120000000", storedPhone.Value);

        // IsBlacklistedAsync matches strictly by Kind
        Assert.True(await DiscountAbuseGuard.IsBlacklistedAsync(db, "09120000000", null));
        Assert.False(await DiscountAbuseGuard.IsBlacklistedAsync(db, null, "09120000000"));

        // Cross-kind collision rejected cleanly
        db.BlacklistEntries.Add(new BlacklistEntry(BlacklistKind.Phone, "203.0.113.10", "seed"));
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<DomainException>(() =>
            addHandler.Handle(new AddDiscountBlacklistEntryCommand("IpAddress", "203.0.113.10"), CancellationToken.None));

        // Attempts query matches IP both as Identifier and IpAddress
        db.DiscountAttempts.Add(new DiscountAttempt("203.0.113.10", "WRONG", false, "203.0.113.10"));
        db.DiscountAttempts.Add(new DiscountAttempt("09121111111", "BAD", false, "203.0.113.10"));
        await db.SaveChangesAsync();

        var getAttempts = new GetDiscountAttemptsQueryHandler(db);
        var ipMatches = await getAttempts.Handle(new GetDiscountAttemptsQuery("203.0.113.10"), CancellationToken.None);
        Assert.Equal(2, ipMatches.Count);

        // Clearing by IP only clears anonymous IP-identifier attempts, preserving phone attempts
        var clearHandler = new ClearDiscountAttemptsCommandHandler(db);
        var removed = await clearHandler.Handle(new ClearDiscountAttemptsCommand("203.0.113.10"), CancellationToken.None);
        Assert.Equal(1, removed);
        Assert.Single(await db.DiscountAttempts.ToListAsync());

        // Whitespace identifier behaves as unfiltered clear (all remaining attempts)
        var clearedAll = await clearHandler.Handle(new ClearDiscountAttemptsCommand("   "), CancellationToken.None);
        Assert.Equal(1, clearedAll);
    }
}
