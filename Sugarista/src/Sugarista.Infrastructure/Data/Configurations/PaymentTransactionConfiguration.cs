using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sugarista.Domain.Entities;

namespace Sugarista.Infrastructure.Data.Configurations;

public sealed class PaymentTransactionConfiguration : IEntityTypeConfiguration<PaymentTransaction>
{
    public void Configure(EntityTypeBuilder<PaymentTransaction> builder)
    {
        builder.ToTable("PaymentTransactions");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.TrackingCode).HasMaxLength(64);
        builder.Property(x => x.ResNum).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Token).HasMaxLength(200);
        builder.Property(x => x.TargetPaymentUrl).HasMaxLength(500);
        builder.Property(x => x.RedirectMethod).HasMaxLength(20).IsRequired();
        builder.Property(x => x.AmountToman).HasColumnType("numeric(18,2)");
        builder.Property(x => x.CellNumber).HasMaxLength(20);
        builder.Property(x => x.TerminalNumber).HasMaxLength(32);
        builder.Property(x => x.RefNum).HasMaxLength(100);
        builder.Property(x => x.Rrn).HasMaxLength(64);
        builder.Property(x => x.TraceNo).HasMaxLength(64);
        builder.Property(x => x.State).HasMaxLength(64);
        builder.Property(x => x.MaskedPan).HasMaxLength(32);
        builder.Property(x => x.HashedPan).HasMaxLength(128);
        builder.Property(x => x.VerifyResultDescription).HasMaxLength(400);
        builder.Property(x => x.ErrorMessage).HasMaxLength(500);
        builder.Property(x => x.ReverseResultDescription).HasMaxLength(400);
        builder.Property(x => x.MetaJson).HasColumnType("text");

        builder.HasIndex(x => x.ResNum).IsUnique();
        // Database-level Double-Spending protection: a SEP RefNum can NEVER be reused across orders.
        builder.HasIndex(x => x.RefNum)
            .IsUnique()
            .HasFilter("\"RefNum\" IS NOT NULL");
        builder.HasIndex(x => new { x.OrderId, x.CreatedAt });
        builder.HasIndex(x => new { x.Status, x.CreatedAt });
    }
}
