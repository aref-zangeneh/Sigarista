using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sugarista.Domain.Entities;

namespace Sugarista.Infrastructure.Data.Configurations;

public class MenuItemConfiguration : IEntityTypeConfiguration<MenuItem>
{
    public void Configure(EntityTypeBuilder<MenuItem> builder)
    {
        builder.Property(item => item.Name)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(item => item.PersianName)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(item => item.EnglishName)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(item => item.Description)
            .HasMaxLength(1000)
            .IsRequired();

        builder.Property(item => item.RecipeDescription)
            .HasMaxLength(4000);

        builder.Property(item => item.ImageUrl)
            .HasMaxLength(1000);

        builder.Property(item => item.GalleryImageUrls)
            .HasColumnType("text[]");

        builder.Property(item => item.Badge)
            .HasMaxLength(100);

        builder.Property(item => item.Price)
            .HasColumnType("numeric(18,2)");

        builder.Property(item => item.PurchasePrice)
            .HasColumnType("numeric(18,2)");

        builder.Property(item => item.SpecialOfferPrice)
            .HasColumnType("numeric(18,2)");

        builder.Property(item => item.SmallPrice)
            .HasColumnType("numeric(18,2)");

        builder.Property(item => item.SmallSpecialOfferPrice)
            .HasColumnType("numeric(18,2)");

        builder.Property(item => item.MediumPrice)
            .HasColumnType("numeric(18,2)");

        builder.Property(item => item.MediumSpecialOfferPrice)
            .HasColumnType("numeric(18,2)");

        builder.Property(item => item.LargePrice)
            .HasColumnType("numeric(18,2)");

        builder.Property(item => item.LargeSpecialOfferPrice)
            .HasColumnType("numeric(18,2)");

        builder.Property(item => item.TaxPercent)
            .HasPrecision(5, 2);

        builder.Property(item => item.MarkupPercent)
            .HasPrecision(5, 2);

        builder.Property(item => item.Volume)
            .HasMaxLength(100);

        builder.Property(item => item.SmallVolume)
            .HasMaxLength(100);

        builder.Property(item => item.SmallName)
            .HasMaxLength(60);

        builder.Property(item => item.MediumVolume)
            .HasMaxLength(100);

        builder.Property(item => item.MediumName)
            .HasMaxLength(60);

        builder.Property(item => item.LargeVolume)
            .HasMaxLength(100);

        builder.Property(item => item.LargeName)
            .HasMaxLength(60);

        builder.Property(item => item.Accent)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(item => item.ShortLabel)
            .HasMaxLength(10)
            .IsRequired();

        builder.Property(item => item.Tags)
            .HasColumnType("text[]");

        builder.Property(item => item.IsBundle)
            .HasDefaultValue(false)
            .IsRequired();

        builder.Property(item => item.ShowInPublicMenu)
            .HasDefaultValue(true)
            .IsRequired();

        builder.HasIndex(item => item.IsBundle);

        builder.Property(item => item.Allergens)
            .HasColumnType("text[]");
    }
}
