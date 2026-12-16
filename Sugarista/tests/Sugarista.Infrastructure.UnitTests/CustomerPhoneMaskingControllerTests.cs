using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Sugarista.Api.Controllers;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Customers.Queries.GetAdminCustomerWallet;
using Sugarista.Domain.Constants;

namespace Sugarista.Infrastructure.UnitTests;

public class CustomerPhoneMaskingControllerTests
{
    private const string FullPhone = "09123456789";
    private const string MaskedPhone = "0912***6789";

    private sealed class FakeCurrentUserService : ICurrentUserService
    {
        public string? UserId => null;

        public bool IsAuthenticated => true;

        public bool IsSuperAdmin { get; init; }

        public IReadOnlyCollection<string> Permissions { get; init; } = [];

        public bool HasPermission(string permission) =>
            IsSuperAdmin || Permissions.Contains(permission, StringComparer.Ordinal);
    }

    private static AdminCustomersController CreateCustomersController(FakeCurrentUserService currentUser) =>
        new(dbContext: null!, currentUser, NullLogger<AdminCustomersController>.Instance);

    private static string InvokeCustomerMask(AdminCustomersController controller, string phone)
    {
        var method = typeof(AdminCustomersController).GetMethod(
            "MaskPhone",
            BindingFlags.Instance | BindingFlags.NonPublic,
            binder: null,
            types: [typeof(string)],
            modifiers: null)!;

        return (string)method.Invoke(controller, [phone])!;
    }

    private static ClaimsPrincipal Principal(params Claim[] claims) =>
        new(new ClaimsIdentity(claims, authenticationType: "TestAuth"));

    private static bool CanWalletViewPhone(ClaimsPrincipal user)
    {
        var controller = new AdminWalletsController
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = user },
            },
        };

        var method = typeof(AdminWalletsController).GetMethod(
            "CanViewCustomerPhone",
            BindingFlags.Instance | BindingFlags.NonPublic)!;

        return (bool)method.Invoke(controller, null)!;
    }

    [Fact]
    public void CustomersController_MasksPhoneWithoutViewPhonePermission()
    {
        Assert.Equal(
            MaskedPhone,
            InvokeCustomerMask(
                CreateCustomersController(new FakeCurrentUserService
                {
                    Permissions = [AdminPermissions.Customers.View],
                }),
                FullPhone));
    }

    [Fact]
    public void CustomersController_ShowsPhoneWithViewPhonePermissionOrSuperAdmin()
    {
        Assert.Equal(
            FullPhone,
            InvokeCustomerMask(
                CreateCustomersController(new FakeCurrentUserService
                {
                    Permissions = [AdminPermissions.Customers.ViewPhone],
                }),
                FullPhone));

        Assert.Equal(
            FullPhone,
            InvokeCustomerMask(
                CreateCustomersController(new FakeCurrentUserService { IsSuperAdmin = true }),
                FullPhone));
    }

    [Fact]
    public void WalletsController_MasksPhoneWithoutViewPhoneClaim()
    {
        var wallet = new AdminCustomerWalletDto(
            Guid.NewGuid(),
            "مشتری",
            FullPhone,
            100_000m,
            []);

        var controller = new AdminWalletsController
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = Principal(new Claim(AdminPermissions.ClaimType, AdminPermissions.Wallets.View)),
                },
            },
        };
        var method = typeof(AdminWalletsController).GetMethod(
            "ApplyPhoneMask",
            BindingFlags.Instance | BindingFlags.NonPublic)!;
        var masked = (AdminCustomerWalletDto)method.Invoke(controller, [wallet])!;

        Assert.Equal(MaskedPhone, masked.PhoneNumber);
    }

    [Theory]
    [InlineData("true")]
    [InlineData("TRUE")]
    public void WalletsController_SuperAdminClaimIsCaseInsensitive(string claimValue)
    {
        Assert.True(CanWalletViewPhone(Principal(new Claim(AdminPermissions.SuperAdminClaimType, claimValue))));
    }

    [Fact]
    public void WalletsController_AllowsExplicitViewPhoneClaim()
    {
        Assert.True(CanWalletViewPhone(Principal(
            new Claim(AdminPermissions.ClaimType, AdminPermissions.Customers.ViewPhone))));
        Assert.False(CanWalletViewPhone(Principal(
            new Claim(AdminPermissions.ClaimType, AdminPermissions.Wallets.View))));
    }
}
