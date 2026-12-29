namespace Sugarista.Application.Common.Interfaces;

/// <summary>
/// Fast server-side validation for admin JWT sessions so deactivated accounts,
/// password resets, permission/role changes, and explicit logouts take effect immediately.
/// </summary>
public interface IAdminSessionValidationService
{
    Task<bool> IsSessionValidAsync(Guid userId, int? tokenVersion, CancellationToken cancellationToken = default);

    void Invalidate(Guid userId);
}
