using Microsoft.AspNetCore.Mvc;
using Sugarista.Application.SiteSettings.Queries.GetSiteSettings;

namespace Sugarista.Api.Controllers;

[Route("api/site-settings")]
public class SiteSettingsController : ApiControllerBase
{
    /// <summary>
    /// Public storefront site settings — excludes internal security thresholds
    /// (discount lockout/abuse rules), admin sound settings, and internal SMS/email templates.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<PublicSiteSettingsDto>> Get(CancellationToken cancellationToken)
    {
        var full = await Mediator.Send(new GetSiteSettingsQuery(), cancellationToken);
        return Ok(PublicSiteSettingsDto.FromFull(full));
    }
}

public sealed record PublicSiteSettingsDto
{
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
    public bool IsOnlineOrderingAvailable { get; init; } = true;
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
    public string AuthPopupTitle { get; init; } = string.Empty;
    public string AuthPopupDescription { get; init; } = string.Empty;
    public string AuthPopupLoginButtonLabel { get; init; } = string.Empty;
    public string AuthPopupSkipButtonLabel { get; init; } = string.Empty;
    public bool LoyaltyEnabled { get; init; }
    public decimal LoyaltyEarnTomanPerPoint { get; init; }
    public decimal LoyaltyRedeemTomanPerPoint { get; init; }
    public int LoyaltyPointsExpiryDays { get; init; }
    public bool StampCardEnabled { get; init; }
    public int StampCardOrdersPerCard { get; init; }
    public decimal StampCardRewardPercent { get; init; }
    public int StampCardRewardValidityDays { get; init; }
    public bool MembershipTiersEnabled { get; init; }
    public int MembershipWindowDays { get; init; }
    public bool MembershipDowngradeEnabled { get; init; }
    public bool WalletEnabled { get; init; }
    public decimal WalletCashbackPercent { get; init; }
    public decimal WalletCashbackMinOrderAmount { get; init; }
    public decimal WalletCashbackMaxPerOrderAmount { get; init; }
    public int WalletCashbackExpiryDays { get; init; }
    public int WalletPaymentMaxPercent { get; init; }
    public bool BirthdayDiscountEnabled { get; init; }
    public Sugarista.Domain.Entities.BirthdayDiscountMode BirthdayDiscountMode { get; init; }
    public decimal BirthdayDiscountPercent { get; init; }
    public int BirthdayDiscountWindowDays { get; init; }
    public string BirthdayGreetingMessage { get; init; } = string.Empty;
    public bool BirthdayEditableByCustomer { get; init; }
    public bool PersonalCupDiscountEnabled { get; init; }
    public decimal PersonalCupDiscountAmount { get; init; }
    public string? PersonalCupCategoryIds { get; init; }
    public string PersonalCupDeliveryNote { get; init; } = string.Empty;
    public string SubscriptionRenewalPolicy { get; init; } = string.Empty;
    public string SubscriptionCancelRefundPolicy { get; init; } = string.Empty;
    public bool CustomDrinkBuilderEnabled { get; init; }
    public bool PickupSchedulingEnabled { get; init; }
    public int PickupSlotMinutes { get; init; }
    public int PickupSlotCapacity { get; init; }
    public string PickupCapacityMode { get; init; } = "Orders";
    public int PickupMinLeadMinutes { get; init; }
    public int PickupMaxDaysAhead { get; init; }
    public int PickupCancelCutoffMinutes { get; init; }
    public string PickupRefundMode { get; init; } = "Wallet";
    public int PickupMaxReschedules { get; init; }
    public string PickupRefundPolicyNote { get; init; } = string.Empty;
    public bool IsBlogEnabled { get; init; }
    public string SeasonalThemeKey { get; init; } = "default";
    public bool SeasonalThemeEnabled { get; init; }
    public DateTimeOffset? SeasonalThemeStartsAt { get; init; }
    public DateTimeOffset? SeasonalThemeEndsAt { get; init; }
    public string SeasonalThemeBannerText { get; init; } = string.Empty;
    public bool SeasonalThemeParticlesEnabled { get; init; }
    public bool HideUnavailableItemsInPublicMenu { get; init; }
    public string ActiveSeasonalThemeKey { get; init; } = "default";
    public IReadOnlyDictionary<string, string> MenuTooltips { get; init; } = new Dictionary<string, string>();

