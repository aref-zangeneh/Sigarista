using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Common.Extensions;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Exports.CreateExportJob;
using Sugarista.Domain.Constants;

namespace Sugarista.Application.Exports.GetExportJobs;

public record GetExportJobsQuery(int Page = 1, int PageSize = 25)
    : IRequest<PaginatedList<ExportJobDto>>;

public class GetExportJobsQueryHandler
    : IRequestHandler<GetExportJobsQuery, PaginatedList<ExportJobDto>>
{
    private readonly IApplicationDbContext _dbContext;
    private readonly ICurrentUserService _currentUserService;

    public GetExportJobsQueryHandler(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUserService)
    {
        _dbContext = dbContext;
        _currentUserService = currentUserService;
    }

    public async Task<PaginatedList<ExportJobDto>> Handle(
        GetExportJobsQuery request,
        CancellationToken cancellationToken)
    {
        var query = _dbContext.ExportJobs.AsNoTracking();

        if (!_currentUserService.IsSuperAdmin)
        {
            var allowedKinds = ExportSectionKinds.AllowedKindsFor(_currentUserService);
            query = query.Where(job => allowedKinds.Contains(job.Kind));

            if (!_currentUserService.HasPermission(AdminPermissions.Exports.View))
            {
                var currentUserId = _currentUserService.UserId ?? string.Empty;
                query = query.Where(job => job.RequestedBy == currentUserId);
            }
        }

        return await query
            .OrderByDescending(job => job.CreatedAt)
            .Select(job => new ExportJobDto(
                job.Id,
                job.Kind,
                job.FromDate,
                job.ToDate,
                job.Status.ToString(),
                job.FileName ?? string.Empty,
                job.ErrorMessage,
                job.RowsCount,
                job.FileSizeBytes,
                job.RequestedBy,
                job.StartedAt,
                job.CompletedAt,
                job.CreatedAt))
            .ToPaginatedListAsync(new PaginationQuery(request.Page, request.PageSize), cancellationToken);
    }
}
