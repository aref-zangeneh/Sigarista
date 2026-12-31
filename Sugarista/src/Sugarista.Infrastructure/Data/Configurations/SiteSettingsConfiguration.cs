using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sugarista.Domain.Entities;

namespace Sugarista.Infrastructure.Data.Configurations;

public class SiteSettingsConfiguration : IEntityTypeConfiguration<SiteSettings>
{
    public void Configure(EntityTypeBuilder<SiteSettings> builder)
    {
        builder.Property(settings => settings.CafeName).HasMaxLength(150).IsRequired();
        builder.Property(settings => settings.BrowserTitle).HasMaxLength(200).IsRequired();
        builder.Property(settings => settings.MetaDescription).HasMaxLength(500).IsRequired();
        builder.Property(settings => settings.Eyebrow).HasMaxLength(150).IsRequired();
        builder.Property(settings => settings.BrandTitle).HasMaxLength(200).IsRequired();
        builder.Property(settings => settings.BrandSubtitle).HasMaxLength(300).IsRequired();
        builder.Property(settings => settings.HeroBadgeText).HasMaxLength(200).IsRequired();
        builder.Property(settings => settings.HeroTitle).HasMaxLength(300).IsRequired();
        builder.Property(settings => settings.HeroDescription).HasMaxLength(1000).IsRequired();
        builder.Property(settings => settings.HeroPrimaryButtonLabel).HasMaxLength(100).IsRequired();
        builder.Property(settings => settings.HeroSecondaryButtonLabel).HasMaxLength(100).IsRequired();
        builder.Property(settings => settings.HeroHours).HasMaxLength(100).IsRequired();
        builder.Property(settings => settings.HowToOrderLabel).HasMaxLength(100).IsRequired();
        builder.Property(settings => settings.HowToOrderTitle).HasMaxLength(200).IsRequired();
        builder.Property(settings => settings.HowToOrderStatus).HasMaxLength(100).IsRequired();
        builder.Property(settings => settings.StepOneTitle).HasMaxLength(200).IsRequired();
        builder.Property(settings => settings.StepOneDescription).HasMaxLength(500).IsRequired();
        builder.Property(settings => settings.StepTwoTitle).HasMaxLength(200).IsRequired();
        builder.Property(settings => settings.StepTwoDescription).HasMaxLength(500).IsRequired();
        builder.Property(settings => settings.StepThreeTitle).HasMaxLength(200).IsRequired();
        builder.Property(settings => settings.StepThreeDescription).HasMaxLength(500).IsRequired();
        builder.Property(settings => settings.QuickAccessLabel).HasMaxLength(100).IsRequired();
        builder.Property(settings => settings.QuickAccessTitle).HasMaxLength(200).IsRequired();
        builder.Property(settings => settings.QuickAccessDescription).HasMaxLength(500).IsRequired();
        builder.Property(settings => settings.PopularLabel).HasMaxLength(100).IsRequired();
        builder.Property(settings => settings.PopularTitle).HasMaxLength(200).IsRequired();
        builder.Property(settings => settings.PopularDescription).HasMaxLength(500).IsRequired();
        builder.Property(settings => settings.MenuLabel).HasMaxLength(100).IsRequired();
        builder.Property(settings => settings.MenuTitle).HasMaxLength(200).IsRequired();
        builder.Property(settings => settings.MenuToolbarHint).HasMaxLength(300).IsRequired();
        builder.Property(settings => settings.SearchPlaceholder).HasMaxLength(200).IsRequired();
        builder.Property(settings => settings.VisitLabel).HasMaxLength(100).IsRequired();
        builder.Property(settings => settings.VisitTitle).HasMaxLength(200).IsRequired();
        builder.Property(settings => settings.VisitDescription).HasMaxLength(1000).IsRequired();
        builder.Property(settings => settings.ContactPhone).HasMaxLength(50).IsRequired();
        builder.Property(settings => settings.Address).HasMaxLength(500).IsRequired();
        builder.Property(settings => settings.BreakfastHours).HasMaxLength(150).IsRequired();
        builder.Property(settings => settings.TakeawayStatus).HasMaxLength(150).IsRequired();
        builder.Property(settings => settings.InstagramUrl).HasMaxLength(300).IsRequired();
        builder.Property(settings => settings.FooterText).HasMaxLength(200).IsRequired();
        builder.Property(settings => settings.FooterPopularLabel).HasMaxLength(100).IsRequired();
        builder.Property(settings => settings.FooterMenuLabel).HasMaxLength(100).IsRequired();
        builder.Property(settings => settings.FooterCallLabel).HasMaxLength(100).IsRequired();
        builder.Property(settings => settings.IsOnlineSalesEnabled).IsRequired();
        builder.Property(settings => settings.OnlineSalesNotice).HasMaxLength(500).IsRequired();
        // Event/occasion banner (بنر ایونت و مناسبت) — admin-driven, optional schedule.
        builder.Property(settings => settings.EventBannerEnabled).IsRequired();
        builder.Property(settings => settings.EventBannerImageUrl).HasMaxLength(400).IsRequired();
        builder.Property(settings => settings.EventBannerTitle).HasMaxLength(200).IsRequired();
        builder.Property(settings => settings.EventBannerLinkUrl).HasMaxLength(400).IsRequired();
        // Serialized receipt layout document (customer + barista copies).
        builder.Property(settings => settings.ReceiptLayoutJson).HasMaxLength(12000);
        builder.Property(settings => settings.TimeZoneId).HasMaxLength(64).IsRequired();
        builder.Property(settings => settings.LightThemeStartHour).IsRequired();
        builder.Property(settings => settings.DarkThemeStartHour).IsRequired();
        builder.Property(settings => settings.ThemeMode).HasMaxLength(16).IsRequired();
        builder.Property(settings => settings.AllowManualThemeOverride).IsRequired();
        builder.Property(settings => settings.OrderAlertSoundEnabled).HasDefaultValue(true).IsRequired();
        builder.Property(settings => settings.OrderAlertSoundIntervalSeconds).HasDefaultValue(10).IsRequired();
        builder.Property(settings => settings.IsBlogEnabled).HasDefaultValue(true).IsRequired();
        builder.Property(settings => settings.BlogSettingsJson).HasMaxLength(16000);
        builder.Property(settings => settings.IsLandingEnabled).HasDefaultValue(true).IsRequired();
        builder.Property(settings => settings.LandingSettingsJson).HasMaxLength(128000);
        builder.Property(settings => settings.GeminiApiKey).HasMaxLength(256).HasDefaultValue(string.Empty).IsRequired();
        builder.Property(settings => settings.GeminiModel).HasMaxLength(80).HasDefaultValue("gemini-2.5-flash").IsRequired();
        builder.Property(settings => settings.SeasonalThemeKey).HasMaxLength(32).HasDefaultValue("default").IsRequired();
        builder.Property(settings => settings.SeasonalThemeEnabled).HasDefaultValue(false).IsRequired();
        builder.Property(settings => settings.SeasonalThemeBannerText).HasMaxLength(240).HasDefaultValue(string.Empty).IsRequired();
        builder.Property(settings => settings.SeasonalThemeParticlesEnabled).HasDefaultValue(true).IsRequired();
        builder.Property(settings => settings.HideUnavailableItemsInPublicMenu).HasDefaultValue(false).IsRequired();
        builder.Property(settings => settings.NeshanWebMapKey).HasMaxLength(256).HasDefaultValue(string.Empty).IsRequired();
        builder.Property(settings => settings.NeshanServiceApiKey).HasMaxLength(256).HasDefaultValue(string.Empty).IsRequired();
        builder.Property(settings => settings.ShowMapRoutingInFooter).HasDefaultValue(true).IsRequired();
        builder.Property(settings => settings.DeliveryDistanceCalculationMode).HasMaxLength(32).HasDefaultValue("NeshanWithFallback").IsRequired();
        builder.Property(settings => settings.DeliveryVehicleType).HasMaxLength(24).HasDefaultValue("motorcycle").IsRequired();
        builder.Property(settings => settings.DefaultDeliveryRadiusKm).HasColumnType("numeric(8,2)").HasDefaultValue(4.0m).IsRequired();
        builder.Property(settings => settings.DeliveryRestrictionModel).HasMaxLength(32).HasDefaultValue("Hybrid").IsRequired();
    }
}
