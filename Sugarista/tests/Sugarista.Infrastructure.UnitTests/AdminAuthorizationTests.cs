using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Sugarista.Api.Authorization;
using Sugarista.Api.Controllers;
using Sugarista.Domain.Constants;
using Sugarista.Infrastructure.Services;

namespace Sugarista.Infrastructure.UnitTests;

public class AdminAuthorizationTests
{
    private static ClaimsPrincipal Principal(params Claim[] claims)
    {
        var identity = new ClaimsIdentity(claims, authenticationType: "TestAuth");
        return new ClaimsPrincipal(identity);
    }

    private static async Task<bool> HandleAsync(
        ClaimsPrincipal user,
        IReadOnlyCollection<string> permissions,
        bool requireAll)
    {
        var handler = new PermissionAuthorizationHandler();
        var requirement = new PermissionRequirement(permissions, requireAll);
        var context = new AuthorizationHandlerContext([requirement], user, resource: null);
        await handler.HandleAsync(context);
        return context.HasSucceeded;
    }

    [Fact]
    public async Task RequireAll_NeedsEveryPermission()
    {
        var user = Principal(
            new Claim(AdminPermissions.ClaimType, AdminPermissions.Orders.View),
            new Claim(AdminPermissions.ClaimType, AdminPermissions.Orders.Update));

        Assert.True(await HandleAsync(user, [AdminPermissions.Orders.View, AdminPermissions.Orders.Update], requireAll: true));
        Assert.False(await HandleAsync(user, [AdminPermissions.Orders.View, AdminPermissions.Orders.Delete], requireAll: true));
    }

    [Fact]
    public async Task RequireAny_NeedsSinglePermission()
    {
        var user = Principal(new Claim(AdminPermissions.ClaimType, AdminPermissions.Uploads.Create));

        Assert.True(await HandleAsync(
            user,
            [AdminPermissions.Uploads.Create, AdminPermissions.MenuItems.Update],
            requireAll: false));
        Assert.False(await HandleAsync(
            user,
            [AdminPermissions.Uploads.Create, AdminPermissions.MenuItems.Update],
            requireAll: true));
    }

    [Theory]
    [InlineData("true")]
    [InlineData("True")]
    [InlineData("TRUE")]
    public async Task SuperAdminClaim_IsCaseInsensitiveAndGrantsEverything(string claimValue)
    {
        var user = Principal(new Claim(AdminPermissions.SuperAdminClaimType, claimValue));

        Assert.True(await HandleAsync(user, [AdminPermissions.Users.ManagePermissions], requireAll: true));
    }

    [Fact]
    public async Task UnauthenticatedUser_IsNeverAuthorized()
    {
        var anonymous = new ClaimsPrincipal(new ClaimsIdentity());
        var superAdminLike = Principal(new Claim(AdminPermissions.SuperAdminClaimType, "true"));
        var superAdminLikeAnonymous = new ClaimsPrincipal(
            new ClaimsIdentity([new Claim(AdminPermissions.SuperAdminClaimType, "true")]));

        Assert.False(await HandleAsync(anonymous, [AdminPermissions.Orders.View], requireAll: true));
        Assert.False(await HandleAsync(superAdminLikeAnonymous, [AdminPermissions.Orders.View], requireAll: true));
        Assert.True(await HandleAsync(superAdminLike, [AdminPermissions.Orders.View], requireAll: true));
    }

    [Fact]
    public void CurrentUserService_ResolvesSuperAdminPermissionsAndClaims()
    {
        var accessor = new HttpContextAccessor();
        var service = new CurrentUserService(accessor);

        Assert.False(service.IsAuthenticated);
        Assert.False(service.HasPermission(AdminPermissions.Orders.View));

        accessor.HttpContext = new DefaultHttpContext
        {
            User = Principal(new Claim(AdminPermissions.SuperAdminClaimType, "TRUE")),
        };

        Assert.True(service.IsAuthenticated);
        Assert.True(service.IsSuperAdmin);
        Assert.True(service.HasPermission("admin.anything.not-required-to-exist"));

        accessor.HttpContext = new DefaultHttpContext
        {
            User = Principal(
                new Claim(AdminPermissions.ClaimType, AdminPermissions.Orders.View),
                new Claim(AdminPermissions.ClaimType, AdminPermissions.Orders.View)),
        };

        Assert.False(service.IsSuperAdmin);
        Assert.Equal([AdminPermissions.Orders.View], service.Permissions);
        Assert.True(service.HasPermission(AdminPermissions.Orders.View));
        Assert.False(service.HasPermission(AdminPermissions.Orders.Update));
    }

