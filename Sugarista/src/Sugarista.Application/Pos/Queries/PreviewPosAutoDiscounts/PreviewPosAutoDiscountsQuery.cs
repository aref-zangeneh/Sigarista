using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Discounts.Engine;
using Sugarista.Application.Pos.Commands.UpsertPosOrder;
using Sugarista.Domain.Entities;

namespace Sugarista.Application.Pos.Queries.PreviewPosAutoDiscounts;

public sealed record PosAutoDiscountLineInput(
    Guid MenuItemId,
    string? SizeKey,
    int Quantity,
    decimal UnitPrice);

public sealed record PreviewPosAutoDiscountsQuery(
    IReadOnlyCollection<PosAutoDiscountLineInput> Items,
    decimal DeliveryFee = 0m,
    Guid? CustomerId = null) : IRequest<IReadOnlyList<PosAutoDiscountPreviewDto>>;

public sealed record PosAutoDiscountPreviewDto(
    string Key,
    Guid DiscountId,
    string Name,
    decimal Amount);

public sealed class PreviewPosAutoDiscountsQueryHandler
    : IRequestHandler<PreviewPosAutoDiscountsQuery, IReadOnlyList<PosAutoDiscountPreviewDto>>
{
    private readonly IApplicationDbContext _dbContext;
    private readonly IDiscountEngine _discountEngine;

    public PreviewPosAutoDiscountsQueryHandler(
        IApplicationDbContext dbContext,
        IDiscountEngine discountEngine)
    {
        _dbContext = dbContext;
        _discountEngine = discountEngine;
    }

    public async Task<IReadOnlyList<PosAutoDiscountPreviewDto>> Handle(
        PreviewPosAutoDiscountsQuery request,
        CancellationToken cancellationToken)
    {
        if (request.Items is null || request.Items.Count == 0)
        {
            return Array.Empty<PosAutoDiscountPreviewDto>();
        }

        var itemIds = request.Items
            .Select(i => i.MenuItemId)
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToList();

        if (itemIds.Count == 0)
        {
            return Array.Empty<PosAutoDiscountPreviewDto>();
        }

        var menuLookup = await _dbContext.MenuItems
            .AsNoTracking()
            .Where(m => itemIds.Contains(m.Id))
            .Select(m => new { m.Id, m.CategoryId, m.PersianName })
            .ToDictionaryAsync(m => m.Id, cancellationToken);

        var discountLines = new List<DiscountLineInput>();
        foreach (var line in request.Items)
        {
            if (line.Quantity <= 0 || line.UnitPrice < 0)
            {
                continue;
            }

            if (!menuLookup.TryGetValue(line.MenuItemId, out var menu))
            {
                continue;
            }

            discountLines.Add(new DiscountLineInput(
                menu.Id,
                menu.CategoryId,
                menu.PersianName,
                line.SizeKey,
                line.Quantity,
                line.UnitPrice,
                null));
        }

        if (discountLines.Count == 0)
        {
            return Array.Empty<PosAutoDiscountPreviewDto>();
        }

        var siteSettings = await _dbContext.SiteSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(cancellationToken);

        var customerGroups = new List<DiscountCustomerGroup>();
        if (request.CustomerId.HasValue)
        {
            var hasPriorPaid = await _dbContext.Orders
                .AsNoTracking()
                .AnyAsync(
                    o => o.CustomerId == request.CustomerId.Value && o.Status == OrderStatus.Paid,
                    cancellationToken);
            customerGroups.Add(hasPriorPaid ? DiscountCustomerGroup.Returning : DiscountCustomerGroup.New);
        }

        var evaluation = await _discountEngine.EvaluateAsync(
            new DiscountEvaluationContext(
                discountLines,
                DeliveryFee: Math.Max(0m, request.DeliveryFee),
                Code: null,
                CustomerId: request.CustomerId,
                CustomerGroups: customerGroups,
                Now: DateTimeOffset.UtcNow,
                Channel: "pos",
                IsOnlinePayment: false,
                TimeZoneId: siteSettings?.TimeZoneId ?? "Asia/Tehran"),
            cancellationToken);

        return evaluation.Applications
            .Where(app => string.IsNullOrWhiteSpace(app.Code) && app.Amount > 0m)
            .Select(app => new PosAutoDiscountPreviewDto(
                Key: PosAutoDiscountExclusions.ForCampaign(app.DiscountId),
                DiscountId: app.DiscountId,
                Name: app.Name,
                Amount: app.Amount))
            .ToList();
    }
}
