using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Users.Roles.GetAdminRoles;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Application.Users.Roles.CreateAdminRole;

public record CreateAdminRoleCommand(
    string Name,
    string DisplayName,
    IReadOnlyList<string> Permissions) : IRequest<AdminRoleDto>;

public class CreateAdminRoleCommandHandler : IRequestHandler<CreateAdminRoleCommand, AdminRoleDto>
{
    private readonly IApplicationDbContext _dbContext;
    private readonly ICurrentUserService _currentUserService;

    public CreateAdminRoleCommandHandler(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUserService)
    {
        _dbContext = dbContext;
        _currentUserService = currentUserService;
    }

    public async Task<AdminRoleDto> Handle(
        CreateAdminRoleCommand request,
        CancellationToken cancellationToken)
    {
        var name = request.Name.Trim();
        if (name.Length is 0 or > 60)
        {
            throw new DomainException("نام نقش باید بین ۱ تا ۶۰ کاراکتر باشد.");
        }

        var duplicated = await _dbContext.AdminRoles
            .AnyAsync(entity => entity.Name == name, cancellationToken);
        if (duplicated)
        {
            throw new DomainException("نقشی با این نام وجود دارد.");
        }

        var normalizedPermissions = AdminPermissions.NormalizePermissionKeys(request.Permissions);
        EnforcePermissionScope(normalizedPermissions);

        var role = new AdminRole(name, request.DisplayName, isSystem: false);
        role.ReplacePermissions(normalizedPermissions);

        _dbContext.AdminRoles.Add(role);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return new AdminRoleDto(
            role.Id,
            role.Name,
            role.DisplayName,
            role.IsSystem,
            0,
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
