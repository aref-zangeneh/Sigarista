using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Sugarista.Application.Common.MultiTenancy;
using Sugarista.Domain.MultiTenancy;
using Sugarista.Infrastructure.MultiTenancy;
using Xunit;

namespace Sugarista.Infrastructure.UnitTests.MultiTenancy;

public sealed class MultiTenancyPhase3Tests
{
    [Fact]
    public async Task PlatformOwner_BypassesQuotaGate_OnBothOnlineAndPos()
    {
        var options = Options.Create(new MultiTenancyOptions { Enabled = true });
        var ownerCtx = new TenantContext(options);
        ownerCtx.SetTenant(TenantInfo.CreatePlatformOwnerFallback());

        // MasterDbContext is never even queried for PlatformOwner
        var dbOpts = new DbContextOptionsBuilder<MasterDbContext>().Options;
        using var masterDb = new MasterDbContext(dbOpts);

        var quota = new TenantQuotaService(masterDb, ownerCtx, options);

        var online = await quota.EvaluateOrderCreationAsync(OrderQuotaChannel.OnlineMenu);
        var pos = await quota.EvaluateOrderCreationAsync(OrderQuotaChannel.Pos);

        Assert.True(online.Allowed);
        Assert.True(online.IsBillingExempt);
        Assert.True(pos.Allowed);
        Assert.True(pos.IsBillingExempt);
    }

    [Fact]
    public void QuotaWindow_Weekly_AlignsToIranianSaturdayStart()
    {
        // 2026-12-11 is Friday in UTC; in Iran (+03:30) it is Friday -> week started Saturday 2026-12-05 00:00 IRST
        var fridayUtc = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);
        var (startUtc, endUtc) = TenantQuotaService.CalculateQuotaWindowUtc(SubscriptionQuotaPeriod.Weekly, fridayUtc);

        var iranStart = startUtc.AddHours(3.5);
        var iranEnd = endUtc.AddHours(3.5);

        Assert.Equal(DayOfWeek.Saturday, iranStart.DayOfWeek);
        Assert.Equal(TimeSpan.Zero, iranStart.TimeOfDay);
        Assert.Equal(TimeSpan.FromDays(7), iranEnd - iranStart);
        Assert.True(fridayUtc >= startUtc && fridayUtc < endUtc);
    }

    [Fact]
    public async Task SaasPaymentGateway_MockMode_InitiatesAndVerifiesCleanly()
    {
        var gateway = new SaasPaymentGateway(
            new DummyHttpClientFactory(),
            Options.Create(new SaasBillingOptions { Provider = "Mock" }),
            NullLogger<SaasPaymentGateway>.Instance);

        var init = await gateway.InitiatePaymentAsync(
            amountToman: 490_000,
            description: "پلن حرفه‌ای ماهانه",
            callbackUrl: "https://cafex.sugarista.ir/api/admin/billing/callback",
            mobile: "09120000000");

        Assert.True(init.Success);
        Assert.Equal("Mock", init.GatewayName);
        Assert.StartsWith("MOCK-", init.Authority);
        Assert.Contains("Status=OK", init.PaymentUrl);

        var verify = await gateway.VerifyPaymentAsync(init.Authority!, 490_000);
        Assert.True(verify.Verified);
        Assert.StartsWith("MOCKREF-", verify.RefId);
    }

    private sealed class DummyHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new();
    }
}
