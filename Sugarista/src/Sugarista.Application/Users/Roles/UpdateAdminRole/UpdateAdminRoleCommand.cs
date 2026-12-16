using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Users.Roles.GetAdminRoles;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Application.Users.Roles.UpdateAdminRole;

public record UpdateAdminRoleCommand(
    Guid Id,
    string DisplayName,
    IReadOnlyList<string> Permissions) : IRequest<AdminRoleDto>;

public class UpdateAdminRoleCommandHandler : IRequestHandler<UpdateAdminRoleCommand, AdminRoleDto>
{
    private readonly IApplicationDbContext _dbContext;
    private readonly ICurrentUserService _currentUserService;

    public UpdateAdminRoleCommandHandler(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUserService)
    {
        _dbContext = dbContext;
        _currentUserService = currentUserService;
    }

    public async Task<AdminRoleDto> Handle(
        UpdateAdminRoleCommand request,
        CancellationToken cancellationToken)
    {
        var role = await _dbContext.AdminRoles
            .Include(entity => entity.Permissions)
            .FirstOrDefaultAsync(entity => entity.Id == request.Id, cancellationToken)
            ?? throw new KeyNotFoundException("Role was not found.");

        var normalizedPermissions = AdminPermissions.NormalizePermissionKeys(request.Permissions);
        EnforcePermissionScope(normalizedPermissions);

        role.Update(request.DisplayName);

        if (role.Permissions.Count > 0)
        {
            _dbContext.AdminRolePermissions.RemoveRange(role.Permissions.ToList());
            role.Permissions.Clear();
        }

        foreach (var key in normalizedPermissions)
        {
            var permission = new AdminRolePermission(role.Id, key);
            role.Permissions.Add(permission);
            _dbContext.AdminRolePermissions.Add(permission);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        var userCount = await _dbContext.AdminUsers
            .AsNoTracking()
            .CountAsync(user => user.Role == role.Name, cancellationToken);

        return new AdminRoleDto(
            role.Id,
            role.Name,
            role.DisplayName,
            role.IsSystem,
            userCount,
            normalizedPermissions
                .OrderBy(key => key, StringComparer.Ordinal)
                .ToList());
    }

    private void EnforcePermissionScope(IReadOnlyCollection<string> permissionKeys)
    {
        if (_currentUserService.IsSuperAdmin)
        {
            return;
        }

        var callerPermissions = _currentUserService.Permissions.ToHashSet(StringComparer.Ordinal);
        var beyondCallerPermissions = permissionKeys
            .FirstOrDefault(permission => !callerPermissions.Contains(permission));
        if (beyondCallerPermissions is not null)
        {
            throw new UnauthorizedAccessException(
                $"You cannot grant permissions you do not have: {beyondCallerPermissions}");
        }
    }
}
