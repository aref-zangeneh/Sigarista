using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sugarista.Domain.Entities;

namespace Sugarista.Infrastructure.Data.Configurations;

public sealed class ExternalOrderSourceConfiguration : IEntityTypeConfiguration<ExternalOrderSource>
{
    public void Configure(EntityTypeBuilder<ExternalOrderSource> builder)
    {
        builder.ToTable("ExternalOrderSources");
        builder.Property(x => x.Name).HasMaxLength(120).IsRequired();
        builder.Property(x => x.Slug).HasMaxLength(120).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(500);
        builder.Property(x => x.ThemeColor).HasMaxLength(16).IsRequired();
        builder.Property(x => x.CommissionPercent).HasPrecision(18, 2);
        builder.Property(x => x.FixedFeePerOrder).HasPrecision(18, 2);
        builder.Property(x => x.TaxPercent).HasPrecision(18, 2);
        builder.Property(x => x.DefaultPackagingFee).HasPrecision(18, 2);

        builder.HasIndex(x => x.Slug).IsUnique();
        builder.HasIndex(x => new { x.IsActive, x.DisplayOrder });

        builder.HasMany(x => x.Items)
            .WithOne(x => x.Source)
            .HasForeignKey(x => x.SourceId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(x => x.Orders)
            .WithOne(x => x.Source)
            .HasForeignKey(x => x.SourceId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(x => x.Settlements)
            .WithOne(x => x.Source)
            .HasForeignKey(x => x.SourceId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ExternalOrderSourceItemConfiguration : IEntityTypeConfiguration<ExternalOrderSourceItem>
{
    public void Configure(EntityTypeBuilder<ExternalOrderSourceItem> builder)
    {
        builder.ToTable("ExternalOrderSourceItems");
        builder.Property(x => x.SourcePrice).HasPrecision(18, 2);
        builder.Property(x => x.CustomName).HasMaxLength(200);

        builder.HasIndex(x => new { x.SourceId, x.MenuItemId }).IsUnique();
        builder.HasIndex(x => new { x.SourceId, x.DisplayOrder });

        builder.HasOne(x => x.MenuItem)
            .WithMany()
            .HasForeignKey(x => x.MenuItemId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ExternalOrderConfiguration : IEntityTypeConfiguration<ExternalOrder>
{
    public void Configure(EntityTypeBuilder<ExternalOrder> builder)
    {
        builder.ToTable("ExternalOrders");
        builder.Property(x => x.ExternalReferenceCode).HasMaxLength(100);
        builder.Property(x => x.CustomerName).HasMaxLength(160);
        builder.Property(x => x.CustomerPhone).HasMaxLength(40);
        builder.Property(x => x.Note).HasMaxLength(1000);

        builder.Property(x => x.SubtotalAmount).HasPrecision(18, 2);
        builder.Property(x => x.PackagingFee).HasPrecision(18, 2);
        builder.Property(x => x.DiscountAmount).HasPrecision(18, 2);
        builder.Property(x => x.GrossAmount).HasPrecision(18, 2);
        builder.Property(x => x.CommissionPercentSnapshot).HasPrecision(18, 2);
        builder.Property(x => x.CommissionAmount).HasPrecision(18, 2);
        builder.Property(x => x.FixedFeeAmount).HasPrecision(18, 2);
        builder.Property(x => x.TaxAmount).HasPrecision(18, 2);
        builder.Property(x => x.NetReceivableAmount).HasPrecision(18, 2);
        builder.Property(x => x.TotalCogs).HasPrecision(18, 2);
        builder.Property(x => x.NetProfitAmount).HasPrecision(18, 2);

        builder.HasIndex(x => new { x.SourceId, x.OrderedAt });
        builder.HasIndex(x => x.OrderedAt);
        builder.HasIndex(x => x.ExternalReferenceCode);

        builder.HasMany(x => x.Lines)
            .WithOne(x => x.ExternalOrder)
            .HasForeignKey(x => x.ExternalOrderId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ExternalOrderLineConfiguration : IEntityTypeConfiguration<ExternalOrderLine>
{
    public void Configure(EntityTypeBuilder<ExternalOrderLine> builder)
    {
        builder.ToTable("ExternalOrderLines");
        builder.Property(x => x.ItemName).HasMaxLength(220).IsRequired();
        builder.Property(x => x.UnitPrice).HasPrecision(18, 2);
        builder.Property(x => x.LineTotal).HasPrecision(18, 2);
        builder.Property(x => x.UnitCogs).HasPrecision(18, 2);
        builder.Property(x => x.LineCogs).HasPrecision(18, 2);

        builder.HasOne(x => x.MenuItem)
            .WithMany()
            .HasForeignKey(x => x.MenuItemId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}

public sealed class ExternalSourceSettlementConfiguration : IEntityTypeConfiguration<ExternalSourceSettlement>
{
    public void Configure(EntityTypeBuilder<ExternalSourceSettlement> builder)
    {
        builder.ToTable("ExternalSourceSettlements");
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.ReferenceCode).HasMaxLength(120);
        builder.Property(x => x.Note).HasMaxLength(600);

        builder.HasIndex(x => new { x.SourceId, x.SettledAt });
    }
}
