using System.Text.Json;
using System.Text.RegularExpressions;

namespace Sugarista.Application.Landing;

/// <summary>One editable header navigation link on the landing page.</summary>
public sealed record LandingNavLink(
    string Label,
    string Url,
    bool Visible = true,
    int DisplayOrder = 0);

/// <summary>One breakfast card promoted on the landing page.</summary>
public sealed record LandingMenuItem(
    string TitleFa,
    string TitleEn,
    string Variants,
    string ImageUrl,
    bool Visible = true,
    int DisplayOrder = 0);

/// <summary>
/// Every piece of copy, image and colour shown on the public landing page
/// (sugarista.ir). Persisted as JSON on <c>SiteSettings.LandingSettingsJson</c>
/// and edited from the admin panel's «صفحهٔ فرود» section. The physical
/// on/off switch lives on <c>SiteSettings.IsLandingEnabled</c> so the proxy can
/// route "/" to the digital menu without parsing this document.
/// </summary>
public sealed record LandingPageSettings
{
    // ── SEO & browser chrome ────────────────────────────────────────────────
    public string MetaTitle { get; init; } = "کافه شوگریستا | منوی جدید صبحانه از ۸ صبح";
    public string MetaDescription { get; init; } =
        "شوگریستا، واژه‌ای بختیاری به معنای محلی برای گذراندن شب؛ منوی جدید صبحانه کافه شوگریستا با کروسان، سیمیت، خاچاپوری و وافل. هر روز از ساعت ۸ صبح.";
    public string ThemeColor { get; init; } = "#FEFDF1";

    // ── Header ──────────────────────────────────────────────────────────────
    public string LogoImageUrl { get; init; } = "assets/sugarista-logo.svg";
    public string LogoAlt { get; init; } = "لوگوی کافه شوگریستا";
    public string BrandTitleEn { get; init; } = "SUGARISTA CAFÉ";
    public string BrandSubtitle { get; init; } = "از ۸ صبح • منوی صبحانه";
    public bool ShowHeaderNav { get; init; } = true;
    public string HeaderCtaLabel { get; init; } = "مشاهده منو";
    public string HeaderCtaUrl { get; init; } = "/menu";
    public IReadOnlyList<LandingNavLink> NavLinks { get; init; } =
    [
        new("ریشه نام", "#etymology", true, 1),
        new("منوی صبحانه", "#menu", true, 2),
        new("شعبه‌ها", "/menu#visit", true, 3)
    ];

    // ── Hero ────────────────────────────────────────────────────────────────
    public string EyebrowText { get; init; } = "منوی جدید صبحانه • هر روز از ساعت ۸ صبح";
    public string Wordmark { get; init; } = "SUGARISTA";
    public string SubtitleEn { get; init; } = "BREAKFAST ITEMS";
    public string TitleFa { get; init; } = "صبحانه در کافه شوگریستا";
    public bool ShowRibbon { get; init; } = true;
    public string RibbonText { get; init; } = "از شوگریستا با عشق";

    // ── Etymology ───────────────────────────────────────────────────────────
    public bool ShowEtymology { get; init; } = true;
    public string EtymologyKicker { get; init; } = "ریشهٔ نام";
    public string EtymologyTitle { get; init; } = "شوگریستا یعنی چه؟";
    public string EtymologyWordOne { get; init; } = "شو";
    public string EtymologyWordTwo { get; init; } = "گر";
    public string EtymologyWordThree { get; init; } = "ایستا";
    public string EtymologyMeaning { get; init; } = "محلی برای گذراندن شب";
    public string EtymologyDescription { get; init; } =
        "شوگریستا واژه‌ای بختیاری است؛ ریشه‌ای گرم و صمیمی که حالا صبح‌های تازه‌ای را هم در کافه شوگریستا می‌سازد.";

    // ── Breakfast menu highlight ───────────────────────────────────────────
    public bool ShowMenuSection { get; init; } = true;
    public string MenuKicker { get; init; } = "تازه‌های صبحانه";
    public string MenuTitle { get; init; } = "منوی جدید صبحانه";
    public string MenuDescription { get; init; } =
        "ترکیب‌های تازه و دست‌ساز، با عطر نان گرم و طعم‌های اصیل؛ صبح شما را از ساعت ۸ شروع می‌کنیم.";
    public IReadOnlyList<LandingMenuItem> MenuItems { get; init; } =
    [
        new(
            "کروسان",
            "Croissant",
            "موز و شکلات · توت‌فرنگی و شکلات · ترکیبی",
            "assets/photos/breakfast-croissant.jpg",
            true,
            1),
        new(
            "سیمیت",
            "Simit",
            "پنیر و گردو · پنیر و سبزیجات · پنیر و گردو و خرما",
            "assets/photos/breakfast-simit.jpg",
            true,
            2),
        new(
            "خاچاپوری",
            "Khachapuri",
            "تخم‌مرغ و پنیر · با بیکن · با سوچوک",
            "assets/photos/breakfast-khachapuri.jpg",
            true,
            3),
        new(
            "وافل",
            "Waffle",
            "شکلات و میوه · موز و کارامل · شکلات و بستنی",
            "assets/photos/breakfast-waffle.jpg",
            true,
            4)
    ];

