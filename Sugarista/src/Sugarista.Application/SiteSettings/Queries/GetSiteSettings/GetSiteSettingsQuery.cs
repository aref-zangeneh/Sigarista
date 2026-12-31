using Sugarista.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Sugarista.Application.Common.Options;
using Sugarista.Application.Orders;
using Sugarista.Application.Printing;
using Sugarista.Application.Printing.ReceiptLayout;

namespace Sugarista.Application.SiteSettings.Queries.GetSiteSettings;

public record GetSiteSettingsQuery : IRequest<SiteSettingsDto>;

public record SiteSettingsDto
{
    public Guid Id { get; init; }
    public string CafeName { get; init; } = string.Empty;
    public string BrowserTitle { get; init; } = string.Empty;
    public string MetaDescription { get; init; } = string.Empty;
    public string Eyebrow { get; init; } = string.Empty;
    public string BrandTitle { get; init; } = string.Empty;
    public string BrandSubtitle { get; init; } = string.Empty;
    public string HeroBadgeText { get; init; } = string.Empty;
    public string HeroTitle { get; init; } = string.Empty;
    public string HeroDescription { get; init; } = string.Empty;
    public string HeroPrimaryButtonLabel { get; init; } = string.Empty;
    public string HeroSecondaryButtonLabel { get; init; } = string.Empty;
    public string HeroHours { get; init; } = string.Empty;
    public string HowToOrderLabel { get; init; } = string.Empty;
    public string HowToOrderTitle { get; init; } = string.Empty;
    public string HowToOrderStatus { get; init; } = string.Empty;
    public string StepOneTitle { get; init; } = string.Empty;
    public string StepOneDescription { get; init; } = string.Empty;
    public string StepTwoTitle { get; init; } = string.Empty;
    public string StepTwoDescription { get; init; } = string.Empty;
    public string StepThreeTitle { get; init; } = string.Empty;
    public string StepThreeDescription { get; init; } = string.Empty;
    public string QuickAccessLabel { get; init; } = string.Empty;
    public string QuickAccessTitle { get; init; } = string.Empty;
    public string QuickAccessDescription { get; init; } = string.Empty;
    public string PopularLabel { get; init; } = string.Empty;
    public string PopularTitle { get; init; } = string.Empty;
    public string PopularDescription { get; init; } = string.Empty;
    public string MenuLabel { get; init; } = string.Empty;
    public string MenuTitle { get; init; } = string.Empty;
    public string MenuToolbarHint { get; init; } = string.Empty;
    public string SearchPlaceholder { get; init; } = string.Empty;
    public string VisitLabel { get; init; } = string.Empty;
    public string VisitTitle { get; init; } = string.Empty;
    public string VisitDescription { get; init; } = string.Empty;
    public string ContactPhone { get; init; } = string.Empty;
    public string Address { get; init; } = string.Empty;
    public string BreakfastHours { get; init; } = string.Empty;
    public string TakeawayStatus { get; init; } = string.Empty;
    public string InstagramUrl { get; init; } = string.Empty;
    public string FooterText { get; init; } = string.Empty;
    public string FooterPopularLabel { get; init; } = string.Empty;
    public string FooterMenuLabel { get; init; } = string.Empty;
    public string FooterCallLabel { get; init; } = string.Empty;
    public bool IsOnlineSalesEnabled { get; init; } = true;
    public string OnlineSalesNotice { get; init; } = string.Empty;
    public bool EventBannerEnabled { get; init; }
    public string EventBannerImageUrl { get; init; } = string.Empty;
    public string EventBannerTitle { get; init; } = string.Empty;
    public string EventBannerLinkUrl { get; init; } = string.Empty;
    public DateTimeOffset? EventBannerStartsAt { get; init; }
    public DateTimeOffset? EventBannerEndsAt { get; init; }
    public string TimeZoneId { get; init; } = "Asia/Tehran";
    public int LightThemeStartHour { get; init; } = 6;
    public int DarkThemeStartHour { get; init; } = 20;
    public string ThemeMode { get; init; } = "auto";
    public bool AllowManualThemeOverride { get; init; } = true;
    public bool IsOnlineOrderingAvailable { get; init; } = true;
    public int WinBackDays { get; init; } = 30;
    public int CustomerSessionDurationDays { get; init; } = 60;
    public string AuthPopupTitle { get; init; } = string.Empty;
    public string AuthPopupDescription { get; init; } = string.Empty;
    public string AuthPopupLoginButtonLabel { get; init; } = string.Empty;
    public string AuthPopupSkipButtonLabel { get; init; } = string.Empty;
    public bool LoyaltyEnabled { get; init; }
    public decimal LoyaltyEarnTomanPerPoint { get; init; } = 10000m;
    public decimal LoyaltyRedeemTomanPerPoint { get; init; } = 1000m;
    public int LoyaltyPointsExpiryDays { get; init; } = 365;
    public bool StampCardEnabled { get; init; } = true;
    public int StampCardOrdersPerCard { get; init; } = 10;
    public decimal StampCardRewardPercent { get; init; } = 10m;
    public int StampCardRewardValidityDays { get; init; } = 30;
    public bool MembershipTiersEnabled { get; init; } = true;
    public int MembershipWindowDays { get; init; } = 365;
    public bool MembershipDowngradeEnabled { get; init; } = true;

