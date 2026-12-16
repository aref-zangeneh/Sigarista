using Microsoft.EntityFrameworkCore;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Application.AdminUsers.Commands.CreateAdminUser;

public record CreateAdminUserCommand(
    string Username,
    string DisplayName,
    string Password,
    string Role,
    bool IsActive,
    bool IsSuperAdmin,
    IReadOnlyCollection<string> Permissions) : IRequest<Guid>;

public class CreateAdminUserCommandValidator : AbstractValidator<CreateAdminUserCommand>
{
    public CreateAdminUserCommandValidator()
    {
        RuleFor(command => command.Username).NotEmpty().MaximumLength(100);
        RuleFor(command => command.DisplayName).NotEmpty().MaximumLength(150);
        RuleFor(command => command.Password).NotEmpty().MinimumLength(8);
        RuleFor(command => command.Role).NotEmpty().MaximumLength(50);
    }
}

public class CreateAdminUserCommandHandler : IRequestHandler<CreateAdminUserCommand, Guid>
{
    private readonly IApplicationDbContext _dbContext;
    private readonly IAdminPasswordService _adminPasswordService;
    private readonly ICurrentUserService _currentUserService;

    public CreateAdminUserCommandHandler(
        IApplicationDbContext dbContext,
        IAdminPasswordService adminPasswordService,
        ICurrentUserService currentUserService)
    {
        _dbContext = dbContext;
        _adminPasswordService = adminPasswordService;
        _currentUserService = currentUserService;
    }

    public async Task<Guid> Handle(CreateAdminUserCommand request, CancellationToken cancellationToken)
    {
        var isSuperAdmin = _currentUserService.IsSuperAdmin;
        if (request.IsSuperAdmin && !isSuperAdmin)
        {
            throw new UnauthorizedAccessException("Only super admins can create other super admins.");
        }

        var requestedRole = request.Role.Trim();
        var requestedPermissions = AdminPermissions.NormalizePermissionKeys(request.Permissions);

        if (!isSuperAdmin)
        {
            var callerPermissions = _currentUserService.Permissions.ToHashSet(StringComparer.Ordinal);
            var rolePermissions = await _dbContext.AdminRoles
                .AsNoTracking()
                .Where(role => role.Name == requestedRole)
                .SelectMany(role => role.Permissions)
                .Select(permission => permission.PermissionKey)
                .ToListAsync(cancellationToken);

            var canManagePermissions = _currentUserService.HasPermission(AdminPermissions.Users.ManagePermissions);
            if (!canManagePermissions && (requestedPermissions.Count > 0 || rolePermissions.Count > 0))
            {
                throw new UnauthorizedAccessException(
                    "Assigning permissions or a permission-bearing role requires the manage-permissions permission.");
            }

            var beyondCallerPermissions = requestedPermissions
                .Concat(rolePermissions)
                .FirstOrDefault(permission => !callerPermissions.Contains(permission));
            if (beyondCallerPermissions is not null)
            {
                throw new UnauthorizedAccessException(
                    $"You cannot grant permissions you do not have: {beyondCallerPermissions}");
            }
        }

        var normalizedUsername = request.Username.Trim().ToLowerInvariant();
        var usernameExists = await _dbContext.AdminUsers
            .AnyAsync(user => user.Username == normalizedUsername, cancellationToken);

        if (usernameExists)
        {
            throw new InvalidOperationException("An admin user with this username already exists.");
        }

        var user = new AdminUser(
            normalizedUsername,
            request.DisplayName,
            passwordHash: "placeholder",
            requestedRole,
            request.IsActive);

        if (request.IsSuperAdmin)
        {
            user.SetSuperAdmin(true);
        }
        else
        {
            user.ReplacePermissions(requestedPermissions);
        }

        user.SetPasswordHash(_adminPasswordService.HashPassword(user, request.Password));

        _dbContext.AdminUsers.Add(user);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return user.Id;
    }
}
