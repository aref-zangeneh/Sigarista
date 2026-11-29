using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sugarista.Domain.Entities;

namespace Sugarista.Infrastructure.Data.Configurations;

public sealed class SupplierProposalConfiguration : IEntityTypeConfiguration<SupplierProposal>
{
    public void Configure(EntityTypeBuilder<SupplierProposal> builder)
    {
        builder.ToTable("SupplierProposals");
        builder.Property(x => x.TrackingCode).HasMaxLength(32).IsRequired();
        builder.Property(x => x.CompanyOrBrandName).HasMaxLength(200).IsRequired();
        builder.Property(x => x.ContactName).HasMaxLength(160).IsRequired();
        builder.Property(x => x.PhoneNumber).HasMaxLength(40).IsRequired();
        builder.Property(x => x.SecondaryPhone).HasMaxLength(40);
        builder.Property(x => x.Email).HasMaxLength(180);
        builder.Property(x => x.City).HasMaxLength(100);
        builder.Property(x => x.WebsiteOrInstagram).HasMaxLength(300);
        builder.Property(x => x.ProductCategory).HasMaxLength(120).IsRequired();
        builder.Property(x => x.ProductTitle).HasMaxLength(240).IsRequired();
        builder.Property(x => x.ProductPresentation).HasMaxLength(4000).IsRequired();
        builder.Property(x => x.PriceRangeOrUnitPrice).HasMaxLength(300);
        builder.Property(x => x.MinimumOrderQuantity).HasMaxLength(200);
        builder.Property(x => x.DeliveryTerms).HasMaxLength(500);
        builder.Property(x => x.CatalogOrSampleLink).HasMaxLength(600);
        builder.Property(x => x.AdminNotes).HasMaxLength(2000);

        builder.HasIndex(x => x.TrackingCode).IsUnique();
        builder.HasIndex(x => new { x.Status, x.CreatedAt });
        builder.HasIndex(x => x.PhoneNumber);
    }
}
