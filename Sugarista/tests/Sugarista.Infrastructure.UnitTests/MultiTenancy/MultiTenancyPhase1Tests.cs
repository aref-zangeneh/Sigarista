using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Sugarista.Api.Middleware;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Common.MultiTenancy;
using Sugarista.Application.Common.Options;
using Sugarista.Domain.MultiTenancy;
using Sugarista.Infrastructure.MultiTenancy;
using Sugarista.Infrastructure.Services;
using Xunit;

namespace Sugarista.Infrastructure.UnitTests.MultiTenancy;

public sealed class MultiTenancyPhase1Tests
{
    [Fact]
    public void PlatformOwner_IsAlwaysBillingExempt_AndCannotBeSuspended()
    {
        var now = DateTime.UtcNow;
        var owner = Tenant.CreatePlatformOwner("sugarista", "شوگاریستا", "sugarista", "key-1", now);

        Assert.Equal(TenantType.PlatformOwner, owner.TenantType);
        Assert.True(owner.IsBillingExempt);
        Assert.Equal(TenantStatus.Active, owner.Status);

        Assert.Throws<InvalidOperationException>(() => owner.Suspend("test", now));
        Assert.Throws<InvalidOperationException>(() => owner.SetBillingExempt(false, now));
    }

    [Fact]
    public void StandardTenant_SupportsActivation_Suspension_AndSlugNormalization()
    {
        var now = DateTime.UtcNow;
        var tenant = Tenant.CreateStandard("  Cafe-X ", "کافه ایکس", "sugarista_tenant_cafex", "09120000000", now);

        Assert.Equal("cafe-x", tenant.Slug);
        Assert.Equal(TenantType.Standard, tenant.TenantType);
        Assert.False(tenant.IsBillingExempt);
        Assert.Equal(TenantStatus.Provisioning, tenant.Status);
        Assert.False(string.IsNullOrWhiteSpace(tenant.PrintAgentApiKey));

        tenant.Activate(now.AddMinutes(1));
        Assert.Equal(TenantStatus.Active, tenant.Status);

        tenant.Suspend("Overdue", now.AddMinutes(2));
        Assert.Equal(TenantStatus.Suspended, tenant.Status);
    }

    [Theory]
    [InlineData("cafex.sugarista.ir", "sugarista.ir", "cafex")]
    [InlineData("CAFEX.SUGARISTA.IR:443", "sugarista.ir", "cafex")]
    [InlineData("www.sugarista.ir", "sugarista.ir", null)]
    [InlineData("api.sugarista.ir", "sugarista.ir", null)]
    [InlineData("sugarista.ir", "sugarista.ir", null)]
    [InlineData("menu.cafex.ir", "sugarista.ir", null)]
    public void TenantResolver_ExtractsSubdomainSlug_Safely(string host, string baseDomain, string? expectedSlug)
    {
        var normalized = TenantResolver.NormalizeHost(host);
        var slug = TenantResolver.ExtractSubdomainSlug(normalized, baseDomain);
        Assert.Equal(expectedSlug, slug);
    }

    [Fact]
    public void SubscriptionInvoice_MarkPaid_IsIdempotent()
    {
        var t0 = DateTime.UtcNow;
        var invoice = SubscriptionInvoice.CreatePending(
            Guid.NewGuid(),
            Guid.NewGuid(),
            490_000,
            "Zarinpal",
            "AUTH-001",
            t0);

        var subId1 = Guid.NewGuid();
        var subId2 = Guid.NewGuid();

        invoice.MarkPaid("REF-111", subId1, t0.AddMinutes(1));
        invoice.MarkPaid("REF-222", subId2, t0.AddMinutes(2));

        Assert.Equal(SubscriptionInvoiceStatus.Paid, invoice.Status);
        Assert.Equal("REF-111", invoice.RefId);
        Assert.Equal(subId1, invoice.SubscriptionId);
    }

    [Fact]
    public async Task TenantJwtBindingMiddleware_BlocksCrossTenantTokenReplay()
    {
        var ownerTenant = TenantInfo.CreatePlatformOwnerFallback();
        var cafeX = new TenantInfo(
            Guid.NewGuid(), "cafex", "کافه ایکس", "sugarista_tenant_cafex",
            TenantType.Standard, IsBillingExempt: false, TenantStatus.Active, "key-x");

        var nextCalled = false;
        var middleware = new TenantJwtBindingMiddleware(
            _ =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            },
            Options.Create(new MultiTenancyOptions { Enabled = true }));

        var tenantContext = new TenantContext(Options.Create(new MultiTenancyOptions { Enabled = true }));
        tenantContext.SetTenant(ownerTenant);

