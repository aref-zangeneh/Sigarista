using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Domain.Constants;

namespace Sugarista.Application.Exports.DeleteExportJob;

public record DeleteExportJobCommand(Guid JobId) : IRequest;

public class DeleteExportJobCommandHandler : IRequestHandler<DeleteExportJobCommand>
{
    private readonly IApplicationDbContext _dbContext;
    private readonly IExportFileStore _fileStore;
    private readonly ICurrentUserService _currentUserService;

    public DeleteExportJobCommandHandler(
        IApplicationDbContext dbContext,
        IExportFileStore fileStore,
        ICurrentUserService currentUserService)
    {
        _dbContext = dbContext;
        _fileStore = fileStore;
        _currentUserService = currentUserService;
    }

    public async Task Handle(
        DeleteExportJobCommand request,
        CancellationToken cancellationToken)
    {
        var job = await _dbContext.ExportJobs
            .FirstOrDefaultAsync(job => job.Id == request.JobId, cancellationToken)
            ?? throw new KeyNotFoundException("Export job was not found.");

        if (!ExportSectionKinds.CanAccessKind(_currentUserService, job.Kind))
        {
            throw new UnauthorizedAccessException("شما مجوز حذف این فایل خروجی را ندارید.");
        }

        if (!_currentUserService.IsSuperAdmin &&
            !_currentUserService.HasPermission(AdminPermissions.Exports.View) &&
            !string.Equals(job.RequestedBy, _currentUserService.UserId, StringComparison.Ordinal))
        {
            throw new UnauthorizedAccessException("فقط سازندهٔ خروجی یا مدیر مرکز خروجی‌ها می‌تواند این فایل را حذف کند.");
        }

        if (!string.IsNullOrEmpty(job.StoragePath))
        {
            _fileStore.Delete(job.StoragePath);
        }

        _dbContext.ExportJobs.Remove(job);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }
}
