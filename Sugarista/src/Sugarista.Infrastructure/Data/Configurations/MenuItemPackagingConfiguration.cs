using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sugarista.Domain.Entities;

namespace Sugarista.Infrastructure.Data.Configurations;

public class MenuItemPackagingConfiguration : IEntityTypeConfiguration<MenuItemPackaging>
{
    public void Configure(EntityTypeBuilder<MenuItemPackaging> builder)
    {
        builder.ToTable("MenuItemPackagings");

        builder.Property(x => x.Quantity)
            .HasPrecision(18, 4)
            .IsRequired();

        builder.Property(x => x.Note)
            .HasMaxLength(300);

        builder.Property(x => x.CustomerPriceOverride)
            .HasPrecision(18, 2);

        builder.Property(x => x.IsChargeable)
            .HasDefaultValue(true);

        builder.Property(x => x.IsDefault)
            .HasDefaultValue(true);

        builder.Property(x => x.IsActive)
            .HasDefaultValue(true);

        builder.Property(x => x.ApplyOnTakeAwayOnly)
            .HasDefaultValue(true);

        builder.Property(x => x.VariantSizeKey)
            .HasMaxLength(32);

        builder.HasOne(x => x.MenuItem)
            .WithMany()
            .HasForeignKey(x => x.MenuItemId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Ingredient)
            .WithMany()
            .HasForeignKey(x => x.IngredientId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.MenuItemOption)
            .WithMany()
            .HasForeignKey(x => x.MenuItemOptionId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(x => new { x.MenuItemId, x.IngredientId });
        builder.HasIndex(x => x.MenuItemId);
        builder.HasIndex(x => x.MenuItemOptionId);
    }
}
