using Sugarista.Application.Common.Interfaces;
using Sugarista.Domain.Constants;

namespace Sugarista.Application.Exports;

/// <summary>Sections available in the export center and their required RBAC permissions.</summary>
public static class ExportSectionKinds
{
    public static readonly IReadOnlyDictionary<string, string> PermissionByKind =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["orders"] = AdminPermissions.Orders.View,
            ["customers"] = AdminPermissions.Customers.View,
            ["menu-items"] = AdminPermissions.MenuItems.View,
            ["recipes"] = AdminPermissions.Recipes.View,
            ["inventory"] = AdminPermissions.Inventory.View,
            ["movements"] = AdminPermissions.Inventory.View,
            ["purchases"] = AdminPermissions.InventoryPurchases.View,
            ["suppliers"] = AdminPermissions.Suppliers.View,
            ["delivery-methods"] = AdminPermissions.DeliveryMethods.View,
            ["accounting"] = AdminPermissions.Accounting.View,
        };

    public static readonly IReadOnlySet<string> KnownKinds =
        PermissionByKind.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);

    public static bool CanAccessKind(ICurrentUserService user, string kind)
    {
        if (user.IsSuperAdmin)
        {
            return true;
        }

        return PermissionByKind.TryGetValue(kind.Trim(), out var requiredPermission) &&
               user.HasPermission(requiredPermission);
    }

    public static IReadOnlyCollection<string> AllowedKindsFor(ICurrentUserService user)
    {
        if (user.IsSuperAdmin)
        {
            return KnownKinds.ToList();
        }

        return PermissionByKind
            .Where(kv => user.HasPermission(kv.Value))
            .Select(kv => kv.Key)
            .ToList();
    }
}
