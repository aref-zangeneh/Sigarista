using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sugarista.Domain.Entities;

namespace Sugarista.Infrastructure.Data.Configurations;

public class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.Property(o => o.TrackingCode)
            .HasMaxLength(20)
            .IsRequired();

        builder.HasIndex(o => o.TrackingCode).IsUnique();

        builder.Property(o => o.CustomerName)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(o => o.CustomerPhone)
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(o => o.Note)
            .HasMaxLength(500);

        builder.Property(o => o.ManagerNote)
            .HasMaxLength(1000);

        builder.Property(o => o.Status)
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(o => o.FulfillmentStatus)
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(o => o.TotalAmount)
            .HasColumnType("numeric(18,2)");

        builder.Property(o => o.DeliveryFee)
            .HasColumnType("numeric(18,2)");

        builder.Property(o => o.ShippingAddressSnapshotJson)
            .HasColumnType("text");

        builder.Property(o => o.BillingAddressSnapshotJson)
            .HasColumnType("text");

        builder.Property(o => o.BillingSameAsShipping)
            .HasDefaultValue(true)
            .IsRequired();

        builder.Property(o => o.DeliveryDistanceKm)
            .HasColumnType("numeric(8,2)");

        builder.Property(o => o.DeliveryZoneLabel)
            .HasMaxLength(160);

        builder.Property(o => o.TaxTotal)
            .HasColumnType("numeric(18,2)");

        builder.Property(o => o.AmountPaid)
            .HasColumnType("numeric(18,2)");

        builder.Property(o => o.DiscountTotal)
            .HasColumnType("numeric(18,2)");

        builder.Property(o => o.ManualDiscountType)
            .HasConversion<string>()
            .HasMaxLength(20);

        builder.Property(o => o.ManualDiscountValue)
            .HasColumnType("numeric(18,2)");

        builder.Property(o => o.ManualDiscountAmount)
            .HasColumnType("numeric(18,2)")
            .HasDefaultValue(0m)
            .IsRequired();

        builder.Property(o => o.ManualDiscountReason)
            .HasMaxLength(300);

        builder.Property(o => o.ManualDiscountAppliedBy)
            .HasMaxLength(150);

        builder.Property(o => o.SplitBillMode)
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(o => o.PaymentAuthority)
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(o => o.IdempotencyKey)
            .HasMaxLength(100);

        builder.HasIndex(o => o.IdempotencyKey)
            .IsUnique()
            .HasFilter("\"IdempotencyKey\" IS NOT NULL");

        builder.HasIndex(o => o.DeliveryAt);

        builder.Property(o => o.Channel)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(o => o.ServiceType)
            .HasConversion<string>()
            .HasMaxLength(20);

        builder.Property(o => o.PaymentMethod)
            .HasConversion<string>()
            .HasMaxLength(20);

        builder.Property(o => o.OrderKind)
            .HasConversion<string>()
            .HasMaxLength(30)
            .HasDefaultValue(OrderKind.Standard)
            .IsRequired();

        builder.Property(o => o.ComplimentaryReason)
            .HasMaxLength(300);

        builder.Property(o => o.IsExcludedFromAccounting)
            .HasDefaultValue(false)
            .IsRequired();

        builder.Property(o => o.ExcludedFromAccountingReason)
            .HasMaxLength(300);

        builder.HasIndex(o => o.OrderKind);
        builder.HasIndex(o => o.IsExcludedFromAccounting);

        builder.HasOne(o => o.SalonTable)
            .WithMany()
            .HasForeignKey(o => o.SalonTableId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(o => o.TableSession)
            .WithMany()
            .HasForeignKey(o => o.TableSessionId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(o => o.DeliveryMethod)
            .WithMany()
            .HasForeignKey(o => o.DeliveryMethodId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(o => o.Channel);
        builder.HasIndex(o => o.SalonTableId);
        builder.HasIndex(o => o.DeliveryMethodId);
        builder.HasIndex(o => o.TableSessionId);
        builder.HasIndex(o => o.Status);

        builder.Property(o => o.IsSplitBill)
            .IsRequired();

        builder.HasIndex(o => o.IsSplitBill);

        builder.HasIndex(o => o.PaymentAuthority);

        builder.HasIndex(o => o.CreatedAt);

        builder.HasIndex(o => o.FulfillmentStatus);
    }
}
