using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Domain.UnitTests;

public class AdminPermissionAdministrationTests
{
    [Fact]
    public void NormalizePermissionKeys_TrimsDeduplicatesAndDropsEmptyEntries()
    {
        var normalized = AdminPermissions.NormalizePermissionKeys(
        [
            "  admin.orders.view  ",
            "",
            "   ",
            AdminPermissions.Orders.View,
            "admin.orders.update",
            "admin.orders.update"
        ]);

        Assert.Equal(
            [AdminPermissions.Orders.View, AdminPermissions.Orders.Update],
            normalized);
    }

    [Fact]
    public void NormalizePermissionKeys_ReturnsEmptyForNull()
    {
        Assert.Empty(AdminPermissions.NormalizePermissionKeys(null));
    }

    [Theory]
    [InlineData("admin.orders.superpower")]
    [InlineData("ADMIN.ORDERS.VIEW")]
    [InlineData("orders.view")]
    public void NormalizePermissionKeys_RejectsUnknownOrMiscasedKeys(string invalidKey)
    {
        var exception = Assert.Throws<DomainException>(() =>
            AdminPermissions.NormalizePermissionKeys([AdminPermissions.Orders.View, invalidKey]));

        Assert.Contains(invalidKey, exception.Message);
    }

    [Fact]
    public void SmsAndUploadPermissions_AreRegisteredCatalogKeys()
    {
        var requiredKeys = new[]
        {
            AdminPermissions.Sms.ViewDashboard,
            AdminPermissions.Sms.SendSingle,
            AdminPermissions.Sms.SendBulk,
            AdminPermissions.Sms.ManageContacts,
            AdminPermissions.Sms.ManageGroups,
            AdminPermissions.Sms.ManageTemplates,
            AdminPermissions.Sms.ViewHistory,
            AdminPermissions.Sms.ExportReports,
            AdminPermissions.Sms.ManageProviders,
            AdminPermissions.Sms.ManageSettings,
            AdminPermissions.Sms.CancelCampaign,
            AdminPermissions.Uploads.Create,
        };

        foreach (var key in requiredKeys)
        {
            Assert.True(AdminPermissions.IsValid(key), $"Permission '{key}' must exist in the catalog.");
            Assert.Contains(AdminPermissions.Catalog, entry => entry.Key == key);
        }

        Assert.Contains(AdminPermissions.Uploads.Create, DefaultRolePermissions.Admin);
    }

    [Fact]
    public void DefaultRolePermissions_AreValidUniqueAndNeverGrantAdminUserManagement()
    {
        var presets = new[]
        {
            ("Admin", DefaultRolePermissions.Admin),
            ("Cashier", DefaultRolePermissions.Cashier),
            ("InventoryManager", DefaultRolePermissions.InventoryManager),
            ("Hr", DefaultRolePermissions.Hr),
        };

        foreach (var (name, keys) in presets)
        {
            Assert.NotEmpty(keys);
            Assert.Equal(keys.Length, keys.Distinct(StringComparer.Ordinal).Count());
            foreach (var key in keys)
            {
                Assert.True(AdminPermissions.IsValid(key), $"Preset {name} contains invalid permission '{key}'.");
            }

            Assert.DoesNotContain(keys, key => key.StartsWith("admin.users.", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void AdminUser_ReplacePermissions_NormalizesAndPersistsKeys()
    {
        var user = new AdminUser(" TestUser ", "کاربر تست", "hash", "Admin");

        user.ReplacePermissions(
        [
            " admin.orders.view ",
            AdminPermissions.Orders.View,
            "",
            AdminPermissions.Orders.Update
        ]);

        Assert.Equal("testuser", user.Username);
        Assert.Equal(
            [AdminPermissions.Orders.View, AdminPermissions.Orders.Update],
            user.Permissions.Select(permission => permission.PermissionKey).ToList());
        Assert.All(user.Permissions, permission => Assert.Equal(user.Id, permission.AdminUserId));
    }

    [Fact]
    public void AdminUser_ReplacePermissions_InvalidKeyDoesNotDropExistingPermissions()
    {
        var user = new AdminUser("testuser", "کاربر تست", "hash", "Admin");
        user.ReplacePermissions([AdminPermissions.Orders.View]);

        Assert.Throws<DomainException>(() =>
            user.ReplacePermissions([AdminPermissions.MenuItems.View, "admin.not-real.view"]));

        var remaining = Assert.Single(user.Permissions);
        Assert.Equal(AdminPermissions.Orders.View, remaining.PermissionKey);
    }

    [Fact]
    public void AdminRole_ReplacePermissions_NormalizesAndRejectsInvalidKeysAtomically()
    {
        var role = new AdminRole("CustomRole", "نقش تست", isSystem: false);

        role.ReplacePermissions(
        [
            " admin.pos.view ",
            AdminPermissions.Pos.View,
            AdminPermissions.Pos.Create
        ]);

        Assert.Equal(
            [AdminPermissions.Pos.View, AdminPermissions.Pos.Create],
            role.Permissions.Select(permission => permission.PermissionKey).ToList());
        Assert.All(role.Permissions, permission => Assert.Equal(role.Id, permission.AdminRoleId));

        Assert.Throws<DomainException>(() =>
            role.ReplacePermissions([AdminPermissions.Pos.Update, "admin.bogus.key"]));

        Assert.Equal(
            [AdminPermissions.Pos.View, AdminPermissions.Pos.Create],
            role.Permissions.Select(permission => permission.PermissionKey).ToList());
    }

    [Fact]
    public void AdminRole_Update_RequiresDisplayName()
    {
        var role = new AdminRole("CustomRole", "نقش تست", isSystem: false);

        role.Update("  نقش جدید  ");
        Assert.Equal("نقش جدید", role.DisplayName);

        Assert.Throws<DomainException>(() => role.Update("   "));
        Assert.Throws<DomainException>(() => new AdminRole(" ", "نقش", isSystem: false));
        Assert.Throws<DomainException>(() => new AdminRole("Role", " ", isSystem: false));
    }
}
