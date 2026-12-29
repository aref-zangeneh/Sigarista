using Sugarista.Domain.Common;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Domain.Entities;

public class AdminUser : BaseAuditableEntity
{
    public AdminUser()
    {
    }

    public AdminUser(string username, string displayName, string passwordHash, string role, bool isActive = true)
    {
        UpdateProfile(username, displayName, role, isActive);
        SetPasswordHash(passwordHash);
        TokenVersion = 1;
    }

    public string Username { get; private set; } = string.Empty;

    public string DisplayName { get; private set; } = string.Empty;

    public string PasswordHash { get; private set; } = string.Empty;

    public string Role { get; private set; } = RoleNames.Admin;

    public string? PhoneNumber { get; private set; }

    public bool IsActive { get; private set; } = true;

    public bool IsSuperAdmin { get; private set; }

    /// <summary>
    /// Monotonically incremented whenever the user's password, active status,
    /// role, or permissions change, or on explicit logout. Validated on JWT
    /// bearer requests so revoked/deactivated sessions stop working immediately.
    /// </summary>
    public int TokenVersion { get; private set; } = 1;

    /// <summary>Consecutive failed admin login attempts (reset on success).</summary>
    public int FailedLoginCount { get; private set; }

    /// <summary>UTC timestamp until which admin login is temporarily locked.</summary>
    public DateTimeOffset? LockoutUntilUtc { get; private set; }

    public ICollection<AdminUserPermission> Permissions { get; private set; } = [];

    public void IncrementTokenVersion()
    {
        TokenVersion = TokenVersion < 1 ? 2 : TokenVersion + 1;
    }

    public bool IsLockedOut(DateTimeOffset nowUtc) =>
        LockoutUntilUtc.HasValue && LockoutUntilUtc.Value > nowUtc;

    public void RecordFailedLogin(int maxFailedAttempts, TimeSpan lockoutDuration, DateTimeOffset nowUtc)
    {
        if (LockoutUntilUtc.HasValue && LockoutUntilUtc.Value <= nowUtc)
        {
            FailedLoginCount = 0;
            LockoutUntilUtc = null;
        }

        FailedLoginCount++;
        if (FailedLoginCount >= Math.Max(1, maxFailedAttempts))
        {
            LockoutUntilUtc = nowUtc.Add(lockoutDuration);
            FailedLoginCount = 0;
        }
    }

    public void ResetLoginFailures()
    {
        FailedLoginCount = 0;
        LockoutUntilUtc = null;
    }

    public void SetPhoneNumber(string? phoneNumber)
    {
        PhoneNumber = string.IsNullOrWhiteSpace(phoneNumber) ? null : phoneNumber.Trim();
    }

    public void UpdateProfile(string username, string displayName, string role, bool isActive, bool isSuperAdmin = false)
    {
        if (string.IsNullOrWhiteSpace(username))
        {
            throw new DomainException("Admin username is required.");
        }

        if (string.IsNullOrWhiteSpace(displayName))
        {
            throw new DomainException("Admin display name is required.");
        }

        var normalizedRole = string.IsNullOrWhiteSpace(role) ? RoleNames.Admin : role.Trim();
        var securityChanged = IsActive != isActive
            || IsSuperAdmin != isSuperAdmin
            || !string.Equals(Role, normalizedRole, StringComparison.Ordinal);

        Username = username.Trim().ToLowerInvariant();
        DisplayName = displayName.Trim();
        Role = normalizedRole;
        IsActive = isActive;
        IsSuperAdmin = isSuperAdmin;

        if (securityChanged)
        {
            IncrementTokenVersion();
        }
    }

    public void SetSuperAdmin(bool isSuperAdmin)
    {
        if (IsSuperAdmin != isSuperAdmin)
        {
            IsSuperAdmin = isSuperAdmin;
            IncrementTokenVersion();
        }
    }

    public void ReplacePermissions(IEnumerable<string> permissionKeys)
    {
        var normalizedKeys = AdminPermissions.NormalizePermissionKeys(permissionKeys);

        Permissions.Clear();

        foreach (var permissionKey in normalizedKeys)
        {
            Permissions.Add(new AdminUserPermission(Id, permissionKey));
        }

        IncrementTokenVersion();
    }

    public void SetPasswordHash(string passwordHash)
    {
        if (string.IsNullOrWhiteSpace(passwordHash))
        {
            throw new DomainException("Admin password hash is required.");
        }

        PasswordHash = passwordHash;
        ResetLoginFailures();
        IncrementTokenVersion();
    }
}
