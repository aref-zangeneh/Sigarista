using Microsoft.EntityFrameworkCore;
using Sugarista.Domain.Constants;
using Sugarista.Infrastructure.Services;

namespace Sugarista.Application.UnitTests.AdminUsers;

public class AdminAuthorizationServiceTests
{
    [Fact]
    public async Task GetPermissionsAsync_UnionsUserRowsAndExactRoleBundle()
    {
        using var database = new AdminTestDatabase();
        await using var db = database.CreateContext();
        AdminTestData.CreateRole(
            db,
            "Cashier",
            permissions: [AdminPermissions.Orders.View, AdminPermissions.Pos.View]);
        AdminTestData.CreateRole(db, "cashier", permissions: [AdminPermissions.Orders.Delete]);
        var user = AdminTestData.CreateUser(
            db,
            "cashier1",
            role: "Cashier",
            permissions: [AdminPermissions.Orders.View, AdminPermissions.MenuItems.View]);
        await db.SaveChangesAsync();

        var service = new AdminAuthorizationService(db);
        var permissions = await service.GetPermissionsAsync(user.Id);

        Assert.Equal(
            new[]
            {
                AdminPermissions.Orders.View,
                AdminPermissions.MenuItems.View,
                AdminPermissions.Pos.View,
            }.OrderBy(key => key, StringComparer.Ordinal).ToList(),
            permissions.OrderBy(key => key, StringComparer.Ordinal).ToList());
        Assert.DoesNotContain(AdminPermissions.Orders.Delete, permissions);
    }

    [Fact]
    public async Task GetPermissionsAsync_SuperAdminReceivesFullCatalog_UnknownUserReceivesEmpty()
    {
        using var database = new AdminTestDatabase();
        await using var db = database.CreateContext();
        var superAdmin = AdminTestData.CreateUser(db, "root", isSuperAdmin: true);
        await db.SaveChangesAsync();

        var service = new AdminAuthorizationService(db);

        var superAdminPermissions = await service.GetPermissionsAsync(superAdmin.Id);
        Assert.Equal(AdminPermissions.AllKeys.Count, superAdminPermissions.Count);
        Assert.Equal(
            AdminPermissions.AllKeys.OrderBy(key => key, StringComparer.Ordinal).ToList(),
            superAdminPermissions.OrderBy(key => key, StringComparer.Ordinal).ToList());
        Assert.True(await service.IsSuperAdminAsync(superAdmin.Id));

        Assert.Empty(await service.GetPermissionsAsync(Guid.NewGuid()));
        Assert.False(await service.IsSuperAdminAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task GetPermissionsAsync_FiltersStaleInvalidPersistedKeys()
    {
        using var database = new AdminTestDatabase();
        await using var db = database.CreateContext();
        var user = AdminTestData.CreateUser(db, "ops", permissions: [AdminPermissions.Orders.View]);
        await db.SaveChangesAsync();

        // Simulate a leftover permission row from an older catalog that is no
        // longer valid (e.g. a removed permission key).
        var staleRow = await db.AdminUserPermissions.SingleAsync();
        db.Entry(staleRow).Property(row => row.PermissionKey).CurrentValue = "admin.removed.view";
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new AdminAuthorizationService(db);
        Assert.Empty(await service.GetPermissionsAsync(user.Id));
    }
}
