using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sugarista.Domain.Entities;

namespace Sugarista.Infrastructure.Data.Configurations;

public class HrKpiDefinitionConfiguration : IEntityTypeConfiguration<HrKpiDefinition>
{
    public void Configure(EntityTypeBuilder<HrKpiDefinition> builder)
    {
        builder.Property(definition => definition.Title)
            .HasMaxLength(160)
            .IsRequired();

        builder.Property(definition => definition.Description)
            .HasMaxLength(800);

        builder.Property(definition => definition.Unit)
            .HasMaxLength(50);

        builder.Property(definition => definition.Kind)
            .IsRequired();

        builder.Property(definition => definition.TargetValue)
            .HasPrecision(18, 2);

        builder.HasIndex(definition => definition.IsActive);
        builder.HasIndex(definition => definition.Kind);
    }
}