    public bool WalletEnabled { get; init; } = true;
    public decimal WalletCashbackPercent { get; init; } = 2m;
    public decimal WalletCashbackMinOrderAmount { get; init; }
    public decimal WalletCashbackMaxPerOrderAmount { get; init; }
    public int WalletCashbackExpiryDays { get; init; }
    public int WalletPaymentMaxPercent { get; init; } = 100;

    public bool BirthdayDiscountEnabled { get; init; }
    public BirthdayDiscountMode BirthdayDiscountMode { get; init; } = BirthdayDiscountMode.Automatic;
    public decimal BirthdayDiscountPercent { get; init; }
    public int BirthdayDiscountWindowDays { get; init; }
    public string BirthdayGreetingMessage { get; init; } = string.Empty;
    public bool BirthdayEditableByCustomer { get; init; } = true;

    public bool PersonalCupDiscountEnabled { get; init; }
    public decimal PersonalCupDiscountAmount { get; init; }
    public string? PersonalCupCategoryIds { get; init; }
    public string PersonalCupDeliveryNote { get; init; } = string.Empty;

    public string SubscriptionRenewalPolicy { get; init; } = string.Empty;
    public string SubscriptionCancelRefundPolicy { get; init; } = string.Empty;
    public bool CustomDrinkBuilderEnabled { get; init; } = true;

    // ── pickup scheduling (TASK-012) ─────────────────────────────────────
    public bool PickupSchedulingEnabled { get; init; }
    public int PickupSlotMinutes { get; init; } = 15;
    public int PickupSlotCapacity { get; init; } = 5;
    public string PickupCapacityMode { get; init; } = "Orders";
    public int PickupMinLeadMinutes { get; init; } = 30;
    public int PickupMaxDaysAhead { get; init; } = 7;
    public int PickupCancelCutoffMinutes { get; init; } = 60;
    public string PickupRefundMode { get; init; } = "Wallet";
    public int PickupMaxReschedules { get; init; } = 2;
    public string PickupRefundPolicyNote { get; init; } = string.Empty;
    public bool DiscountAbuseProtectionEnabled { get; init; } = true;
    public int DiscountMaxFailedAttempts { get; init; } = 5;
    public int DiscountLockoutMinutes { get; init; } = 15;
    public decimal DiscountDailyCapPerCustomer { get; init; }
    public bool AbandonedCartReminderEnabled { get; init; } = true;
    public int AbandonedCartHours { get; init; } = 4;
    public bool AbandonedCartSmsEnabled { get; init; } = true;
    public bool AbandonedCartEmailEnabled { get; init; }
    public decimal AbandonedCartDiscountPercent { get; init; } = 10m;
    public int AbandonedCartCodeValidityHours { get; init; } = 48;
    public string AbandonedCartSmsTemplate { get; init; } = string.Empty;
    public string AbandonedCartEmailSubject { get; init; } = string.Empty;
    public string AbandonedCartEmailTemplate { get; init; } = string.Empty;
    public bool OrderAlertSoundEnabled { get; init; } = true;
    public int OrderAlertSoundIntervalSeconds { get; init; } = 10;
    public bool IsBlogEnabled { get; init; } = true;
    public string SeasonalThemeKey { get; init; } = "default";
    public bool SeasonalThemeEnabled { get; init; }
    public DateTimeOffset? SeasonalThemeStartsAt { get; init; }
    public DateTimeOffset? SeasonalThemeEndsAt { get; init; }
    public string SeasonalThemeBannerText { get; init; } = string.Empty;
    public bool SeasonalThemeParticlesEnabled { get; init; } = true;
    public bool HideUnavailableItemsInPublicMenu { get; init; }
    public double? CafeLatitude { get; init; }
    public double? CafeLongitude { get; init; }
    public string NeshanWebMapKey { get; init; } = string.Empty;
    public bool ShowMapRoutingInFooter { get; init; } = true;
    public string DeliveryDistanceCalculationMode { get; init; } = "NeshanWithFallback";
    public string DeliveryVehicleType { get; init; } = "motorcycle";
    public decimal DefaultDeliveryRadiusKm { get; init; } = 4.0m;
    public string DeliveryRestrictionModel { get; init; } = "Hybrid";
    public string? NeshanNavigationUrl { get; init; }
    public string? GoogleMapsNavigationUrl { get; init; }
    /// <summary>Server-evaluated effective theme key ("default" when disabled or outside scheduled window).</summary>
    public string ActiveSeasonalThemeKey { get; init; } = "default";
    public ResolvedReceiptLayout? ReceiptLayout { get; init; }
    public IReadOnlyDictionary<string, string> MenuTooltips { get; init; } = new Dictionary<string, string>();
}

