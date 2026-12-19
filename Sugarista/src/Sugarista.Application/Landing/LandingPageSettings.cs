using System.Text;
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

/// <summary>One heading + rich-text body block in the story modal.</summary>
public sealed record LandingArticleSection(
    string Heading,
    string Body);

/// <summary>One part of the «شو + گر + ایستا = ...» formula card.</summary>
public sealed record LandingFormulaTerm(
    string Word,
    string Gloss);

/// <summary>One reference link inside a references-box row.</summary>
public sealed record LandingReferenceLink(
    string Label,
    string Url);

/// <summary>One row in the references box (label + one or more safe links).</summary>
public sealed record LandingReferenceItem(
    string Label,
    IReadOnlyList<LandingReferenceLink> Links);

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

    // ── Story modal («داستان نام شوگریستا») ────────────────────────────────
    public bool ShowStory { get; init; } = true;
    public string StoryButtonLabel { get; init; } = "داستان نام شوگریستا";
    public string StoryModalCloseLabel { get; init; } = "بستن";

    public string ArticleBadge { get; init; } = "ریشه نام و فرهنگ کافه";
    public string ArticleTitlePrefix { get; init; } = "ریشه بختیاری نام «شوگریستا» (";
    public string ArticleTitleLatin { get; init; } = "Sugarista";
    public string ArticleTitleSuffix { get; init; } = ")";
    public string ArticleLead { get; init; } =
        "وقتی برای نخستین بار نام **«شوگریستا»** و املای لاتین **`Sugarista`** را می‌بینیم یا می‌شنویم، شاید در نگاه اول به نظر برسد که با یک واژه فرنگی یا اصطلاحی برگرفته از زبان انگلیسی روبه‌رو هستیم؛ اما کافی است کمی عمیق‌تر در لایه‌های زنده زبان فارسی و گویش شیرین بختیاری قدم بزنیم تا ببینیم این نام، ریشه‌ای کاملاً اصیل، بومی و پر‌معنا در فرهنگ ما دارد.";
    public string ArticleIntro { get; init; } =
        "در این مقاله، سراغ هر سه بخش سازنده واژه **«شوگریستا»** (**شو**، **گر** و **ایستا / ایستادن**) می‌رویم، هم بار فرهنگی و اجتماعی آن را در زندگی بختیاری بررسی می‌کنیم و هم با استناد به ثبت‌های واژه‌شناختی در **لغت‌نامه دهخدا** و سایر فرهنگ‌های لغت معتبر نشان می‌دهیم که چگونه این نام، روایتی گرم و صمیمی از ماندن، هم‌نشینی و خوش‌گذرانی است.";
    public IReadOnlyList<LandingArticleSection> ArticleSections { get; init; } =
    [
        new(
            "چرا «شوگریستا» یک نام بومی و فارسی است؟",
            "در زبان فارسی و گویش‌های اصیل ایرانی، بسیاری از واژه‌های ترکیبی از کنار هم نشستن بن‌ها، اسم‌ها و پسوندهای معنایی شکل گرفته‌اند. در گویش بختیاری نیز این ویژگی واژه‌سازی بسیار زنده و پویاست؛ واژه‌ها اغلب تصویری از زندگی روزمره، طبیعت، گرمای جمع و زمان‌های زیستن را در خود نگه می‌دارند.\nنام **«شوگریستا»** دقیقاً از همین سنت واژه‌سازی بومی می‌آید: ترکیبی از **«شو»**، **«گر»** و **«ایستا»** که در معنا و کاربرد گویشی، به **«محلی برای گذراندن شب»** اشاره دارد."),
        new(
            "۱. «شو»: شب؛ زمان آرامش، قصه و همنشینی",
            "بخش نخست این ترکیب، واژه **«شو»** است که صورت اصیل و گویشی **«شب»** در فارسی میانه، گویش بختیاری و بسیاری از گویش‌های ایرانی به‌شمار می‌رود. در فرهنگ بختیاری، «شو» صرفاً به معنای پایان روشنایی روز نیست؛ بلکه زمانی است که شلوغی و تکاپوی روزانه فروکش می‌کند، خانواده‌ها و دوستان گرد هم می‌آیند، چای و گفت‌وگو جریان می‌گیرد و خاطره ساخته می‌شود.\nبرای مطالعه صورت گویشی، کاربردها و معانی این واژه می‌توانید به [مدخل «شو» در لغت‌نامه دهخدا (پارسی ویکی)](https://www.parsi.wiki/fa/wiki/297065/%D8%B4%D9%88) و همچنین برای بررسی تطبیقی آن در منابع واژگانی به [جستجوی «شو» در فرهنگ‌های لغت آبادیس](https://abadis.ir/fatofa/%D8%B4%D9%88/) مراجعه کنید."),
        new(
            "۲. «گر»: پیوند، گرما و جان‌بخشیدن به ترکیب",
            "بخش میانی این واژه، جزء **«گر»** است که در زبان فارسی و گویش‌های ایرانی هم در جایگاه پسوند واژه‌ساز (سازنده اسم فاعل، صفت یا نسبت و پیوند) ظاهر می‌شود و هم در لایه‌های کهن واژگانی، با مفاهیمی چون گرما، تابش و گردآوری در پیوند است.\nدر یک واژه ترکیبی، «گر» مانند نخی است که دو بخش معنایی را به هم می‌دوزد و به کل واژه، حالتی زنده و کنش‌مند می‌دهد؛ به‌طوری که ترکیب، از یک اسم ساده فراتر می‌رود و به یک مفهوم یا جایگاه تبدیل می‌شود. برای آشنایی بیشتر با ساختار واژگان، پسوندها و معانی دقیق فارسی به فارسی، علاوه بر [جستجوی «شو» در فرهنگ‌های لغت آبادیس](https://abadis.ir/fatofa/%D8%B4%D9%88/)، می‌توانید به [معرفی فرهنگ فارسی عمید در ویکی‌پدیا](https://fa.wikipedia.org/wiki/%D9%81%D8%B1%D9%87%D9%86%DA%AF_%D8%B9%D9%85%DB%8C%D8%AF) نیز سر بزنید."),
        new(
            "۳. «ایستا»: ماندن، درنگ کردن و پناه گرفتن",
            "بخش سوم این نام، **«ایستا»** است؛ واژه‌ای هم‌ریشه با مصدر **«ایستادن»** در زبان فارسی که پیشینه تاریخی آن به زبان‌های ایرانی باستان و پهلوی بازمی‌گردد. در خانواده واژگانی *ایستادن* و *ایستانیدن*، معانی روشن و پرمغزی همچون برپا بودن، توقف کردن، درنگ کردن، ماندن و اقامت گزیدن دیده می‌شود.\nوقتی در گویش بختیاری و زبان فارسی این حسِ «ایست و درنگ» با «شو» گره می‌خورد، معنای آن بسیار ملموس و انسانی می‌شود: جایی که برای گذراندن شب در آن می‌مانند و درنگ می‌کنند؛ پاتوقی امن، گرم و آشنا. برای بررسی ریشه تاریخی و معانی این خانواده واژگانی می‌توانید به [معنی ایستادن و ریشه‌های آن در آبادیس](https://abadis.ir/fatofa/%D8%A7%DB%8C%D8%B3%D8%AA%D8%A7%D8%AF%D9%86/) و همچنین [معنی ایستانیدن در لغت‌نامه دهخدا (آبادیس)](https://abadis.ir/fatofa/%D8%A7%DB%8C%D8%B3%D8%AA%D8%A7%D9%86%DB%8C%D8%AF%D9%86/) مراجعه کنید.")
    ];

    public bool ShowArticleFormula { get; init; } = true;
    public IReadOnlyList<LandingFormulaTerm> ArticleFormulaTerms { get; init; } =
    [
        new("شو", "شب و همنشینی"),
        new("گر", "پیوند و گرما"),
        new("ایستا", "ماندن و درنگ کردن")
    ];
    public string ArticleFormulaResult { get; init; } = "محلی برای گذراندن شب";
    public string ArticleFormulaSub { get; init; } =
        "ریشه‌ای بختیاری و صمیمی که امروز از ساعت ۸ صبح با عطر نان تازه و منوی صبحانه میزبان شماست.";

    public bool ShowArticleClosing { get; init; } = true;
    public string ArticleClosingHeading { get; init; } = "از ریشه بختیاری تا صبح‌های کافه شوگریستا";
    public string ArticleClosingBody { get; init; } =
        "اگرچه ریشه واژه **شوگریستا** با «شب» و شب‌نشینی‌های صمیمی بختیاری پیوند خورده، اما امروز در **کافه شوگریستا** این روحیه گرم و مهمان‌نواز از **ساعت ۸ صبح** آغاز می‌شود؛ جایی که با عطر نان تازه و منوی صبحانه—از انواع کروسان و سیمیت گرفته تا خاچاپوری و وافل—شروع روز را برای مهمانان شیرین می‌کند تا از صبح تا شب، پاتوقی دلنشین برای لحظه‌هایشان باشد.";

    public bool ShowArticleReferences { get; init; } = true;
    public string ArticleReferencesTitle { get; init; } = "منابع و پیوندهای ارجاعی";
    public IReadOnlyList<LandingReferenceItem> ArticleReferences { get; init; } =
    [
        new(
            "لغت‌نامه دهخدا (پارسی ویکی):",
            [
                new("مدخل «شو»", "https://www.parsi.wiki/fa/wiki/297065/%D8%B4%D9%88")
            ]),
        new(
            "آبادیس (دهخدا و فرهنگ‌های فارسی):",
            [
                new("جستجوی «شو»", "https://abadis.ir/fatofa/%D8%B4%D9%88/"),
                new("معنی ایستادن", "https://abadis.ir/fatofa/%D8%A7%DB%8C%D8%B3%D8%AA%D8%A7%D8%AF%D9%86/"),
                new("معنی ایستانیدن", "https://abadis.ir/fatofa/%D8%A7%DB%8C%D8%B3%D8%AA%D8%A7%D9%86%DB%8C%D8%AF%D9%86/")
            ]),
        new(
            "فرهنگ فارسی عمید:",
            [
                new("معرفی فرهنگ عمید در ویکی‌پدیا", "https://fa.wikipedia.org/wiki/%D9%81%D8%B1%D9%87%D9%86%DA%AF_%D8%B9%D9%85%DB%8C%D8%AF")
            ])
    ];

    public bool ShowArticleEditorialNote { get; init; } = true;
    public string ArticleEditorialNoteTitle { get; init; } = "یادداشت شفافیت:";
    public string ArticleEditorialNoteText { get; init; } =
        "ترکیب یکپارچه «شوگریستا» یک نام ترکیبی بختیاری است و در فرهنگ‌های لغت به عنوان یک مدخل مستقل ثبت نشده است؛ بنابراین لینک‌های بالا به‌صورت دقیق به اجزای ریشه‌ای و هم‌خانواده واژه—یعنی «شو» و خانواده «ایستادن / ایستانیدن»—ارجاع می‌دهند.";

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
    public const int MaxArticleSections = 16;
    public const int MaxFormulaTerms = 6;
    public const int MaxReferenceItems = 12;
    public const int MaxReferenceLinks = 4;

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

        var articleSections = (raw.ArticleSections ?? [])
            .Where(section => section is not null)
            .Select(section => new LandingArticleSection(
                CleanText(section.Heading, 180) ?? string.Empty,
                CleanMultiline(section.Body, 2800) ?? string.Empty))
            .Where(section => section.Heading.Length > 0 || section.Body.Length > 0)
            .Take(MaxArticleSections)
            .ToList();

        var formulaTerms = (raw.ArticleFormulaTerms ?? [])
            .Where(term => term is not null && !string.IsNullOrWhiteSpace(term.Word))
            .Select(term => new LandingFormulaTerm(
                CleanText(term.Word, 40) ?? string.Empty,
                CleanText(term.Gloss, 120) ?? string.Empty))
            .Where(term => term.Word.Length > 0)
            .Take(MaxFormulaTerms)
            .ToList();

        var references = (raw.ArticleReferences ?? [])
            .Where(item => item is not null)
            .Select(item =>
            {
                var links = (item.Links ?? [])
                    .Where(link => link is not null)
                    .Select(link => new LandingReferenceLink(
                        CleanText(link.Label, 140) ?? string.Empty,
                        SanitizeUrl(link.Url) ?? string.Empty))
                    .Where(link => link.Label.Length > 0 && link.Url.Length > 0)
                    .Take(MaxReferenceLinks)
                    .ToList();

                return new LandingReferenceItem(
                    CleanText(item.Label, 140) ?? string.Empty,
                    links);
            })
            .Where(item => item.Label.Length > 0 || item.Links.Count > 0)
            .Take(MaxReferenceItems)
            .ToList();

        return new LandingPageSettings
        {
            MetaTitle = CleanText(raw.MetaTitle, 160) ?? string.Empty,
            MetaDescription = CleanText(raw.MetaDescription, 320) ?? string.Empty,
            ThemeColor = NormalizeHex(raw.ThemeColor, def.ThemeColor),

            LogoImageUrl = SanitizeUrl(raw.LogoImageUrl) ?? def.LogoImageUrl,
            LogoAlt = CleanText(raw.LogoAlt, 120) ?? string.Empty,
            BrandTitleEn = CleanText(raw.BrandTitleEn, 60, localizeDigits: false) ?? string.Empty,
            BrandSubtitle = CleanText(raw.BrandSubtitle, 120) ?? string.Empty,
            ShowHeaderNav = raw.ShowHeaderNav,
            HeaderCtaLabel = CleanText(raw.HeaderCtaLabel, 40) ?? string.Empty,
            HeaderCtaUrl = SanitizeUrl(raw.HeaderCtaUrl) ?? def.HeaderCtaUrl,
            NavLinks = navLinks,

            EyebrowText = CleanText(raw.EyebrowText, 160) ?? string.Empty,
            Wordmark = CleanText(raw.Wordmark, 50, localizeDigits: false) ?? string.Empty,
            SubtitleEn = CleanText(raw.SubtitleEn, 60, localizeDigits: false) ?? string.Empty,
            TitleFa = CleanText(raw.TitleFa, 120) ?? string.Empty,
            ShowRibbon = raw.ShowRibbon,
            RibbonText = CleanText(raw.RibbonText, 80) ?? string.Empty,

            ShowEtymology = raw.ShowEtymology,
            EtymologyKicker = CleanText(raw.EtymologyKicker, 60) ?? string.Empty,
            EtymologyTitle = CleanText(raw.EtymologyTitle, 120) ?? string.Empty,
            EtymologyWordOne = CleanText(raw.EtymologyWordOne, 40) ?? string.Empty,
            EtymologyWordTwo = CleanText(raw.EtymologyWordTwo, 40) ?? string.Empty,
            EtymologyWordThree = CleanText(raw.EtymologyWordThree, 40) ?? string.Empty,
            EtymologyMeaning = CleanText(raw.EtymologyMeaning, 80) ?? string.Empty,
            EtymologyDescription = CleanText(raw.EtymologyDescription, 400) ?? string.Empty,

            ShowStory = raw.ShowStory,
            StoryButtonLabel = CleanText(raw.StoryButtonLabel, 60) ?? string.Empty,
            StoryModalCloseLabel = CleanText(raw.StoryModalCloseLabel, 40) ?? string.Empty,
            ArticleBadge = CleanText(raw.ArticleBadge, 120) ?? string.Empty,
            ArticleTitlePrefix = CleanText(raw.ArticleTitlePrefix, 160) ?? string.Empty,
            ArticleTitleLatin = CleanText(raw.ArticleTitleLatin, 80, localizeDigits: false) ?? string.Empty,
            ArticleTitleSuffix = CleanText(raw.ArticleTitleSuffix, 80) ?? string.Empty,
            ArticleLead = CleanMultiline(raw.ArticleLead, 1200) ?? string.Empty,
            ArticleIntro = CleanMultiline(raw.ArticleIntro, 1600) ?? string.Empty,
            ArticleSections = articleSections,
            ShowArticleFormula = raw.ShowArticleFormula,
            ArticleFormulaTerms = formulaTerms,
            ArticleFormulaResult = CleanText(raw.ArticleFormulaResult, 120) ?? string.Empty,
            ArticleFormulaSub = CleanMultiline(raw.ArticleFormulaSub, 400) ?? string.Empty,
            ShowArticleClosing = raw.ShowArticleClosing,
            ArticleClosingHeading = CleanText(raw.ArticleClosingHeading, 160) ?? string.Empty,
            ArticleClosingBody = CleanMultiline(raw.ArticleClosingBody, 1600) ?? string.Empty,
            ShowArticleReferences = raw.ShowArticleReferences,
            ArticleReferencesTitle = CleanText(raw.ArticleReferencesTitle, 120) ?? string.Empty,
            ArticleReferences = references,
            ShowArticleEditorialNote = raw.ShowArticleEditorialNote,
            ArticleEditorialNoteTitle = CleanText(raw.ArticleEditorialNoteTitle, 80) ?? string.Empty,
            ArticleEditorialNoteText = CleanMultiline(raw.ArticleEditorialNoteText, 1200) ?? string.Empty,

            ShowMenuSection = raw.ShowMenuSection,
            MenuKicker = CleanText(raw.MenuKicker, 60) ?? string.Empty,
            MenuTitle = CleanText(raw.MenuTitle, 120) ?? string.Empty,
            MenuDescription = CleanText(raw.MenuDescription, 400) ?? string.Empty,
            MenuItems = menuItems,

            ShowCta = raw.ShowCta,
            CtaLabel = CleanText(raw.CtaLabel, 60) ?? string.Empty,
            CtaUrl = SanitizeUrl(raw.CtaUrl) ?? def.CtaUrl,
            CtaNote = CleanText(raw.CtaNote, 120) ?? string.Empty,

            ShowFooter = raw.ShowFooter,
            FooterBrand = CleanText(raw.FooterBrand, 80) ?? string.Empty,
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

    /// <summary>
    /// Like <see cref="CleanText"/> but keeps line breaks so an article block
    /// can hold multiple paragraphs. Every line is trimmed and empty lines are
    /// collapsed; angle brackets/control characters are still stripped.
    /// </summary>
    private static string? CleanMultiline(string? value, int maxLen, bool localizeDigits = true)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;

        var normalized = value.Replace("\r\n", "\n").Replace('\r', '\n');
        var builder = new StringBuilder(normalized.Length);
        foreach (var c in normalized)
        {
            if (c is '<' or '>' || char.IsControl(c) && c is not '\n')
            {
                continue;
            }

            builder.Append(c);
        }

        var lines = builder.ToString()
            .Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.Length > 0);
        var t = string.Join("\n", lines);
        if (t.Length == 0) return null;
        if (t.Length > maxLen) t = t[..maxLen].Trim();
        return localizeDigits ? LocalizeDigits(t) : t;
    }
}
