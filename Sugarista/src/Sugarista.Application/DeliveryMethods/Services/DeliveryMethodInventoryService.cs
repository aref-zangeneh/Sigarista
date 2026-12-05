using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Inventory.Services;
using Sugarista.Application.Packaging.Services;
using Sugarista.Domain.Entities;

namespace Sugarista.Application.DeliveryMethods.Services;

/// <summary>
/// Deducts (and restores) a delivery method's disposable packaging set from stock.
/// Deduction is idempotent per order via Order.PackagingDeducted.
/// </summary>
internal static class DeliveryMethodInventoryService
{
    /// <summary>Number of packaging units deducted per order. Might go negative; waste is tracked.</summary>
    internal static async Task DeductForOrderAsync(
        IApplicationDbContext dbContext,
        Domain.Entities.Order order,
        CancellationToken cancellationToken = default)
    {
        if (order.PackagingDeducted || order.DeliveryMethodId is not { } methodId)
        {
            return;
        }

        var method = await dbContext.DeliveryMethods
            .AsNoTracking()
            .Include(m => m.Packagings)
            .ThenInclude(line => line.Ingredient)
            .FirstOrDefaultAsync(m => m.Id == methodId, cancellationToken);

        if (method is null || method.Packagings.Count == 0)
        {
            return;
        }

        var ingredientIds = method.Packagings.Select(line => line.IngredientId).ToList();
        var stocks = await dbContext.InventoryStocks
            .Where(stock => ingredientIds.Contains(stock.IngredientId))
            .ToListAsync(cancellationToken);

        var newMovements = new List<StockMovement>();
        var totalItemQuantity = order.Lines.Sum(l => l.Quantity);

        foreach (var line in method.Packagings)
        {
            var stock = stocks.FirstOrDefault(s => s.IngredientId == line.IngredientId);
            if (stock is null)
            {
                continue;
            }

            var qty = line.ResolveQuantity(totalItemQuantity);
            var movement = stock.DeductForPackaging(qty, method.PersianName, order.Id);
            await InventoryLotAllocator.DeductAsync(dbContext, line.IngredientId, qty, cancellationToken);
            newMovements.Add(movement);
        }

        if (newMovements.Count > 0)
        {
            dbContext.StockMovements.AddRange(newMovements);
        }

        order.SetPackagingDeducted(true);
    }

    internal static async Task RestoreForOrderAsync(
        IApplicationDbContext dbContext,
        Domain.Entities.Order order,
        CancellationToken cancellationToken = default)
    {
        // Restore any Smart OrderPackagings deducted for this order (idempotent).
        await SmartPackagingInventoryService.RestoreForOrderAsync(dbContext, order.Id, null, cancellationToken);

        // Always restore any custom POS packaging items deducted for this order (idempotent).
        const string customPackagingLabel = "بسته‌بندی سفارشی صندوق";
        var customDeductions = await dbContext.StockMovements
            .AsNoTracking()
            .Where(m => m.OrderId == order.Id &&
                        m.MovementType == StockMovementType.PackagingConsumption &&
                        m.SourceMenuItemName == customPackagingLabel &&
                        m.Quantity < 0m)
            .ToListAsync(cancellationToken);

        if (customDeductions.Count > 0)
        {
            var alreadyRestoredCustom = await dbContext.StockMovements
                .AnyAsync(m => m.OrderId == order.Id &&
                               m.MovementType == StockMovementType.SaleReversal &&
                               m.SourceMenuItemName == customPackagingLabel,
                          cancellationToken);

            if (!alreadyRestoredCustom)
            {
                var customIds = customDeductions.Select(m => m.IngredientId).Distinct().ToList();
                var customStocks = await dbContext.InventoryStocks
                    .Where(s => customIds.Contains(s.IngredientId))
                    .ToListAsync(cancellationToken);

                foreach (var group in customDeductions.GroupBy(m => m.IngredientId))
                {
                    var qtyToRestore = group.Sum(m => Math.Abs(m.Quantity));
                    if (qtyToRestore <= 0m) continue;
                    var stock = customStocks.FirstOrDefault(s => s.IngredientId == group.Key);
                    if (stock is null) continue;
                    var restoreMovement = stock.Restore(
                        qtyToRestore,
                        customPackagingLabel,
                        note: $"بازگشت {customPackagingLabel}",
                        orderId: order.Id);
                    await InventoryLotAllocator.RestoreAsync(dbContext, group.Key, qtyToRestore, cancellationToken);
                    dbContext.StockMovements.Add(restoreMovement);
                }
            }
        }

        if (!order.PackagingDeducted || order.DeliveryMethodId is not { } methodId)
        {
            return;
        }

        var method = await dbContext.DeliveryMethods
            .AsNoTracking()
            .Include(m => m.Packagings)
            .ThenInclude(line => line.Ingredient)
            .FirstOrDefaultAsync(m => m.Id == methodId, cancellationToken);

        if (method is null || method.Packagings.Count == 0)
        {
            order.SetPackagingDeducted(false);
            return;
        }

        var ingredientIds = method.Packagings.Select(line => line.IngredientId).ToList();
        var stocks = await dbContext.InventoryStocks
            .Where(stock => ingredientIds.Contains(stock.IngredientId))
            .ToListAsync(cancellationToken);

        var newMovements = new List<StockMovement>();
        var totalItemQuantity = order.Lines.Sum(l => l.Quantity);

        foreach (var line in method.Packagings)
        {
            var stock = stocks.FirstOrDefault(s => s.IngredientId == line.IngredientId);
            if (stock is null)
            {
                continue;
            }

            var qty = line.ResolveQuantity(totalItemQuantity);
            var movement = stock.Restore(
                qty,
                method.PersianName,
                note: $"بازگشت بسته‌بندی تحویل — {method.PersianName}",
                orderId: order.Id);
            await InventoryLotAllocator.RestoreAsync(dbContext, line.IngredientId, qty, cancellationToken);
            newMovements.Add(movement);
        }

        if (newMovements.Count > 0)
        {
            dbContext.StockMovements.AddRange(newMovements);
        }

        order.SetPackagingDeducted(false);
    }
}