    public static PublicSiteSettingsDto FromFull(SiteSettingsDto s) => new()
    {
        CafeName = s.CafeName,
        BrowserTitle = s.BrowserTitle,
        MetaDescription = s.MetaDescription,
        Eyebrow = s.Eyebrow,
        BrandTitle = s.BrandTitle,
        BrandSubtitle = s.BrandSubtitle,
        HeroBadgeText = s.HeroBadgeText,
        HeroTitle = s.HeroTitle,
        HeroDescription = s.HeroDescription,
        HeroPrimaryButtonLabel = s.HeroPrimaryButtonLabel,
        HeroSecondaryButtonLabel = s.HeroSecondaryButtonLabel,
        HeroHours = s.HeroHours,
        HowToOrderLabel = s.HowToOrderLabel,
        HowToOrderTitle = s.HowToOrderTitle,
        HowToOrderStatus = s.HowToOrderStatus,
        StepOneTitle = s.StepOneTitle,
        StepOneDescription = s.StepOneDescription,
        StepTwoTitle = s.StepTwoTitle,
        StepTwoDescription = s.StepTwoDescription,
        StepThreeTitle = s.StepThreeTitle,
        StepThreeDescription = s.StepThreeDescription,
        QuickAccessLabel = s.QuickAccessLabel,
        QuickAccessTitle = s.QuickAccessTitle,
        QuickAccessDescription = s.QuickAccessDescription,
        PopularLabel = s.PopularLabel,
        PopularTitle = s.PopularTitle,
        PopularDescription = s.PopularDescription,
        MenuLabel = s.MenuLabel,
        MenuTitle = s.MenuTitle,
        MenuToolbarHint = s.MenuToolbarHint,
        SearchPlaceholder = s.SearchPlaceholder,
        VisitLabel = s.VisitLabel,
        VisitTitle = s.VisitTitle,
        VisitDescription = s.VisitDescription,
        ContactPhone = s.ContactPhone,
        Address = s.Address,
        BreakfastHours = s.BreakfastHours,
        TakeawayStatus = s.TakeawayStatus,
        InstagramUrl = s.InstagramUrl,
        FooterText = s.FooterText,
        FooterPopularLabel = s.FooterPopularLabel,
        FooterMenuLabel = s.FooterMenuLabel,
        FooterCallLabel = s.FooterCallLabel,
        IsOnlineSalesEnabled = s.IsOnlineSalesEnabled,
        IsOnlineOrderingAvailable = s.IsOnlineOrderingAvailable,
        OnlineSalesNotice = s.OnlineSalesNotice,
        EventBannerEnabled = s.EventBannerEnabled,
        EventBannerImageUrl = s.EventBannerImageUrl,
        EventBannerTitle = s.EventBannerTitle,
        EventBannerLinkUrl = s.EventBannerLinkUrl,
        EventBannerStartsAt = s.EventBannerStartsAt,
        EventBannerEndsAt = s.EventBannerEndsAt,
        TimeZoneId = s.TimeZoneId,
        LightThemeStartHour = s.LightThemeStartHour,
        DarkThemeStartHour = s.DarkThemeStartHour,
        ThemeMode = s.ThemeMode,
        AllowManualThemeOverride = s.AllowManualThemeOverride,
        AuthPopupTitle = s.AuthPopupTitle,
        AuthPopupDescription = s.AuthPopupDescription,
        AuthPopupLoginButtonLabel = s.AuthPopupLoginButtonLabel,
        AuthPopupSkipButtonLabel = s.AuthPopupSkipButtonLabel,
        LoyaltyEnabled = s.LoyaltyEnabled,
        LoyaltyEarnTomanPerPoint = s.LoyaltyEarnTomanPerPoint,
        LoyaltyRedeemTomanPerPoint = s.LoyaltyRedeemTomanPerPoint,
        LoyaltyPointsExpiryDays = s.LoyaltyPointsExpiryDays,
        StampCardEnabled = s.StampCardEnabled,
        StampCardOrdersPerCard = s.StampCardOrdersPerCard,
        StampCardRewardPercent = s.StampCardRewardPercent,
        StampCardRewardValidityDays = s.StampCardRewardValidityDays,
        MembershipTiersEnabled = s.MembershipTiersEnabled,
        MembershipWindowDays = s.MembershipWindowDays,
        MembershipDowngradeEnabled = s.MembershipDowngradeEnabled,
        WalletEnabled = s.WalletEnabled,
        WalletCashbackPercent = s.WalletCashbackPercent,
        WalletCashbackMinOrderAmount = s.WalletCashbackMinOrderAmount,
        WalletCashbackMaxPerOrderAmount = s.WalletCashbackMaxPerOrderAmount,
        WalletCashbackExpiryDays = s.WalletCashbackExpiryDays,
        WalletPaymentMaxPercent = s.WalletPaymentMaxPercent,
        BirthdayDiscountEnabled = s.BirthdayDiscountEnabled,
        BirthdayDiscountMode = s.BirthdayDiscountMode,
        BirthdayDiscountPercent = s.BirthdayDiscountPercent,
        BirthdayDiscountWindowDays = s.BirthdayDiscountWindowDays,
        BirthdayGreetingMessage = s.BirthdayGreetingMessage,
        BirthdayEditableByCustomer = s.BirthdayEditableByCustomer,
        PersonalCupDiscountEnabled = s.PersonalCupDiscountEnabled,
        PersonalCupDiscountAmount = s.PersonalCupDiscountAmount,
        PersonalCupCategoryIds = s.PersonalCupCategoryIds,
        PersonalCupDeliveryNote = s.PersonalCupDeliveryNote,
        SubscriptionRenewalPolicy = s.SubscriptionRenewalPolicy,
        SubscriptionCancelRefundPolicy = s.SubscriptionCancelRefundPolicy,
        CustomDrinkBuilderEnabled = s.CustomDrinkBuilderEnabled,
        PickupSchedulingEnabled = s.PickupSchedulingEnabled,
        PickupSlotMinutes = s.PickupSlotMinutes,
        PickupSlotCapacity = s.PickupSlotCapacity,
        PickupCapacityMode = s.PickupCapacityMode,
        PickupMinLeadMinutes = s.PickupMinLeadMinutes,
        PickupMaxDaysAhead = s.PickupMaxDaysAhead,
        PickupCancelCutoffMinutes = s.PickupCancelCutoffMinutes,
        PickupRefundMode = s.PickupRefundMode,
        PickupMaxReschedules = s.PickupMaxReschedules,
        PickupRefundPolicyNote = s.PickupRefundPolicyNote,
        IsBlogEnabled = s.IsBlogEnabled,
        SeasonalThemeKey = s.SeasonalThemeKey,
        SeasonalThemeEnabled = s.SeasonalThemeEnabled,
        SeasonalThemeStartsAt = s.SeasonalThemeStartsAt,
        SeasonalThemeEndsAt = s.SeasonalThemeEndsAt,
        SeasonalThemeBannerText = s.SeasonalThemeBannerText,
        SeasonalThemeParticlesEnabled = s.SeasonalThemeParticlesEnabled,
        HideUnavailableItemsInPublicMenu = s.HideUnavailableItemsInPublicMenu,
        ActiveSeasonalThemeKey = s.ActiveSeasonalThemeKey,
        MenuTooltips = s.MenuTooltips,
    };
}
