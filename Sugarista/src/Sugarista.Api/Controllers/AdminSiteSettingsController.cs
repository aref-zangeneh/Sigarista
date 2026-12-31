using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Sugarista.Api.Authorization;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.SiteSettings.Commands.UpdateOrderAlertSoundSettings;
using Sugarista.Application.SiteSettings.Commands.UpdateSiteSettings;
using Sugarista.Application.SiteSettings.Queries.GetSiteSettings;
using Sugarista.Domain.Constants;

namespace Sugarista.Api.Controllers;

[Authorize]
[Route("api/admin/site-settings")]
public class AdminSiteSettingsController : ApiControllerBase
{
    private static readonly HashSet<string> AllowedSeasonalThemes = new(StringComparer.OrdinalIgnoreCase)
    {
        "default",
        "yalda",
        "christmas",
        "valentine",
        "nowruz",
    };

    private readonly IApplicationDbContext _dbContext;
    private readonly INeshanMapService? _neshanMapService;

    public AdminSiteSettingsController(
        IApplicationDbContext dbContext,
        INeshanMapService? neshanMapService = null)
    {
        _dbContext = dbContext;
        _neshanMapService = neshanMapService;
    }

    [HttpGet]
    [RequirePermission(AdminPermissions.SiteSettings.View)]
    public async Task<ActionResult<SiteSettingsDto>> Get(CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(new GetSiteSettingsQuery(), cancellationToken));
    }

    [HttpPut]
    [RequirePermission(AdminPermissions.SiteSettings.Update)]
    public async Task<ActionResult<Guid>> Update(
        [FromBody] UpdateSiteSettingsCommand command,
        CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(command, cancellationToken));
    }

    private static readonly HashSet<string> ExplicitPatchAllowlist = new(StringComparer.OrdinalIgnoreCase)
    {
        "IsBlogEnabled",
        "IsOnlineSalesEnabled",
        "IsOnlineOrderingAvailable",
        "OnlineSalesNotice",
        "EventBannerEnabled",
        "EventBannerImageUrl",
        "EventBannerTitle",
        "EventBannerLinkUrl",
        "EventBannerStartsAt",
        "EventBannerEndsAt",
        "PickupSchedulingEnabled",
        "PickupSlotMinutes",
        "PickupSlotCapacity",
        "PickupCapacityMode",
        "PickupMinLeadMinutes",
        "PickupMaxDaysAhead",
        "PickupCancelCutoffMinutes",
        "PickupRefundMode",
        "PickupMaxReschedules",
        "PickupRefundPolicyNote",
        "AbandonedCartReminderEnabled",
        "AbandonedCartHours",
        "AbandonedCartDiscountPercent",
        "AbandonedCartCodeValidityHours",
        "AbandonedCartSmsEnabled",
        "AbandonedCartSmsTemplate",
        "AbandonedCartEmailEnabled",
        "AbandonedCartEmailSubject",
        "AbandonedCartEmailTemplate",
        "AuthPopupTitle",
        "AuthPopupDescription",
        "AuthPopupLoginButtonLabel",
        "AuthPopupSkipButtonLabel",
        "CustomerSessionDurationDays",
        "WinBackDays",
        "LoyaltyEnabled",
        "LoyaltyEarnTomanPerPoint",
        "LoyaltyRedeemTomanPerPoint",
        "LoyaltyPointsExpiryDays",
        "StampCardEnabled",
        "StampCardOrdersPerCard",
        "StampCardRewardPercent",
        "StampCardRewardValidityDays",
        "MembershipTiersEnabled",
        "MembershipWindowDays",
        "MembershipDowngradeEnabled",
        "WalletEnabled",
        "WalletCashbackPercent",
        "WalletCashbackMinOrderAmount",
        "WalletCashbackMaxPerOrderAmount",
        "WalletCashbackExpiryDays",
        "WalletPaymentMaxPercent",
        "BirthdayDiscountEnabled",
        "BirthdayDiscountMode",
        "BirthdayDiscountPercent",
        "BirthdayDiscountWindowDays",
        "BirthdayEditableByCustomer",
        "BirthdayGreetingMessage",
        "PersonalCupDiscountEnabled",
        "PersonalCupDiscountAmount",
        "PersonalCupDeliveryNote",
        "PersonalCupCategoryIds",
        "SubscriptionRenewalPolicy",
        "SubscriptionCancelRefundPolicy",
        "CustomDrinkBuilderEnabled",
        "DiscountAbuseProtectionEnabled",
        "DiscountMaxFailedAttempts",
        "DiscountLockoutMinutes",
        "DiscountDailyCapPerCustomer",
        "ThemeMode",
        "TimeZoneId",
        "LightThemeStartHour",
        "DarkThemeStartHour",
        "AllowManualThemeOverride",
        "SeasonalThemeKey",
        "SeasonalThemeEnabled",
        "SeasonalThemeStartsAt",
        "SeasonalThemeEndsAt",
        "SeasonalThemeBannerText",
        "SeasonalThemeParticlesEnabled",
        "HideUnavailableItemsInPublicMenu",
    };

    private static readonly Dictionary<string, PropertyInfo> PatchableSiteSettingProperties =
        typeof(Sugarista.Domain.Entities.SiteSettings)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(p => p.CanWrite && p.SetMethod?.IsPublic == true && ExplicitPatchAllowlist.Contains(p.Name))
            .ToDictionary(p => p.Name, p => p, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Updates only the subset of SiteSettings fields submitted by a single settings section,
    /// avoiding full-form payload transfer and preventing unrelated section validation errors.
    /// </summary>
    [HttpPatch("section")]
    [RequirePermission(AdminPermissions.SiteSettings.Update)]
    public async Task<ActionResult<PatchSiteSettingsSectionResultDto>> PatchSection(
        [FromBody] Dictionary<string, JsonElement> fields,
        CancellationToken cancellationToken)
    {
        if (fields is null || fields.Count == 0)
        {
            return BadRequest(new { message = "هیچ فیلدی برای ذخیره ارسال نشده است." });
        }

        var settings = await _dbContext.SiteSettings
            .OrderBy(s => s.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (settings is null)
        {
            settings = new Sugarista.Domain.Entities.SiteSettings();
            _dbContext.SiteSettings.Add(settings);
        }

        var updatedCount = 0;

        foreach (var (rawKey, element) in fields)
        {
            if (!PatchableSiteSettingProperties.TryGetValue(rawKey, out var prop))
            {
                continue;
            }

            if (!TryConvertPatchValue(prop.PropertyType, element, out var convertedValue, out var errorMessage))
            {
                return BadRequest(new { message = $"مقدار نامعتبر برای فیلد «{rawKey}»: {errorMessage}" });
            }

            var validationError = ValidatePatchedSettingField(prop.Name, convertedValue);
            if (validationError is not null)
            {
                return BadRequest(new { message = validationError });
            }

            prop.SetValue(settings, convertedValue);
            updatedCount++;
        }

        if (updatedCount > 0)
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        return Ok(new PatchSiteSettingsSectionResultDto(settings.Id, updatedCount));
    }

    private static bool TryConvertPatchValue(
        Type targetType,
        JsonElement element,
        out object? result,
        out string error)
    {
        error = string.Empty;
        result = null;

        var underlying = Nullable.GetUnderlyingType(targetType);
        var isNullable = underlying is not null || !targetType.IsValueType;
        var coreType = underlying ?? targetType;

        if (element.ValueKind == JsonValueKind.Null || element.ValueKind == JsonValueKind.Undefined)
        {
            if (coreType == typeof(string))
            {
                result = underlying is null ? string.Empty : null;
                return true;
            }

            if (isNullable)
            {
                result = null;
                return true;
            }

            error = "مقدار نمی‌تواند خالی باشد.";
            return false;
        }

        try
        {
            if (coreType == typeof(string))
            {
                var str = element.ValueKind == JsonValueKind.String
                    ? element.GetString()
                    : element.ToString();
                result = str?.Trim() ?? string.Empty;
                return true;
            }

            if (coreType == typeof(bool))
            {
                if (element.ValueKind is JsonValueKind.True or JsonValueKind.False)
                {
                    result = element.GetBoolean();
                    return true;
                }

                if (element.ValueKind == JsonValueKind.String && bool.TryParse(element.GetString(), out var parsedBool))
                {
                    result = parsedBool;
                    return true;
                }

                error = "مقدار بولی نامعتبر است.";
                return false;
            }

            if (coreType == typeof(int))
            {
                if (element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out var intVal))
                {
                    result = intVal;
                    return true;
                }

                if (element.ValueKind == JsonValueKind.String)
                {
                    var s = element.GetString()?.Trim();
                    if (string.IsNullOrEmpty(s))
                    {
                        result = underlying is not null ? null : 0;
                        return true;
                    }

                    if (int.TryParse(s, out var parsedInt))
                    {
                        result = parsedInt;
                        return true;
                    }
                }

                error = "عدد صحیح نامعتبر است.";
                return false;
            }

            if (coreType == typeof(decimal))
            {
                if (element.ValueKind == JsonValueKind.Number && element.TryGetDecimal(out var decVal))
                {
                    result = decVal;
                    return true;
                }

                if (element.ValueKind == JsonValueKind.String)
                {
                    var s = element.GetString()?.Trim();
                    if (string.IsNullOrEmpty(s))
                    {
                        result = underlying is not null ? null : 0m;
                        return true;
                    }

                    if (decimal.TryParse(s, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var parsedDec))
                    {
                        result = parsedDec;
                        return true;
                    }
                }

                error = "عدد نامعتبر است.";
                return false;
            }

            if (coreType == typeof(DateTimeOffset))
            {
                if (element.ValueKind == JsonValueKind.String)
                {
                    var s = element.GetString()?.Trim();
                    if (string.IsNullOrEmpty(s))
                    {
                        result = underlying is not null ? null : default(DateTimeOffset);
                        return true;
                    }

                    if (DateTimeOffset.TryParse(s, out var dto))
                    {
                        result = dto.ToUniversalTime();
                        return true;
                    }
                }

                error = "تاریخ نامعتبر است.";
                return false;
            }

            result = JsonSerializer.Deserialize(element.GetRawText(), targetType);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static string? ValidatePatchedSettingField(string propName, object? value) => propName switch
    {
        nameof(Sugarista.Domain.Entities.SiteSettings.CafeName) when string.IsNullOrWhiteSpace(value as string)
            => "نام کافه نمی‌تواند خالی باشد.",
        nameof(Sugarista.Domain.Entities.SiteSettings.LightThemeStartHour) when value is int h && (h < 0 || h > 23)
            => "ساعت شروع تم روز باید بین ۰ تا ۲۳ باشد.",
        nameof(Sugarista.Domain.Entities.SiteSettings.DarkThemeStartHour) when value is int h && (h < 0 || h > 23)
            => "ساعت شروع تم شب باید بین ۰ تا ۲۳ باشد.",
        nameof(Sugarista.Domain.Entities.SiteSettings.WalletCashbackPercent) when value is decimal p && (p < 0m || p > 100m)
            => "درصد کش‌بک باید بین ۰ تا ۱۰۰ باشد.",
        nameof(Sugarista.Domain.Entities.SiteSettings.WalletPaymentMaxPercent) when value is int p && (p < 1 || p > 100)
            => "سقف پرداخت از کیف پول باید بین ۱ تا ۱۰۰ درصد باشد.",
        nameof(Sugarista.Domain.Entities.SiteSettings.BirthdayDiscountPercent) when value is decimal p && (p < 0m || p > 100m)
            => "درصد تخفیف تولد باید بین ۰ تا ۱۰۰ باشد.",
        nameof(Sugarista.Domain.Entities.SiteSettings.StampCardRewardPercent) when value is decimal p && (p < 0m || p > 100m)
            => "درصد پاداش کارت وفاداری باید بین ۰ تا ۱۰۰ باشد.",
        nameof(Sugarista.Domain.Entities.SiteSettings.CustomerSessionDurationDays) when value is int d && (d < 1 || d > 365)
            => "مدت ماندگاری ورود مشتری باید بین ۱ تا ۳۶۵ روز باشد.",
        _ => null,
    };

    [HttpPatch("order-alert-sound")]
    [RequireAnyPermission(AdminPermissions.SiteSettings.Update, AdminPermissions.Orders.Update)]
    public async Task<ActionResult<OrderAlertSoundSettingsDto>> UpdateOrderAlertSound(
        [FromBody] UpdateOrderAlertSoundSettingsCommand command,
        CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(command, cancellationToken));
    }

    [HttpGet("seasonal-theme")]
    [RequirePermission(AdminPermissions.SiteSettings.View)]
    public async Task<ActionResult<SeasonalThemeSettingsDto>> GetSeasonalTheme(CancellationToken cancellationToken)
    {
        var row = await _dbContext.SiteSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(cancellationToken);

        if (row is null) return NotFound();

        return Ok(BuildSeasonalDto(row));
    }

    [HttpPut("seasonal-theme")]
    [RequirePermission(AdminPermissions.SiteSettings.Update)]
    public async Task<ActionResult<SeasonalThemeSettingsDto>> UpdateSeasonalTheme(
        [FromBody] UpdateSeasonalThemeRequest request,
        CancellationToken cancellationToken)
    {
        var row = await _dbContext.SiteSettings.FirstOrDefaultAsync(cancellationToken);
        if (row is null) return NotFound();

        var key = string.IsNullOrWhiteSpace(request.SeasonalThemeKey)
            ? "default"
            : request.SeasonalThemeKey.Trim().ToLowerInvariant();

        if (!AllowedSeasonalThemes.Contains(key))
        {
            return BadRequest(new { message = "تم انتخاب‌شده معتبر نیست." });
        }

        if (request.SeasonalThemeStartsAt.HasValue &&
            request.SeasonalThemeEndsAt.HasValue &&
            request.SeasonalThemeEndsAt.Value <= request.SeasonalThemeStartsAt.Value)
        {
            return BadRequest(new { message = "تاریخ پایان نمایش تم باید بعد از تاریخ شروع باشد." });
        }

        row.SeasonalThemeKey = key;
        row.SeasonalThemeEnabled = key != "default" && request.SeasonalThemeEnabled;
        row.SeasonalThemeStartsAt = request.SeasonalThemeStartsAt;
        row.SeasonalThemeEndsAt = request.SeasonalThemeEndsAt;
        row.SeasonalThemeBannerText = (request.SeasonalThemeBannerText ?? string.Empty).Trim();
        if (row.SeasonalThemeBannerText.Length > 240)
            row.SeasonalThemeBannerText = row.SeasonalThemeBannerText[..240];
        row.SeasonalThemeParticlesEnabled = request.SeasonalThemeParticlesEnabled;

        await _dbContext.SaveChangesAsync(cancellationToken);
        return Ok(BuildSeasonalDto(row));
    }

    private static SeasonalThemeSettingsDto BuildSeasonalDto(Domain.Entities.SiteSettings row)
    {
        var nowUtc = DateTimeOffset.UtcNow;
        var active =
            row.SeasonalThemeEnabled &&
            !string.Equals(row.SeasonalThemeKey, "default", StringComparison.OrdinalIgnoreCase) &&
            (!row.SeasonalThemeStartsAt.HasValue || nowUtc >= row.SeasonalThemeStartsAt.Value) &&
            (!row.SeasonalThemeEndsAt.HasValue || nowUtc <= row.SeasonalThemeEndsAt.Value);

        var scheduleState = !row.SeasonalThemeEnabled || row.SeasonalThemeKey == "default"
            ? "Disabled"
            : row.SeasonalThemeStartsAt.HasValue && nowUtc < row.SeasonalThemeStartsAt.Value
                ? "Scheduled"
                : row.SeasonalThemeEndsAt.HasValue && nowUtc > row.SeasonalThemeEndsAt.Value
                    ? "Expired"
                    : "Active";

        return new SeasonalThemeSettingsDto(
            SeasonalThemeKey: row.SeasonalThemeKey,
            SeasonalThemeEnabled: row.SeasonalThemeEnabled,
            SeasonalThemeStartsAt: row.SeasonalThemeStartsAt,
            SeasonalThemeEndsAt: row.SeasonalThemeEndsAt,
            SeasonalThemeBannerText: row.SeasonalThemeBannerText,
            SeasonalThemeParticlesEnabled: row.SeasonalThemeParticlesEnabled,
            ActiveSeasonalThemeKey: active ? row.SeasonalThemeKey : "default",
            ScheduleState: scheduleState);
    }

    [HttpGet("location")]
    [RequirePermission(AdminPermissions.SiteSettings.View)]
    public async Task<ActionResult<CafeLocationNeshanSettingsDto>> GetLocationSettings(CancellationToken cancellationToken)
    {
        var row = await _dbContext.SiteSettings
            .AsNoTracking()
            .OrderBy(s => s.Id)
            .FirstOrDefaultAsync(cancellationToken);

        return Ok(BuildLocationDto(row ?? new Domain.Entities.SiteSettings()));
    }

    [HttpPut("location")]
    [RequirePermission(AdminPermissions.SiteSettings.Update)]
    public async Task<ActionResult<CafeLocationNeshanSettingsDto>> UpdateLocationSettings(
        [FromBody] UpdateCafeLocationNeshanRequest request,
        CancellationToken cancellationToken)
    {
        if (request.CafeLatitude.HasValue && (request.CafeLatitude.Value < -90 || request.CafeLatitude.Value > 90))
        {
            return BadRequest(new { message = "عرض جغرافیایی کافه معتبر نیست." });
        }

        if (request.CafeLongitude.HasValue && (request.CafeLongitude.Value < -180 || request.CafeLongitude.Value > 180))
        {
            return BadRequest(new { message = "طول جغرافیایی کافه معتبر نیست." });
        }

        if (request.DefaultDeliveryRadiusKm < 0.5m || request.DefaultDeliveryRadiusKm > 100m)
        {
            return BadRequest(new { message = "شعاع پیش‌فرض ارسال باید بین ۰.۵ تا ۱۰۰ کیلومتر باشد." });
        }

        var row = await _dbContext.SiteSettings
            .OrderBy(s => s.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            row = new Domain.Entities.SiteSettings();
            _dbContext.SiteSettings.Add(row);
        }

        row.CafeLatitude = request.CafeLatitude;
        row.CafeLongitude = request.CafeLongitude;
        if (request.Address is not null)
        {
            var addr = request.Address.Trim();
            row.Address = addr.Length > 500 ? addr[..500] : addr;
        }

        if (request.NeshanWebMapKey is not null)
        {
            var webKey = request.NeshanWebMapKey.Trim();
            row.NeshanWebMapKey = webKey.Length > 256 ? webKey[..256] : webKey;
        }

        if (request.ClearServiceApiKey)
        {
            row.NeshanServiceApiKey = string.Empty;
        }
        else if (!string.IsNullOrWhiteSpace(request.NeshanServiceApiKey))
        {
            var svcKey = request.NeshanServiceApiKey.Trim();
            row.NeshanServiceApiKey = svcKey.Length > 256 ? svcKey[..256] : svcKey;
        }

        row.ShowMapRoutingInFooter = request.ShowMapRoutingInFooter;
        row.DeliveryDistanceCalculationMode = request.DeliveryDistanceCalculationMode?.Trim() switch
        {
            "Haversine" or "NeshanWithFallback" or "NeshanStrict" => request.DeliveryDistanceCalculationMode.Trim(),
            _ => "NeshanWithFallback",
        };
        row.DeliveryVehicleType = string.Equals(request.DeliveryVehicleType?.Trim(), "car", StringComparison.OrdinalIgnoreCase)
            ? "car"
            : "motorcycle";
        row.DefaultDeliveryRadiusKm = Math.Round(request.DefaultDeliveryRadiusKm, 2, MidpointRounding.AwayFromZero);
        row.DeliveryRestrictionModel = request.DeliveryRestrictionModel?.Trim() switch
        {
            "Radius" or "TehranZones" or "Hybrid" => request.DeliveryRestrictionModel.Trim(),
            _ => "Hybrid",
        };

        await _dbContext.SaveChangesAsync(cancellationToken);
        return Ok(BuildLocationDto(row));
    }

    [HttpPost("location/test-neshan")]
    [RequirePermission(AdminPermissions.SiteSettings.Update)]
    public async Task<ActionResult<NeshanTestResultDto>> TestNeshanConnection(CancellationToken cancellationToken)
    {
        if (_neshanMapService is null)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = "سرویس نشان در سرور فعال نیست." });
        }

        var result = await _neshanMapService.TestConnectionAsync(cancellationToken);
        return Ok(result);
    }

    private static CafeLocationNeshanSettingsDto BuildLocationDto(Domain.Entities.SiteSettings row)
    {
        var hasCoords = row.CafeLatitude.HasValue && row.CafeLongitude.HasValue;
        var hasServiceKey = !string.IsNullOrWhiteSpace(row.NeshanServiceApiKey);
        var maskedServiceKey = hasServiceKey
            ? (row.NeshanServiceApiKey.Length > 10
                ? $"{row.NeshanServiceApiKey[..6]}••••{row.NeshanServiceApiKey[^4..]}"
                : "••••••••")
            : string.Empty;

        return new CafeLocationNeshanSettingsDto(
            CafeLatitude: row.CafeLatitude,
            CafeLongitude: row.CafeLongitude,
            Address: row.Address,
            NeshanWebMapKey: row.NeshanWebMapKey,
            HasNeshanServiceApiKey: hasServiceKey,
            NeshanServiceApiKeyMasked: maskedServiceKey,
            ShowMapRoutingInFooter: row.ShowMapRoutingInFooter,
            DeliveryDistanceCalculationMode: row.DeliveryDistanceCalculationMode,
            DeliveryVehicleType: row.DeliveryVehicleType,
            DefaultDeliveryRadiusKm: row.DefaultDeliveryRadiusKm,
            DeliveryRestrictionModel: row.DeliveryRestrictionModel,
            NeshanNavigationUrl: hasCoords
                ? Sugarista.Application.Locations.GeoMath.BuildNeshanNavigationUrl(row.CafeLatitude!.Value, row.CafeLongitude!.Value)
                : null,
            GoogleMapsNavigationUrl: hasCoords
                ? Sugarista.Application.Locations.GeoMath.BuildGoogleMapsNavigationUrl(row.CafeLatitude!.Value, row.CafeLongitude!.Value)
                : null);
    }
}

