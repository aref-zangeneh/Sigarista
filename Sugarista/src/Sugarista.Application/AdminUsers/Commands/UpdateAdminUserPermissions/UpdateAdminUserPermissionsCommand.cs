using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Application.AdminUsers.Commands.UpdateAdminUserPermissions;

public record UpdateAdminUserPermissionsCommand(Guid Id, IReadOnlyCollection<string> Permissions) : IRequest<Guid>;

public class UpdateAdminUserPermissionsCommandHandler : IRequestHandler<UpdateAdminUserPermissionsCommand, Guid>
{
    private readonly IApplicationDbContext _dbContext;
    private readonly ICurrentUserService _currentUserService;
    private readonly IAdminSessionValidationService? _sessionValidator;

    public UpdateAdminUserPermissionsCommandHandler(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUserService,
        IAdminSessionValidationService? sessionValidator = null)
    {
        _dbContext = dbContext;
        _currentUserService = currentUserService;
        _sessionValidator = sessionValidator;
    }

    public async Task<Guid> Handle(UpdateAdminUserPermissionsCommand request, CancellationToken cancellationToken)
    {
        var user = await _dbContext.AdminUsers
            .Include(adminUser => adminUser.Permissions)
            .FirstOrDefaultAsync(adminUser => adminUser.Id == request.Id, cancellationToken)
            ?? throw new KeyNotFoundException("Admin user was not found.");

        if (user.IsSuperAdmin)
        {
            throw new InvalidOperationException("Super admins always have full access and cannot be restricted.");
        }

        if (!_currentUserService.IsSuperAdmin
            && Guid.TryParse(_currentUserService.UserId, out var currentUserId)
            && currentUserId == user.Id)
        {
            throw new InvalidOperationException("You cannot change your own permissions.");
        }

        var normalizedKeys = AdminPermissions.NormalizePermissionKeys(request.Permissions);

        if (!_currentUserService.IsSuperAdmin)
        {
            if (!_currentUserService.HasPermission(AdminPermissions.Users.ManagePermissions))
            {
                throw new UnauthorizedAccessException(
                    "You need the manage-permissions permission to change user permissions.");
            }

            var callerPermissions = _currentUserService.Permissions.ToHashSet(StringComparer.Ordinal);
            var beyondCallerPermissions = normalizedKeys
                .FirstOrDefault(permission => !callerPermissions.Contains(permission));
            if (beyondCallerPermissions is not null)
            {
                throw new UnauthorizedAccessException(
                    $"You cannot grant permissions you do not have: {beyondCallerPermissions}");
            }
        }

        if (user.Permissions.Count > 0)
        {
            _dbContext.AdminUserPermissions.RemoveRange(user.Permissions.ToList());
            user.Permissions.Clear();
        }

        foreach (var permissionKey in normalizedKeys)
        {
            var entry = new AdminUserPermission(user.Id, permissionKey);
            user.Permissions.Add(entry);
            _dbContext.AdminUserPermissions.Add(entry);
        }

        user.IncrementTokenVersion();
        await _dbContext.SaveChangesAsync(cancellationToken);
        _sessionValidator?.Invalidate(user.Id);
        return user.Id;
    }
}
