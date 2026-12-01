using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sugarista.Domain.Entities;

namespace Sugarista.Infrastructure.Data.Configurations;

public class CashShiftConfiguration : IEntityTypeConfiguration<CashShift>
{
    public void Configure(EntityTypeBuilder<CashShift> builder)
    {
        builder.ToTable("CashShifts");

        builder.Property(x => x.ShiftCode)
            .IsRequired()
            .HasMaxLength(32);

        builder.Property(x => x.OpenedByName)
            .IsRequired()
            .HasMaxLength(150);

        builder.Property(x => x.ClosedByName)
            .HasMaxLength(150);

        builder.Property(x => x.OpeningCashAmount).HasPrecision(18, 2);
        builder.Property(x => x.ExpectedCashAmount).HasPrecision(18, 2);
        builder.Property(x => x.CountedCashAmount).HasPrecision(18, 2);
        builder.Property(x => x.CashVariance).HasPrecision(18, 2);
        builder.Property(x => x.CashSalesTotal).HasPrecision(18, 2);
        builder.Property(x => x.CardSalesTotal).HasPrecision(18, 2);
        builder.Property(x => x.CardToCardSalesTotal).HasPrecision(18, 2);
        builder.Property(x => x.WalletSalesTotal).HasPrecision(18, 2);
        builder.Property(x => x.TotalSalesAmount).HasPrecision(18, 2);

        builder.Property(x => x.Notes).HasMaxLength(1000);

        builder.HasIndex(x => x.ShiftCode).IsUnique();
        builder.HasIndex(x => x.IsClosed);
        builder.HasIndex(x => x.OpenedAt);
    }
}
