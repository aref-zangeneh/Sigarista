using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sugarista.Domain.Entities;

namespace Sugarista.Infrastructure.Data.Configurations;

public class HrSelfServiceSettingConfiguration : IEntityTypeConfiguration<HrSelfServiceSetting>
{
    public void Configure(EntityTypeBuilder<HrSelfServiceSetting> builder)
    {
        builder.Property(setting => setting.ShowPosition).HasDefaultValue(true);
        builder.Property(setting => setting.ShowPhoneNumber).HasDefaultValue(false);
        builder.Property(setting => setting.ShowNationalId).HasDefaultValue(false);
        builder.Property(setting => setting.ShowHireDate).HasDefaultValue(true);
        builder.Property(setting => setting.ShowNotes).HasDefaultValue(false);
        builder.Property(setting => setting.ShowPayPlan).HasDefaultValue(true);
        builder.Property(setting => setting.ShowWorkLogs).HasDefaultValue(true);
        builder.Property(setting => setting.ShowAttendance).HasDefaultValue(true);
        builder.Property(setting => setting.ShowShiftPlans).HasDefaultValue(true);
        builder.Property(setting => setting.ShowPayroll).HasDefaultValue(true);
        builder.Property(setting => setting.ShowTasks).HasDefaultValue(true);
        builder.Property(setting => setting.ShowKpi).HasDefaultValue(true);
        builder.Property(setting => setting.ShowFines).HasDefaultValue(true);
        builder.Property(setting => setting.ShowRewards).HasDefaultValue(true);
    }
}
