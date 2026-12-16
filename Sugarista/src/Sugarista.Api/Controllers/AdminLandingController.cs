using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Sugarista.Api.Authorization;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Landing;
using Sugarista.Domain.Constants;
using Sugarista.Infrastructure.Settings;

namespace Sugarista.Api.Controllers;

/// <summary>
/// Admin editor for the public landing page (sugarista.ir): the on/off switch,
/// every text/image/colour and the promoted breakfast cards. The switch is also
/// mirrored into the proxy marker file so "/" can serve the digital menu
/// instantly without a database round-trip.
/// </summary>
[Authorize]
[Route("api/admin/landing")]
public class AdminLandingController(
    IApplicationDbContext dbContext,
    AppSetupStore appSetupStore,
    IAuditLog audit) : ApiControllerBase
{
    public sealed record LandingVisibilityRequest(bool Enabled);

    [HttpGet]
    [RequirePermission(AdminPermissions.SiteSettings.View)]
    public async Task<ActionResult<LandingPageDto>> Get(CancellationToken cancellationToken)
    {
        var settings = await dbContext.SiteSettings
            .AsNoTracking()
            .OrderBy(row => row.Id)
            .FirstOrDefaultAsync(cancellationToken);

        return Ok(new LandingPageDto(
            settings?.IsLandingEnabled ?? true,
            LandingSettingsResolver.Resolve(settings?.LandingSettingsJson)));
    }

    [HttpPut]
    [RequirePermission(AdminPermissions.SiteSettings.Update)]
    public async Task<ActionResult<LandingPageDto>> Update(
        [FromBody] LandingPageSettings request,
        CancellationToken cancellationToken)
    {
        var settings = await dbContext.SiteSettings
            .OrderBy(row => row.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (settings is null)
        {
            settings = new Sugarista.Domain.Entities.SiteSettings();
            dbContext.SiteSettings.Add(settings);
        }

        var sanitized = LandingSettingsResolver.Sanitize(request);
        settings.LandingSettingsJson = LandingSettingsResolver.Serialize(sanitized);
        await dbContext.SaveChangesAsync(cancellationToken);

        audit.Write("landing_settings_updated", "متن‌ها، تصاویر و ظاهر صفحهٔ فرود به‌روزرسانی شد.");

        return Ok(new LandingPageDto(settings.IsLandingEnabled, sanitized));
    }

    [HttpPatch("visibility")]
    [RequirePermission(AdminPermissions.SiteSettings.Update)]
    public async Task<ActionResult<LandingPageDto>> SetVisibility(
        [FromBody] LandingVisibilityRequest request,
        CancellationToken cancellationToken)
    {
        var settings = await dbContext.SiteSettings
            .OrderBy(row => row.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (settings is null)
        {
            settings = new Sugarista.Domain.Entities.SiteSettings();
            dbContext.SiteSettings.Add(settings);
        }

        settings.IsLandingEnabled = request.Enabled;
        await dbContext.SaveChangesAsync(cancellationToken);

        // The proxy reads this marker on every request: writing/removing it is
        // what actually flips "/" between the landing page and the menu.
        appSetupStore.SetLandingEnabled(request.Enabled);

        audit.Write(
            "landing_visibility_changed",
            request.Enabled
                ? "صفحهٔ فرود روشن شد — بازدیدکنندگان ابتدا لندینگ را می‌بینند."
                : "صفحهٔ فرود خاموش شد — «/» مستقیماً منوی دیجیتال را نشان می‌دهد.");

        return Ok(new LandingPageDto(
            settings.IsLandingEnabled,
            LandingSettingsResolver.Resolve(settings.LandingSettingsJson)));
    }

    [HttpPost("reset")]
    [RequirePermission(AdminPermissions.SiteSettings.Update)]
    public async Task<ActionResult<LandingPageDto>> Reset(CancellationToken cancellationToken)
    {
        var settings = await dbContext.SiteSettings
            .OrderBy(row => row.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (settings is null)
        {
            return NotFound(new { detail = "تنظیمات سایت یافت نشد." });
        }

        settings.LandingSettingsJson = null;
        await dbContext.SaveChangesAsync(cancellationToken);

        audit.Write("landing_settings_reset", "تنظیمات صفحهٔ فرود به پیش‌فرض شوگریستا بازنشانی شد.");

        return Ok(new LandingPageDto(
            settings.IsLandingEnabled,
            LandingSettingsResolver.CreateDefaults()));
    }
}
