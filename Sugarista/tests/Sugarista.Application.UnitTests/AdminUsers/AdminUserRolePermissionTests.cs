using Microsoft.EntityFrameworkCore;
using Sugarista.Application.AdminUsers.Commands.CreateAdminUser;
using Sugarista.Application.AdminUsers.Commands.DeactivateAdminUser;
using Sugarista.Application.AdminUsers.Commands.ResetAdminUserPassword;
using Sugarista.Application.AdminUsers.Commands.UpdateAdminUser;
using Sugarista.Application.AdminUsers.Commands.UpdateAdminUserPermissions;
using Sugarista.Application.Users.Roles.CreateAdminRole;
using Sugarista.Application.Users.Roles.DeleteAdminRole;
using Sugarista.Application.Users.Roles.GetAdminRoles;
using Sugarista.Application.Users.Roles.UpdateAdminRole;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Application.UnitTests.AdminUsers;

public class AdminUserRolePermissionTests
{
    [Fact]
    public async Task CreateAdminUser_NonSuperAdminCannotGrantSuperAdminOrBypassManagePermissions()
    {
        using var database = new AdminTestDatabase();
        await using var db = database.CreateContext();
        AdminTestData.CreateRole(db, "EmptyRole");
        AdminTestData.CreateRole(db, "PermissionRole", permissions: [AdminPermissions.Orders.View]);
        await db.SaveChangesAsync();

        var currentUser = new FakeCurrentUserService
        {
            UserId = Guid.NewGuid().ToString(),
            Permissions = [AdminPermissions.Users.Create],
        };
        var handler = new CreateAdminUserCommandHandler(db, new FakeAdminPasswordService(), currentUser);

        var superAdminRequest = new CreateAdminUserCommand(
            "root2", "Root 2", "Password123!", "EmptyRole", true, true, []);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            handler.Handle(superAdminRequest, CancellationToken.None));