public class GetSiteSettingsQueryHandler : IRequestHandler<GetSiteSettingsQuery, SiteSettingsDto>
{
    private readonly IApplicationDbContext _dbContext;
    private readonly PaymentOptions _paymentOptions;

    public GetSiteSettingsQueryHandler(
        IApplicationDbContext dbContext,
        IOptions<PaymentOptions> paymentOptions)
    {
        _dbContext = dbContext;
        _paymentOptions = paymentOptions.Value;
    }

    public async Task<SiteSettingsDto> Handle(GetSiteSettingsQuery request, CancellationToken cancellationToken)
    {
        var settings = await _dbContext.SiteSettings
            .AsNoTracking()
            .Select(settings => new SiteSettingsDto
            {
                Id = settings.Id,
                CafeName = settings.CafeName,
                BrowserTitle = settings.BrowserTitle,
                MetaDescription = settings.MetaDescription,
                Eyebrow = settings.Eyebrow,
                BrandTitle = settings.BrandTitle,
                BrandSubtitle = settings.BrandSubtitle,
                HeroBadgeText = settings.HeroBadgeText,
                HeroTitle = settings.HeroTitle,
                HeroDescription = settings.HeroDescription,
                HeroPrimaryButtonLabel = settings.HeroPrimaryButtonLabel,
                HeroSecondaryButtonLabel = settings.HeroSecondaryButtonLabel,
                HeroHours = settings.HeroHours,
                HowToOrderLabel = settings.HowToOrderLabel,
                HowToOrderTitle = settings.HowToOrderTitle,
                HowToOrderStatus = settings.HowToOrderStatus,
                StepOneTitle = settings.StepOneTitle,
                StepOneDescription = settings.StepOneDescription,
                StepTwoTitle = settings.StepTwoTitle,
                StepTwoDescription = settings.StepTwoDescription,
                StepThreeTitle = settings.StepThreeTitle,
                StepThreeDescription = settings.StepThreeDescription,
                QuickAccessLabel = settings.QuickAccessLabel,
                QuickAccessTitle = settings.QuickAccessTitle,
                QuickAccessDescription = settings.QuickAccessDescription,
                PopularLabel = settings.PopularLabel,
                PopularTitle = settings.PopularTitle,
                PopularDescription = settings.PopularDescription,
                MenuLabel = settings.MenuLabel,
                MenuTitle = settings.MenuTitle,
                MenuToolbarHint = settings.MenuToolbarHint,
                SearchPlaceholder = settings.SearchPlaceholder,
                VisitLabel = settings.VisitLabel,
                VisitTitle = settings.VisitTitle,
                VisitDescription = settings.VisitDescription,
                ContactPhone = settings.ContactPhone,
                Address = settings.Address,
                BreakfastHours = settings.BreakfastHours,
                TakeawayStatus = settings.TakeawayStatus,
                InstagramUrl = settings.InstagramUrl,
                FooterText = settings.FooterText,
                FooterPopularLabel = settings.FooterPopularLabel,
                FooterMenuLabel = settings.FooterMenuLabel,
                FooterCallLabel = settings.FooterCallLabel,
                IsOnlineSalesEnabled = settings.IsOnlineSalesEnabled,
                OnlineSalesNotice = settings.OnlineSalesNotice,
                EventBannerEnabled = settings.EventBannerEnabled,
                EventBannerImageUrl = settings.EventBannerImageUrl,
                EventBannerTitle = settings.EventBannerTitle,
                EventBannerLinkUrl = settings.EventBannerLinkUrl,
                EventBannerStartsAt = settings.EventBannerStartsAt,
                EventBannerEndsAt = settings.EventBannerEndsAt,
                TimeZoneId = settings.TimeZoneId,
                LightThemeStartHour = settings.LightThemeStartHour,
                DarkThemeStartHour = settings.DarkThemeStartHour,
                ThemeMode = settings.ThemeMode,
                AllowManualThemeOverride = settings.AllowManualThemeOverride,
                WinBackDays = settings.WinBackDays,
                CustomerSessionDurationDays = settings.CustomerSessionDurationDays,
                AuthPopupTitle = settings.AuthPopupTitle,
                AuthPopupDescription = settings.AuthPopupDescription,
                AuthPopupLoginButtonLabel = settings.AuthPopupLoginButtonLabel,
                AuthPopupSkipButtonLabel = settings.AuthPopupSkipButtonLabel,
                LoyaltyEnabled = settings.LoyaltyEnabled,
                LoyaltyEarnTomanPerPoint = settings.LoyaltyEarnTomanPerPoint,
                LoyaltyRedeemTomanPerPoint = settings.LoyaltyRedeemTomanPerPoint,
                LoyaltyPointsExpiryDays = settings.LoyaltyPointsExpiryDays,
                StampCardEnabled = settings.StampCardEnabled,
                StampCardOrdersPerCard = settings.StampCardOrdersPerCard,
                StampCardRewardPercent = settings.StampCardRewardPercent,
                StampCardRewardValidityDays = settings.StampCardRewardValidityDays,
                MembershipTiersEnabled = settings.MembershipTiersEnabled,
                MembershipWindowDays = settings.MembershipWindowDays,
                MembershipDowngradeEnabled = settings.MembershipDowngradeEnabled,
                WalletEnabled = settings.WalletEnabled,
                WalletCashbackPercent = settings.WalletCashbackPercent,
                WalletCashbackMinOrderAmount = settings.WalletCashbackMinOrderAmount,
                WalletCashbackMaxPerOrderAmount = settings.WalletCashbackMaxPerOrderAmount,
                WalletCashbackExpiryDays = settings.WalletCashbackExpiryDays,
                WalletPaymentMaxPercent = settings.WalletPaymentMaxPercent,
                BirthdayDiscountEnabled = settings.BirthdayDiscountEnabled,
                BirthdayDiscountMode = settings.BirthdayDiscountMode,
                BirthdayDiscountPercent = settings.BirthdayDiscountPercent,
                BirthdayDiscountWindowDays = settings.BirthdayDiscountWindowDays,
                BirthdayGreetingMessage = settings.BirthdayGreetingMessage,
                BirthdayEditableByCustomer = settings.BirthdayEditableByCustomer,
                PersonalCupDiscountEnabled = settings.PersonalCupDiscountEnabled,
                PersonalCupDiscountAmount = settings.PersonalCupDiscountAmount,
                PersonalCupCategoryIds = settings.PersonalCupCategoryIds,
                PersonalCupDeliveryNote = settings.PersonalCupDeliveryNote,
                SubscriptionRenewalPolicy = settings.SubscriptionRenewalPolicy,
                SubscriptionCancelRefundPolicy = settings.SubscriptionCancelRefundPolicy,
                CustomDrinkBuilderEnabled = settings.CustomDrinkBuilderEnabled,
                PickupSchedulingEnabled = settings.PickupSchedulingEnabled,
                PickupSlotMinutes = settings.PickupSlotMinutes,
                PickupSlotCapacity = settings.PickupSlotCapacity,
                PickupCapacityMode = settings.PickupCapacityMode,
                PickupMinLeadMinutes = settings.PickupMinLeadMinutes,
                PickupMaxDaysAhead = settings.PickupMaxDaysAhead,
                PickupCancelCutoffMinutes = settings.PickupCancelCutoffMinutes,
                PickupRefundMode = settings.PickupRefundMode,
                PickupMaxReschedules = settings.PickupMaxReschedules,
                PickupRefundPolicyNote = settings.PickupRefundPolicyNote,
                DiscountAbuseProtectionEnabled = settings.DiscountAbuseProtectionEnabled,
                DiscountMaxFailedAttempts = settings.DiscountMaxFailedAttempts,
                DiscountLockoutMinutes = settings.DiscountLockoutMinutes,
                DiscountDailyCapPerCustomer = settings.DiscountDailyCapPerCustomer,
                AbandonedCartReminderEnabled = settings.AbandonedCartReminderEnabled,
                AbandonedCartHours = settings.AbandonedCartHours,
                AbandonedCartSmsEnabled = settings.AbandonedCartSmsEnabled,
                AbandonedCartEmailEnabled = settings.AbandonedCartEmailEnabled,
                AbandonedCartDiscountPercent = settings.AbandonedCartDiscountPercent,
                AbandonedCartCodeValidityHours = settings.AbandonedCartCodeValidityHours,
                AbandonedCartSmsTemplate = settings.AbandonedCartSmsTemplate,
                AbandonedCartEmailSubject = settings.AbandonedCartEmailSubject,
                AbandonedCartEmailTemplate = settings.AbandonedCartEmailTemplate,
                OrderAlertSoundEnabled = settings.OrderAlertSoundEnabled,
                OrderAlertSoundIntervalSeconds = settings.OrderAlertSoundIntervalSeconds,
                IsBlogEnabled = settings.IsBlogEnabled,
                SeasonalThemeKey = settings.SeasonalThemeKey,
                SeasonalThemeEnabled = settings.SeasonalThemeEnabled,
                SeasonalThemeStartsAt = settings.SeasonalThemeStartsAt,
                SeasonalThemeEndsAt = settings.SeasonalThemeEndsAt,
                SeasonalThemeBannerText = settings.SeasonalThemeBannerText,
                SeasonalThemeParticlesEnabled = settings.SeasonalThemeParticlesEnabled,
                HideUnavailableItemsInPublicMenu = settings.HideUnavailableItemsInPublicMenu,
                CafeLatitude = settings.CafeLatitude,
                CafeLongitude = settings.CafeLongitude,
                NeshanWebMapKey = settings.NeshanWebMapKey,
                ShowMapRoutingInFooter = settings.ShowMapRoutingInFooter,
                DeliveryDistanceCalculationMode = settings.DeliveryDistanceCalculationMode,
                DeliveryVehicleType = settings.DeliveryVehicleType,
                DefaultDeliveryRadiusKm = settings.DefaultDeliveryRadiusKm,
                DeliveryRestrictionModel = settings.DeliveryRestrictionModel
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (settings is null)
        {
            throw new InvalidOperationException("Site settings were not found.");
        }

        var nowUtc = DateTimeOffset.UtcNow;
        var isSeasonalActive =
            settings.SeasonalThemeEnabled &&
            !string.IsNullOrWhiteSpace(settings.SeasonalThemeKey) &&
            !string.Equals(settings.SeasonalThemeKey, "default", StringComparison.OrdinalIgnoreCase) &&
            (!settings.SeasonalThemeStartsAt.HasValue || nowUtc >= settings.SeasonalThemeStartsAt.Value) &&
            (!settings.SeasonalThemeEndsAt.HasValue || nowUtc <= settings.SeasonalThemeEndsAt.Value);
        var activeSeasonalKey = isSeasonalActive
            ? settings.SeasonalThemeKey.Trim().ToLowerInvariant()
            : "default";

        var menuTooltips = await _dbContext.AdminTooltips
            .AsNoTracking()
            .Where(tooltip => tooltip.Key.StartsWith("menu."))
            .Select(tooltip => new { tooltip.Key, tooltip.Text, tooltip.IsActive })
            .ToDictionaryAsync(
                entry => entry.Key,
                entry => entry.IsActive ? entry.Text : string.Empty,
                cancellationToken);

        var receiptLayoutJson = await _dbContext.SiteSettings
            .AsNoTracking()
            .Where(entry => entry.Id == settings.Id)
            .Select(entry => entry.ReceiptLayoutJson)
            .FirstOrDefaultAsync(cancellationToken);

        var isOnlineOrderingAvailable = await PaymentAvailability.IsOnlinePaymentConfiguredAsync(
            _paymentOptions,
            _dbContext,
            cancellationToken);

        var neshanNav = settings.CafeLatitude.HasValue && settings.CafeLongitude.HasValue
            ? Sugarista.Application.Locations.GeoMath.BuildNeshanNavigationUrl(settings.CafeLatitude.Value, settings.CafeLongitude.Value)
            : null;
        var googleNav = settings.CafeLatitude.HasValue && settings.CafeLongitude.HasValue
            ? Sugarista.Application.Locations.GeoMath.BuildGoogleMapsNavigationUrl(settings.CafeLatitude.Value, settings.CafeLongitude.Value)
            : null;

        return settings with
        {
            ActiveSeasonalThemeKey = activeSeasonalKey,
            IsOnlineOrderingAvailable = isOnlineOrderingAvailable,
            ReceiptLayout = ReceiptLayoutJsonParser.Parse(receiptLayoutJson),
            MenuTooltips = menuTooltips,
            NeshanNavigationUrl = neshanNav,
            GoogleMapsNavigationUrl = googleNav
        };
    }
}
