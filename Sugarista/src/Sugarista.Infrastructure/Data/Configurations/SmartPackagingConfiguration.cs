using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sugarista.Domain.Entities;

namespace Sugarista.Infrastructure.Data.Configurations;

public sealed class PackagingCatalogProfileConfiguration : IEntityTypeConfiguration<PackagingCatalogProfile>
{
    public void Configure(EntityTypeBuilder<PackagingCatalogProfile> builder)
    {
        builder.ToTable("PackagingCatalogProfiles");
        builder.Property(x => x.Code).HasMaxLength(64).IsRequired();
        builder.Property(x => x.CustomerPrice).HasPrecision(18, 2);
        builder.Property(x => x.Category).HasMaxLength(80);
        builder.Property(x => x.Description).HasMaxLength(500);

        builder.HasIndex(x => x.IngredientId).IsUnique();
        builder.HasIndex(x => x.Code).IsUnique();

        builder.HasOne(x => x.Ingredient)
            .WithOne()
            .HasForeignKey<PackagingCatalogProfile>(x => x.IngredientId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PackagingRuleConfiguration : IEntityTypeConfiguration<PackagingRule>
{
    public void Configure(EntityTypeBuilder<PackagingRule> builder)
    {
        builder.ToTable("PackagingRules");
        builder.Property(x => x.Name).HasMaxLength(160).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(500);
        builder.Property(x => x.ConditionsJson).HasMaxLength(4000).IsRequired();
        builder.Property(x => x.ActionsJson).HasMaxLength(4000).IsRequired();

        builder.HasIndex(x => new { x.IsActive, x.Priority });
    }
}

public sealed class OrderPackagingConfiguration : IEntityTypeConfiguration<OrderPackaging>
{
    public void Configure(EntityTypeBuilder<OrderPackaging> builder)
    {
        builder.ToTable("OrderPackagings");
        builder.Property(x => x.PackagingNameSnapshot).HasMaxLength(200).IsRequired();
        builder.Property(x => x.PackagingCodeSnapshot).HasMaxLength(64);
        builder.Property(x => x.SuggestedQuantity).HasPrecision(18, 4);
        builder.Property(x => x.Quantity).HasPrecision(18, 4);
        builder.Property(x => x.UnitCostSnapshot).HasPrecision(18, 2);
        builder.Property(x => x.UnitCustomerPriceSnapshot).HasPrecision(18, 2);
        builder.Property(x => x.TotalCost).HasPrecision(18, 2);
        builder.Property(x => x.TotalCustomerCharge).HasPrecision(18, 2);
        builder.Property(x => x.SourceReason).HasMaxLength(300);
        builder.Property(x => x.Note).HasMaxLength(400);

        builder.HasIndex(x => x.OrderId);
        builder.HasIndex(x => new { x.OrderId, x.IngredientId, x.Scope });
        builder.HasIndex(x => x.IngredientId);

        builder.HasOne(x => x.Order)
            .WithMany()
            .HasForeignKey(x => x.OrderId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Ingredient)
            .WithMany()
            .HasForeignKey(x => x.IngredientId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class OrderPackagingAuditLogConfiguration : IEntityTypeConfiguration<OrderPackagingAuditLog>
{
    public void Configure(EntityTypeBuilder<OrderPackagingAuditLog> builder)
    {
        builder.ToTable("OrderPackagingAuditLogs");
        builder.Property(x => x.PackagingName).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Action).HasMaxLength(64).IsRequired();
        builder.Property(x => x.OldQuantity).HasPrecision(18, 4);
        builder.Property(x => x.NewQuantity).HasPrecision(18, 4);
        builder.Property(x => x.OldPrice).HasPrecision(18, 2);
        builder.Property(x => x.NewPrice).HasPrecision(18, 2);
        builder.Property(x => x.Source).HasMaxLength(40).IsRequired();
        builder.Property(x => x.ChangedBy).HasMaxLength(160);
        builder.Property(x => x.Reason).HasMaxLength(500);

        builder.HasIndex(x => new { x.OrderId, x.ChangedAt });
        builder.HasIndex(x => x.ChangedAt);
    }
}
