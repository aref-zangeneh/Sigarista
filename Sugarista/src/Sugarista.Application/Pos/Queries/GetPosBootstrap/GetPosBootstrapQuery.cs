using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Menu.Queries.GetPublicMenu;
using Sugarista.Application.Salon.Queries.GetSalonStatus;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;

namespace Sugarista.Application.Pos.Queries.GetPosBootstrap;

public record GetPosBootstrapQuery : IRequest<PosBootstrapDto>;

public class GetPosBootstrapQueryHandler : IRequestHandler<GetPosBootstrapQuery, PosBootstrapDto>
{
    private readonly IApplicationDbContext _dbContext;
    private readonly ISender _sender;
    private readonly IDateTime _dateTime;
    private readonly ICurrentUserService _currentUserService;

    public GetPosBootstrapQueryHandler(
        IApplicationDbContext dbContext,
        ISender sender,
        IDateTime dateTime,
        ICurrentUserService currentUserService)
    {
        _dbContext = dbContext;
        _sender = sender;
        _dateTime = dateTime;
        _currentUserService = currentUserService;
    }

    public async Task<PosBootstrapDto> Handle(GetPosBootstrapQuery request, CancellationToken cancellationToken)
    {
        // POS must keep selling items that were only hidden from the customer-facing
        // digital menu (ShowInPublicMenu = false). Only IsActive removes an item
        // from POS, matching the semantics of the two admin toggles.
        var menu = await _sender.Send(new GetPublicMenuQuery(IncludeHiddenFromPublicMenu: true), cancellationToken);
        var salon = await _sender.Send(new GetSalonStatusQuery(), cancellationToken);
        var now = _dateTime.UtcNow;
        var includeManagerNote = _currentUserService.HasPermission(AdminPermissions.Pos.ManagerNote);

        var openBalances = await _dbContext.Orders
            .AsNoTracking()
            .Where(order =>
                order.Channel == OrderChannel.Pos &&
                order.TableSessionId != null &&
                order.Status != OrderStatus.Cancelled &&
                order.Status != OrderStatus.Failed &&
                order.Status != OrderStatus.Paid)
            .GroupBy(order => order.TableSessionId!.Value)
            .Select(group => new
            {
                SessionId = group.Key,
                Balance = group.Sum(order => order.TotalAmount - order.AmountPaid)
            })
            .ToDictionaryAsync(entry => entry.SessionId, entry => entry.Balance, cancellationToken);

        var tables = salon.Tables
            .Select(table => new PosTableDto(
                table.Id,
                table.Name,
                table.Capacity,
                table.DisplayOrder,
                table.IsActive,
                table.IsOccupied,
                table.ActiveSessionId,
                table.PeopleCount,
                table.StartedAt,
                table.DurationMinutes,
                table.Note,
                table.ActiveSessionId.HasValue && openBalances.TryGetValue(table.ActiveSessionId.Value, out var balance)
                    ? balance
                    : 0m))
            .ToArray();

        var tableNames = salon.Tables.ToDictionary(table => table.Id, table => table.Name);

        var heldOrders = await LoadOrderSummariesAsync(
            _dbContext.Orders
                .AsNoTracking()
                .Where(order =>
                    order.Channel == OrderChannel.Pos &&
                    order.Status == OrderStatus.Held),
            tableNames,
            includeManagerNote,
            cancellationToken);

        var recentOrders = await LoadOrderSummariesAsync(
            _dbContext.Orders
                .AsNoTracking()
                .Where(order =>
                    order.Channel == OrderChannel.Pos &&
                    order.Status != OrderStatus.Held &&
                    order.CreatedAt >= now.AddDays(-2)),
            tableNames,
            includeManagerNote,
            cancellationToken,
            limit: 30);

        var packagingOptions = await _dbContext.Ingredients
            .AsNoTracking()
            .Where(i => i.IsActive && i.Kind == "packaging")
            .OrderBy(i => i.DisplayOrder)
            .ThenBy(i => i.PersianName)
            .Select(i => new PosPackagingOptionDto(
                i.Id,
                i.PersianName,
                i.EnglishName,
                i.Unit,
                i.UnitCost,
                i.Stock != null ? i.Stock.CurrentQuantity : 0m))
            .ToArrayAsync(cancellationToken);

        return new PosBootstrapDto(menu, tables, heldOrders, recentOrders, packagingOptions);
    }

    private static async Task<IReadOnlyCollection<PosOrderSummaryDto>> LoadOrderSummariesAsync(
        IQueryable<Order> query,
        IReadOnlyDictionary<Guid, string> tableNames,
        bool includeManagerNote,
        CancellationToken cancellationToken,
        int limit = 50)
    {
        var orders = await query
            .Include(order => order.Lines)
            .Include(order => order.Payments)
            .OrderByDescending(order => order.HeldAt ?? order.CreatedAt)
            .Take(limit)
            .ToListAsync(cancellationToken);

        return orders
            .Select(order => PosOrderMapper.ToSummary(order, tableNames, includeManagerNote))
            .ToArray();
    }
}
