using Microsoft.EntityFrameworkCore;
using Sugarista.Domain.Constants;

namespace Sugarista.Application.AdminUsers.Commands.UpdateAdminUser;

public record UpdateAdminUserCommand(
    Guid Id,
    string DisplayName,
    string Role,
    bool IsActive,
    bool IsSuperAdmin) : IRequest<Guid>;

public class UpdateAdminUserCommandValidator : AbstractValidator<UpdateAdminUserCommand>
{
    public UpdateAdminUserCommandValidator()
    {
        RuleFor(command => command.DisplayName).NotEmpty().MaximumLength(150);
        RuleFor(command => command.Role).NotEmpty().MaximumLength(50);
    }
}

public class UpdateAdminUserCommandHandler : IRequestHandler<UpdateAdminUserCommand, Guid>
{
    private readonly IApplicationDbContext _dbContext;
    private readonly ICurrentUserService _currentUserService;
    private readonly IAdminSessionValidationService? _sessionValidator;

    public UpdateAdminUserCommandHandler(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUserService,
        IAdminSessionValidationService? sessionValidator = null)
    {
        _dbContext = dbContext;
        _currentUserService = currentUserService;
        _sessionValidator = sessionValidator;
    }

    public async Task<Guid> Handle(UpdateAdminUserCommand request, CancellationToken cancellationToken)
    {
        var user = await _dbContext.AdminUsers
            .Include(adminUser => adminUser.Permissions)
            .FirstOrDefaultAsync(adminUser => adminUser.Id == request.Id, cancellationToken)
            ?? throw new KeyNotFoundException("Admin user was not found.");

        var isSuperAdmin = _currentUserService.IsSuperAdmin;
        if (!isSuperAdmin && user.IsSuperAdmin)
        {
            throw new UnauthorizedAccessException("Only super admins can modify super admin accounts.");
        }

        if (Guid.TryParse(_currentUserService.UserId, out var currentUserId)
            && currentUserId == user.Id
            && !request.IsActive)
        {
            throw new InvalidOperationException("You cannot deactivate your own account.");
        }

        if (request.IsSuperAdmin && !isSuperAdmin)
        {
            throw new UnauthorizedAccessException("Only super admins can grant super admin access.");
        }

        if (user.IsSuperAdmin && !request.IsSuperAdmin && !isSuperAdmin)
        {
            throw new UnauthorizedAccessException("Only super admins can remove super admin access.");
        }

        var requestedRole = request.Role.Trim();
        if (!isSuperAdmin && !string.Equals(requestedRole, user.Role, StringComparison.Ordinal))
        {
            if (!_currentUserService.HasPermission(AdminPermissions.Users.ManagePermissions))
            {
                throw new UnauthorizedAccessException(
                    "Changing a user's role requires the manage-permissions permission.");
            }

            var rolePermissions = await _dbContext.AdminRoles
                .AsNoTracking()
                .Where(role => role.Name == requestedRole)
                .SelectMany(role => role.Permissions)
                .Select(permission => permission.PermissionKey)
                .ToListAsync(cancellationToken);

            var callerPermissions = _currentUserService.Permissions.ToHashSet(StringComparer.Ordinal);
            var beyondCallerPermissions = rolePermissions
                .FirstOrDefault(permission => !callerPermissions.Contains(permission));
            if (beyondCallerPermissions is not null)
            {
                throw new UnauthorizedAccessException(
                    $"You cannot assign a role that grants permissions you do not have: {beyondCallerPermissions}");
            }
        }

        user.UpdateProfile(user.Username, request.DisplayName, requestedRole, request.IsActive, request.IsSuperAdmin);

        if (request.IsSuperAdmin)
        {
            user.ReplacePermissions([]);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        _sessionValidator?.Invalidate(user.Id);
        return user.Id;
    }
}