    private static MethodInfo GetAction(Type controllerType, string methodName) =>
        controllerType
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Single(method => method.Name == methodName);

    private static IReadOnlyList<PermissionRequirement> GetPermissionRequirements(
        Type controllerType,
        string methodName)
    {
        var method = GetAction(controllerType, methodName);
        return method
            .GetCustomAttributes(inherit: true)
            .OfType<IAuthorizationRequirementData>()
            .SelectMany(attribute => attribute.GetRequirements())
            .OfType<PermissionRequirement>()
            .ToList();
    }

    private static void AssertRequiresPermission(Type controllerType, string methodName, string expectedPermission)
    {
        var requirements = GetPermissionRequirements(controllerType, methodName);
        var requirement = Assert.Single(requirements);
        Assert.True(requirement.RequireAll);
        Assert.Equal(expectedPermission, Assert.Single(requirement.Permissions));
    }

    private static void AssertRequiresAnyPermission(
        Type controllerType,
        string methodName,
        params string[] expectedPermissions)
    {
        var requirements = GetPermissionRequirements(controllerType, methodName);
        var matching = Assert.Single(
            requirements,
            requirement => !requirement.RequireAll && expectedPermissions.All(requirement.Permissions.Contains));
        Assert.Equal(expectedPermissions.OrderBy(key => key).ToList(), matching.Permissions.OrderBy(key => key).ToList());
    }

    [Fact]
    public void StaffTaskCompletion_IsIntentionallyNotPermissionGated()
    {
        Assert.Empty(GetPermissionRequirements(typeof(AdminStaffTasksController), nameof(AdminStaffTasksController.GetMyDueTasks)));
        Assert.Empty(GetPermissionRequirements(typeof(AdminStaffTasksController), nameof(AdminStaffTasksController.Complete)));
        AssertRequiresPermission(
            typeof(AdminStaffTasksController),
            nameof(AdminStaffTasksController.GetBoard),
            AdminPermissions.StaffTasks.View);
        AssertRequiresPermission(
            typeof(AdminStaffTasksController),
            nameof(AdminStaffTasksController.Reopen),
            AdminPermissions.StaffTasks.Update);
    }

    [Fact]
    public void ReadOnlyAuthenticatedEndpoints_DoNotRequirePermissions()
    {
        Assert.Empty(GetPermissionRequirements(typeof(AdminTooltipsController), nameof(AdminTooltipsController.GetActive)));
        AssertRequiresPermission(
            typeof(AdminTooltipsController),
            nameof(AdminTooltipsController.Get),
            AdminPermissions.Tooltips.View);
        Assert.NotNull(GetAction(typeof(AdminTooltipsController), nameof(AdminTooltipsController.GetPublic))
            .GetCustomAttribute<AllowAnonymousAttribute>());
    }

    [Fact]
    public void GeminiGenerateDraft_UsesSectionPermissionCheckedInController()
    {
        Assert.Empty(GetPermissionRequirements(typeof(AdminAiContentController), nameof(AdminAiContentController.GenerateDraft)));
        AssertRequiresPermission(
            typeof(AdminAiContentController),
            nameof(AdminAiContentController.GetSettings),
            AdminPermissions.SiteSettings.View);
        AssertRequiresPermission(
            typeof(AdminAiContentController),
            nameof(AdminAiContentController.UpdateSettings),
            AdminPermissions.SiteSettings.Update);
        AssertRequiresPermission(
            typeof(AdminAiContentController),
            nameof(AdminAiContentController.TestConnection),
            AdminPermissions.SiteSettings.Update);

        var controller = new AdminAiContentController(null!)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };
        var hasSectionPermission = typeof(AdminAiContentController).GetMethod(
            "HasSectionPermission",
            BindingFlags.Instance | BindingFlags.NonPublic)!;
        bool Can(string section) => (bool)hasSectionPermission.Invoke(controller, [section])!;