        var permissionRequest = new CreateAdminUserCommand(
            "ops", "Ops", "Password123!", "EmptyRole", true, false, [AdminPermissions.Orders.View]);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            handler.Handle(permissionRequest, CancellationToken.None));

        var roleRequest = new CreateAdminUserCommand(
            "ops", "Ops", "Password123!", "PermissionRole", true, false, []);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            handler.Handle(roleRequest, CancellationToken.None));

        var plainRequest = new CreateAdminUserCommand(
            "plain", "Plain", "Password123!", "EmptyRole", true, false, []);
        var createdId = await handler.Handle(plainRequest, CancellationToken.None);
        Assert.NotEqual(Guid.Empty, createdId);
    }

    [Fact]
    public async Task CreateAdminUser_ManagePermissionsCallerCannotGrantBeyondOwnPermissions()
    {
        using var database = new AdminTestDatabase();
        await using var db = database.CreateContext();
        AdminTestData.CreateRole(db, "Cashier");
        AdminTestData.CreateRole(
            db,
            "Manager",
            permissions: [AdminPermissions.Orders.View, AdminPermissions.Orders.Update]);
        await db.SaveChangesAsync();

        var currentUser = new FakeCurrentUserService
        {
            UserId = Guid.NewGuid().ToString(),
            Permissions =
            [
                AdminPermissions.Users.ManagePermissions,
                AdminPermissions.Orders.View,
            ],
        };
        var handler = new CreateAdminUserCommandHandler(db, new FakeAdminPasswordService(), currentUser);

        var beyondOwn = new CreateAdminUserCommand(
            "cashier1", "Cashier 1", "Password123!", "Cashier", true, false, [AdminPermissions.Orders.Update]);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            handler.Handle(beyondOwn, CancellationToken.None));

        var roleBeyondOwn = new CreateAdminUserCommand(
            "manager1", "Manager 1", "Password123!", "Manager", true, false, []);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            handler.Handle(roleBeyondOwn, CancellationToken.None));

        var withinOwn = new CreateAdminUserCommand(
            "cashier2", "Cashier 2", "Password123!", "Cashier", true, false, [AdminPermissions.Orders.View]);
        var id = await handler.Handle(withinOwn, CancellationToken.None);

        db.ChangeTracker.Clear();
        var user = await db.AdminUsers.Include(entity => entity.Permissions).SingleAsync(entity => entity.Id == id);
        Assert.Equal("cashier2", user.Username);
        Assert.Equal(AdminPermissions.Orders.View, Assert.Single(user.Permissions).PermissionKey);
        Assert.Equal("hashed::Password123!", user.PasswordHash);
    }

    [Fact]
    public async Task CreateAdminUser_SuperAdminCanCreateSuperAdmin_AndNormalizesInvalidAndDuplicateKeys()
    {
        using var database = new AdminTestDatabase();
        await using var db = database.CreateContext();
        AdminTestData.CreateRole(db, "Role1");
        await db.SaveChangesAsync();

        var superAdmin = new FakeCurrentUserService
        {
            UserId = Guid.NewGuid().ToString(),
            IsSuperAdmin = true,
        };
        var handler = new CreateAdminUserCommandHandler(db, new FakeAdminPasswordService(), superAdmin);

        var createdSuperAdminId = await handler.Handle(
            new CreateAdminUserCommand("root2", "Root 2", "Password123!", "Role1", true, true, []),
            CancellationToken.None);
        var createdSuperAdmin = await db.AdminUsers.FindAsync(createdSuperAdminId);
        Assert.NotNull(createdSuperAdmin);
        Assert.True(createdSuperAdmin!.IsSuperAdmin);
        Assert.Empty(createdSuperAdmin.Permissions);

        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(
            new CreateAdminUserCommand("bad", "Bad", "Password123!", "Role1", true, false, ["admin.invalid.key"]),
            CancellationToken.None));

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.Handle(
            new CreateAdminUserCommand("root2", "Duplicate", "Password123!", "Role1", true, false, []),
            CancellationToken.None));

        var normalizedId = await handler.Handle(
            new CreateAdminUserCommand(
                "ops",
                "Ops",
                "Password123!",
                "Role1",
                true,
                false,
                [" admin.orders.view ", AdminPermissions.Orders.View, AdminPermissions.Orders.Update]),
            CancellationToken.None);

        db.ChangeTracker.Clear();
        var normalizedUser = await db.AdminUsers
            .Include(entity => entity.Permissions)
            .SingleAsync(entity => entity.Id == normalizedId);
        Assert.Equal(
            [AdminPermissions.Orders.View, AdminPermissions.Orders.Update],
            normalizedUser.Permissions.Select(p => p.PermissionKey).ToList());
    }

    [Fact]
    public async Task UpdateAdminUser_EnforcesSuperAdminRoleAndSelfRules()
    {
        using var database = new AdminTestDatabase();
        await using var db = database.CreateContext();
        var targetSuperAdmin = AdminTestData.CreateUser(db, "root", isSuperAdmin: true);
        var targetUser = AdminTestData.CreateUser(db, "cashier", role: "Cashier");
        var assignedUser = AdminTestData.CreateUser(
            db,
            "assigned",
            role: "OldRole",
            permissions: [AdminPermissions.Orders.View]);
        AdminTestData.CreateRole(db, "Cashier", permissions: [AdminPermissions.Pos.View]);
        AdminTestData.CreateRole(db, "Expanded", permissions: [AdminPermissions.Orders.Update]);
        await db.SaveChangesAsync();

        var nonSuperAdmin = new FakeCurrentUserService
        {
            UserId = Guid.NewGuid().ToString(),
            Permissions = [AdminPermissions.Users.Update],
        };
        var handler = new UpdateAdminUserCommandHandler(db, nonSuperAdmin);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => handler.Handle(
            new UpdateAdminUserCommand(targetSuperAdmin.Id, "Root", "Cashier", true, false),
            CancellationToken.None));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => handler.Handle(
            new UpdateAdminUserCommand(assignedUser.Id, "Assigned", "OldRole", true, true),
            CancellationToken.None));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => handler.Handle(
            new UpdateAdminUserCommand(assignedUser.Id, "Assigned", "Expanded", true, false),
            CancellationToken.None));

        nonSuperAdmin.UserId = targetUser.Id.ToString();
        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.Handle(
            new UpdateAdminUserCommand(targetUser.Id, "Self", "Cashier", false, false),
            CancellationToken.None));

        nonSuperAdmin.UserId = Guid.NewGuid().ToString();
        nonSuperAdmin.Permissions =
        [
            AdminPermissions.Users.Update,
            AdminPermissions.Users.ManagePermissions,
            AdminPermissions.Pos.View,
        ];
        var updatedId = await handler.Handle(
            new UpdateAdminUserCommand(assignedUser.Id, "Updated Name", "Cashier", true, false),
            CancellationToken.None);
        Assert.Equal(assignedUser.Id, updatedId);

        db.ChangeTracker.Clear();
        var reloaded = await db.AdminUsers.SingleAsync(user => user.Id == assignedUser.Id);
        Assert.Equal("Updated Name", reloaded.DisplayName);
        Assert.Equal("Cashier", reloaded.Role);
        Assert.False(reloaded.IsSuperAdmin);
    }

    [Fact]
    public async Task UpdateAdminUser_SuperAdminPromotionClearsPersonalPermissions()
    {
        using var database = new AdminTestDatabase();
        await using var db = database.CreateContext();
        var user = AdminTestData.CreateUser(db, "ops", permissions: [AdminPermissions.Orders.View]);
        await db.SaveChangesAsync();

        var superAdmin = new FakeCurrentUserService
        {
            UserId = Guid.NewGuid().ToString(),
            IsSuperAdmin = true,
        };
        var handler = new UpdateAdminUserCommandHandler(db, superAdmin);
        await handler.Handle(
            new UpdateAdminUserCommand(user.Id, "Ops Root", "Admin", true, true),
            CancellationToken.None);

        db.ChangeTracker.Clear();
        var reloaded = await db.AdminUsers.Include(entity => entity.Permissions)
            .SingleAsync(entity => entity.Id == user.Id);
        Assert.True(reloaded.IsSuperAdmin);
        Assert.Empty(reloaded.Permissions);
        Assert.Equal("Admin", reloaded.Role);
    }

    [Fact]
    public async Task UpdateAdminUserPermissions_EnforcesGuardsAndReplacesPersistedRows()
    {
        using var database = new AdminTestDatabase();
        await using var db = database.CreateContext();
        var targetSuperAdmin = AdminTestData.CreateUser(db, "root", isSuperAdmin: true);
        var selfUser = AdminTestData.CreateUser(db, "self", permissions: [AdminPermissions.Orders.View]);
        var targetUser = AdminTestData.CreateUser(
            db,
            "target",
            permissions: [AdminPermissions.Orders.View, AdminPermissions.MenuItems.View]);
        await db.SaveChangesAsync();

        var currentUser = new FakeCurrentUserService
        {
            UserId = Guid.NewGuid().ToString(),
            Permissions = [AdminPermissions.Users.ManagePermissions, AdminPermissions.Orders.View],
        };
        var handler = new UpdateAdminUserPermissionsCommandHandler(db, currentUser);

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.Handle(
            new UpdateAdminUserPermissionsCommand(targetSuperAdmin.Id, [AdminPermissions.Orders.View]),
            CancellationToken.None));

        currentUser.UserId = selfUser.Id.ToString();
        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.Handle(
            new UpdateAdminUserPermissionsCommand(selfUser.Id, [AdminPermissions.Orders.View]),
            CancellationToken.None));

        currentUser.UserId = Guid.NewGuid().ToString();
        currentUser.Permissions = [AdminPermissions.Orders.View];
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => handler.Handle(
            new UpdateAdminUserPermissionsCommand(targetUser.Id, [AdminPermissions.Orders.View]),
            CancellationToken.None));

        currentUser.Permissions = [AdminPermissions.Users.ManagePermissions, AdminPermissions.Orders.View];
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => handler.Handle(
            new UpdateAdminUserPermissionsCommand(targetUser.Id, [AdminPermissions.Orders.Update]),
            CancellationToken.None));

        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(
            new UpdateAdminUserPermissionsCommand(targetUser.Id, [AdminPermissions.Orders.View, "admin.bad.key"]),
            CancellationToken.None));

        currentUser.Permissions =
        [
            AdminPermissions.Users.ManagePermissions,
            AdminPermissions.Orders.View,
            AdminPermissions.MenuItems.View,
        ];
        await handler.Handle(
            new UpdateAdminUserPermissionsCommand(
                targetUser.Id,
                [" admin.orders.view ", AdminPermissions.Orders.View, AdminPermissions.MenuItems.View]),
            CancellationToken.None);

        db.ChangeTracker.Clear();
        var persisted = await db.AdminUserPermissions
            .Where(permission => permission.AdminUserId == targetUser.Id)
            .Select(permission => permission.PermissionKey)
            .OrderBy(key => key)
            .ToListAsync();
        Assert.Equal(
            new[] { AdminPermissions.MenuItems.View, AdminPermissions.Orders.View }.OrderBy(k => k).ToList(),
            persisted);
    }

    [Fact]
    public async Task DeactivateAndResetPassword_EnforceSuperAdminAndSelfRules()
    {
        using var database = new AdminTestDatabase();
        await using var db = database.CreateContext();
        var targetSuperAdmin = AdminTestData.CreateUser(db, "root", isSuperAdmin: true);
        var selfUser = AdminTestData.CreateUser(db, "self");
        var targetUser = AdminTestData.CreateUser(db, "target");
        await db.SaveChangesAsync();

        var nonSuperAdmin = new FakeCurrentUserService
        {
            UserId = Guid.NewGuid().ToString(),
            Permissions = [AdminPermissions.Users.Delete, AdminPermissions.Users.Update],
        };

        var deactivateHandler = new DeactivateAdminUserCommandHandler(db, nonSuperAdmin);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            deactivateHandler.Handle(new DeactivateAdminUserCommand(targetSuperAdmin.Id), CancellationToken.None));

        nonSuperAdmin.UserId = selfUser.Id.ToString();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            deactivateHandler.Handle(new DeactivateAdminUserCommand(selfUser.Id), CancellationToken.None));

        nonSuperAdmin.UserId = targetSuperAdmin.Id.ToString();
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => deactivateHandler.Handle(
            new DeactivateAdminUserCommand(targetSuperAdmin.Id),
            CancellationToken.None));

        var passwordHandler = new ResetAdminUserPasswordCommandHandler(
            db,
            new FakeAdminPasswordService(),
            nonSuperAdmin);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => passwordHandler.Handle(
            new ResetAdminUserPasswordCommand(targetSuperAdmin.Id, "NewPassword123!"),
            CancellationToken.None));

        nonSuperAdmin.IsSuperAdmin = true;
        await deactivateHandler.Handle(new DeactivateAdminUserCommand(targetUser.Id), CancellationToken.None);
        await passwordHandler.Handle(
            new ResetAdminUserPasswordCommand(targetSuperAdmin.Id, "NewPassword123!"),
            CancellationToken.None);

        db.ChangeTracker.Clear();
        var deactivated = await db.AdminUsers.SingleAsync(user => user.Id == targetUser.Id);
        Assert.False(deactivated.IsActive);
        var reset = await db.AdminUsers.SingleAsync(user => user.Id == targetSuperAdmin.Id);
        Assert.Equal("hashed::NewPassword123!", reset.PasswordHash);
    }

    [Fact]
    public async Task CreateAdminRole_ValidatesAndEnforcesCallerScope()
    {
        using var database = new AdminTestDatabase();
        await using var db = database.CreateContext();
        AdminTestData.CreateRole(db, "Existing");
        await db.SaveChangesAsync();

        var currentUser = new FakeCurrentUserService
        {
            UserId = Guid.NewGuid().ToString(),
            Permissions = [AdminPermissions.Orders.View],
        };
        var handler = new CreateAdminRoleCommandHandler(db, currentUser);

        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(
            new CreateAdminRoleCommand("Existing", "Existing", []),
            CancellationToken.None));
        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(
            new CreateAdminRoleCommand("  ", "Bad", []),
            CancellationToken.None));

        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(
            new CreateAdminRoleCommand("BadKey", "Bad key", ["admin.invalid.key"]),
            CancellationToken.None));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => handler.Handle(
            new CreateAdminRoleCommand("Beyond", "Beyond", [AdminPermissions.Orders.View, AdminPermissions.Orders.Update]),
            CancellationToken.None));

        var dto = await handler.Handle(
            new CreateAdminRoleCommand(
                "Scoped",
                "نقش محدود",
                [" admin.orders.view ", AdminPermissions.Orders.View]),
            CancellationToken.None);

        Assert.Equal("Scoped", dto.Name);
        Assert.False(dto.IsSystem);
        Assert.Equal([AdminPermissions.Orders.View], dto.Permissions);

        db.ChangeTracker.Clear();
        var savedRole = await db.AdminRoles.Include(role => role.Permissions)
            .SingleAsync(role => role.Name == "Scoped");
        Assert.Equal([AdminPermissions.Orders.View], savedRole.Permissions.Select(p => p.PermissionKey).ToList());
    }

    [Fact]
    public async Task UpdateAdminRole_PreservesGuardsAndReplacesPersistedPermissions()
    {
        using var database = new AdminTestDatabase();
        await using var db = database.CreateContext();
        var roleToUpdate = AdminTestData.CreateRole(
            db,
            "Custom",
            permissions: [AdminPermissions.Orders.View]);
        AdminTestData.CreateRole(db, "Unrelated", permissions: [AdminPermissions.Pos.View]);
        AdminTestData.CreateUser(db, "member", role: "Custom");
        await db.SaveChangesAsync();

        var currentUser = new FakeCurrentUserService
        {
            UserId = Guid.NewGuid().ToString(),
            Permissions = [AdminPermissions.Orders.View, AdminPermissions.Orders.Update],
        };
        var handler = new UpdateAdminRoleCommandHandler(db, currentUser);

        await Assert.ThrowsAsync<KeyNotFoundException>(() => handler.Handle(
            new UpdateAdminRoleCommand(Guid.NewGuid(), "Missing", []),
            CancellationToken.None));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => handler.Handle(
            new UpdateAdminRoleCommand(roleToUpdate.Id, "Updated", [AdminPermissions.Pos.View]),
            CancellationToken.None));

        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(
            new UpdateAdminRoleCommand(roleToUpdate.Id, "Updated", ["admin.invalid.key"]),
            CancellationToken.None));

        var dto = await handler.Handle(
            new UpdateAdminRoleCommand(
                roleToUpdate.Id,
                "نقش ویرایش‌شده",
                [AdminPermissions.Orders.View, AdminPermissions.Orders.Update]),
            CancellationToken.None);

        Assert.Equal("نقش ویرایش‌شده", dto.DisplayName);
        Assert.Equal(1, dto.UserCount);
        Assert.Equal(
            [AdminPermissions.Orders.Update, AdminPermissions.Orders.View],
            dto.Permissions);

        db.ChangeTracker.Clear();
        var permissions = await db.AdminRolePermissions
            .Where(permission => permission.AdminRoleId == roleToUpdate.Id)
            .Select(permission => permission.PermissionKey)
            .OrderBy(key => key)
            .ToListAsync();
        Assert.Equal(
            new[] { AdminPermissions.Orders.View, AdminPermissions.Orders.Update }.OrderBy(k => k).ToList(),
            permissions);

        var savedRole = await db.AdminRoles.SingleAsync(role => role.Id == roleToUpdate.Id);
        Assert.Equal("نقش ویرایش‌شده", savedRole.DisplayName);
    }

    [Fact]
    public async Task UpdateAdminRole_SuperAdminCanAssignAnyValidPermissions()
    {
        using var database = new AdminTestDatabase();
        await using var db = database.CreateContext();
        var role = AdminTestData.CreateRole(db, "AdminEditable", permissions: [AdminPermissions.Orders.View]);
        await db.SaveChangesAsync();

        var superAdmin = new FakeCurrentUserService
        {
            UserId = Guid.NewGuid().ToString(),
            IsSuperAdmin = true,
        };
        var handler = new UpdateAdminRoleCommandHandler(db, superAdmin);
        var dto = await handler.Handle(
            new UpdateAdminRoleCommand(role.Id, "Full", [AdminPermissions.Users.ManagePermissions]),
            CancellationToken.None);

        Assert.Equal([AdminPermissions.Users.ManagePermissions], dto.Permissions);
    }

    [Fact]
    public async Task DeleteAdminRole_RespectsSystemAndAssignmentRulesAndDeletesPermissions()
    {
        using var database = new AdminTestDatabase();
        await using var db = database.CreateContext();
        var systemRole = AdminTestData.CreateRole(db, "Admin", isSystem: true);
        var assignedRole = AdminTestData.CreateRole(db, "Assigned", permissions: [AdminPermissions.Orders.View]);
        var deletableRole = AdminTestData.CreateRole(db, "Deletable", permissions: [AdminPermissions.Pos.View]);
        AdminTestData.CreateUser(db, "member", role: "Assigned");
        await db.SaveChangesAsync();

        var handler = new DeleteAdminRoleCommandHandler(db);

        await Assert.ThrowsAsync<KeyNotFoundException>(() => handler.Handle(
            new DeleteAdminRoleCommand(Guid.NewGuid()),
            CancellationToken.None));
        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(
            new DeleteAdminRoleCommand(systemRole.Id),
            CancellationToken.None));
        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(
            new DeleteAdminRoleCommand(assignedRole.Id),
            CancellationToken.None));

        await handler.Handle(new DeleteAdminRoleCommand(deletableRole.Id), CancellationToken.None);

        db.ChangeTracker.Clear();
        Assert.False(await db.AdminRoles.AnyAsync(role => role.Id == deletableRole.Id));
        Assert.False(await db.AdminRolePermissions.AnyAsync(p => p.AdminRoleId == deletableRole.Id));
        Assert.True(await db.AdminRoles.AnyAsync(role => role.Id == assignedRole.Id));
    }

    [Fact]
    public async Task GetAdminRoles_ReturnsSortedPermissionsAndAssignedUserCounts()
    {
        using var database = new AdminTestDatabase();
        await using var db = database.CreateContext();
        var role = AdminTestData.CreateRole(
            db,
            "Custom",
            permissions: [AdminPermissions.Orders.View, AdminPermissions.MenuItems.View]);
        AdminTestData.CreateUser(db, "one", role: "Custom");
        AdminTestData.CreateUser(db, "two", role: "Custom");
        await db.SaveChangesAsync();

        var handler = new GetAdminRolesQueryHandler(db);
        var roles = await handler.Handle(new GetAdminRolesQuery(), CancellationToken.None);

        var dto = Assert.Single(roles, item => item.Id == role.Id);
        Assert.Equal(2, dto.UserCount);
        Assert.Equal(
            [AdminPermissions.MenuItems.View, AdminPermissions.Orders.View],
            dto.Permissions);
    }
}
