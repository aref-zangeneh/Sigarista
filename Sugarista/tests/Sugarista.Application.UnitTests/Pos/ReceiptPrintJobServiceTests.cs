using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Sugarista.Domain.Entities;
using Sugarista.Infrastructure.Data;
using Sugarista.Infrastructure.Printing;

namespace Sugarista.Application.UnitTests.Pos;

public class ReceiptPrintJobServiceTests
{
    private static ApplicationDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"print-jobs-{Guid.NewGuid():N}", new InMemoryDatabaseRoot())
            .Options;
        return new ApplicationDbContext(options);
    }

    [Fact]
    public async Task EnqueueOrderReceipts_IdempotentByDefault_ForceReprintSupportsSelectiveCopiesAndComplimentaryPayload()
    {
        await using var db = CreateDb();
        db.SiteSettings.Add(new Domain.Entities.SiteSettings { CafeName = "شوگریستا" });

        var order = Order.CreatePosDraft(
            trackingCode: "POS-9001",
            customerName: "سارا",
            customerPhone: "09121112233",
            note: null,
            totalAmount: 100_000m,
            serviceType: PosServiceType.DineIn,
            salonTableId: null,
            tableSessionId: null,
            servedByAdminUserId: null);
        order.AddLine(new OrderLine(
            order.Id,
            Guid.NewGuid(),
            "اسپرسو",
            "Espresso",
            null,
            null,
            1,
            100_000m,
            []));
        order.AddLine(new OrderLine(
            order.Id,
            Guid.NewGuid(),
            "کیک هویج",
            "Carrot Cake",
            null,
            null,
            1,
            0m,
            [],
            isComplimentary: true,
            complimentaryReason: "هدیه مهمان",
            originalUnitPrice: 180_000m));
        order.PayAtPos(PosPaymentMethod.Card);

        db.Orders.Add(order);
        await db.SaveChangesAsync();

        var service = new ReceiptPrintJobService(db, NullLogger<ReceiptPrintJobService>.Instance);

        // 1. Initial automatic enqueue creates Customer + Barista
        var first = await service.EnqueueOrderReceiptsAsync(order, copies: null, forceReprint: false);
        Assert.False(first.SkippedBecauseAlreadyQueued);
        Assert.Equal(2, first.JobIds.Count);

        // 2. Duplicate automatic enqueue is skipped (idempotent)
        var duplicate = await service.EnqueueOrderReceiptsAsync(order, copies: null, forceReprint: false);
        Assert.True(duplicate.SkippedBecauseAlreadyQueued);
        Assert.Empty(duplicate.JobIds);

        // 3. Explicit 1-click reprint for ONLY Barista creates 1 fresh Pending job immediately
        var baristaReprint = await service.EnqueueOrderReceiptsAsync(
            order,
            copies: [PrintJobCopyType.Barista],
            forceReprint: true);
        Assert.False(baristaReprint.SkippedBecauseAlreadyQueued);
        Assert.Single(baristaReprint.JobIds);
        Assert.Equal(["barista"], baristaReprint.Copies);

        // 4. Explicit 1-click reprint for ONLY Customer creates 1 fresh Pending job immediately
        var customerReprint = await service.EnqueueOrderReceiptsAsync(
            order,
            copies: [PrintJobCopyType.Customer],
            forceReprint: true);
        Assert.False(customerReprint.SkippedBecauseAlreadyQueued);
        Assert.Single(customerReprint.JobIds);
        Assert.Equal(["customer"], customerReprint.Copies);

        var allJobs = await db.PrintJobs.Where(j => j.OrderId == order.Id).ToListAsync();
        Assert.Equal(4, allJobs.Count);

        // Verify complimentary fields are embedded in the Customer receipt payload
        var customerJob = allJobs.First(j => j.CopyType == PrintJobCopyType.Customer);
        using var doc = JsonDocument.Parse(customerJob.PayloadJson);
        var items = doc.RootElement.GetProperty("items");
        var cakeItem = items.EnumerateArray().Single(i => i.GetProperty("name").GetString() == "کیک هویج");
        Assert.True(cakeItem.GetProperty("isComplimentary").GetBoolean());
        Assert.Equal("هدیه مهمان", cakeItem.GetProperty("complimentaryReason").GetString());
        Assert.Equal("رایگان (۰)", cakeItem.GetProperty("totalLabel").GetString());
    }

    [Fact]
    public void PrintAgentStatusTracker_TracksOnlineStateAndPrinterName()
    {
        var tracker = new PrintAgentStatusTracker();
        var initial = tracker.GetSnapshot();
        Assert.False(initial.IsOnline);
        Assert.Null(initial.LastSeenAt);

        tracker.RecordHeartbeat("GA-E200I");
        var active = tracker.GetSnapshot();
        Assert.True(active.IsOnline);
        Assert.NotNull(active.LastSeenAt);
        Assert.Equal("GA-E200I", active.PrinterName);
    }
}