        Assert.False(Can("blog"));
        Assert.False(Can("unknown-section"));

        controller.ControllerContext.HttpContext.User = Principal(
            new Claim(AdminPermissions.ClaimType, AdminPermissions.Blog.Update));
        Assert.True(Can("blog"));
        Assert.False(Can("menu-item"));

        controller.ControllerContext.HttpContext.User = Principal(
            new Claim(AdminPermissions.SuperAdminClaimType, "TRUE"));
        Assert.True(Can("blog"));
        Assert.True(Can("anything"));
    }

    [Fact]
    public void UploadEndpoints_AcceptUploadPermissionAndDomainSpecificContentPermissions()
    {
        AssertRequiresAnyPermission(
            typeof(AdminUploadsController),
            nameof(AdminUploadsController.UploadInventoryDocument),
            AdminPermissions.Uploads.Create,
            AdminPermissions.InventoryPurchases.Create);

        var imageRequirement = Assert.Single(GetPermissionRequirements(
            typeof(AdminUploadsController),
            nameof(AdminUploadsController.UploadImage)));
        Assert.False(imageRequirement.RequireAll);
        Assert.Contains(AdminPermissions.Uploads.Create, imageRequirement.Permissions);
        Assert.Contains(AdminPermissions.MenuItems.Update, imageRequirement.Permissions);
        Assert.Contains(AdminPermissions.Blog.Create, imageRequirement.Permissions);
        Assert.Contains(AdminPermissions.SiteSettings.Update, imageRequirement.Permissions);

        AssertRequiresAnyPermission(
            typeof(AdminBadgesController),
            nameof(AdminBadgesController.UploadImage),
            AdminPermissions.Uploads.Create,
            AdminPermissions.Customers.Create,
            AdminPermissions.Customers.Update);
    }

    [Fact]
    public void AdminUsersAndRoles_UseUsersPermissions()
    {
        AssertRequiresPermission(typeof(AdminRolesController), nameof(AdminRolesController.GetRoles), AdminPermissions.Users.View);
        AssertRequiresPermission(typeof(AdminRolesController), nameof(AdminRolesController.CreateRole), AdminPermissions.Users.ManagePermissions);
        AssertRequiresPermission(typeof(AdminRolesController), nameof(AdminRolesController.UpdateRole), AdminPermissions.Users.ManagePermissions);
        AssertRequiresPermission(typeof(AdminRolesController), nameof(AdminRolesController.DeleteRole), AdminPermissions.Users.ManagePermissions);

        AssertRequiresPermission(typeof(AdminUsersController), nameof(AdminUsersController.GetPermissionCatalog), AdminPermissions.Users.View);
        AssertRequiresPermission(typeof(AdminUsersController), nameof(AdminUsersController.Get), AdminPermissions.Users.View);
        AssertRequiresPermission(typeof(AdminUsersController), nameof(AdminUsersController.GetById), AdminPermissions.Users.View);
        AssertRequiresPermission(typeof(AdminUsersController), nameof(AdminUsersController.Create), AdminPermissions.Users.Create);
        AssertRequiresPermission(typeof(AdminUsersController), nameof(AdminUsersController.Update), AdminPermissions.Users.Update);
        AssertRequiresPermission(typeof(AdminUsersController), nameof(AdminUsersController.ResetPassword), AdminPermissions.Users.Update);
        AssertRequiresPermission(typeof(AdminUsersController), nameof(AdminUsersController.UpdatePermissions), AdminPermissions.Users.ManagePermissions);
        AssertRequiresPermission(typeof(AdminUsersController), nameof(AdminUsersController.Deactivate), AdminPermissions.Users.Delete);
    }

    [Fact]
    public void CustomerClubEndpoints_UseCustomersPermissions()
    {
        AssertRequiresPermission(typeof(AdminMembershipTiersController), nameof(AdminMembershipTiersController.Get), AdminPermissions.Customers.View);
        AssertRequiresPermission(typeof(AdminMembershipTiersController), nameof(AdminMembershipTiersController.Create), AdminPermissions.Customers.Create);
        AssertRequiresPermission(typeof(AdminMembershipTiersController), nameof(AdminMembershipTiersController.Update), AdminPermissions.Customers.Update);
        AssertRequiresPermission(typeof(AdminMembershipTiersController), nameof(AdminMembershipTiersController.Delete), AdminPermissions.Customers.Delete);

        AssertRequiresPermission(typeof(AdminCustomerGroupsController), nameof(AdminCustomerGroupsController.Get), AdminPermissions.Customers.View);
        AssertRequiresAnyPermission(
            typeof(AdminCustomerGroupsController),
            nameof(AdminCustomerGroupsController.Upsert),
            AdminPermissions.Customers.Create,
            AdminPermissions.Customers.Update);
        AssertRequiresPermission(typeof(AdminCustomerGroupsController), nameof(AdminCustomerGroupsController.Delete), AdminPermissions.Customers.Delete);

        AssertRequiresPermission(typeof(AdminSubscriptionPackagesController), nameof(AdminSubscriptionPackagesController.Get), AdminPermissions.Customers.View);
        AssertRequiresAnyPermission(
            typeof(AdminSubscriptionPackagesController),
            nameof(AdminSubscriptionPackagesController.Upsert),
            AdminPermissions.Customers.Create,
            AdminPermissions.Customers.Update);
        AssertRequiresPermission(typeof(AdminSubscriptionPackagesController), nameof(AdminSubscriptionPackagesController.Delete), AdminPermissions.Customers.Delete);

        AssertRequiresPermission(typeof(AdminCustomerBenefitsController), nameof(AdminCustomerBenefitsController.GetGroups), AdminPermissions.Customers.View);
        AssertRequiresPermission(typeof(AdminCustomerBenefitsController), nameof(AdminCustomerBenefitsController.AssignGroup), AdminPermissions.Customers.Update);
        AssertRequiresPermission(typeof(AdminCustomerBenefitsController), nameof(AdminCustomerBenefitsController.RemoveGroup), AdminPermissions.Customers.Update);
        AssertRequiresPermission(typeof(AdminCustomerBenefitsController), nameof(AdminCustomerBenefitsController.GetSubscriptions), AdminPermissions.Customers.View);
        AssertRequiresPermission(typeof(AdminCustomerBenefitsController), nameof(AdminCustomerBenefitsController.Activate), AdminPermissions.Customers.Update);
        AssertRequiresPermission(typeof(AdminCustomerBenefitsController), nameof(AdminCustomerBenefitsController.Cancel), AdminPermissions.Customers.Update);
    }

    [Fact]
    public void WalletPackages_UseSiteSettingsPermissions_AndBadgesUseCustomersPermissions()
    {
        AssertRequiresPermission(typeof(AdminWalletPackagesController), nameof(AdminWalletPackagesController.Get), AdminPermissions.SiteSettings.View);
        AssertRequiresPermission(typeof(AdminWalletPackagesController), nameof(AdminWalletPackagesController.Upsert), AdminPermissions.SiteSettings.Update);
        AssertRequiresPermission(typeof(AdminWalletPackagesController), nameof(AdminWalletPackagesController.Delete), AdminPermissions.SiteSettings.Update);

        AssertRequiresPermission(typeof(AdminBadgesController), nameof(AdminBadgesController.Get), AdminPermissions.Customers.View);
        AssertRequiresPermission(typeof(AdminBadgesController), nameof(AdminBadgesController.Create), AdminPermissions.Customers.Create);
        AssertRequiresPermission(typeof(AdminBadgesController), nameof(AdminBadgesController.Update), AdminPermissions.Customers.Update);
        AssertRequiresPermission(typeof(AdminBadgesController), nameof(AdminBadgesController.Delete), AdminPermissions.Customers.Delete);
    }

    [Fact]
    public void CustomerEndpoints_RequireCustomersPermissions()
    {
        AssertRequiresPermission(typeof(AdminCustomersController), nameof(AdminCustomersController.Get), AdminPermissions.Customers.View);
        AssertRequiresPermission(typeof(AdminCustomersController), nameof(AdminCustomersController.GetById), AdminPermissions.Customers.View);
        AssertRequiresPermission(typeof(AdminCustomersController), nameof(AdminCustomersController.GetWallet), AdminPermissions.Customers.View);
        AssertRequiresPermission(typeof(AdminCustomersController), nameof(AdminCustomersController.Update), AdminPermissions.Customers.Update);
        AssertRequiresPermission(typeof(AdminCustomersController), nameof(AdminCustomersController.AdjustWallet), AdminPermissions.Customers.Update);
        AssertRequiresPermission(typeof(AdminCustomersController), nameof(AdminCustomersController.ImpersonateById), AdminPermissions.Customers.Update);
        AssertRequiresPermission(typeof(AdminCustomersController), nameof(AdminCustomersController.ImpersonateByPhone), AdminPermissions.Customers.Update);
    }

    [Fact]
    public void EveryAdminEndpoint_RequiresPermissionUnlessExplicitlyAllowListed()
    {
        var intentionallyFreeEndpoints = new HashSet<string>(StringComparer.Ordinal)
        {
            $"{nameof(AdminAiContentController)}.{nameof(AdminAiContentController.GenerateDraft)}",
            $"{nameof(AdminStaffTasksController)}.{nameof(AdminStaffTasksController.GetMyDueTasks)}",
            $"{nameof(AdminStaffTasksController)}.{nameof(AdminStaffTasksController.Complete)}",
            $"{nameof(AdminTooltipsController)}.{nameof(AdminTooltipsController.GetActive)}",
        };

        var adminControllers = typeof(ApiControllerBase).Assembly
            .GetTypes()
            .Where(type => !type.IsAbstract && typeof(ControllerBase).IsAssignableFrom(type))
            .Where(type => type.GetCustomAttributes<RouteAttribute>(inherit: true)
                .Any(route => route.Template
                    .TrimStart('/')
                    .StartsWith("api/admin", StringComparison.OrdinalIgnoreCase)))
            .ToList();

        Assert.NotEmpty(adminControllers);

        var offenders = new List<string>();
        foreach (var controller in adminControllers)
        {
            var controllerAllowAnonymous = controller.IsDefined(typeof(AllowAnonymousAttribute), inherit: true);
            var controllerRequirements = controller
                .GetCustomAttributes(inherit: true)
                .OfType<IAuthorizationRequirementData>()
                .SelectMany(attribute => attribute.GetRequirements())
                .OfType<PermissionRequirement>()
                .Any();

            var actions = controller
                .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(method => method.IsDefined(typeof(HttpMethodAttribute), inherit: true));

            foreach (var action in actions)
            {
                if (controllerAllowAnonymous
                    || action.IsDefined(typeof(AllowAnonymousAttribute), inherit: true))
                {
                    continue;
                }

                var hasRequirement = controllerRequirements || action
                    .GetCustomAttributes(inherit: true)
                    .OfType<IAuthorizationRequirementData>()
                    .SelectMany(attribute => attribute.GetRequirements())
                    .OfType<PermissionRequirement>()
                    .Any();

                var key = $"{controller.Name}.{action.Name}";
                if (!hasRequirement && !intentionallyFreeEndpoints.Contains(key))
                {
                    offenders.Add(key);
                }
            }
        }

        Assert.True(
            offenders.Count == 0,
            $"Admin endpoints without permission attributes: {string.Join(", ", offenders)}");
    }
}
