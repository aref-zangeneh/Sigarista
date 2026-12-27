using Sugarista.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Sugarista.Application.SiteSettings.Commands.UpdateSiteSettings;

public record UpdateSiteSettingsCommand : IRequest<Guid>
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
    public string OnlineSalesNotice { get; init; } = string.Empty;
    public bool? HideUnavailableItemsInPublicMenu { get; init; }

    /// <summary>Event/occasion banner toggle — off = the banner is gone entirely.</summary>
    public bool EventBannerEnabled { get; init; }

    /// <summary>Event banner image URL.</summary>
    public string EventBannerImageUrl { get; init; } = string.Empty;

    /// <summary>Optional headline written over the banner.</summary>
    public string EventBannerTitle { get; init; } = string.Empty;

    /// <summary>Optional click-through URL when the banner is tapped.</summary>
    public string EventBannerLinkUrl { get; init; } = string.Empty;

    /// <summary>Optional schedule start (UTC); banner hides before this moment.</summary>
    public DateTimeOffset? EventBannerStartsAt { get; init; }

    /// <summary>Optional schedule end (UTC); banner hides after this moment.</summary>
    public DateTimeOffset? EventBannerEndsAt { get; init; }

    public string TimeZoneId { get; init; } = "Asia/Tehran";

    public int LightThemeStartHour { get; init; } = 6;

    public int DarkThemeStartHour { get; init; } = 20;

    public string ThemeMode { get; init; } = "auto";

    public bool AllowManualThemeOverride { get; init; } = true;

    public int WinBackDays { get; init; } = 30;

    /// <summary>How long a phone-login session of the digital menu stays valid (days).</summary>
    public int CustomerSessionDurationDays { get; init; } = 60;

    /// <summary>Texts of the phone-login popup; empty strings mean the storefront defaults.</summary>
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
}

