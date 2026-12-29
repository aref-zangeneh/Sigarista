using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Sugarista.Api.Authorization;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Infrastructure.Data.DbConnection;
using Sugarista.Infrastructure.Settings;
using Sugarista.Domain.Constants;

namespace Sugarista.Api.Controllers;

/// <summary>
/// Runtime control of the site's special paths. The admin can open/close the
/// controllable ones from here; INFORMATIONAL entries describe paths owned by
/// other layers (proxy, theme) that never leave the standard posture.
/// </summary>
[Authorize]
[Route("api/admin/route-flags")]
public class AdminRouteFlagsController(
    DbConnectionManager connectionManager,
    AppSetupStore appSetupStore,
    IAuditLog audit) : ApiControllerBase
{
    public sealed record RouteFlagDto(
        string Key,
        string Label,
        string Path,
        bool Enabled,
        bool Editable,
        string Description);

    public sealed record ToggleRequest(string Key, bool Enabled, int? TtlMinutes = null);

    private bool IsSuperAdmin() =>
        string.Equals(
            User.FindFirst(AdminPermissions.SuperAdminClaimType)?.Value,
            bool.TrueString,
            StringComparison.OrdinalIgnoreCase);

    [HttpGet]
    [RequirePermission(AdminPermissions.SpecialRoutes.View)]
    public ActionResult<IReadOnlyList<RouteFlagDto>> Get()
    {
        var secrets = appSetupStore.Load();
        var dbConfigured = connectionManager.IsConfigured;
        var setupOpen = dbConfigured && appSetupStore.IsSetupPageEffectiveOpen(secrets);
        var swaggerOpen = appSetupStore.IsSwaggerEffectiveOpen(isDevelopment: false, secrets);
        var dbAdminOpen = appSetupStore.IsDbAdminOpen;

        return Ok(new[]
        {
            new RouteFlagDto(
                "setup_page",
                "صفحهٔ راه‌اندازی اولیه (شامل تغییر رمز دیتابیس)",
                "/api/setup",
                setupOpen,
                Editable: true,
                dbConfigured
                    ? "بعد از راه‌اندازی اولیه بسته می‌ماند و در صورت باز کردن، پس از ۳۰ دقیقه به‌صورت خودکار بسته می‌شود."
                    : "تا پایان راه‌اندازی اولیه همیشه باز است و از پنل قابل بستن نیست."),
            new RouteFlagDto(
                "public_health",
                "Health از بیرون (مانیتورینگ، پینگ)",
                "/health",
                secrets.PublicHealthEnabled ?? true,
                Editable: true,
                "بستن این مسیر فقط دسترسی بیرونی را قطع میکند؛ بررسی سلامت خودِ کانتینر همیشه کار میکند و سایت را نمی‌اندازد."),

            new RouteFlagDto(
                "swagger",
                "مستندات API (Swagger)",
                "/swagger",
                swaggerOpen,
                Editable: true,
                "مستندات فنی و تست زندهٔ APIها — پیش‌فرض بسته و در صورت باز شدن پس از ۳۰ دقیقه به‌طور خودکار بسته می‌شود."),

            new RouteFlagDto(
                "admin_panel",
                "پنل مدیریت",
                "/admin/",
                Enabled: true,
                Editable: false,
                "پنل مدیریت محافظت‌شده با رمز — باز می‌ماند."),
            new RouteFlagDto(
                "public_theme",
                "تم عمومی سایت",
                "/",
                Enabled: true,
                Editable: false,
                "منوی دیجیتال و صفحات عمومی — همیشه باز."),
            new RouteFlagDto(
                "files",
                "فایل‌های عمومی (تصاویر محصولات، فایل‌ها)",
                "/api/files",
                Enabled: true,
                Editable: false,
                "برای نمایش صفحهٔ تم لازم است — فقط فایل‌های عمومی (تصاویر) سرو می‌شوند."),
            new RouteFlagDto(
                "db_admin",
                "Adminer (مدیریت دیتابیس)",
                "/db-admin",
                dbAdminOpen,
                Editable: true,
                "پیش‌فرض بسته (فقط مدیر کل). در صورت باز شدن، پس از ۳۰ دقیقه به‌طور خودکار بسته می‌شود."),
            new RouteFlagDto(
                "affiliate_portal",
                "پنل همکاران فروش (Affiliate)",
                "/affiliate/",
                appSetupStore.IsAffiliatePortalOpen,
                Editable: true,
                "صفحه معرفی، ثبت‌نام با OTP و داشبورد همکاران فروش — پیش‌فرض باز. در صورت بستن، بازدیدکنندگان به صفحهٔ اصلی ریدایرکت می‌شوند."),
            new RouteFlagDto(
                "affiliate_redirect",
                "لینک‌های ارجاع همکاری در فروش",
                "/r/{slug}",
                Enabled: true,
                Editable: false,
                "مسیر ردیابی کلیک‌ها، ثبت کوکی افیلیت (aff_token) و ریدایرکت به مقصد — همیشه باز.")
        });
    }

    [HttpPut]
    [RequirePermission(AdminPermissions.SpecialRoutes.Update)]
    public IActionResult Toggle([FromBody] ToggleRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Key))
        {
            return BadRequest(new { success = false, message = "کلید مسیر ارسال نشده است." });
        }

        if (request.Key is "db_admin" or "setup_page" or "swagger" && !IsSuperAdmin())
        {
            return Forbid();
        }

        var ttlMinutes = Math.Clamp(request.TtlMinutes ?? 30, 5, 120);
        var ttl = TimeSpan.FromMinutes(ttlMinutes);

        switch (request.Key)
        {
            case "setup_page" when !connectionManager.IsConfigured:
                return BadRequest(new
                {
                    success = false,
                    message = "قبل از پایان راه‌اندازی اولیه نمی‌توان صفحهٔ setup را بست."
                });

            case "setup_page":
                appSetupStore.PatchRouteFlags(
                    setupPageEnabled: request.Enabled,
                    publicHealthEnabled: null,
                    setupTtl: ttl);
                break;

            case "public_health":
                appSetupStore.PatchRouteFlags(
                    setupPageEnabled: null,
                    publicHealthEnabled: request.Enabled);
                break;

            case "db_admin":
                appSetupStore.SetDbAdminOpen(request.Enabled, ttl);
                break;

            case "affiliate_portal":
                appSetupStore.SetAffiliatePortalOpen(request.Enabled);
                break;

            case "swagger":
                appSetupStore.PatchSwaggerEnabled(request.Enabled, ttl);
                break;

            default:
                return BadRequest(new
                {
                    success = false,
                    message = "این مسیر از پنل کنترل نمی‌شود."
                });
        }

        audit.Write("route_flag_changed", $"{request.Key} → {(request.Enabled ? $"open ({ttlMinutes}m)" : "closed")}");

        var isSensitiveTtlRoute = request.Key is "db_admin" or "setup_page" or "swagger";
        return Ok(new
        {
            success = true,
            message = request.Enabled
                ? (isSensitiveTtlRoute
                    ? $"مسیر باز شد و پس از {ttlMinutes} دقیقه به‌صورت خودکار بسته می‌شود."
                    : "مسیر باز شد — بلافاصله از بیرون قابل دسترسی است.")
                : "مسیر بسته شد — آدرس‌های بیرونی به صفحهٔ اصلی ریدایرکت می‌شوند؛ سایت و پنل بی‌تغییر کار میکنند."
        });
    }
}
