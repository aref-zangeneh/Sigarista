using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sugarista.Domain.Entities;

namespace Sugarista.Infrastructure.Data.Configurations;

public class CustomerAddressConfiguration : IEntityTypeConfiguration<CustomerAddress>
{
    public void Configure(EntityTypeBuilder<CustomerAddress> builder)
    {
        builder.Property(a => a.Title).HasMaxLength(80).IsRequired();
        builder.Property(a => a.AddressKind).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(a => a.RecipientName).HasMaxLength(200).IsRequired();
        builder.Property(a => a.RecipientPhone).HasMaxLength(30).IsRequired();
        builder.Property(a => a.Province).HasMaxLength(80).HasDefaultValue("تهران").IsRequired();
        builder.Property(a => a.City).HasMaxLength(80).HasDefaultValue("تهران").IsRequired();
        builder.Property(a => a.Neighborhood).HasMaxLength(120);
        builder.Property(a => a.FormattedAddress).HasMaxLength(600).IsRequired();
        builder.Property(a => a.Plaque).HasMaxLength(40);
        builder.Property(a => a.Unit).HasMaxLength(40);
        builder.Property(a => a.PostalCode).HasMaxLength(20);
        builder.Property(a => a.Notes).HasMaxLength(300);
        builder.Property(a => a.IsActive).HasDefaultValue(true).IsRequired();

        builder.HasOne(a => a.Customer)
            .WithMany(c => c.Addresses)
            .HasForeignKey(a => a.CustomerId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(a => new { a.CustomerId, a.IsActive });
        builder.HasIndex(a => new { a.CustomerId, a.IsDefaultShipping });
        builder.HasIndex(a => new { a.CustomerId, a.IsDefaultBilling });
    }
}
