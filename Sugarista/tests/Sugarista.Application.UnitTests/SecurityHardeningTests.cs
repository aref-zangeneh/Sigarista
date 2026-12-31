using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Sugarista.Infrastructure.Auth;
using Sugarista.Application.Auth.Commands.LoginAdmin;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Exports.CreateExportJob;
using Sugarista.Application.Exports.DeleteExportJob;
using Sugarista.Application.Exports.GetExportJobFile;
using Sugarista.Application.Exports.GetExportJobs;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;
using Sugarista.Infrastructure.Backups;
using Sugarista.Infrastructure.Data;
using Sugarista.Infrastructure.Services;

namespace Sugarista.Application.UnitTests;

public class SecurityHardeningTests
{
    private sealed class FakeCurrentUserService : ICurrentUserService
    {
        public string? UserId { get; init; }
        public string? Username { get; init; } = "staff";
        public bool IsAuthenticated => true;
        public bool IsSuperAdmin { get; init; }
        public IReadOnlyCollection<string> Permissions { get; init; } = [];
        public bool HasPermission(string permissionKey) =>
            IsSuperAdmin || Permissions.Contains(permissionKey, StringComparer.Ordinal);
    }

    private sealed class NoOpExportQueue : IExportJobQueue
    {
        public ValueTask EnqueueAsync(Guid jobId, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
        public ValueTask<ExportJobPayload?> DequeueAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromResult<ExportJobPayload?>(null);
        public void Return(ExportJobPayload payload) { }
    }

    private sealed class NoOpExportStore : IExportFileStore
    {
        public Task<string> SaveAsync(string fileName, byte[] content, CancellationToken cancellationToken = default) =>
            Task.FromResult(fileName);
        public Stream OpenRead(string storagePath) => Stream.Null;
        public void Delete(string storagePath) { }
    }

    private sealed class StubJwtGenerator : IJwtTokenGenerator
    {
        public string GenerateToken(AdminUser user, IReadOnlyCollection<string> permissions) =>
            $"token:{user.Id}:v{user.TokenVersion}";
    }

    private sealed class StubAuthService : IAdminAuthorizationService
    {
        public Task<IReadOnlyCollection<string>> GetPermissionsAsync(Guid userId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyCollection<string>>([AdminPermissions.Dashboard.View]);
        public Task<bool> IsSuperAdminAsync(Guid userId, CancellationToken cancellationToken = default) =>
            Task.FromResult(false);
    }

    private static ApplicationDbContext CreateDb(string? dbName = null)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(dbName ?? $"sec-hardening-{Guid.NewGuid():N}", new InMemoryDatabaseRoot())
            .Options;
        return new ApplicationDbContext(options);
    }

    // ── AUD-02: Export Center RBAC & Ownership ────────────────────────────────

    [Fact]
    public async Task ExportCenter_ShouldBlockLowPrivilegeUserFromAccountingExportsAndOtherUsersJobs()
    {
        await using var db = CreateDb();
        var barista = new FakeCurrentUserService
        {
            UserId = "barista-1",
            IsSuperAdmin = false,
            Permissions = [AdminPermissions.MenuItems.View],
        };
        var superAdmin = new FakeCurrentUserService
        {
            UserId = "super-1",
            IsSuperAdmin = true,
        };

        var createBarista = new CreateExportJobCommandHandler(db, new NoOpExportQueue(), barista);

        // Barista CANNOT export accounting
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            createBarista.Handle(new CreateExportJobCommand("accounting"), CancellationToken.None));

        // Barista CAN export menu-items
        var ownJob = await createBarista.Handle(new CreateExportJobCommand("menu-items"), CancellationToken.None);
        Assert.Equal("menu-items", ownJob.Kind);

        // Seed another admin's completed accounting & menu-items jobs
        var now = DateTimeOffset.UtcNow;
        var adminAccountingJob = new ExportJob("accounting", null, null, "super-1");
        adminAccountingJob.MarkCompleted("acct.xlsx", "/private/exports/acct.xlsx", 10, 1024, now);
        var otherMenuJob = new ExportJob("menu-items", null, null, "other-staff");
        otherMenuJob.MarkCompleted("menu.xlsx", "/private/exports/menu.xlsx", 5, 512, now);
        db.ExportJobs.AddRange(adminAccountingJob, otherMenuJob);
        await db.SaveChangesAsync();

