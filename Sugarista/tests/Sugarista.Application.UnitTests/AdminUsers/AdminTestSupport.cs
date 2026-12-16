using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Domain.Entities;
using Sugarista.Infrastructure.Data;

namespace Sugarista.Application.UnitTests.AdminUsers;

internal sealed class FakeCurrentUserService : ICurrentUserService
{
    public string? UserId { get; set; }

    public bool IsAuthenticated => true;

    public bool IsSuperAdmin { get; set; }

    public IReadOnlyCollection<string> Permissions { get; set; } = [];

    public bool HasPermission(string permission) =>
        IsSuperAdmin || Permissions.Contains(permission, StringComparer.Ordinal);
}

internal sealed class FakeAdminPasswordService : IAdminPasswordService
{
    public string HashPassword(AdminUser user, string password) => $"hashed::{password}";

    public bool VerifyPassword(AdminUser user, string password) =>
        user.PasswordHash == $"hashed::{password}";
}

internal sealed class AdminTestDatabase : IDisposable
{
    private readonly string _name = $"sugarista-admin-tests-{Guid.NewGuid():N}";
    private readonly InMemoryDatabaseRoot _root = new();

    public ApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(_name, _root)
            .Options;

        return new ApplicationDbContext(options);
    }

    public void Dispose()
    {
        using var context = CreateContext();
        context.Database.EnsureDeleted();
    }
}

internal static class AdminTestData
{
    public static readonly Guid CurrentUserId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    public static AdminUser CreateUser(
        ApplicationDbContext db,
        string username,
        string role = "Admin",
        bool isSuperAdmin = false,
        bool isActive = true,
        params string[] permissions)
    {
        var user = new AdminUser(username, username, "initial-hash", role, isActive);
        if (isSuperAdmin)
        {
            user.SetSuperAdmin(true);
        }
        else
        {
            user.ReplacePermissions(permissions);
        }

        db.AdminUsers.Add(user);
        return user;
    }

    public static AdminRole CreateRole(
        ApplicationDbContext db,
        string name,
        bool isSystem = false,
        params string[] permissions)
    {
        var role = new AdminRole(name, name, isSystem);
        role.ReplacePermissions(permissions);
        db.AdminRoles.Add(role);
        return role;
    }
}
