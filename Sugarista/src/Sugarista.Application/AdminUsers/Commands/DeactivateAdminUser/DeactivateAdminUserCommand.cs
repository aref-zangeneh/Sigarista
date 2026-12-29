namespace Sugarista.Application.AdminUsers.Commands.DeactivateAdminUser;

public record DeactivateAdminUserCommand(Guid Id) : IRequest<Guid>;

public class DeactivateAdminUserCommandHandler : IRequestHandler<DeactivateAdminUserCommand, Guid>
{
    private readonly IApplicationDbContext _dbContext;
    private readonly ICurrentUserService _currentUserService;
    private readonly IAdminSessionValidationService? _sessionValidator;

    public DeactivateAdminUserCommandHandler(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUserService,
        IAdminSessionValidationService? sessionValidator = null)
    {
        _dbContext = dbContext;
        _currentUserService = currentUserService;
        _sessionValidator = sessionValidator;
    }

    public async Task<Guid> Handle(DeactivateAdminUserCommand request, CancellationToken cancellationToken)
    {
        var user = await _dbContext.AdminUsers
            .FirstOrDefaultAsync(adminUser => adminUser.Id == request.Id, cancellationToken)
            ?? throw new KeyNotFoundException("Admin user was not found.");

        if (user.IsSuperAdmin && !_currentUserService.IsSuperAdmin)
        {
            throw new UnauthorizedAccessException("Only super admins can deactivate super admin accounts.");
        }

        if (Guid.TryParse(_currentUserService.UserId, out var currentUserId) && currentUserId == user.Id)
        {
            throw new InvalidOperationException("You cannot deactivate your own account.");
        }

        user.UpdateProfile(user.Username, user.DisplayName, user.Role, isActive: false, user.IsSuperAdmin);
        await _dbContext.SaveChangesAsync(cancellationToken);
        _sessionValidator?.Invalidate(user.Id);
        return user.Id;
    }
}
