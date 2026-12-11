using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Sugarista.Api.Auth;
using Sugarista.Api.Middleware;
using Sugarista.Application.Common.MultiTenancy;
using Sugarista.Domain.MultiTenancy;
using Sugarista.Infrastructure.MultiTenancy;
using Xunit;

namespace Sugarista.Infrastructure.UnitTests.MultiTenancy;

public sealed class MultiTenancyPhase4Tests
{
    [Fact]
    public async Task PrintAgentKeyMiddleware_IsolatesKeysPerTenant_AndPreservesOwnerLegacyKey()
    {
        var owner = TenantInfo.CreatePlatformOwnerFallback(printAgentApiKey: "owner-tenant-key");
        var cafeX = new TenantInfo(
            Guid.NewGuid(), "cafex", "کافه ایکس", "sugarista_tenant_cafex",
            TenantType.Standard, IsBillingExempt: false, TenantStatus.Active, "cafex-secret-key");

        var resolver = new StubTenantResolver(new Dictionary<string, TenantInfo>
        {
            ["sugarista.ir"] = owner,
            ["cafex.sugarista.ir"] = cafeX,
        });

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["PrintAgent:ApiKey"] = "legacy-owner-env-key",
            })
            .Build();

        var mtOptions = Options.Create(new MultiTenancyOptions { Enabled = true });

        // 1. Cafe X key on Cafe X host -> 200 OK (Allowed)
        var allowed1 = false;
        var mw1 = new PrintAgentKeyMiddleware(_ => { allowed1 = true; return Task.CompletedTask; }, config, mtOptions);
        var ctx1 = CreatePrintAgentContext("cafex.sugarista.ir", "cafex-secret-key");
        await mw1.InvokeAsync(ctx1, resolver, new TenantContext(mtOptions));
        Assert.True(allowed1);

        // 2. Cafe X key replayed on Sugarista host -> 401 Unauthorized
        var allowed2 = false;
        var mw2 = new PrintAgentKeyMiddleware(_ => { allowed2 = true; return Task.CompletedTask; }, config, mtOptions);
        var ctx2 = CreatePrintAgentContext("sugarista.ir", "cafex-secret-key");
        await mw2.InvokeAsync(ctx2, resolver, new TenantContext(mtOptions));
        Assert.False(allowed2);
        Assert.Equal(StatusCodes.Status401Unauthorized, ctx2.Response.StatusCode);

        // 3. Legacy env key on Cafe X host -> 401 Unauthorized
        var allowed3 = false;
        var mw3 = new PrintAgentKeyMiddleware(_ => { allowed3 = true; return Task.CompletedTask; }, config, mtOptions);
        var ctx3 = CreatePrintAgentContext("cafex.sugarista.ir", "legacy-owner-env-key");
        await mw3.InvokeAsync(ctx3, resolver, new TenantContext(mtOptions));
        Assert.False(allowed3);
        Assert.Equal(StatusCodes.Status401Unauthorized, ctx3.Response.StatusCode);

        // 4. Legacy env key on PlatformOwner (Sugarista) -> Allowed (zero breakage for existing Mac PrintAgent!)
        var allowed4 = false;
        var mw4 = new PrintAgentKeyMiddleware(_ => { allowed4 = true; return Task.CompletedTask; }, config, mtOptions);
        var ctx4 = CreatePrintAgentContext("sugarista.ir", "legacy-owner-env-key");
        await mw4.InvokeAsync(ctx4, resolver, new TenantContext(mtOptions));
        Assert.True(allowed4);
    }

    [Theory]
    [InlineData("/api/admin/accounting/ledger", "accounting")]
    [InlineData("/api/admin/hr/employees", "hr")]
    [InlineData("/api/admin/sms/campaigns", "sms")]
    [InlineData("/api/admin/smart-packaging/catalog", "smartPackaging")]
    [InlineData("/api/admin/cost-dashboard/items", "costControl")]
    [InlineData("/api/admin/pos/orders", null)]
    [InlineData("/api/admin/billing/summary", null)]
    public void TenantFeatureGateMiddleware_MapsRoutePrefixesToPlanFeatures(string path, string? expectedFeature)
    {
        Assert.Equal(expectedFeature, TenantFeatureGateMiddleware.ResolveRequiredFeatureKey(path));
    }

    [Fact]
    public async Task TenantFeatureGateMiddleware_BlocksDisabledModuleForStandardTenant_BypassesForOwner()
    {
        var mtOptions = Options.Create(new MultiTenancyOptions { Enabled = true });
        var cafeX = new TenantInfo(
            Guid.NewGuid(), "cafex", "کافه ایکس", "sugarista_tenant_cafex",
            TenantType.Standard, IsBillingExempt: false, TenantStatus.Active, "key-x");

        var quotaStub = new StubQuotaService(new Dictionary<string, bool> { ["accounting"] = false, ["hr"] = true });

        // Standard tenant hitting /api/admin/accounting -> 403 FEATURE_NOT_IN_PLAN
        var stdNext = false;
        var mw1 = new TenantFeatureGateMiddleware(_ => { stdNext = true; return Task.CompletedTask; }, mtOptions);
        var stdCtx = new TenantContext(mtOptions);
        stdCtx.SetTenant(cafeX);
        var http1 = new DefaultHttpContext();
        http1.Request.Path = "/api/admin/accounting/summary";
        await mw1.InvokeAsync(http1, stdCtx, quotaStub);
        Assert.False(stdNext);
        Assert.Equal(StatusCodes.Status403Forbidden, http1.Response.StatusCode);

        // PlatformOwner hitting /api/admin/accounting -> Always Allowed (0ms bypass)
        var ownerNext = false;
        var mw2 = new TenantFeatureGateMiddleware(_ => { ownerNext = true; return Task.CompletedTask; }, mtOptions);
        var ownerCtx = new TenantContext(mtOptions);
        ownerCtx.SetTenant(TenantInfo.CreatePlatformOwnerFallback());
        var http2 = new DefaultHttpContext();
        http2.Request.Path = "/api/admin/accounting/summary";
        await mw2.InvokeAsync(http2, ownerCtx, quotaStub);
        Assert.True(ownerNext);
    }

    private static DefaultHttpContext CreatePrintAgentContext(string host, string key)
    {
        var ctx = new DefaultHttpContext();
        ctx.Request.Host = new HostString(host);
        ctx.Request.Path = "/api/print-agent/pending";
        ctx.Request.Headers[PrintAgentKeyMiddleware.HeaderName] = key;
        return ctx;
    }

    private sealed class StubTenantResolver(Dictionary<string, TenantInfo> byHost) : ITenantResolver
    {
        public Task<TenantInfo?> ResolveByHostAsync(string? host, CancellationToken cancellationToken = default)
            => Task.FromResult(host is not null && byHost.TryGetValue(host, out var t) ? t : null);

        public Task<TenantInfo?> ResolveByIdAsync(Guid tenantId, CancellationToken cancellationToken = default)
            => Task.FromResult<TenantInfo?>(null);

        public Task<TenantInfo> GetPlatformOwnerAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(TenantInfo.CreatePlatformOwnerFallback());

        public void InvalidateCache(string? hostname = null, Guid? tenantId = null) { }
    }

    private sealed class StubQuotaService(Dictionary<string, bool> features) : ITenantQuotaService
    {
        public Task<TenantQuotaDecision> EvaluateOrderCreationAsync(OrderQuotaChannel channel, CancellationToken cancellationToken = default)
            => Task.FromResult(TenantQuotaDecision.Exempt());

        public Task RecordOrderCreatedAsync(bool isGraceOrder, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task<TenantSubscriptionSummary> GetCurrentSummaryAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new TenantSubscriptionSummary(
                IsPlatformOwner: false,
                IsBillingExempt: false,
                PlanCode: "free-200w",
                PlanName: "رایگان",
                PriceToman: 0,
                QuotaPeriod: "Weekly",
                MaxOrdersPerPeriod: 200,
                UsedOrdersInPeriod: 10,
                SoftBlockGraceHours: 24,
                SoftBlockGraceOrders: 10,
                GraceOrdersUsed: 0,
                GraceStartedAtUtc: null,
                WindowStartUtc: null,
                WindowEndUtc: null,
                SubscriptionEndsAtUtc: null,
                IsSoftBlocked: false,
                IsHardBlocked: false,
                EnabledFeatures: features));
    }
}
