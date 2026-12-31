namespace Sugarista.Application.Common.Interfaces;

public sealed record AdminSessionValidationResult(
    bool IsValid,
    bool IsSuperAdmin,
    IReadOnlyList<string> Permissions)
{
    public static AdminSessionValidationResult Invalid { get; } = new(false, false, []);
}

/// <summary>
/// Fast server-side validation and permission hydration for admin JWT sessions so
/// deactivated accounts, password resets, permission/role changes, and explicit
/// logouts take effect immediately while keeping JWT cookies compact (&lt; 500 bytes).
/// </summary>
public interface IAdminSessionValidationService
{
    Task<bool> IsSessionValidAsync(Guid userId, int? tokenVersion, CancellationToken cancellationToken = default);

    Task<AdminSessionValidationResult> ValidateSessionAsync(
        Guid userId,
        int? tokenVersion,
        CancellationToken cancellationToken = default);

    void Invalidate(Guid userId);
}
