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

        builder.HasOne(x => x.MenuItem)
            .WithMany()
            .HasForeignKey(x => x.MenuItemId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Ingredient)
            .WithMany()
            .HasForeignKey(x => x.IngredientId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.MenuItemId, x.IngredientId }).IsUnique();
        builder.HasIndex(x => x.MenuItemId);
    }
}