public class UpdateSiteSettingsCommandValidator : AbstractValidator<UpdateSiteSettingsCommand>
{
    public UpdateSiteSettingsCommandValidator()
    {
        RuleFor(command => command.CafeName).NotEmpty().MaximumLength(150);
        RuleFor(command => command.BrowserTitle).NotEmpty().MaximumLength(200);
        RuleFor(command => command.MetaDescription).MaximumLength(500);
        RuleFor(command => command.ContactPhone).MaximumLength(50);
        RuleFor(command => command.Address).MaximumLength(500);
        RuleFor(command => command.InstagramUrl).MaximumLength(300);
        RuleFor(command => command.TimeZoneId).NotEmpty().MaximumLength(64);
        RuleFor(command => command.LightThemeStartHour).InclusiveBetween(0, 23);
        RuleFor(command => command.DarkThemeStartHour).InclusiveBetween(0, 23);
        RuleFor(command => command.ThemeMode)
            .Must(mode => mode is "auto" or "light" or "dark")
            .WithMessage("حالت تم باید یکی از auto، light یا dark باشد.");
        RuleFor(command => command.WinBackDays).InclusiveBetween(0, 365);
        RuleFor(command => command.CustomerSessionDurationDays).InclusiveBetween(1, 730);
        RuleFor(command => command.AuthPopupTitle).MaximumLength(150);
        RuleFor(command => command.AuthPopupDescription).MaximumLength(600);
        RuleFor(command => command.AuthPopupLoginButtonLabel).MaximumLength(100);
        RuleFor(command => command.AuthPopupSkipButtonLabel).MaximumLength(100);
        RuleFor(command => command.LoyaltyEarnTomanPerPoint).GreaterThanOrEqualTo(0);
        RuleFor(command => command.LoyaltyRedeemTomanPerPoint).GreaterThanOrEqualTo(0);
        RuleFor(command => command.LoyaltyPointsExpiryDays).InclusiveBetween(0, 3650);
        RuleFor(command => command.StampCardOrdersPerCard).InclusiveBetween(1, 1000);
        RuleFor(command => command.StampCardRewardPercent).InclusiveBetween(0, 100);
        RuleFor(command => command.StampCardRewardValidityDays).InclusiveBetween(0, 3650);
        RuleFor(command => command.MembershipWindowDays).InclusiveBetween(0, 3650);
        RuleFor(command => command.WalletCashbackPercent).InclusiveBetween(0, 100);
        RuleFor(command => command.WalletCashbackMinOrderAmount).GreaterThanOrEqualTo(0);
        RuleFor(command => command.WalletCashbackMaxPerOrderAmount).GreaterThanOrEqualTo(0);
        RuleFor(command => command.WalletCashbackExpiryDays).InclusiveBetween(0, 3650);
        RuleFor(command => command.WalletPaymentMaxPercent).InclusiveBetween(1, 100);
        RuleFor(command => command.BirthdayDiscountPercent).InclusiveBetween(0, 100);
        RuleFor(command => command.BirthdayDiscountWindowDays).InclusiveBetween(0, 60);
        RuleFor(command => command.BirthdayGreetingMessage).MaximumLength(500);
        RuleFor(command => command.PersonalCupDiscountAmount).GreaterThanOrEqualTo(0);
        RuleFor(command => command.PersonalCupCategoryIds).MaximumLength(2000);
        RuleFor(command => command.PersonalCupDeliveryNote).MaximumLength(500);
        RuleFor(command => command.SubscriptionRenewalPolicy).MaximumLength(1000);
        RuleFor(command => command.SubscriptionCancelRefundPolicy).MaximumLength(1000);
        RuleFor(command => command.PickupSlotMinutes).InclusiveBetween(5, 120);
        RuleFor(command => command.PickupSlotCapacity).InclusiveBetween(1, 1000);
        RuleFor(command => command.PickupCapacityMode)
            .Must(mode => mode is "Orders" or "Items")
            .WithMessage("حالت ظرفیت بازه باید Orders یا Items باشد.");
        RuleFor(command => command.PickupMinLeadMinutes).InclusiveBetween(0, 1440);
        RuleFor(command => command.PickupMaxDaysAhead).InclusiveBetween(0, 60);
        RuleFor(command => command.PickupCancelCutoffMinutes).InclusiveBetween(0, 10080);
        RuleFor(command => command.PickupRefundMode)
            .Must(mode => mode is "Wallet" or "CardToCard")
            .WithMessage("روش بازپرداخت باید Wallet یا CardToCard باشد.");
        RuleFor(command => command.PickupMaxReschedules).InclusiveBetween(0, 100);
        RuleFor(command => command.PickupRefundPolicyNote).MaximumLength(1000);
        RuleFor(command => command.DiscountMaxFailedAttempts).InclusiveBetween(1, 100);
        RuleFor(command => command.DiscountLockoutMinutes).InclusiveBetween(1, 10080);
        RuleFor(command => command.DiscountDailyCapPerCustomer).GreaterThanOrEqualTo(0);
        RuleFor(command => command.AbandonedCartHours).InclusiveBetween(0, 720);
        RuleFor(command => command.AbandonedCartDiscountPercent).InclusiveBetween(0, 100);
        RuleFor(command => command.AbandonedCartCodeValidityHours).InclusiveBetween(1, 720);
        RuleFor(command => command.AbandonedCartSmsTemplate).MaximumLength(1000);
        RuleFor(command => command.AbandonedCartEmailSubject).MaximumLength(200);
        RuleFor(command => command.AbandonedCartEmailTemplate).MaximumLength(4000);
        RuleFor(command => command.EventBannerImageUrl).MaximumLength(400);
        RuleFor(command => command.EventBannerTitle).MaximumLength(200);
        RuleFor(command => command.EventBannerLinkUrl).MaximumLength(400);
        RuleFor(command => command.EventBannerLinkUrl)
            .Matches(@"^(https?://|/).*$")
            .When(command => !string.IsNullOrWhiteSpace(command.EventBannerLinkUrl))
            .WithMessage("لینک بنر باید با http:// یا https:// شروع شود یا مسیر داخلی باشد.");
        RuleFor(command => command)
            .Must(command => !command.EventBannerStartsAt.HasValue || !command.EventBannerEndsAt.HasValue
                || command.EventBannerEndsAt.Value >= command.EventBannerStartsAt.Value)
            .WithMessage("پایان بازهٔ نمایش بنر باید بعد از شروع آن باشد.");
        RuleFor(command => command.OrderAlertSoundIntervalSeconds)
            .Must(seconds => seconds == 0 || (seconds >= 3 && seconds <= 300))
            .WithMessage("فاصلهٔ تکرار صدای اعلان سفارش باید ۰ (بدون تکرار) یا بین ۳ تا ۳۰۰ ثانیه باشد.");
    }
}

