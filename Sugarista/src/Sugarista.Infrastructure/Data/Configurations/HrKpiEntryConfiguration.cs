using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sugarista.Domain.Entities;

namespace Sugarista.Infrastructure.Data.Configurations;

public class HrKpiEntryConfiguration : IEntityTypeConfiguration<HrKpiEntry>
{
    public void Configure(EntityTypeBuilder<HrKpiEntry> builder)
    {
        builder.Property(entry => entry.Amount)
            .HasPrecision(18, 2);

        builder.Property(entry => entry.Note)
            .HasMaxLength(800);

        builder.HasIndex(entry => new { entry.EmployeeId, entry.PeriodYear, entry.PeriodMonth });
        builder.HasIndex(entry => entry.DefinitionId);

        builder.HasOne(entry => entry.Definition)
            .WithMany(definition => definition.Entries)
            .HasForeignKey(entry => entry.DefinitionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(entry => entry.Employee)
            .WithMany()
            .HasForeignKey(entry => entry.EmployeeId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
