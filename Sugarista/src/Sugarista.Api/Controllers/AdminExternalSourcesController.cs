using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Sugarista.Api.Authorization;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Api.Controllers;

[Authorize]
[Route("api/admin/external-sources")]
public class AdminExternalSourcesController : ApiControllerBase
{
    private readonly IApplicationDbContext _dbContext;

    public AdminExternalSourcesController(IApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    [HttpGet]
    [RequireAnyPermission(AdminPermissions.Pos.View, AdminPermissions.Orders.View, AdminPermissions.Dashboard.View)]
    public async Task<ActionResult<IReadOnlyList<ExternalSourceSummaryDto>>> GetSources(
        [FromQuery] DateTimeOffset? from,
        [FromQuery] DateTimeOffset? to,
        CancellationToken cancellationToken)
    {
        var sources = await _dbContext.ExternalOrderSources
            .AsNoTracking()
            .OrderBy(x => x.DisplayOrder)
            .ThenBy(x => x.Name)
            .ToListAsync(cancellationToken);

        if (sources.Count == 0)
        {
            return Ok(Array.Empty<ExternalSourceSummaryDto>());
        }

        var sourceIds = sources.Select(x => x.Id).ToList();

        var itemCounts = await _dbContext.ExternalOrderSourceItems
            .AsNoTracking()
            .Where(x => sourceIds.Contains(x.SourceId))
            .GroupBy(x => x.SourceId)
            .Select(g => new { SourceId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.SourceId, x => x.Count, cancellationToken);

        var ordersQuery = _dbContext.ExternalOrders
            .AsNoTracking()
            .Where(x => sourceIds.Contains(x.SourceId));

        if (from.HasValue)
        {
            var fromUtc = from.Value.ToUniversalTime();
            ordersQuery = ordersQuery.Where(x => x.OrderedAt >= fromUtc);
        }

        if (to.HasValue)
        {
            var toUtc = to.Value.ToUniversalTime();
            ordersQuery = ordersQuery.Where(x => x.OrderedAt <= toUtc);
        }

        var periodOrderAgg = await ordersQuery
            .GroupBy(x => x.SourceId)
            .Select(g => new
            {
                SourceId = g.Key,
                OrderCount = g.Count(),
                GrossRevenue = g.Sum(x => x.GrossAmount),
                CommissionTotal = g.Sum(x => x.CommissionAmount),
                FixedFeeTotal = g.Sum(x => x.FixedFeeAmount),
                TaxTotal = g.Sum(x => x.TaxAmount),
                NetReceivable = g.Sum(x => x.NetReceivableAmount),
                TotalCogs = g.Sum(x => x.TotalCogs),
                NetProfit = g.Sum(x => x.NetProfitAmount)
            })
            .ToDictionaryAsync(x => x.SourceId, cancellationToken);

        var allTimeReceivables = await _dbContext.ExternalOrders
            .AsNoTracking()
            .Where(x => sourceIds.Contains(x.SourceId))
            .GroupBy(x => x.SourceId)
            .Select(g => new { SourceId = g.Key, TotalReceivable = g.Sum(x => x.NetReceivableAmount) })
            .ToDictionaryAsync(x => x.SourceId, x => x.TotalReceivable, cancellationToken);

        var allTimeSettled = await _dbContext.ExternalSourceSettlements
            .AsNoTracking()
            .Where(x => sourceIds.Contains(x.SourceId))
            .GroupBy(x => x.SourceId)
            .Select(g => new { SourceId = g.Key, TotalSettled = g.Sum(x => x.Amount) })
            .ToDictionaryAsync(x => x.SourceId, x => x.TotalSettled, cancellationToken);

        var result = sources.Select(s =>
        {
            periodOrderAgg.TryGetValue(s.Id, out var agg);
            var totalAllTimeRec = allTimeReceivables.GetValueOrDefault(s.Id, 0m);
            var totalAllTimeSet = allTimeSettled.GetValueOrDefault(s.Id, 0m);
            var commission = agg?.CommissionTotal ?? 0m;
            var fixedFee = agg?.FixedFeeTotal ?? 0m;
            var tax = agg?.TaxTotal ?? 0m;

            return new ExternalSourceSummaryDto(
                s.Id,
                s.Name,
                s.Slug,
                s.Description,
                s.ThemeColor,
                s.CommissionPercent,
                s.FixedFeePerOrder,
                s.TaxPercent,
                s.DefaultPackagingFee,
                s.SettlementDays,
                s.DeductInventory,
                s.SyncPricesWithStore,
                s.DisplayOrder,
                s.IsActive,
                itemCounts.GetValueOrDefault(s.Id, 0),
                agg?.OrderCount ?? 0,
                agg?.GrossRevenue ?? 0m,
                commission,
                fixedFee,
                tax,
                commission + fixedFee + tax,
                agg?.NetReceivable ?? 0m,
                agg?.TotalCogs ?? 0m,
                agg?.NetProfit ?? 0m,
                totalAllTimeSet,
                Math.Round(totalAllTimeRec - totalAllTimeSet, 2, MidpointRounding.AwayFromZero));
        }).ToList();

        return Ok(result);
    }

    [HttpPost]
    [RequireAnyPermission(AdminPermissions.Pos.Create, AdminPermissions.Orders.Update)]
    public async Task<ActionResult<ExternalSourceSummaryDto>> CreateSource(
        [FromBody] UpsertExternalSourceRequest request,
        CancellationToken cancellationToken)
    {
        var baseSlug = NormalizeSlug(request.Slug, request.Name);
        var slug = baseSlug;
        var suffix = 2;
        while (await _dbContext.ExternalOrderSources.AnyAsync(x => x.Slug == slug, cancellationToken))
        {
            slug = $"{baseSlug}-{suffix++}";
        }

        var source = new ExternalOrderSource(
            request.Name,
            slug,
            request.ThemeColor,
            request.CommissionPercent,
            request.FixedFeePerOrder,
            request.TaxPercent,
            request.DefaultPackagingFee,
            request.SettlementDays,
            request.DeductInventory,
            request.Description,
            request.DisplayOrder,
            request.IsActive,
            request.SyncPricesWithStore);

        _dbContext.ExternalOrderSources.Add(source);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Ok(new ExternalSourceSummaryDto(
            source.Id,
            source.Name,
            source.Slug,
            source.Description,
            source.ThemeColor,
            source.CommissionPercent,
            source.FixedFeePerOrder,
            source.TaxPercent,
            source.DefaultPackagingFee,
            source.SettlementDays,
            source.DeductInventory,
            source.SyncPricesWithStore,
            source.DisplayOrder,
            source.IsActive,
            0, 0, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m));
    }

    [HttpPut("{id:guid}")]
    [RequireAnyPermission(AdminPermissions.Pos.Update, AdminPermissions.Orders.Update)]
    public async Task<IActionResult> UpdateSource(
        Guid id,
        [FromBody] UpsertExternalSourceRequest request,
        CancellationToken cancellationToken)
    {
        var source = await _dbContext.ExternalOrderSources
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (source is null)
        {
            return NotFound(new { message = "منبع سفارش پیدا نشد." });
        }

        var desiredSlug = NormalizeSlug(request.Slug, request.Name);
        var slugTaken = await _dbContext.ExternalOrderSources
            .AnyAsync(x => x.Slug == desiredSlug && x.Id != id, cancellationToken);
        if (slugTaken)
        {
            desiredSlug = $"{desiredSlug}-{id.ToString("N")[..4]}";
        }

        source.Update(
            request.Name,
            desiredSlug,
            request.ThemeColor,
            request.CommissionPercent,
            request.FixedFeePerOrder,
            request.TaxPercent,
            request.DefaultPackagingFee,
            request.SettlementDays,
            request.DeductInventory,
            request.Description,
            request.DisplayOrder,
            request.IsActive,
            request.SyncPricesWithStore);

        await _dbContext.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpDelete("{id:guid}")]
    [RequireAnyPermission(AdminPermissions.Pos.Delete, AdminPermissions.Orders.Delete)]
    public async Task<IActionResult> DeleteSource(
        Guid id,
        [FromQuery] bool force = false,
        CancellationToken cancellationToken = default)
    {
        var source = await _dbContext.ExternalOrderSources
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (source is null)
        {
            return NotFound(new { message = "منبع سفارش پیدا نشد." });
        }

        var orderCount = await _dbContext.ExternalOrders
            .CountAsync(x => x.SourceId == id, cancellationToken);
        if (orderCount > 0 && !force)
        {
            return Conflict(new
            {
                message = $"این منبع دارای {orderCount} سفارش ثبت‌شده است. برای حفظ تاریخچه حسابداری، پیشنهاد می‌شود آن را غیرفعال کنید یا برای حذف کامل دوباره تأیید نمایید.",
                orderCount
            });
        }

        _dbContext.ExternalOrderSources.Remove(source);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpGet("{id:guid}/items")]
    [RequireAnyPermission(AdminPermissions.Pos.View, AdminPermissions.Orders.View)]
    public async Task<ActionResult<ExternalSourceItemsResponseDto>> GetSourceItems(
        Guid id,
        CancellationToken cancellationToken)
    {
        var source = await _dbContext.ExternalOrderSources
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (source is null)
        {
            return NotFound(new { message = "منبع سفارش پیدا نشد." });
        }

        var allMenuItems = await _dbContext.MenuItems
            .AsNoTracking()
            .Include(x => x.Category)
            .OrderBy(x => x.Category.DisplayOrder)
            .ThenBy(x => x.DisplayOrder)
            .ThenBy(x => x.PersianName)
            .ToListAsync(cancellationToken);

        var cogsMap = await ComputeUnitCogsMapAsync(
            allMenuItems.Select(x => x.Id).ToList(),
            allMenuItems.ToDictionary(x => x.Id, x => x.PurchasePrice),
            cancellationToken);

        var assigned = await _dbContext.ExternalOrderSourceItems
            .AsNoTracking()
            .Where(x => x.SourceId == id)
            .OrderBy(x => x.DisplayOrder)
            .ToListAsync(cancellationToken);

        var menuLookup = allMenuItems.ToDictionary(x => x.Id);

        var assignedDtos = new List<ExternalSourceItemDto>(assigned.Count);
        foreach (var item in assigned)
        {
            if (!menuLookup.TryGetValue(item.MenuItemId, out var menu))
            {
                continue;
            }

            var effectivePrice = source.SyncPricesWithStore ? menu.Price : item.SourcePrice;
            var unitCogs = cogsMap.GetValueOrDefault(menu.Id, 0m);
            var estCommission = Math.Round(effectivePrice * source.CommissionPercent / 100m, 0, MidpointRounding.AwayFromZero);
            var estTax = Math.Round(effectivePrice * source.TaxPercent / 100m, 0, MidpointRounding.AwayFromZero);
            var estNetProfit = Math.Round(effectivePrice - estCommission - estTax - unitCogs, 0, MidpointRounding.AwayFromZero);

            assignedDtos.Add(new ExternalSourceItemDto(
                item.Id,
                item.MenuItemId,
                menu.PersianName,
                menu.EnglishName,
                item.CustomName,
                string.IsNullOrWhiteSpace(item.CustomName) ? menu.PersianName : item.CustomName,
                menu.CategoryId,
                menu.Category?.Name ?? "سایر",
                menu.ImageUrl,
                menu.Price,
                effectivePrice,
                unitCogs,
                estCommission + estTax,
                estNetProfit,
                item.IsAvailable,
                item.DisplayOrder));
        }

        var catalogDtos = allMenuItems
            .Where(x => x.IsActive)
            .Select(m => new ExternalCatalogMenuItemDto(
                m.Id,
                m.PersianName,
                m.EnglishName,
                m.CategoryId,
                m.Category?.Name ?? "سایر",
                m.ImageUrl,
                m.Price,
                cogsMap.GetValueOrDefault(m.Id, 0m)))
            .ToList();

        return Ok(new ExternalSourceItemsResponseDto(assignedDtos, catalogDtos));
    }

    [HttpPut("{id:guid}/items")]
    [RequireAnyPermission(AdminPermissions.Pos.Update, AdminPermissions.Orders.Update)]
    public async Task<IActionResult> SyncSourceItems(
        Guid id,
        [FromBody] SyncExternalSourceItemsRequest request,
        CancellationToken cancellationToken)
    {
        var sourceExists = await _dbContext.ExternalOrderSources
            .AnyAsync(x => x.Id == id, cancellationToken);
        if (!sourceExists)
        {
            return NotFound(new { message = "منبع سفارش پیدا نشد." });
        }

        var incoming = request.Items ?? [];
        var validMenuIds = await _dbContext.MenuItems
            .AsNoTracking()
            .Where(x => incoming.Select(i => i.MenuItemId).Contains(x.Id))
            .Select(x => x.Id)
            .ToHashSetAsync(cancellationToken);

        var existing = await _dbContext.ExternalOrderSourceItems
            .Where(x => x.SourceId == id)
            .ToListAsync(cancellationToken);

        var existingByMenuId = existing.ToDictionary(x => x.MenuItemId);
        var keepMenuIds = new HashSet<Guid>();

        var orderIndex = 0;
        foreach (var dto in incoming)
        {
            if (!validMenuIds.Contains(dto.MenuItemId) || !keepMenuIds.Add(dto.MenuItemId))
            {
                continue;
            }

            if (existingByMenuId.TryGetValue(dto.MenuItemId, out var current))
            {
                current.Update(dto.SourcePrice, dto.CustomName, dto.IsAvailable, dto.DisplayOrder ?? orderIndex);
            }
            else
            {
                _dbContext.ExternalOrderSourceItems.Add(new ExternalOrderSourceItem(
                    id,
                    dto.MenuItemId,
                    dto.SourcePrice,
                    dto.CustomName,
                    dto.IsAvailable,
                    dto.DisplayOrder ?? orderIndex));
            }

            orderIndex++;
        }

        foreach (var stale in existing.Where(x => !keepMenuIds.Contains(x.MenuItemId)))
        {
            _dbContext.ExternalOrderSourceItems.Remove(stale);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpGet("{id:guid}/orders")]
    [RequireAnyPermission(AdminPermissions.Pos.View, AdminPermissions.Orders.View)]
    public async Task<ActionResult<ExternalOrdersListResponseDto>> GetSourceOrders(
        Guid id,
        [FromQuery] DateTimeOffset? from,
        [FromQuery] DateTimeOffset? to,
        [FromQuery] string? search,
        CancellationToken cancellationToken)
    {
        var sourceExists = await _dbContext.ExternalOrderSources
            .AnyAsync(x => x.Id == id, cancellationToken);
        if (!sourceExists)
        {
            return NotFound(new { message = "منبع سفارش پیدا نشد." });
        }

        var query = _dbContext.ExternalOrders
            .AsNoTracking()
            .Include(x => x.Lines)
            .Where(x => x.SourceId == id);

        if (from.HasValue)
        {
            var fromUtc = from.Value.ToUniversalTime();
            query = query.Where(x => x.OrderedAt >= fromUtc);
        }

        if (to.HasValue)
        {
            var toUtc = to.Value.ToUniversalTime();
            query = query.Where(x => x.OrderedAt <= toUtc);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var q = search.Trim();
            query = query.Where(x =>
                (x.ExternalReferenceCode != null && EF.Functions.ILike(x.ExternalReferenceCode, $"%{q}%")) ||
                (x.CustomerName != null && EF.Functions.ILike(x.CustomerName, $"%{q}%")) ||
                (x.CustomerPhone != null && EF.Functions.ILike(x.CustomerPhone, $"%{q}%")) ||
                (x.Note != null && EF.Functions.ILike(x.Note, $"%{q}%")));
        }

        var orders = await query
            .OrderByDescending(x => x.OrderedAt)
            .Take(500)
            .ToListAsync(cancellationToken);

        var items = orders.Select(o => new ExternalOrderDto(
            o.Id,
            o.SourceId,
            o.ExternalReferenceCode,
            o.OrderedAt,
            o.CustomerName,
            o.CustomerPhone,
            o.SubtotalAmount,
            o.PackagingFee,
            o.DiscountAmount,
            o.GrossAmount,
            o.CommissionPercentSnapshot,
            o.CommissionAmount,
            o.FixedFeeAmount,
            o.TaxAmount,
            o.NetReceivableAmount,
            o.TotalCogs,
            o.NetProfitAmount,
            o.Note,
            o.Lines.Select(l => new ExternalOrderLineDto(
                l.Id,
                l.MenuItemId,
                l.ItemName,
                l.Quantity,
                l.UnitPrice,
                l.LineTotal,
                l.UnitCogs,
                l.LineCogs)).ToList())).ToList();

        return Ok(new ExternalOrdersListResponseDto(
            items,
            items.Count,
            items.Sum(x => x.GrossAmount),
            items.Sum(x => x.CommissionAmount + x.FixedFeeAmount + x.TaxAmount),
            items.Sum(x => x.NetReceivableAmount),
            items.Sum(x => x.TotalCogs),
            items.Sum(x => x.NetProfitAmount)));
    }

    [HttpPost("{id:guid}/orders")]
    [RequireAnyPermission(AdminPermissions.Pos.Create, AdminPermissions.Orders.Update)]
    public async Task<ActionResult<ExternalOrderDto>> CreateExternalOrder(
        Guid id,
        [FromBody] CreateExternalOrderRequest request,
        CancellationToken cancellationToken)
    {
        var source = await _dbContext.ExternalOrderSources
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (source is null)
        {
            return NotFound(new { message = "منبع سفارش پیدا نشد." });
        }

        if (request.Lines is null || request.Lines.Count == 0)
        {
            throw new DomainException("حداقل یک آیتم برای ثبت سفارش الزامی است.");
        }

        var menuItemIds = request.Lines
            .Where(x => x.MenuItemId.HasValue)
            .Select(x => x.MenuItemId!.Value)
            .Distinct()
            .ToList();

        var menuItems = await _dbContext.MenuItems
            .AsNoTracking()
            .Where(x => menuItemIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, cancellationToken);

        var cogsMap = await ComputeUnitCogsMapAsync(
            menuItemIds,
            menuItems.ToDictionary(x => x.Key, x => x.Value.PurchasePrice),
            cancellationToken);

        var subtotal = 0m;
        var totalCogs = 0m;
        var preparedLines = new List<(Guid? MenuItemId, string Name, int Qty, decimal UnitPrice, decimal UnitCogs)>();

        foreach (var line in request.Lines)
        {
            var qty = Math.Max(1, line.Quantity);
            MenuItem? matchedMenu = null;
            var hasMenu = line.MenuItemId.HasValue && menuItems.TryGetValue(line.MenuItemId.Value, out matchedMenu);
            var unitPrice = source.SyncPricesWithStore && hasMenu && matchedMenu is not null
                ? Math.Max(0m, matchedMenu.Price)
                : Math.Max(0m, line.UnitPrice);
            var unitCogs = line.MenuItemId.HasValue
                ? cogsMap.GetValueOrDefault(line.MenuItemId.Value, 0m)
                : 0m;

            var name = !string.IsNullOrWhiteSpace(line.ItemName)
                ? line.ItemName.Trim()
                : (hasMenu && matchedMenu is not null ? matchedMenu.PersianName : "آیتم");

            subtotal += Math.Round(unitPrice * qty, 2, MidpointRounding.AwayFromZero);
            totalCogs += Math.Round(unitCogs * qty, 2, MidpointRounding.AwayFromZero);
            preparedLines.Add((line.MenuItemId, name, qty, unitPrice, unitCogs));
        }

        var packagingFee = Math.Max(0m, request.PackagingFee ?? source.DefaultPackagingFee);
        var discountAmount = Math.Max(0m, request.DiscountAmount ?? 0m);
        var grossAmount = Math.Max(0m, subtotal + packagingFee - discountAmount);

        var commissionPercent = Math.Clamp(request.CommissionPercentOverride ?? source.CommissionPercent, 0m, 100m);
        var commissionAmount = Math.Round(grossAmount * commissionPercent / 100m, 0, MidpointRounding.AwayFromZero);
        var fixedFeeAmount = Math.Max(0m, request.FixedFeeOverride ?? source.FixedFeePerOrder);
        var taxPercent = Math.Clamp(request.TaxPercentOverride ?? source.TaxPercent, 0m, 100m);
        var taxAmount = Math.Round(grossAmount * taxPercent / 100m, 0, MidpointRounding.AwayFromZero);

        var orderedAt = (request.OrderedAt ?? DateTimeOffset.UtcNow).ToUniversalTime();

        var order = new ExternalOrder(
            source.Id,
            request.ExternalReferenceCode,
            orderedAt,
            request.CustomerName,
            request.CustomerPhone,
            subtotal,
            packagingFee,
            discountAmount,
            commissionPercent,
            commissionAmount,
            fixedFeeAmount,
            taxAmount,
            totalCogs,
            request.Note);

        _dbContext.ExternalOrders.Add(order);

        var createdLines = new List<ExternalOrderLine>(preparedLines.Count);
        foreach (var line in preparedLines)
        {
            var entity = new ExternalOrderLine(
                order.Id,
                line.MenuItemId,
                line.Name,
                line.Qty,
                line.UnitPrice,
                line.UnitCogs);
            _dbContext.ExternalOrderLines.Add(entity);
            createdLines.Add(entity);
        }

        if (source.DeductInventory && menuItemIds.Count > 0)
        {
            await DeductExternalOrderInventoryAsync(source.Name, preparedLines, cancellationToken);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        return Ok(new ExternalOrderDto(
            order.Id,
            order.SourceId,
            order.ExternalReferenceCode,
            order.OrderedAt,
            order.CustomerName,
            order.CustomerPhone,
            order.SubtotalAmount,
            order.PackagingFee,
            order.DiscountAmount,
            order.GrossAmount,
            order.CommissionPercentSnapshot,
            order.CommissionAmount,
            order.FixedFeeAmount,
            order.TaxAmount,
            order.NetReceivableAmount,
            order.TotalCogs,
            order.NetProfitAmount,
            order.Note,
            createdLines.Select(l => new ExternalOrderLineDto(
                l.Id,
                l.MenuItemId,
                l.ItemName,
                l.Quantity,
                l.UnitPrice,
                l.LineTotal,
                l.UnitCogs,
                l.LineCogs)).ToList()));
    }

    [HttpDelete("{id:guid}/orders/{orderId:guid}")]
    [RequireAnyPermission(AdminPermissions.Pos.Delete, AdminPermissions.Orders.Delete)]
    public async Task<IActionResult> DeleteExternalOrder(
        Guid id,
        Guid orderId,
        CancellationToken cancellationToken)
    {
        var order = await _dbContext.ExternalOrders
            .FirstOrDefaultAsync(x => x.Id == orderId && x.SourceId == id, cancellationToken);
        if (order is null)
        {
            return NotFound(new { message = "سفارش پیدا نشد." });
        }

        _dbContext.ExternalOrders.Remove(order);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpGet("{id:guid}/settlements")]
    [RequireAnyPermission(AdminPermissions.Pos.View, AdminPermissions.Orders.View)]
    public async Task<ActionResult<ExternalSourceSettlementsResponseDto>> GetSettlements(
        Guid id,
        CancellationToken cancellationToken)
    {
        var sourceExists = await _dbContext.ExternalOrderSources
            .AnyAsync(x => x.Id == id, cancellationToken);
        if (!sourceExists)
        {
            return NotFound(new { message = "منبع سفارش پیدا نشد." });
        }

        var settlements = await _dbContext.ExternalSourceSettlements
            .AsNoTracking()
            .Where(x => x.SourceId == id)
            .OrderByDescending(x => x.SettledAt)
            .Take(200)
            .Select(x => new ExternalSourceSettlementDto(
                x.Id,
                x.SourceId,
                x.Amount,
                x.SettledAt,
                x.ReferenceCode,
                x.Note))
            .ToListAsync(cancellationToken);

        var totalReceivable = await _dbContext.ExternalOrders
            .AsNoTracking()
            .Where(x => x.SourceId == id)
            .SumAsync(x => (decimal?)x.NetReceivableAmount, cancellationToken) ?? 0m;

        var totalSettled = await _dbContext.ExternalSourceSettlements
            .AsNoTracking()
            .Where(x => x.SourceId == id)
            .SumAsync(x => (decimal?)x.Amount, cancellationToken) ?? 0m;

        return Ok(new ExternalSourceSettlementsResponseDto(
            settlements,
            totalReceivable,
            totalSettled,
            Math.Round(totalReceivable - totalSettled, 2, MidpointRounding.AwayFromZero)));
    }

    [HttpPost("{id:guid}/settlements")]
    [RequireAnyPermission(AdminPermissions.Pos.Update, AdminPermissions.Orders.Update)]
    public async Task<ActionResult<ExternalSourceSettlementDto>> CreateSettlement(
        Guid id,
        [FromBody] CreateExternalSettlementRequest request,
        CancellationToken cancellationToken)
    {
        var sourceExists = await _dbContext.ExternalOrderSources
            .AnyAsync(x => x.Id == id, cancellationToken);
        if (!sourceExists)
        {
            return NotFound(new { message = "منبع سفارش پیدا نشد." });
        }

        var settledAt = (request.SettledAt ?? DateTimeOffset.UtcNow).ToUniversalTime();
        var settlement = new ExternalSourceSettlement(
            id,
            request.Amount,
            settledAt,
            request.ReferenceCode,
            request.Note);

        _dbContext.ExternalSourceSettlements.Add(settlement);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Ok(new ExternalSourceSettlementDto(
            settlement.Id,
            settlement.SourceId,
            settlement.Amount,
            settlement.SettledAt,
            settlement.ReferenceCode,
            settlement.Note));
    }

    [HttpDelete("{id:guid}/settlements/{settlementId:guid}")]
    [RequireAnyPermission(AdminPermissions.Pos.Delete, AdminPermissions.Orders.Delete)]
    public async Task<IActionResult> DeleteSettlement(
        Guid id,
        Guid settlementId,
        CancellationToken cancellationToken)
    {
        var settlement = await _dbContext.ExternalSourceSettlements
            .FirstOrDefaultAsync(x => x.Id == settlementId && x.SourceId == id, cancellationToken);
        if (settlement is null)
        {
            return NotFound(new { message = "تسویه پیدا نشد." });
        }

        _dbContext.ExternalSourceSettlements.Remove(settlement);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpGet("consolidated-report")]
    [RequireAnyPermission(AdminPermissions.Pos.View, AdminPermissions.Orders.View, AdminPermissions.Dashboard.View)]
    public async Task<ActionResult<ConsolidatedChannelReportDto>> GetConsolidatedReport(
        [FromQuery] DateTimeOffset? from,
        [FromQuery] DateTimeOffset? to,
        CancellationToken cancellationToken)
    {
        var fromUtc = from?.ToUniversalTime();
        var toUtc = to?.ToUniversalTime();

        // 1. Café core sales (Hall/POS + Online Website — strictly read-only, paid standard orders not excluded)
        var cafeOrdersQuery = _dbContext.Orders
            .AsNoTracking()
            .Where(x =>
                x.Status == OrderStatus.Paid &&
                x.OrderKind == OrderKind.Standard &&
                !x.IsExcludedFromAccounting);

        if (fromUtc.HasValue)
        {
            cafeOrdersQuery = cafeOrdersQuery.Where(x => (x.PaidAt ?? x.CreatedAt) >= fromUtc.Value);
        }

        if (toUtc.HasValue)
        {
            cafeOrdersQuery = cafeOrdersQuery.Where(x => (x.PaidAt ?? x.CreatedAt) <= toUtc.Value);
        }

        var cafeOrderSummaries = await cafeOrdersQuery
            .Select(x => new
            {
                x.Id,
                x.Channel,
                x.TotalAmount,
                x.DiscountTotal
            })
            .ToListAsync(cancellationToken);

        var cafeOrderIds = cafeOrderSummaries.Select(x => x.Id).ToList();
        var cafeCogs = 0m;

        if (cafeOrderIds.Count > 0)
        {
            var cafeLines = await _dbContext.OrderLines
                .AsNoTracking()
                .Where(x => cafeOrderIds.Contains(x.OrderId))
                .Select(x => new { x.MenuItemId, x.Quantity })
                .ToListAsync(cancellationToken);

            var uniqueMenuIds = cafeLines.Select(x => x.MenuItemId).Distinct().ToList();
            var purchasePrices = await _dbContext.MenuItems
                .AsNoTracking()
                .Where(x => uniqueMenuIds.Contains(x.Id))
                .ToDictionaryAsync(x => x.Id, x => x.PurchasePrice, cancellationToken);

            var unitCogsMap = await ComputeUnitCogsMapAsync(uniqueMenuIds, purchasePrices, cancellationToken);
            cafeCogs = Math.Round(
                cafeLines.Sum(l => unitCogsMap.GetValueOrDefault(l.MenuItemId, 0m) * l.Quantity),
                0,
                MidpointRounding.AwayFromZero);
        }

        var cafeOrderCount = cafeOrderSummaries.Count;
        var cafeRevenue = cafeOrderSummaries.Sum(x => x.TotalAmount);
        var cafePosRevenue = cafeOrderSummaries.Where(x => x.Channel == OrderChannel.Pos).Sum(x => x.TotalAmount);
        var cafeOnlineRevenue = cafeOrderSummaries.Where(x => x.Channel != OrderChannel.Pos).Sum(x => x.TotalAmount);
        var cafeDiscounts = cafeOrderSummaries.Sum(x => x.DiscountTotal);
        var cafeNetProfit = Math.Round(cafeRevenue - cafeCogs, 0, MidpointRounding.AwayFromZero);

        // 2. External sources
        var sources = await _dbContext.ExternalOrderSources
            .AsNoTracking()
            .OrderBy(x => x.DisplayOrder)
            .ThenBy(x => x.Name)
            .ToListAsync(cancellationToken);

        var extOrdersQuery = _dbContext.ExternalOrders.AsNoTracking().AsQueryable();
        if (fromUtc.HasValue)
        {
            extOrdersQuery = extOrdersQuery.Where(x => x.OrderedAt >= fromUtc.Value);
        }

        if (toUtc.HasValue)
        {
            extOrdersQuery = extOrdersQuery.Where(x => x.OrderedAt <= toUtc.Value);
        }

        var extPeriodAgg = await extOrdersQuery
            .GroupBy(x => x.SourceId)
            .Select(g => new
            {
                SourceId = g.Key,
                OrderCount = g.Count(),
                GrossRevenue = g.Sum(x => x.GrossAmount),
                CommissionTotal = g.Sum(x => x.CommissionAmount),
                FixedFeeTotal = g.Sum(x => x.FixedFeeAmount),
                TaxTotal = g.Sum(x => x.TaxAmount),
                NetReceivable = g.Sum(x => x.NetReceivableAmount),
                TotalCogs = g.Sum(x => x.TotalCogs),
                NetProfit = g.Sum(x => x.NetProfitAmount)
            })
            .ToDictionaryAsync(x => x.SourceId, cancellationToken);

        var extSettlementsPeriodQuery = _dbContext.ExternalSourceSettlements.AsNoTracking().AsQueryable();
        if (fromUtc.HasValue)
        {
            extSettlementsPeriodQuery = extSettlementsPeriodQuery.Where(x => x.SettledAt >= fromUtc.Value);
        }

        if (toUtc.HasValue)
        {
            extSettlementsPeriodQuery = extSettlementsPeriodQuery.Where(x => x.SettledAt <= toUtc.Value);
        }

        var periodSettledMap = await extSettlementsPeriodQuery
            .GroupBy(x => x.SourceId)
            .Select(g => new { SourceId = g.Key, Amount = g.Sum(x => x.Amount) })
            .ToDictionaryAsync(x => x.SourceId, x => x.Amount, cancellationToken);

        var allTimeReceivableMap = await _dbContext.ExternalOrders
            .AsNoTracking()
            .GroupBy(x => x.SourceId)
            .Select(g => new { SourceId = g.Key, Amount = g.Sum(x => x.NetReceivableAmount) })
            .ToDictionaryAsync(x => x.SourceId, x => x.Amount, cancellationToken);

        var allTimeSettledMap = await _dbContext.ExternalSourceSettlements
            .AsNoTracking()
            .GroupBy(x => x.SourceId)
            .Select(g => new { SourceId = g.Key, Amount = g.Sum(x => x.Amount) })
            .ToDictionaryAsync(x => x.SourceId, x => x.Amount, cancellationToken);

        var extGrossTotal = extPeriodAgg.Values.Sum(x => x.GrossRevenue);
        var grandGross = cafeRevenue + extGrossTotal;

        var channelRows = new List<ConsolidatedChannelRowDto>
        {
            new(
                Id: null,
                Name: "کافه (سالن و سایت)",
                Kind: "cafe",
                ThemeColor: "#AA3171",
                CommissionPercent: 0m,
                OrderCount: cafeOrderCount,
                GrossRevenue: cafeRevenue,
                CommissionTotal: 0m,
                FixedFeeTotal: 0m,
                TaxTotal: 0m,
                TotalFees: 0m,
                NetRevenue: cafeRevenue,
                TotalCogs: cafeCogs,
                NetProfit: cafeNetProfit,
                PeriodSettled: cafeRevenue,
                RemainingReceivable: 0m,
                RevenueSharePercent: grandGross > 0m ? Math.Round(cafeRevenue * 100m / grandGross, 1) : 0m)
        };

        foreach (var src in sources)
        {
            extPeriodAgg.TryGetValue(src.Id, out var agg);
            var gross = agg?.GrossRevenue ?? 0m;
            var comm = agg?.CommissionTotal ?? 0m;
            var fixedFee = agg?.FixedFeeTotal ?? 0m;
            var tax = agg?.TaxTotal ?? 0m;
            var fees = comm + fixedFee + tax;
            var netRec = agg?.NetReceivable ?? 0m;
            var cogs = agg?.TotalCogs ?? 0m;
            var netProfit = agg?.NetProfit ?? 0m;
            var periodSettled = periodSettledMap.GetValueOrDefault(src.Id, 0m);
            var remaining = Math.Round(
                allTimeReceivableMap.GetValueOrDefault(src.Id, 0m) - allTimeSettledMap.GetValueOrDefault(src.Id, 0m),
                2,
                MidpointRounding.AwayFromZero);

            channelRows.Add(new ConsolidatedChannelRowDto(
                Id: src.Id,
                Name: src.Name,
                Kind: "external",
                ThemeColor: src.ThemeColor,
                CommissionPercent: src.CommissionPercent,
                OrderCount: agg?.OrderCount ?? 0,
                GrossRevenue: gross,
                CommissionTotal: comm,
                FixedFeeTotal: fixedFee,
                TaxTotal: tax,
                TotalFees: fees,
                NetRevenue: netRec,
                TotalCogs: cogs,
                NetProfit: netProfit,
                PeriodSettled: periodSettled,
                RemainingReceivable: remaining,
                RevenueSharePercent: grandGross > 0m ? Math.Round(gross * 100m / grandGross, 1) : 0m));
        }

        var grandOrderCount = channelRows.Sum(x => x.OrderCount);
        var grandTotalFees = channelRows.Sum(x => x.TotalFees);
        var grandNetRevenue = channelRows.Sum(x => x.NetRevenue);
        var grandTotalCogs = channelRows.Sum(x => x.TotalCogs);
        var grandNetProfit = channelRows.Sum(x => x.NetProfit);
        var grandMargin = grandNetRevenue > 0m ? Math.Round(grandNetProfit * 100m / grandNetRevenue, 1) : 0m;
        var totalRemainingReceivables = channelRows.Where(x => x.Kind == "external").Sum(x => x.RemainingReceivable);

        return Ok(new ConsolidatedChannelReportDto(
            fromUtc,
            toUtc,
            cafePosRevenue,
            cafeOnlineRevenue,
            cafeDiscounts,
            grandOrderCount,
            grandGross,
            grandTotalFees,
            grandNetRevenue,
            grandTotalCogs,
            grandNetProfit,
            grandMargin,
            totalRemainingReceivables,
            channelRows));
    }

    private async Task<Dictionary<Guid, decimal>> ComputeUnitCogsMapAsync(
        IReadOnlyCollection<Guid> menuItemIds,
        IReadOnlyDictionary<Guid, decimal?> purchasePrices,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, decimal>();
        if (menuItemIds.Count == 0)
        {
            return result;
        }

        var recipeCosts = await _dbContext.RecipeItems
            .AsNoTracking()
            .Where(x => menuItemIds.Contains(x.MenuItemId))
            .GroupBy(x => x.MenuItemId)
            .Select(g => new
            {
                MenuItemId = g.Key,
                Cost = g.Sum(r => r.Quantity * r.Ingredient.UnitCost)
            })
            .ToDictionaryAsync(x => x.MenuItemId, x => x.Cost, cancellationToken);

        var packagingCosts = await _dbContext.MenuItemPackagings
            .AsNoTracking()
            .Where(x => menuItemIds.Contains(x.MenuItemId))
            .GroupBy(x => x.MenuItemId)
            .Select(g => new
            {
                MenuItemId = g.Key,
                Cost = g.Sum(p => p.Quantity * p.Ingredient.UnitCost)
            })
            .ToDictionaryAsync(x => x.MenuItemId, x => x.Cost, cancellationToken);

        foreach (var id in menuItemIds)
        {
            var recipeCost = recipeCosts.GetValueOrDefault(id, 0m);
            var packagingCost = packagingCosts.GetValueOrDefault(id, 0m);
            var purchasePrice = purchasePrices.TryGetValue(id, out var pp) && pp.HasValue && pp.Value > 0m
                ? pp.Value
                : 0m;

            var baseCost = recipeCost > 0m ? recipeCost : purchasePrice;
            result[id] = Math.Round(baseCost + packagingCost, 2, MidpointRounding.AwayFromZero);
        }

        return result;
    }

    private async Task DeductExternalOrderInventoryAsync(
        string sourceName,
        IReadOnlyList<(Guid? MenuItemId, string Name, int Qty, decimal UnitPrice, decimal UnitCogs)> lines,
        CancellationToken cancellationToken)
    {
        var menuIds = lines.Where(x => x.MenuItemId.HasValue).Select(x => x.MenuItemId!.Value).Distinct().ToList();
        if (menuIds.Count == 0)
        {
            return;
        }

        var itemStocks = await _dbContext.MenuItemStocks
            .Where(x => menuIds.Contains(x.MenuItemId))
            .ToDictionaryAsync(x => x.MenuItemId, cancellationToken);

        var recipes = await _dbContext.RecipeItems
            .AsNoTracking()
            .Where(x => menuIds.Contains(x.MenuItemId))
            .ToListAsync(cancellationToken);

        var recipesByMenu = recipes.GroupBy(x => x.MenuItemId).ToDictionary(g => g.Key, g => g.ToList());
        var ingredientIds = recipes.Select(x => x.IngredientId).Distinct().ToList();

        var invStocks = ingredientIds.Count > 0
            ? await _dbContext.InventoryStocks
                .Where(x => ingredientIds.Contains(x.IngredientId))
                .ToDictionaryAsync(x => x.IngredientId, cancellationToken)
            : new Dictionary<Guid, InventoryStock>();

        foreach (var line in lines)
        {
            if (!line.MenuItemId.HasValue)
            {
                continue;
            }

            if (itemStocks.TryGetValue(line.MenuItemId.Value, out var itemStock))
            {
                itemStock.DeductForSale(line.Qty);
                continue;
            }

            if (recipesByMenu.TryGetValue(line.MenuItemId.Value, out var recipeLines))
            {
                foreach (var recipe in recipeLines)
                {
                    if (!invStocks.TryGetValue(recipe.IngredientId, out var stock))
                    {
                        stock = new InventoryStock(recipe.IngredientId, 0m);
                        _dbContext.InventoryStocks.Add(stock);
                        invStocks[recipe.IngredientId] = stock;
                    }

                    var needed = recipe.Quantity * line.Qty;
                    if (needed > 0m)
                    {
                        var movement = stock.Deduct(needed, $"[{sourceName}] {line.Name}");
                        _dbContext.StockMovements.Add(movement);
                    }
                }
            }
        }
    }

    private static string NormalizeSlug(string? slug, string name)
    {
        var raw = string.IsNullOrWhiteSpace(slug) ? name : slug;
        var cleaned = new string(raw.Trim().ToLowerInvariant()
            .Select(ch => char.IsLetterOrDigit(ch) || ch == '-' ? ch : '-')
            .ToArray());

        while (cleaned.Contains("--", StringComparison.Ordinal))
        {
            cleaned = cleaned.Replace("--", "-", StringComparison.Ordinal);
        }

        cleaned = cleaned.Trim('-');
        return string.IsNullOrWhiteSpace(cleaned) ? $"source-{Guid.NewGuid():N}"[..12] : cleaned;
    }

    public sealed record UpsertExternalSourceRequest(
        string Name,
        string? Slug,
        string? Description,
        string ThemeColor,
        decimal CommissionPercent,
        decimal FixedFeePerOrder = 0m,
        decimal TaxPercent = 0m,
        decimal DefaultPackagingFee = 0m,
        int SettlementDays = 7,
        bool DeductInventory = false,
        int DisplayOrder = 0,
        bool IsActive = true,
        bool SyncPricesWithStore = false);

    public sealed record ExternalSourceSummaryDto(
        Guid Id,
        string Name,
        string Slug,
        string? Description,
        string ThemeColor,
        decimal CommissionPercent,
        decimal FixedFeePerOrder,
        decimal TaxPercent,
        decimal DefaultPackagingFee,
        int SettlementDays,
        bool DeductInventory,
        bool SyncPricesWithStore,
        int DisplayOrder,
        bool IsActive,
        int ItemCount,
        int OrderCount,
        decimal GrossRevenue,
        decimal CommissionTotal,
        decimal FixedFeeTotal,
        decimal TaxTotal,
        decimal TotalFees,
        decimal NetReceivable,
        decimal TotalCogs,
        decimal NetProfit,
        decimal TotalSettled,
        decimal RemainingReceivable);

    public sealed record ExternalSourceItemDto(
        Guid Id,
        Guid MenuItemId,
        string PersianName,
        string EnglishName,
        string? CustomName,
        string DisplayName,
        Guid CategoryId,
        string CategoryName,
        string? ImageUrl,
        decimal BasePrice,
        decimal SourcePrice,
        decimal UnitCogs,
        decimal EstimatedFees,
        decimal EstimatedNetProfit,
        bool IsAvailable,
        int DisplayOrder);

    public sealed record ExternalCatalogMenuItemDto(
        Guid MenuItemId,
        string PersianName,
        string EnglishName,
        Guid CategoryId,
        string CategoryName,
        string? ImageUrl,
        decimal BasePrice,
        decimal UnitCogs);

    public sealed record ExternalSourceItemsResponseDto(
        IReadOnlyList<ExternalSourceItemDto> AssignedItems,
        IReadOnlyList<ExternalCatalogMenuItemDto> CatalogItems);

    public sealed record SyncExternalSourceItemInput(
        Guid MenuItemId,
        decimal SourcePrice,
        string? CustomName = null,
        bool IsAvailable = true,
        int? DisplayOrder = null);

    public sealed record SyncExternalSourceItemsRequest(
        IReadOnlyList<SyncExternalSourceItemInput> Items);

    public sealed record CreateExternalOrderLineInput(
        Guid? MenuItemId,
        string? ItemName,
        int Quantity,
        decimal UnitPrice);

    public sealed record CreateExternalOrderRequest(
        IReadOnlyList<CreateExternalOrderLineInput> Lines,
        string? ExternalReferenceCode = null,
        DateTimeOffset? OrderedAt = null,
        string? CustomerName = null,
        string? CustomerPhone = null,
        decimal? PackagingFee = null,
        decimal? DiscountAmount = null,
        decimal? CommissionPercentOverride = null,
        decimal? FixedFeeOverride = null,
        decimal? TaxPercentOverride = null,
        string? Note = null);

    public sealed record ExternalOrderLineDto(
        Guid Id,
        Guid? MenuItemId,
        string ItemName,
        int Quantity,
        decimal UnitPrice,
        decimal LineTotal,
        decimal UnitCogs,
        decimal LineCogs);

    public sealed record ExternalOrderDto(
        Guid Id,
        Guid SourceId,
        string? ExternalReferenceCode,
        DateTimeOffset OrderedAt,
        string? CustomerName,
        string? CustomerPhone,
        decimal SubtotalAmount,
        decimal PackagingFee,
        decimal DiscountAmount,
        decimal GrossAmount,
        decimal CommissionPercentSnapshot,
        decimal CommissionAmount,
        decimal FixedFeeAmount,
        decimal TaxAmount,
        decimal NetReceivableAmount,
        decimal TotalCogs,
        decimal NetProfitAmount,
        string? Note,
        IReadOnlyList<ExternalOrderLineDto> Lines);

    public sealed record ExternalOrdersListResponseDto(
        IReadOnlyList<ExternalOrderDto> Items,
        int TotalCount,
        decimal TotalGross,
        decimal TotalFees,
        decimal TotalNetReceivable,
        decimal TotalCogs,
        decimal TotalNetProfit);

    public sealed record ExternalSourceSettlementDto(
        Guid Id,
        Guid SourceId,
        decimal Amount,
        DateTimeOffset SettledAt,
        string? ReferenceCode,
        string? Note);

    public sealed record ExternalSourceSettlementsResponseDto(
        IReadOnlyList<ExternalSourceSettlementDto> Items,
        decimal TotalReceivable,
        decimal TotalSettled,
        decimal RemainingBalance);

    public sealed record CreateExternalSettlementRequest(
        decimal Amount,
        DateTimeOffset? SettledAt = null,
        string? ReferenceCode = null,
        string? Note = null);

    public sealed record ConsolidatedChannelRowDto(
        Guid? Id,
        string Name,
        string Kind,
        string ThemeColor,
        decimal CommissionPercent,
        int OrderCount,
        decimal GrossRevenue,
        decimal CommissionTotal,
        decimal FixedFeeTotal,
        decimal TaxTotal,
        decimal TotalFees,
        decimal NetRevenue,
        decimal TotalCogs,
        decimal NetProfit,
        decimal PeriodSettled,
        decimal RemainingReceivable,
        decimal RevenueSharePercent);

    public sealed record ConsolidatedChannelReportDto(
        DateTimeOffset? From,
        DateTimeOffset? To,
        decimal CafePosRevenue,
        decimal CafeOnlineRevenue,
        decimal CafeDiscounts,
        int GrandOrderCount,
        decimal GrandGrossRevenue,
        decimal GrandTotalFees,
        decimal GrandNetRevenue,
        decimal GrandTotalCogs,
        decimal GrandNetProfit,
        decimal GrandProfitMarginPercent,
        decimal TotalRemainingReceivables,
        IReadOnlyList<ConsolidatedChannelRowDto> Channels);
}