    // ── Closing CTA ─────────────────────────────────────────────────────────
    public bool ShowCta { get; init; } = true;
    public string CtaLabel { get; init; } = "ورود و مشاهده منو";
    public string CtaUrl { get; init; } = "/menu";
    public string CtaNote { get; init; } = "سرو صبحانه هر روز از ساعت ۸:۰۰ صبح";

    // ── Footer ──────────────────────────────────────────────────────────────
    public bool ShowFooter { get; init; } = true;
    public string FooterBrand { get; init; } = "کافه شوگریستا";
    public string FooterTagline { get; init; } = "از شوگریستا با عشق";

    // ── Palette ─────────────────────────────────────────────────────────────
    public string PrimaryColor { get; init; } = "#0C344F";
    public string AccentColor { get; init; } = "#AA3171";
    public string GoldColor { get; init; } = "#E5AA2F";
    public string BackgroundColor { get; init; } = "#FEFDF1";
}

/// <summary>Public payload served to the landing page.</summary>
public sealed record LandingPageDto(bool Enabled, LandingPageSettings Settings);

public static partial class LandingSettingsResolver
{
    public const int MaxMenuItems = 8;
    public const int MaxNavLinks = 8;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [GeneratedRegex(@"^#[0-9A-Fa-f]{6}$")]
    private static partial Regex HexColorRegex();

    [GeneratedRegex(@"[<>\u0000-\u001F]")]
    private static partial Regex DangerousTextRegex();

    public static LandingPageSettings CreateDefaults() => new();

    public static LandingPageSettings Resolve(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return CreateDefaults();
        }

