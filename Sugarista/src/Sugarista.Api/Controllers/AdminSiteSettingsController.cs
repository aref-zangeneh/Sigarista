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

    public AdminSiteSettingsController(IApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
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
}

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