        var httpContext = new DefaultHttpContext();
        httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "cafex-admin"),
            new Claim(TenantClaimTypes.TenantId, cafeX.Id.ToString()),
        ], "Bearer"));

        await middleware.InvokeAsync(httpContext, tenantContext);

        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status403Forbidden, httpContext.Response.StatusCode);
    }

    [Fact]
    public async Task TenantJwtBindingMiddleware_AllowsLegacyTokenOnOwner_BlocksOnStandardTenant()
    {
        var options = Options.Create(new MultiTenancyOptions { Enabled = true });
        var cafeX = new TenantInfo(
            Guid.NewGuid(), "cafex", "کافه ایکس", "sugarista_tenant_cafex",
            TenantType.Standard, IsBillingExempt: false, TenantStatus.Active, "key-x");

        var legacyUser = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "legacy-admin")], "Bearer"));

        // 1. Legacy token on PlatformOwner -> Allowed
        var ownerNext = false;
        var mw1 = new TenantJwtBindingMiddleware(_ => { ownerNext = true; return Task.CompletedTask; }, options);
        var ownerCtx = new TenantContext(options);
        ownerCtx.SetTenant(TenantInfo.CreatePlatformOwnerFallback());
        var http1 = new DefaultHttpContext { User = legacyUser };
        await mw1.InvokeAsync(http1, ownerCtx);
        Assert.True(ownerNext);

        // 2. Legacy token on Standard tenant -> Blocked (403)
        var stdNext = false;
        var mw2 = new TenantJwtBindingMiddleware(_ => { stdNext = true; return Task.CompletedTask; }, options);
        var stdCtx = new TenantContext(options);
        stdCtx.SetTenant(cafeX);
        var http2 = new DefaultHttpContext { User = legacyUser };
        await mw2.InvokeAsync(http2, stdCtx);
        Assert.False(stdNext);
        Assert.Equal(StatusCodes.Status403Forbidden, http2.Response.StatusCode);
    }

    [Fact]
    public async Task LocalImageFileStore_IsolatesStandardTenantUploads_AndPreservesOwnerPaths()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"sugarista-mt-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);

        try
        {
            var env = new StubHostEnvironment(tempRoot);
            var storageOptions = Options.Create(new FileStorageOptions { UploadRootPath = tempRoot });
            var mtOptions = Options.Create(new MultiTenancyOptions { Enabled = true });

            // Owner preserves exact legacy URL /api/files/images/...
            var ownerCtx = new TenantContext(mtOptions);
            ownerCtx.SetTenant(TenantInfo.CreatePlatformOwnerFallback());
            var ownerStore = new LocalImageFileStore(env, storageOptions, ownerCtx);
            var ownerUrl = await ownerStore.SaveImageAsync(new UploadedImageFile([1, 2, 3], ".webp", "image/webp"));
            Assert.StartsWith("/api/files/images/", ownerUrl);

            // Standard tenant stores under /api/files/tenants/cafex/images/...
            var cafeCtx = new TenantContext(mtOptions);
            cafeCtx.SetTenant(new TenantInfo(
                Guid.NewGuid(), "cafex", "کافه ایکس", "sugarista_tenant_cafex",
                TenantType.Standard, IsBillingExempt: false, TenantStatus.Active, "key-x"));
            var cafeStore = new LocalImageFileStore(env, storageOptions, cafeCtx);
            var cafeUrl = await cafeStore.SaveImageAsync(new UploadedImageFile([4, 5, 6], ".webp", "image/webp"));
            Assert.StartsWith("/api/files/tenants/cafex/images/", cafeUrl);

            // Cafe X attempting to delete Owner's image must NOT delete it
            await cafeStore.DeleteImageAsync([ownerUrl]);
            var ownerFileName = Path.GetFileName(ownerUrl);
            Assert.True(File.Exists(Path.Combine(tempRoot, "images", ownerFileName)));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void SaasFeatureCatalog_SerializesAndParsesOverridesCleanly()
    {
        var json = SaasFeatureCatalog.SerializeFeatures(new Dictionary<string, bool>
        {
            ["accounting"] = true,
            ["hr"] = true,
            ["menu"] = false,
        });

        var parsed = SaasFeatureCatalog.ParseFeatures(json);
        Assert.True(parsed["accounting"]);
        Assert.True(parsed["hr"]);
        Assert.False(parsed["menu"]);
        Assert.True(parsed["pos"]); // defaultInFree preserved
    }

    [Fact]
    public void TenantProvisioningService_BuildsSafePostgresDatabaseName()
    {
        Assert.Equal("sugarista_tenant_cafe_x", TenantProvisioningService.BuildDatabaseName("cafe-x"));
        Assert.Equal("sugarista_tenant_roastery99", TenantProvisioningService.BuildDatabaseName("roastery99"));
    }

    private sealed class StubHostEnvironment(string rootPath) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "Sugarista.Tests";
        public string ContentRootPath { get; set; } = rootPath;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