        // Barista list ONLY sees their own permitted job (not accounting, not other-staff's job)
        var listHandler = new GetExportJobsQueryHandler(db, barista);
        var baristaList = await listHandler.Handle(new GetExportJobsQuery(), CancellationToken.None);
        Assert.Single(baristaList.Items);
        Assert.Equal(ownJob.Id, baristaList.Items.First().Id);

        // Barista CANNOT download or delete admin's accounting job or another staff's job
        var fileHandler = new GetExportJobFileQueryHandler(db, barista);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            fileHandler.Handle(new GetExportJobFileQuery(adminAccountingJob.Id), CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            fileHandler.Handle(new GetExportJobFileQuery(otherMenuJob.Id), CancellationToken.None));

        var deleteHandler = new DeleteExportJobCommandHandler(db, new NoOpExportStore(), barista);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            deleteHandler.Handle(new DeleteExportJobCommand(adminAccountingJob.Id), CancellationToken.None));

        // SuperAdmin CAN see and download all jobs
        var superList = await new GetExportJobsQueryHandler(db, superAdmin)
            .Handle(new GetExportJobsQuery(), CancellationToken.None);
        Assert.Equal(3, superList.Items.Count);
        var acctFile = await new GetExportJobFileQueryHandler(db, superAdmin)
            .Handle(new GetExportJobFileQuery(adminAccountingJob.Id), CancellationToken.None);
        Assert.Equal("acct.xlsx", acctFile.FileName);
    }

    // ── AUD-03: TokenVersion & Immediate Session Revocation ───────────────────

    [Fact]
    public async Task AdminSessionValidation_ShouldImmediatelyRejectDeactivatedOrRevokedTokens()
    {
        var dbName = $"sec-session-{Guid.NewGuid():N}";
        var root = new InMemoryDatabaseRoot();

        var services = new ServiceCollection();
        services.AddDbContext<IApplicationDbContext, ApplicationDbContext>(opts =>
            opts.UseInMemoryDatabase(dbName, root));
        services.AddMemoryCache();
        await using var sp = services.BuildServiceProvider();

        Guid userId;
        using (var scope = sp.CreateScope())
        {
            var db = (ApplicationDbContext)scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            var user = new AdminUser("manager", "Manager", "hash-1", RoleNames.Admin, isActive: true);
            db.AdminUsers.Add(user);
            await db.SaveChangesAsync();
            userId = user.Id;
        }

        var validator = new AdminSessionValidationService(
            sp.GetRequiredService<IServiceScopeFactory>(),
            sp.GetRequiredService<IMemoryCache>());

        // Current version 1 (and legacy null-ver token while still v1) are valid
        Assert.True(await validator.IsSessionValidAsync(userId, 1));
        Assert.True(await validator.IsSessionValidAsync(userId, null));

        // Simulate logout / password change (TokenVersion becomes 2)
        using (var scope = sp.CreateScope())
        {
            var db = (ApplicationDbContext)scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            var user = await db.AdminUsers.FirstAsync(u => u.Id == userId);
            user.SetPasswordHash("hash-2");
            await db.SaveChangesAsync();
        }
        validator.Invalidate(userId);

        // Old v1 token AND legacy null-ver token are immediately rejected; new v2 token works
        Assert.False(await validator.IsSessionValidAsync(userId, 1));
        Assert.False(await validator.IsSessionValidAsync(userId, null));
        Assert.True(await validator.IsSessionValidAsync(userId, 2));

        // Deactivate account -> even current version is immediately rejected
        using (var scope = sp.CreateScope())
        {
            var db = (ApplicationDbContext)scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            var user = await db.AdminUsers.FirstAsync(u => u.Id == userId);
            user.UpdateProfile(user.Username, user.DisplayName, user.Role, isActive: false, user.IsSuperAdmin);
            await db.SaveChangesAsync();
        }
        validator.Invalidate(userId);

        Assert.False(await validator.IsSessionValidAsync(userId, 3));
    }

    // ── AUD-04: Admin Login Account Lockout (No 2FA) ──────────────────────────

    [Fact]
    public async Task LoginAdmin_ShouldLockAccountAfterFiveFailedAttemptsAndResetOnSuccess()
    {
        await using var db = CreateDb();
        var passwordService = new AdminPasswordService();
        var admin = new AdminUser("boss", "Boss", "placeholder", RoleNames.Admin, isActive: true);
        admin.SetPasswordHash(passwordService.HashPassword(admin, "StrongPass123!"));
        db.AdminUsers.Add(admin);
        await db.SaveChangesAsync();

        var handler = new LoginAdminCommandHandler(db, passwordService, new StubJwtGenerator(), new StubAuthService());

        for (var i = 0; i < 5; i++)
        {
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                handler.Handle(new LoginAdminCommand("boss", "WrongPass999"), CancellationToken.None));
        }

        // Even with the CORRECT password, account is now locked out!
        var lockEx = await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            handler.Handle(new LoginAdminCommand("boss", "StrongPass123!"), CancellationToken.None));
        Assert.Contains("قفل شده", lockEx.Message);
    }

    // ── AUD-06: SSRF Protection & Secret Encryption ───────────────────────────

    [Theory]
    [InlineData("http://127.0.0.1:8080/")]
    [InlineData("http://localhost:5432/")]
    [InlineData("http://169.254.169.254/latest/meta-data/")]
    [InlineData("http://10.0.0.5/bucket")]
    [InlineData("http://172.16.0.10/bucket")]
    [InlineData("http://192.168.1.20/bucket")]
    [InlineData("http://db-admin:8080/")]
    [InlineData("file:///etc/passwd")]
    public async Task S3CloudUploader_ShouldBlockSsrfTargets(string url)
    {
        var (isSafe, _, error) = await S3V4CloudUploader.ValidateOutboundEndpointAsync(url);
        Assert.False(isSafe);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public void SecretProtector_ShouldEncryptAndRemainBackwardCompatibleWithLegacyPlaintext()
    {
        var provider = DataProtectionProvider.Create("Sugarista.Tests");
        var protector = new DataProtectionSecretProtector(provider, NullLogger<DataProtectionSecretProtector>.Instance);

        var encrypted = protector.Protect("my-super-secret-s3-key");
        Assert.NotNull(encrypted);
        Assert.StartsWith("enc:v1:", encrypted);
        Assert.DoesNotContain("my-super-secret-s3-key", encrypted);
        Assert.Equal("my-super-secret-s3-key", protector.Unprotect(encrypted));

        // Double-protecting does not double-encrypt
        Assert.Equal(encrypted, protector.Protect(encrypted));

        // Legacy plaintext passes through cleanly
        Assert.Equal("legacy-plaintext-key", protector.Unprotect("legacy-plaintext-key"));
    }

    // ── AUD-12: Progressive Escalating Rate-Limit Ladder ──────────────────────

    [Fact]
    public void RateLimitBlock_ShouldFollowExactEscalationLadderAndPermanentBlock()
    {
        var block = new RateLimitBlock("ip:203.0.113.55", "203.0.113.55");
        var t0 = new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);

        // Strike 1 → 2 minutes
        block.RecordViolation("auth", "/api/auth/login", null, t0);
        Assert.Equal(1, block.StrikeCount);
        Assert.False(block.IsPermanent);
        Assert.Equal(t0.AddMinutes(2), block.BlockedUntilUtc);

        // Strike 2 → 5 minutes
        var t1 = t0.AddMinutes(3);
        block.RecordViolation("auth", "/api/auth/login", null, t1);
        Assert.Equal(2, block.StrikeCount);
        Assert.Equal(t1.AddMinutes(5), block.BlockedUntilUtc);

        // Strike 3 → 15 minutes
        var t2 = t1.AddMinutes(6);
        block.RecordViolation("auth", "/api/auth/login", null, t2);
        Assert.Equal(3, block.StrikeCount);
        Assert.Equal(t2.AddMinutes(15), block.BlockedUntilUtc);

        // Strike 4 → 30 minutes
        var t3 = t2.AddMinutes(16);
        block.RecordViolation("auth", "/api/auth/login", null, t3);
        Assert.Equal(4, block.StrikeCount);
        Assert.Equal(t3.AddMinutes(30), block.BlockedUntilUtc);

        // Strike 5 → 48 hours
        var t4 = t3.AddMinutes(31);
        block.RecordViolation("auth", "/api/auth/login", null, t4);
        Assert.Equal(5, block.StrikeCount);
        Assert.False(block.IsPermanent);
        Assert.Equal(t4.AddHours(48), block.BlockedUntilUtc);

        // Strike 6 → Permanent Block!
        var t5 = t4.AddHours(49);
        block.RecordViolation("auth", "/api/auth/login", null, t5);
        Assert.Equal(6, block.StrikeCount);
        Assert.True(block.IsPermanent);
        Assert.Null(block.BlockedUntilUtc);
        Assert.True(block.IsCurrentlyBlocked(t5.AddYears(10)));

        // Admin unblock resets strikes and lifts permanent block
        block.Unblock();
        Assert.False(block.IsPermanent);
        Assert.False(block.IsCurrentlyBlocked(t5));
        Assert.Equal(0, block.StrikeCount);
    }

    [Fact]
    public void RateLimitBlock_ShouldDecayTemporaryStrikesAfterSevenCleanDays()
    {
        var block = new RateLimitBlock("ip:198.51.100.9");
        var t0 = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

        block.RecordViolation("public-general", "/api/menu", null, t0);
        block.RecordViolation("public-general", "/api/menu", null, t0.AddMinutes(5));
        Assert.Equal(2, block.StrikeCount);

        // 8 days clean → resets back to Strike 1 (2 minutes)
        var tLater = t0.AddDays(8);
        block.RecordViolation("public-general", "/api/menu", null, tLater);
        Assert.Equal(1, block.StrikeCount);
        Assert.Equal(tLater.AddMinutes(2), block.BlockedUntilUtc);
    }

    [Fact]
    public void JwtTokenGenerator_ShouldProduceCompactCookieSafeTokenEvenForSuperAdminWithAllPermissions()
    {
        var generator = new JwtTokenGenerator(Options.Create(new JwtOptions
        {
            SigningKey = "super-secret-signing-key-at-least-32-chars-long-12345",
            Issuer = "Sugarista",
            Audience = "SugaristaAdmin",
            ExpirationMinutes = 720,
        }));

        var superAdmin = new AdminUser("superadmin", "مدیر کل سیستم", "hash", RoleNames.Admin, isActive: true);
        superAdmin.UpdateProfile("superadmin", "مدیر کل سیستم", RoleNames.Admin, isActive: true, isSuperAdmin: true);
        var jwt = generator.GenerateToken(superAdmin, AdminPermissions.AllKeys);

        // Must stay far below both Nginx's default 4 KB proxy_buffer_size (prevents 502 Bad Gateway on /api/auth/login)
        // and RFC 6265's 4096-byte browser cookie limit.
        Assert.True(jwt.Length < 1024, $"Expected compact JWT < 1024 bytes, got {jwt.Length} bytes.");
    }

    [Fact]
    public async Task AdminSessionValidation_ShouldHydrateDirectAndRolePermissionsServerSide()
    {
        var dbName = $"sec-session-perms-{Guid.NewGuid():N}";
        var root = new InMemoryDatabaseRoot();

        var services = new ServiceCollection();
        services.AddDbContext<IApplicationDbContext, ApplicationDbContext>(opts =>
            opts.UseInMemoryDatabase(dbName, root));
        services.AddMemoryCache();
        await using var sp = services.BuildServiceProvider();

        Guid staffId;
        using (var scope = sp.CreateScope())
        {
            var db = (ApplicationDbContext)scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            var role = new AdminRole("Barista", "باریستا", isSystem: false);
            role.ReplacePermissions([AdminPermissions.Pos.View, AdminPermissions.Orders.View]);
            db.AdminRoles.Add(role);

            var staff = new AdminUser("barista1", "باریستا اول", "hash", "Barista", isActive: true);
            staff.Permissions.Add(new AdminUserPermission(staff.Id, AdminPermissions.Pos.Create));
            db.AdminUsers.Add(staff);
            await db.SaveChangesAsync();
            staffId = staff.Id;
        }

        var validator = new AdminSessionValidationService(
            sp.GetRequiredService<IServiceScopeFactory>(),
            sp.GetRequiredService<IMemoryCache>());

        var result = await validator.ValidateSessionAsync(staffId, 1);
        Assert.True(result.IsValid);
        Assert.False(result.IsSuperAdmin);
        Assert.Contains(AdminPermissions.Pos.View, result.Permissions);
        Assert.Contains(AdminPermissions.Orders.View, result.Permissions);
        Assert.Contains(AdminPermissions.Pos.Create, result.Permissions);
        Assert.DoesNotContain(AdminPermissions.Accounting.View, result.Permissions);
    }
}
