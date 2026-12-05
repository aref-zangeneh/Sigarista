using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Inventory.Services;
using Sugarista.Domain.Entities;

namespace Sugarista.Application.Packaging.Services;

/// <summary>
/// Idempotent inventory deduction &amp; restoration for Smart OrderPackagings.
/// Respects PackagingCatalogProfile.InventoryTrackingEnabled and records OrderPackagingAuditLog entries.
/// </summary>
public static class SmartPackagingInventoryService
{
    public const string SmartPackagingMovementLabel = "بسته‌بندی هوشمند سفارش";

    public static async Task DeductForOrderAsync(
        IApplicationDbContext dbContext,
        Guid orderId,
        string? changedBy = null,
        CancellationToken cancellationToken = default)
    {
        var lines = await dbContext.OrderPackagings
            .Where(x => x.OrderId == orderId && !x.InventoryDeducted)
            .ToListAsync(cancellationToken);

        var activeLines = lines.Where(x => x.IsActiveInOrder).ToList();
        if (activeLines.Count == 0)
        {
            return;
        }

        var ingredientIds = activeLines.Select(x => x.IngredientId).Distinct().ToList();
        var profiles = await dbContext.PackagingCatalogProfiles
            .AsNoTracking()
            .Where(p => ingredientIds.Contains(p.IngredientId))
            .ToDictionaryAsync(p => p.IngredientId, cancellationToken);

        var stocks = await dbContext.InventoryStocks
            .Where(s => ingredientIds.Contains(s.IngredientId))
            .ToDictionaryAsync(s => s.IngredientId, cancellationToken);

        foreach (var line in activeLines)
        {
            var trackingEnabled = !profiles.TryGetValue(line.IngredientId, out var profile) || profile.InventoryTrackingEnabled;
            if (!trackingEnabled)
            {
                line.MarkInventoryDeducted(true);
                continue;
            }

            if (stocks.TryGetValue(line.IngredientId, out var stock))
            {
                var movement = stock.DeductForPackaging(line.Quantity, SmartPackagingMovementLabel, orderId);
                await InventoryLotAllocator.DeductAsync(dbContext, line.IngredientId, line.Quantity, cancellationToken);
                dbContext.StockMovements.Add(movement);
            }

            line.MarkInventoryDeducted(true);
            dbContext.OrderPackagingAuditLogs.Add(new OrderPackagingAuditLog(
                orderId: orderId,
                ingredientId: line.IngredientId,
                packagingName: line.PackagingNameSnapshot,
                action: "InventoryDeducted",
                oldQuantity: null,
                newQuantity: line.Quantity,
                oldPrice: null,
                newPrice: line.UnitCostSnapshot,
                source: "System",
                changedBy: changedBy,
                reason: "کسر خودکار موجودی بسته‌بندی در زمان نهایی‌شدن سفارش"));
        }
    }

    public static async Task RestoreForOrderAsync(
        IApplicationDbContext dbContext,
        Guid orderId,
        string? changedBy = null,
        CancellationToken cancellationToken = default)
    {
        var deductedLines = await dbContext.OrderPackagings
            .Where(x => x.OrderId == orderId && x.InventoryDeducted)
            .ToListAsync(cancellationToken);

        if (deductedLines.Count == 0)
        {
            return;
        }

        var ingredientIds = deductedLines.Select(x => x.IngredientId).Distinct().ToList();
        var profiles = await dbContext.PackagingCatalogProfiles
            .AsNoTracking()
            .Where(p => ingredientIds.Contains(p.IngredientId))
            .ToDictionaryAsync(p => p.IngredientId, cancellationToken);

        var stocks = await dbContext.InventoryStocks
            .Where(s => ingredientIds.Contains(s.IngredientId))
            .ToDictionaryAsync(s => s.IngredientId, cancellationToken);

        foreach (var line in deductedLines)
        {
            var trackingEnabled = !profiles.TryGetValue(line.IngredientId, out var profile) || profile.InventoryTrackingEnabled;
            if (trackingEnabled && line.Quantity > 0m && stocks.TryGetValue(line.IngredientId, out var stock))
            {
                var restoreMovement = stock.Restore(
                    line.Quantity,
                    SmartPackagingMovementLabel,
                    note: $"بازگشت {SmartPackagingMovementLabel}",
                    orderId: orderId);
                await InventoryLotAllocator.RestoreAsync(dbContext, line.IngredientId, line.Quantity, cancellationToken);
                dbContext.StockMovements.Add(restoreMovement);
            }

            line.MarkInventoryDeducted(false);
            dbContext.OrderPackagingAuditLogs.Add(new OrderPackagingAuditLog(
                orderId: orderId,
                ingredientId: line.IngredientId,
                packagingName: line.PackagingNameSnapshot,
                action: "InventoryRestored",
                oldQuantity: line.Quantity,
                newQuantity: 0m,
                oldPrice: line.UnitCostSnapshot,
                newPrice: null,
                source: "System",
                changedBy: changedBy,
                reason: "بازگشت موجودی بسته‌بندی به‌دلیل لغو سفارش"));
        }
    }
}
