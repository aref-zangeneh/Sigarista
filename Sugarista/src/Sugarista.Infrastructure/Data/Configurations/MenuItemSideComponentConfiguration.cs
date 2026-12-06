using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sugarista.Domain.Entities;

namespace Sugarista.Infrastructure.Data.Configurations;

public sealed class MenuItemSideComponentConfiguration : IEntityTypeConfiguration<MenuItemSideComponent>
{
    public void Configure(EntityTypeBuilder<MenuItemSideComponent> builder)
    {
        builder.ToTable("MenuItemSideComponents");
        builder.Property(x => x.Quantity).HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.Note).HasMaxLength(300);

        builder.HasOne(x => x.MenuItem)
            .WithMany()
            .HasForeignKey(x => x.MenuItemId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.ComponentMenuItem)
            .WithMany()
            .HasForeignKey(x => x.ComponentMenuItemId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Ingredient)
            .WithMany()
            .HasForeignKey(x => x.IngredientId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.MenuItemId);
        builder.HasIndex(x => x.ComponentMenuItemId);
        builder.HasIndex(x => x.IngredientId);
    }
}