        try
        {
            var parsed = JsonSerializer.Deserialize<LandingPageSettings>(json, JsonOptions);
            return parsed is null ? CreateDefaults() : Sanitize(parsed);
        }
        catch
        {
            return CreateDefaults();
        }
    }

    public static string Serialize(LandingPageSettings settings) =>
        JsonSerializer.Serialize(Sanitize(settings), JsonOptions);

    public static LandingPageSettings Sanitize(LandingPageSettings raw)
    {
        var def = CreateDefaults();

        var navLinks = (raw.NavLinks ?? [])
            .Select(link => new
            {
                Label = CleanText(link.Label, 40),
                Url = SanitizeUrl(link.Url),
                link.Visible,
                DisplayOrder = Math.Max(0, link.DisplayOrder)
            })
            .Where(link => link.Label is not null && link.Url is not null)
            .OrderBy(link => link.DisplayOrder)
            .Take(MaxNavLinks)
            .Select(link => new LandingNavLink(link.Label!, link.Url!, link.Visible, link.DisplayOrder))
            .ToList();

        var menuItems = (raw.MenuItems ?? [])
            .Where(item => !string.IsNullOrWhiteSpace(item.TitleFa))
            .Select(item => new LandingMenuItem(
                CleanText(item.TitleFa, 60) ?? string.Empty,
                CleanText(item.TitleEn, 60, localizeDigits: false) ?? string.Empty,
                CleanText(item.Variants, 220) ?? string.Empty,
                SanitizeUrl(item.ImageUrl) ?? string.Empty,
                item.Visible,
                Math.Max(0, item.DisplayOrder)))
            .Where(item => item.TitleFa.Length > 0)
            .OrderBy(item => item.DisplayOrder)
            .Take(MaxMenuItems)
            .ToList();

        return new LandingPageSettings
        {
            MetaTitle = CleanText(raw.MetaTitle, 160) ?? def.MetaTitle,
            MetaDescription = CleanText(raw.MetaDescription, 320) ?? def.MetaDescription,
            ThemeColor = NormalizeHex(raw.ThemeColor, def.ThemeColor),

            LogoImageUrl = SanitizeUrl(raw.LogoImageUrl) ?? def.LogoImageUrl,
            LogoAlt = CleanText(raw.LogoAlt, 120) ?? def.LogoAlt,
            BrandTitleEn = CleanText(raw.BrandTitleEn, 60, localizeDigits: false) ?? def.BrandTitleEn,
            BrandSubtitle = CleanText(raw.BrandSubtitle, 120) ?? string.Empty,
            ShowHeaderNav = raw.ShowHeaderNav,
            HeaderCtaLabel = CleanText(raw.HeaderCtaLabel, 40) ?? def.HeaderCtaLabel,
            HeaderCtaUrl = SanitizeUrl(raw.HeaderCtaUrl) ?? def.HeaderCtaUrl,
            NavLinks = navLinks,

            EyebrowText = CleanText(raw.EyebrowText, 160) ?? string.Empty,
            Wordmark = CleanText(raw.Wordmark, 50, localizeDigits: false) ?? def.Wordmark,
            SubtitleEn = CleanText(raw.SubtitleEn, 60, localizeDigits: false) ?? string.Empty,
            TitleFa = CleanText(raw.TitleFa, 120) ?? def.TitleFa,
            ShowRibbon = raw.ShowRibbon,
            RibbonText = CleanText(raw.RibbonText, 80) ?? string.Empty,

            ShowEtymology = raw.ShowEtymology,
            EtymologyKicker = CleanText(raw.EtymologyKicker, 60) ?? string.Empty,
            EtymologyTitle = CleanText(raw.EtymologyTitle, 120) ?? def.EtymologyTitle,
            EtymologyWordOne = CleanText(raw.EtymologyWordOne, 40) ?? string.Empty,
            EtymologyWordTwo = CleanText(raw.EtymologyWordTwo, 40) ?? string.Empty,
            EtymologyWordThree = CleanText(raw.EtymologyWordThree, 40) ?? string.Empty,
            EtymologyMeaning = CleanText(raw.EtymologyMeaning, 80) ?? string.Empty,
            EtymologyDescription = CleanText(raw.EtymologyDescription, 400) ?? string.Empty,

            ShowMenuSection = raw.ShowMenuSection,
            MenuKicker = CleanText(raw.MenuKicker, 60) ?? string.Empty,
            MenuTitle = CleanText(raw.MenuTitle, 120) ?? def.MenuTitle,
            MenuDescription = CleanText(raw.MenuDescription, 400) ?? string.Empty,
            MenuItems = menuItems,

            ShowCta = raw.ShowCta,
            CtaLabel = CleanText(raw.CtaLabel, 60) ?? def.CtaLabel,
            CtaUrl = SanitizeUrl(raw.CtaUrl) ?? def.CtaUrl,
            CtaNote = CleanText(raw.CtaNote, 120) ?? string.Empty,

            ShowFooter = raw.ShowFooter,
            FooterBrand = CleanText(raw.FooterBrand, 80) ?? def.FooterBrand,
            FooterTagline = CleanText(raw.FooterTagline, 120) ?? string.Empty,

            PrimaryColor = NormalizeHex(raw.PrimaryColor, def.PrimaryColor),
            AccentColor = NormalizeHex(raw.AccentColor, def.AccentColor),
            GoldColor = NormalizeHex(raw.GoldColor, def.GoldColor),
            BackgroundColor = NormalizeHex(raw.BackgroundColor, def.BackgroundColor)
        };
    }

    public static string NormalizeHex(string? input, string fallback)
    {
        if (string.IsNullOrWhiteSpace(input)) return fallback;
        var trimmed = input.Trim();
        return HexColorRegex().IsMatch(trimmed) ? trimmed.ToUpperInvariant() : fallback;
    }

    /// <summary>
    /// Accepts in-page anchors (#menu), same-site paths (/menu, assets/logo.svg)
    /// and absolute http(s) URLs. Everything else (javascript:, data:, protocol
    /// relative //evil) is rejected so the admin can never inject a script URL.
    /// </summary>
    public static string? SanitizeUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;

        var trimmed = url.Trim();
        if (trimmed.Length > 500) return null;
        if (trimmed.Contains('<') || trimmed.Contains('>') || trimmed.Contains('"') || trimmed.Contains('\'') ||
            trimmed.Contains('\\') || trimmed.Any(char.IsControl))
        {
            return null;
        }

        if (trimmed.StartsWith('#'))
        {
            return trimmed.Length <= 80 && trimmed.Length > 1 ? trimmed : null;
        }

        if (trimmed.StartsWith("//", StringComparison.Ordinal))
        {
            return null;
        }

        // Only explicit http(s) schemes are accepted. On Unix a rooted path
        // like "/menu" can parse as a file:// URI, so check the scheme itself.
        if (trimmed.Contains(':'))
        {
            return Uri.TryCreate(trimmed, UriKind.Absolute, out var absolute)
                && absolute.Scheme is "http" or "https"
                    ? trimmed
                    : null;
        }

        // Relative, same-site path: reject whitespace (header injection guard).
        if (trimmed.Any(char.IsWhiteSpace)) return null;
        return trimmed;
    }

    /// <summary>
    /// Persian copy on the landing page always uses Persian numerals («۸ صبح»),
    /// matching the shipped defaults. The admin panel stores canonical ASCII
    /// digits, so prose is localised here; Latin-facing fields (wordmark, the
    /// English card names) opt out to keep their digits untouched.
    /// </summary>
    private static string LocalizeDigits(string text)
    {
        Span<char> buffer = text.Length <= 512 ? stackalloc char[text.Length] : new char[text.Length];
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            buffer[i] = c switch
            {
                >= '0' and <= '9' => (char)('۰' + (c - '0')),
                >= '\u0660' and <= '\u0669' => (char)('۰' + (c - '\u0660')),
                _ => c
            };
        }

        return new string(buffer);
    }

    private static string? CleanText(string? value, int maxLen, bool localizeDigits = true)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var t = DangerousTextRegex().Replace(value.Trim(), string.Empty);
        if (t.Length == 0) return null;
        if (t.Length > maxLen) t = t[..maxLen].Trim();
        return localizeDigits ? LocalizeDigits(t) : t;
    }
}
