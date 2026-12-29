using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;

namespace Sugarista.Application.Exports.GetExportJobFile;

/// <summary>
/// Resolves the download info of a completed export job (file name + storage path).
/// The controller streams the file from storage — no buffering in memory.
/// </summary>
public record GetExportJobFileQuery(Guid JobId) : IRequest<ExportJobFileDto>;

public record ExportJobFileDto(string FileName, string StoragePath, string ContentType);

public class GetExportJobFileQueryHandler : IRequestHandler<GetExportJobFileQuery, ExportJobFileDto>
{
    private readonly IApplicationDbContext _dbContext;
    private readonly ICurrentUserService _currentUserService;

    public GetExportJobFileQueryHandler(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUserService)
    {
        _dbContext = dbContext;
        _currentUserService = currentUserService;
    }

    public async Task<ExportJobFileDto> Handle(
        GetExportJobFileQuery request,
        CancellationToken cancellationToken)
    {
        var job = await _dbContext.ExportJobs
            .AsNoTracking()
            .SingleOrDefaultAsync(job => job.Id == request.JobId, cancellationToken)
            ?? throw new KeyNotFoundException("Export job was not found.");

        if (!ExportSectionKinds.CanAccessKind(_currentUserService, job.Kind))
        {
            throw new UnauthorizedAccessException("شما مجوز دانلود این فایل خروجی را ندارید.");
        }

        if (!_currentUserService.IsSuperAdmin &&
            !_currentUserService.HasPermission(AdminPermissions.Exports.View) &&
            !string.Equals(job.RequestedBy, _currentUserService.UserId, StringComparison.Ordinal))
        {
            throw new UnauthorizedAccessException("فقط سازندهٔ خروجی یا مدیر مرکز خروجی‌ها می‌تواند این فایل را دانلود کند.");
        }

        if (job.Status != ExportJobStatus.Completed || string.IsNullOrEmpty(job.StoragePath))
        {
            throw new InvalidOperationException("Export job file is not ready.");
        }

        return new ExportJobFileDto(
            job.FileName ?? $"sugarista-{job.Kind}.xlsx",
            job.StoragePath,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
    }
}
