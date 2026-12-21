using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sugarista.Domain.Entities;

namespace Sugarista.Infrastructure.Data.Configurations;

public sealed class KpiRuleConfiguration : IEntityTypeConfiguration<KpiRule>
{
    public void Configure(EntityTypeBuilder<KpiRule> builder)
    {
        builder.ToTable("KpiRules");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Title).HasMaxLength(200).IsRequired();
        builder.Property(x => x.AmountImpact).HasPrecision(18, 2);
        builder.HasIndex(x => new { x.IsActive, x.Category });
    }
}

public sealed class KpiSettingsConfiguration : IEntityTypeConfiguration<KpiSettings>
{
    public void Configure(EntityTypeBuilder<KpiSettings> builder)
    {
        builder.ToTable("KpiSettings");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.KpiBonusPoolPercent).HasPrecision(6, 2);
        builder.Property(x => x.KpiBonusPoolFixedAmount).HasPrecision(18, 2);
        builder.Property(x => x.MaxPenaltyCapPercent).HasPrecision(6, 2);
        builder.Property(x => x.AllowedWastePercent).HasPrecision(6, 2);
        builder.Property(x => x.LatePenaltyAmount).HasPrecision(18, 2);
        builder.Property(x => x.MonthlySalesTarget).HasPrecision(18, 2);
        builder.Property(x => x.SalesExcessBonusPercent).HasPrecision(6, 2);
        builder.Property(x => x.UpsellCommissionPercent).HasPrecision(6, 2);
        builder.Property(x => x.UpsellCategoryIdsJson).HasMaxLength(2000).IsRequired();
    }
}

public sealed class KpiLogEntryConfiguration : IEntityTypeConfiguration<KpiLogEntry>
{
    public void Configure(EntityTypeBuilder<KpiLogEntry> builder)
    {
        builder.ToTable("KpiLogEntries");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Title).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Reason).HasMaxLength(1000).IsRequired();
        builder.Property(x => x.AttachmentUrl).HasMaxLength(500);
        builder.Property(x => x.ReferenceKey).HasMaxLength(160);
        builder.Property(x => x.RecordedByName).HasMaxLength(120).IsRequired();
        builder.Property(x => x.OverrideReason).HasMaxLength(500);
        builder.Property(x => x.OverriddenByName).HasMaxLength(120);
        builder.Property(x => x.AmountImpact).HasPrecision(18, 2);

        builder.HasIndex(x => new { x.EmployeeId, x.OccurredDate });
        builder.HasIndex(x => x.ReferenceKey);

        builder.HasOne(x => x.Employee)
            .WithMany()
            .HasForeignKey(x => x.EmployeeId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ShiftChecklistLogConfiguration : IEntityTypeConfiguration<ShiftChecklistLog>
{
    public void Configure(EntityTypeBuilder<ShiftChecklistLog> builder)
    {
        builder.ToTable("ShiftChecklistLogs");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.ItemsJson).HasMaxLength(4000).IsRequired();
        builder.Property(x => x.PhotoUrl).HasMaxLength(500);
        builder.Property(x => x.Note).HasMaxLength(600);

        builder.HasIndex(x => new { x.EmployeeId, x.WorkDate, x.ChecklistType }).IsUnique();

        builder.HasOne(x => x.Employee)
            .WithMany()
            .HasForeignKey(x => x.EmployeeId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class DailyWasteLogConfiguration : IEntityTypeConfiguration<DailyWasteLog>
{
    public void Configure(EntityTypeBuilder<DailyWasteLog> builder)
    {
        builder.ToTable("DailyWasteLogs");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Quantity).HasPrecision(18, 3);
        builder.Property(x => x.Unit).HasMaxLength(40).IsRequired();
        builder.Property(x => x.EstimatedCost).HasPrecision(18, 2);
        builder.Property(x => x.Reason).HasMaxLength(600).IsRequired();
        builder.Property(x => x.RecordedByName).HasMaxLength(120).IsRequired();

        builder.HasIndex(x => new { x.WorkDate, x.EmployeeId });

        builder.HasOne(x => x.Employee)
            .WithMany()
            .HasForeignKey(x => x.EmployeeId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(x => x.Ingredient)
            .WithMany()
            .HasForeignKey(x => x.IngredientId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class StaffNotificationConfiguration : IEntityTypeConfiguration<StaffNotification>
{
    public void Configure(EntityTypeBuilder<StaffNotification> builder)
    {
        builder.ToTable("StaffNotifications");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Title).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Message).HasMaxLength(1200).IsRequired();

        builder.HasIndex(x => new { x.EmployeeId, x.IsRead, x.CreatedAt });

        builder.HasOne(x => x.Employee)
            .WithMany()
            .HasForeignKey(x => x.EmployeeId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
