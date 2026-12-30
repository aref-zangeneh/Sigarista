using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sugarista.Domain.Entities;

namespace Sugarista.Infrastructure.Data.Configurations;

public sealed class PaymentGatewayConfigConfiguration : IEntityTypeConfiguration<PaymentGatewayConfig>
{
    public void Configure(EntityTypeBuilder<PaymentGatewayConfig> builder)
    {
        builder.ToTable("PaymentGatewayConfigs");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Key).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Title).HasMaxLength(160).IsRequired();
        builder.Property(x => x.MerchantId).HasMaxLength(200);
        builder.Property(x => x.TerminalPassword).HasMaxLength(1000);
        builder.Property(x => x.CallbackUrl).HasMaxLength(500).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(600);
        builder.Property(x => x.SettingsJson).HasColumnType("text");

        builder.HasIndex(x => x.Key).IsUnique();
        builder.HasIndex(x => new { x.IsEnabled, x.IsDefault });
    }
}