public class UpdateSiteSettingsCommandHandler : IRequestHandler<UpdateSiteSettingsCommand, Guid>
{
    private readonly IApplicationDbContext _dbContext;

    public UpdateSiteSettingsCommandHandler(IApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<Guid> Handle(UpdateSiteSettingsCommand request, CancellationToken cancellationToken)
    {
        var settings = await _dbContext.SiteSettings.FirstOrDefaultAsync(cancellationToken);

        if (settings is null)
        {
            settings = new Domain.Entities.SiteSettings();
            _dbContext.SiteSettings.Add(settings);
        }

        settings.CafeName = request.CafeName.Trim();
        settings.BrowserTitle = request.BrowserTitle.Trim();
        settings.MetaDescription = request.MetaDescription.Trim();
        settings.Eyebrow = request.Eyebrow.Trim();
        settings.BrandTitle = request.BrandTitle.Trim();
        settings.BrandSubtitle = request.BrandSubtitle.Trim();
        settings.HeroBadgeText = request.HeroBadgeText.Trim();
        settings.HeroTitle = request.HeroTitle.Trim();
        settings.HeroDescription = request.HeroDescription.Trim();
        settings.HeroPrimaryButtonLabel = request.HeroPrimaryButtonLabel.Trim();
        settings.HeroSecondaryButtonLabel = request.HeroSecondaryButtonLabel.Trim();
        settings.HeroHours = request.HeroHours.Trim();
        settings.HowToOrderLabel = request.HowToOrderLabel.Trim();
        settings.HowToOrderTitle = request.HowToOrderTitle.Trim();
        settings.HowToOrderStatus = request.HowToOrderStatus.Trim();
        settings.StepOneTitle = request.StepOneTitle.Trim();
        settings.StepOneDescription = request.StepOneDescription.Trim();
        settings.StepTwoTitle = request.StepTwoTitle.Trim();
        settings.StepTwoDescription = request.StepTwoDescription.Trim();
        settings.StepThreeTitle = request.StepThreeTitle.Trim();
        settings.StepThreeDescription = request.StepThreeDescription.Trim();
        settings.QuickAccessLabel = request.QuickAccessLabel.Trim();
        settings.QuickAccessTitle = request.QuickAccessTitle.Trim();
        settings.QuickAccessDescription = request.QuickAccessDescription.Trim();
        settings.PopularLabel = request.PopularLabel.Trim();
        settings.PopularTitle = request.PopularTitle.Trim();
        settings.PopularDescription = request.PopularDescription.Trim();
        settings.MenuLabel = request.MenuLabel.Trim();
        settings.MenuTitle = request.MenuTitle.Trim();
        settings.MenuToolbarHint = request.MenuToolbarHint.Trim();
        settings.SearchPlaceholder = request.SearchPlaceholder.Trim();
        settings.VisitLabel = request.VisitLabel.Trim();
        settings.VisitTitle = request.VisitTitle.Trim();
        settings.VisitDescription = request.VisitDescription.Trim();
        settings.ContactPhone = request.ContactPhone.Trim();
        settings.Address = request.Address.Trim();
        settings.BreakfastHours = request.BreakfastHours.Trim();
        settings.TakeawayStatus = request.TakeawayStatus.Trim();
        settings.InstagramUrl = request.InstagramUrl.Trim();
        settings.FooterText = request.FooterText.Trim();
        settings.FooterPopularLabel = request.FooterPopularLabel.Trim();
        settings.FooterMenuLabel = request.FooterMenuLabel.Trim();
        settings.FooterCallLabel = request.FooterCallLabel.Trim();
        settings.IsOnlineSalesEnabled = request.IsOnlineSalesEnabled;
        settings.OnlineSalesNotice = request.OnlineSalesNotice.Trim();
        settings.EventBannerEnabled = request.EventBannerEnabled;
        settings.EventBannerImageUrl = request.EventBannerImageUrl.Trim();
        settings.EventBannerTitle = request.EventBannerTitle.Trim();
        settings.EventBannerLinkUrl = request.EventBannerLinkUrl.Trim();
        settings.EventBannerStartsAt = request.EventBannerStartsAt;
        settings.EventBannerEndsAt = request.EventBannerEndsAt;
        settings.TimeZoneId = request.TimeZoneId.Trim();
        settings.LightThemeStartHour = request.LightThemeStartHour;
        settings.DarkThemeStartHour = request.DarkThemeStartHour;
        settings.ThemeMode = request.ThemeMode.Trim().ToLowerInvariant();
        settings.AllowManualThemeOverride = request.AllowManualThemeOverride;
        settings.WinBackDays = request.WinBackDays;
        settings.CustomerSessionDurationDays = request.CustomerSessionDurationDays;
        settings.AuthPopupTitle = request.AuthPopupTitle.Trim();
        settings.AuthPopupDescription = request.AuthPopupDescription.Trim();
        settings.AuthPopupLoginButtonLabel = request.AuthPopupLoginButtonLabel.Trim();
        settings.AuthPopupSkipButtonLabel = request.AuthPopupSkipButtonLabel.Trim();
        settings.LoyaltyEnabled = request.LoyaltyEnabled;
        settings.LoyaltyEarnTomanPerPoint = request.LoyaltyEarnTomanPerPoint;
        settings.LoyaltyRedeemTomanPerPoint = request.LoyaltyRedeemTomanPerPoint;
        settings.LoyaltyPointsExpiryDays = request.LoyaltyPointsExpiryDays;
        settings.StampCardEnabled = request.StampCardEnabled;
        settings.StampCardOrdersPerCard = request.StampCardOrdersPerCard;
        settings.StampCardRewardPercent = request.StampCardRewardPercent;
        settings.StampCardRewardValidityDays = request.StampCardRewardValidityDays;
        settings.MembershipTiersEnabled = request.MembershipTiersEnabled;
        settings.MembershipWindowDays = request.MembershipWindowDays;
        settings.MembershipDowngradeEnabled = request.MembershipDowngradeEnabled;
        settings.WalletEnabled = request.WalletEnabled;
        settings.WalletCashbackPercent = request.WalletCashbackPercent;
        settings.WalletCashbackMinOrderAmount = request.WalletCashbackMinOrderAmount;
        settings.WalletCashbackMaxPerOrderAmount = request.WalletCashbackMaxPerOrderAmount;
        settings.WalletCashbackExpiryDays = request.WalletCashbackExpiryDays;
        settings.WalletPaymentMaxPercent = request.WalletPaymentMaxPercent;
        settings.BirthdayDiscountEnabled = request.BirthdayDiscountEnabled;
        settings.BirthdayDiscountMode = request.BirthdayDiscountMode;
        settings.BirthdayDiscountPercent = request.BirthdayDiscountPercent;
        settings.BirthdayDiscountWindowDays = request.BirthdayDiscountWindowDays;
        settings.BirthdayGreetingMessage = string.IsNullOrWhiteSpace(request.BirthdayGreetingMessage)
            ? "تولدت مبارک! 🎉 هدیهٔ کافه به مناسبت تولدت فعال شد."
            : request.BirthdayGreetingMessage.Trim();
        settings.BirthdayEditableByCustomer = request.BirthdayEditableByCustomer;
        settings.PersonalCupDiscountEnabled = request.PersonalCupDiscountEnabled;
        settings.PersonalCupDiscountAmount = request.PersonalCupDiscountAmount;
        settings.PersonalCupCategoryIds = string.IsNullOrWhiteSpace(request.PersonalCupCategoryIds)
            ? null
            : request.PersonalCupCategoryIds.Trim();
        settings.PersonalCupDeliveryNote = string.IsNullOrWhiteSpace(request.PersonalCupDeliveryNote)
            ? "لیوان شخصی را هنگام تحویل به باریستا نشان دهید."
            : request.PersonalCupDeliveryNote.Trim();
        settings.SubscriptionRenewalPolicy = string.IsNullOrWhiteSpace(request.SubscriptionRenewalPolicy)
            ? settings.SubscriptionRenewalPolicy
            : request.SubscriptionRenewalPolicy.Trim();
        settings.SubscriptionCancelRefundPolicy = string.IsNullOrWhiteSpace(request.SubscriptionCancelRefundPolicy)
            ? settings.SubscriptionCancelRefundPolicy
            : request.SubscriptionCancelRefundPolicy.Trim();
        settings.PickupSchedulingEnabled = request.PickupSchedulingEnabled;
        settings.PickupSlotMinutes = request.PickupSlotMinutes;
        settings.PickupSlotCapacity = request.PickupSlotCapacity;
        settings.PickupCapacityMode = request.PickupCapacityMode is "Items" ? "Items" : "Orders";
        settings.PickupMinLeadMinutes = request.PickupMinLeadMinutes;
        settings.PickupMaxDaysAhead = request.PickupMaxDaysAhead;
        settings.PickupCancelCutoffMinutes = request.PickupCancelCutoffMinutes;
        settings.PickupRefundMode = request.PickupRefundMode is "CardToCard" ? "CardToCard" : "Wallet";
        settings.PickupMaxReschedules = request.PickupMaxReschedules;
        settings.PickupRefundPolicyNote = string.IsNullOrWhiteSpace(request.PickupRefundPolicyNote)
            ? settings.PickupRefundPolicyNote
            : request.PickupRefundPolicyNote.Trim();
        settings.CustomDrinkBuilderEnabled = request.CustomDrinkBuilderEnabled;
        settings.DiscountAbuseProtectionEnabled = request.DiscountAbuseProtectionEnabled;
        settings.DiscountMaxFailedAttempts = request.DiscountMaxFailedAttempts;
        settings.DiscountLockoutMinutes = request.DiscountLockoutMinutes;
        settings.DiscountDailyCapPerCustomer = request.DiscountDailyCapPerCustomer;
        settings.AbandonedCartReminderEnabled = request.AbandonedCartReminderEnabled;
        settings.AbandonedCartHours = request.AbandonedCartHours;
        settings.AbandonedCartSmsEnabled = request.AbandonedCartSmsEnabled;
        settings.AbandonedCartEmailEnabled = request.AbandonedCartEmailEnabled;
        settings.AbandonedCartDiscountPercent = request.AbandonedCartDiscountPercent;
        settings.AbandonedCartCodeValidityHours = request.AbandonedCartCodeValidityHours;
        settings.AbandonedCartSmsTemplate = request.AbandonedCartSmsTemplate.Trim();
        settings.AbandonedCartEmailSubject = request.AbandonedCartEmailSubject.Trim();
        settings.AbandonedCartEmailTemplate = request.AbandonedCartEmailTemplate.Trim();
        settings.OrderAlertSoundEnabled = request.OrderAlertSoundEnabled;
        settings.OrderAlertSoundIntervalSeconds = request.OrderAlertSoundIntervalSeconds;
        settings.IsBlogEnabled = request.IsBlogEnabled;
        if (request.HideUnavailableItemsInPublicMenu.HasValue)
        {
            settings.HideUnavailableItemsInPublicMenu = request.HideUnavailableItemsInPublicMenu.Value;
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        return settings.Id;
    }
}
