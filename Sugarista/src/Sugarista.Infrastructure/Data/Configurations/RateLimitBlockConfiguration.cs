using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sugarista.Domain.Entities;

namespace Sugarista.Infrastructure.Data.Configurations;

public class RateLimitBlockConfiguration : IEntityTypeConfiguration<RateLimitBlock>
{
    public void Configure(EntityTypeBuilder<RateLimitBlock> builder)
    {
        builder.ToTable("RateLimitBlocks");

        builder.HasKey(block => block.Id);

        builder.Property(block => block.ClientKey)
            .HasMaxLength(160)
            .IsRequired();

        builder.HasIndex(block => block.ClientKey)
            .IsUnique();

        builder.Property(block => block.SubjectLabel)
            .HasMaxLength(160);

        builder.Property(block => block.PolicyName)
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(block => block.LastPath)
            .HasMaxLength(200);

        builder.Property(block => block.Reason)
            .HasMaxLength(500);

        builder.HasIndex(block => new { block.IsPermanent, block.BlockedUntilUtc });
    }
}