public record CafeLocationNeshanSettingsDto(
    double? CafeLatitude,
    double? CafeLongitude,
    string Address,
    string NeshanWebMapKey,
    bool HasNeshanServiceApiKey,
    string NeshanServiceApiKeyMasked,
    bool ShowMapRoutingInFooter,
    string DeliveryDistanceCalculationMode,
    string DeliveryVehicleType,
    decimal DefaultDeliveryRadiusKm,
    string DeliveryRestrictionModel,
    string? NeshanNavigationUrl,
    string? GoogleMapsNavigationUrl);

public record UpdateCafeLocationNeshanRequest(
    double? CafeLatitude,
    double? CafeLongitude,
    string? Address,
    string? NeshanWebMapKey,
    string? NeshanServiceApiKey,
    bool ClearServiceApiKey = false,
    bool ShowMapRoutingInFooter = true,
    string? DeliveryDistanceCalculationMode = "NeshanWithFallback",
    string? DeliveryVehicleType = "motorcycle",
    decimal DefaultDeliveryRadiusKm = 4.0m,
    string? DeliveryRestrictionModel = "Hybrid");

public record SeasonalThemeSettingsDto(
    string SeasonalThemeKey,
    bool SeasonalThemeEnabled,
    DateTimeOffset? SeasonalThemeStartsAt,
    DateTimeOffset? SeasonalThemeEndsAt,
    string SeasonalThemeBannerText,
    bool SeasonalThemeParticlesEnabled,
    string ActiveSeasonalThemeKey,
    string ScheduleState);

public record UpdateSeasonalThemeRequest(
    string? SeasonalThemeKey = "default",
    bool SeasonalThemeEnabled = false,
    DateTimeOffset? SeasonalThemeStartsAt = null,
    DateTimeOffset? SeasonalThemeEndsAt = null,
    string? SeasonalThemeBannerText = null,
    bool SeasonalThemeParticlesEnabled = true);

public record PatchSiteSettingsSectionResultDto(Guid Id, int UpdatedFields);
