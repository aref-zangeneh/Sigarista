using Sugarista.Application.Landing;

namespace Sugarista.Application.UnitTests.Landing;

public class LandingSettingsResolverTests
{
    [Fact]
    public void CreateDefaults_MatchesSugaristaLandingCopy()
    {
        var defaults = LandingSettingsResolver.CreateDefaults();

        Assert.Equal("SUGARISTA", defaults.Wordmark);
        Assert.Equal("BREAKFAST ITEMS", defaults.SubtitleEn);
        Assert.Equal("ریشهٔ نام", defaults.EtymologyKicker);
        Assert.Equal("assets/sugarista-logo.svg", defaults.LogoImageUrl);
        Assert.Equal("#0C344F", defaults.PrimaryColor);
        Assert.Equal("#AA3171", defaults.AccentColor);
        Assert.Equal("#E5AA2F", defaults.GoldColor);
        Assert.True(defaults.ShowRibbon);
        Assert.True(defaults.ShowFooter);
        Assert.Equal(3, defaults.NavLinks.Count);
        Assert.Equal(4, defaults.MenuItems.Count);
        Assert.Equal(new[] { "کروسان", "سیمیت", "خاچاپوری", "وافل" }, defaults.MenuItems.Select(item => item.TitleFa));
        Assert.True(defaults.ShowStory);
        Assert.Equal("داستان نام شوگریستا", defaults.StoryButtonLabel);
        Assert.Equal("ریشه نام و فرهنگ کافه", defaults.ArticleBadge);
        Assert.Equal(4, defaults.ArticleSections.Count);
        Assert.Equal(3, defaults.ArticleReferences.Count);
    }

    [Fact]
    public void Resolve_WhenJsonIsMissingOrBroken_ReturnsDefaults()
    {
        Assert.Equal(
            LandingSettingsResolver.CreateDefaults().Wordmark,
            LandingSettingsResolver.Resolve(null).Wordmark);

        Assert.Equal(
            LandingSettingsResolver.CreateDefaults().Wordmark,
            LandingSettingsResolver.Resolve("   ").Wordmark);

        Assert.Equal(
            LandingSettingsResolver.CreateDefaults().Wordmark,
            LandingSettingsResolver.Resolve("{not-json").Wordmark);

        Assert.Equal(
            LandingSettingsResolver.CreateDefaults().Wordmark,
            LandingSettingsResolver.Resolve("null").Wordmark);
    }

    [Fact]
    public void SerializeAndResolve_RoundTripsEveryEditableField()
    {
        var custom = LandingSettingsResolver.CreateDefaults() with
        {
            MetaTitle = "صبحانه تازه",
            MetaDescription = "توضیح متا",
            ThemeColor = "#123456",
            LogoImageUrl = "uploads/images/logo.webp",
            LogoAlt = "لوگوی تازه",
            BrandTitleEn = "NEW BRAND",
            BrandSubtitle = "زیرعنوان",
            ShowHeaderNav = false,
            HeaderCtaLabel = "برو به منو",
            HeaderCtaUrl = "/menu#visit",
            EyebrowText = "ایبرو",
            Wordmark = "SUGARISTA",
            SubtitleEn = "BREAKFAST",
            TitleFa = "عنوان فارسی",
            ShowRibbon = false,
            RibbonText = "ریبن",
            ShowEtymology = false,
            EtymologyKicker = "کیکر",
            EtymologyTitle = "تایتل",
            EtymologyWordOne = "یک",
            EtymologyWordTwo = "دو",
            EtymologyWordThree = "سه",
            EtymologyMeaning = "معنی",
            EtymologyDescription = "توضیح",
            ShowMenuSection = false,
            MenuKicker = "کیکر منو",
            MenuTitle = "عنوان منو",
            MenuDescription = "توضیح منو",
            ShowCta = false,
            CtaLabel = "سی‌تی‌ای",
            CtaUrl = "https://example.com/menu",
            CtaNote = "نوت",
            ShowFooter = false,
            FooterBrand = "برند فوتر",
            FooterTagline = "شعار فوتر",
            PrimaryColor = "#111111",
            AccentColor = "#222222",
            GoldColor = "#333333",
            BackgroundColor = "#444444",
            NavLinks = [new LandingNavLink("لینک", "/menu", false, 4)],
            MenuItems =
            [
                new LandingMenuItem("کارت", "Card", "واریانت", "uploads/images/card.webp", false, 9)
            ]
        };

        var resolved = LandingSettingsResolver.Resolve(LandingSettingsResolver.Serialize(custom));

        Assert.Equal("صبحانه تازه", resolved.MetaTitle);
        Assert.Equal("توضیح متا", resolved.MetaDescription);
        Assert.Equal("#123456", resolved.ThemeColor);
        Assert.Equal("uploads/images/logo.webp", resolved.LogoImageUrl);
        Assert.Equal("لوگوی تازه", resolved.LogoAlt);
        Assert.Equal("NEW BRAND", resolved.BrandTitleEn);
        Assert.Equal("زیرعنوان", resolved.BrandSubtitle);
        Assert.False(resolved.ShowHeaderNav);
        Assert.Equal("برو به منو", resolved.HeaderCtaLabel);
        Assert.Equal("/menu#visit", resolved.HeaderCtaUrl);
        Assert.Equal("ایبرو", resolved.EyebrowText);
        Assert.Equal("عنوان فارسی", resolved.TitleFa);
        Assert.False(resolved.ShowRibbon);
        Assert.Equal("ریبن", resolved.RibbonText);
        Assert.False(resolved.ShowEtymology);
        Assert.Equal("تایتل", resolved.EtymologyTitle);
        Assert.Equal("معنی", resolved.EtymologyMeaning);
        Assert.False(resolved.ShowMenuSection);
        Assert.Equal("عنوان منو", resolved.MenuTitle);
        Assert.False(resolved.ShowCta);
        Assert.Equal("سی‌تی‌ای", resolved.CtaLabel);
        Assert.Equal("https://example.com/menu", resolved.CtaUrl);
        Assert.False(resolved.ShowFooter);
        Assert.Equal("برند فوتر", resolved.FooterBrand);
        Assert.Equal("شعار فوتر", resolved.FooterTagline);
        Assert.Equal("#111111", resolved.PrimaryColor);
        Assert.Equal("#222222", resolved.AccentColor);
        Assert.Equal("#333333", resolved.GoldColor);
        Assert.Equal("#444444", resolved.BackgroundColor);
        Assert.Single(resolved.NavLinks);
        Assert.Equal("لینک", resolved.NavLinks[0].Label);
        Assert.False(resolved.NavLinks[0].Visible);
        Assert.Single(resolved.MenuItems);
        Assert.Equal("Card", resolved.MenuItems[0].TitleEn);
        Assert.False(resolved.MenuItems[0].Visible);
    }

    [Fact]
    public void Sanitize_RejectsScriptUrlsAndControlCharacters()
    {
        Assert.Null(LandingSettingsResolver.SanitizeUrl("javascript:alert(1)"));
        Assert.Null(LandingSettingsResolver.SanitizeUrl("JavaScript:alert(1)"));
        Assert.Null(LandingSettingsResolver.SanitizeUrl("data:text/html;base64,AAAA"));
        Assert.Null(LandingSettingsResolver.SanitizeUrl("//evil.example.com"));
        Assert.Null(LandingSettingsResolver.SanitizeUrl("https://example.com/<script>"));
        Assert.Null(LandingSettingsResolver.SanitizeUrl("/menu\nX-Injected: 1"));
        Assert.Null(LandingSettingsResolver.SanitizeUrl("#"));
        Assert.Null(LandingSettingsResolver.SanitizeUrl(new string('a', 501)));
        Assert.Null(LandingSettingsResolver.SanitizeUrl("vbscript:msgbox"));

        Assert.Equal("/menu", LandingSettingsResolver.SanitizeUrl(" /menu "));
        Assert.Equal("#menu", LandingSettingsResolver.SanitizeUrl("#menu"));
        Assert.Equal("assets/logo.svg", LandingSettingsResolver.SanitizeUrl("assets/logo.svg"));
        Assert.Equal("https://cdn.example.com/photo.jpg", LandingSettingsResolver.SanitizeUrl("https://cdn.example.com/photo.jpg"));
    }

    [Fact]
    public void Sanitize_DropsBlankNavLinksAndCapsLists()
    {
        var raw = LandingSettingsResolver.CreateDefaults() with
        {
            NavLinks = Enumerable.Range(0, 20)
                .Select(index => new LandingNavLink($"لینک {index}", $"/page-{index}", true, index))
                .Append(new LandingNavLink("", "/blank", true, 0))
                .Append(new LandingNavLink("بد", "javascript:alert(1)", true, 1))
                .ToList(),
            MenuItems = Enumerable.Range(0, 20)
                .Select(index => new LandingMenuItem($"آیتم {index}", "Item", "v", "assets/photo.jpg", true, index))
                .Append(new LandingMenuItem("", "No title", "v", "assets/photo.jpg", true, 0))
                .ToList()
        };

        var sanitized = LandingSettingsResolver.Sanitize(raw);

        Assert.Equal(LandingSettingsResolver.MaxNavLinks, sanitized.NavLinks.Count);
        Assert.Equal(LandingSettingsResolver.MaxMenuItems, sanitized.MenuItems.Count);
        Assert.DoesNotContain(sanitized.NavLinks, link => link.Label.Length == 0);
        Assert.DoesNotContain(sanitized.NavLinks, link => link.Url.StartsWith("javascript", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(sanitized.MenuItems, item => item.TitleFa.Length == 0);
        Assert.Equal("لینک ۰", sanitized.NavLinks[0].Label);
        Assert.Equal("آیتم ۰", sanitized.MenuItems[0].TitleFa);
    }

    [Fact]
    public void Sanitize_NormalizesColorsAndTruncatesOverlongText()
    {
        var raw = LandingSettingsResolver.CreateDefaults() with
        {
            PrimaryColor = "#abcdef",
            AccentColor = "not-a-color",
            GoldColor = "#12345",
            BackgroundColor = "",
            Wordmark = new string('W', 120),
            MenuDescription = new string('D', 900)
        };

        var sanitized = LandingSettingsResolver.Sanitize(raw);

        Assert.Equal("#ABCDEF", sanitized.PrimaryColor);
        Assert.Equal(LandingSettingsResolver.CreateDefaults().AccentColor, sanitized.AccentColor);
        Assert.Equal(LandingSettingsResolver.CreateDefaults().GoldColor, sanitized.GoldColor);
        Assert.Equal(LandingSettingsResolver.CreateDefaults().BackgroundColor, sanitized.BackgroundColor);
        Assert.Equal(50, sanitized.Wordmark.Length);
        Assert.Equal(400, sanitized.MenuDescription.Length);
    }

    [Fact]
    public void Sanitize_StripsAngleBracketsSoAdminCopyCannotInjectMarkup()
    {
        var sanitized = LandingSettingsResolver.Sanitize(
            LandingSettingsResolver.CreateDefaults() with
            {
                TitleFa = "<script>alert(1)</script>",
                MenuItems =
                [
                    new LandingMenuItem("<b>کروسان</b>", "Croissant", "<i>موز</i>", "assets/photo.jpg", true, 1)
                ]
            });

        Assert.DoesNotContain('<', sanitized.TitleFa);
        Assert.DoesNotContain('>', sanitized.TitleFa);
        Assert.DoesNotContain('<', sanitized.MenuItems[0].TitleFa);
        Assert.DoesNotContain('<', sanitized.MenuItems[0].Variants);
    }

    [Fact]
    public void Sanitize_LocalizesDigitsInPersianCopyButLeavesLatinFieldsAlone()
    {
        var sanitized = LandingSettingsResolver.Sanitize(
            LandingSettingsResolver.CreateDefaults() with
            {
                EyebrowText = "منوی جدید صبحانه • هر روز از ساعت 8 صبح",
                TitleFa = "صبحانه ۱۰ تا ۱۲",
                CtaNote = "سرو صبحانه هر روز از ساعت ۸:۰۰ صبح",
                MetaTitle = "از 8 صبح",
                BrandSubtitle = "از ٨ صبح",
                Wordmark = "SUGARISTA 2",
                SubtitleEn = "BREAKFAST 2 ITEMS",
                BrandTitleEn = "SUGARISTA CAFÉ 2",
                MenuItems =
                [
                    new LandingMenuItem("کارت 3", "Card 3", "۲ عدد", "assets/photo.jpg", true, 1)
                ]
            });

        // Persian prose always renders with Persian numerals, whatever the
        // admin's canonical digit storage sends.
        Assert.Equal("منوی جدید صبحانه • هر روز از ساعت ۸ صبح", sanitized.EyebrowText);
        Assert.Equal("صبحانه ۱۰ تا ۱۲", sanitized.TitleFa);
        Assert.Equal("سرو صبحانه هر روز از ساعت ۸:۰۰ صبح", sanitized.CtaNote);
        Assert.Equal("از ۸ صبح", sanitized.MetaTitle);
        Assert.Equal("از ۸ صبح", sanitized.BrandSubtitle);
        Assert.Equal("کارت ۳", sanitized.MenuItems[0].TitleFa);

        // Latin-facing fields keep their digits untouched.
        Assert.Equal("SUGARISTA 2", sanitized.Wordmark);
        Assert.Equal("BREAKFAST 2 ITEMS", sanitized.SubtitleEn);
        Assert.Equal("SUGARISTA CAFÉ 2", sanitized.BrandTitleEn);
        Assert.Equal("Card 3", sanitized.MenuItems[0].TitleEn);

        // URLs never contain localized digits.
        Assert.Equal("assets/photo.jpg", sanitized.MenuItems[0].ImageUrl);
    }

    [Fact]
    public void Sanitize_IsIdempotentForLocalizedDigits()
    {
        var once = LandingSettingsResolver.Sanitize(
            LandingSettingsResolver.CreateDefaults() with { EyebrowText = "از 8 صبح" });

        var twice = LandingSettingsResolver.Sanitize(once);

        Assert.Equal("از ۸ صبح", once.EyebrowText);
        Assert.Equal(once.EyebrowText, twice.EyebrowText);
    }

    [Fact]
    public void Sanitize_PreservesExplicitlyClearedTextFields()
    {
        var raw = LandingSettingsResolver.CreateDefaults() with
        {
            BrandTitleEn = "",
            Wordmark = "   ",
            TitleFa = "",
            MenuTitle = ""
        };

        var sanitized = LandingSettingsResolver.Sanitize(raw);
        var resolved = LandingSettingsResolver.Resolve(LandingSettingsResolver.Serialize(raw));

        // Clearing the Latin brand name in the admin must stay empty instead of
        // silently snapping back to the default copy.
        Assert.Equal(string.Empty, sanitized.BrandTitleEn);
        Assert.Equal(string.Empty, sanitized.Wordmark);
        Assert.Equal(string.Empty, sanitized.TitleFa);
        Assert.Equal(string.Empty, sanitized.MenuTitle);
        Assert.Equal(string.Empty, resolved.BrandTitleEn);
        Assert.Equal(string.Empty, resolved.Wordmark);
        Assert.Equal(string.Empty, resolved.TitleFa);
        Assert.Equal(string.Empty, resolved.MenuTitle);
    }

    [Fact]
    public void SerializeAndResolve_RoundTripsStoryModalContent()
    {
        var custom = LandingSettingsResolver.CreateDefaults() with
        {
            ShowStory = false,
            StoryButtonLabel = "داستان ما",
            StoryModalCloseLabel = "ببند",
            ArticleBadge = "نشان تازه",
            ArticleTitlePrefix = "پیشوند ",
            ArticleTitleLatin = "Sugarista",
            ArticleTitleSuffix = " پسوند",
            ArticleLead = "لید **مهم**\nخط دوم",
            ArticleIntro = "مقدمه\nپاراگراف دوم",
            ArticleSections =
            [
                new LandingArticleSection("عنوان بخش", "متن اول\nمتن دوم")
            ],
            ShowArticleFormula = false,
            ArticleFormulaTerms = [new LandingFormulaTerm("شو", "شب")],
            ArticleFormulaResult = "نتیجه",
            ArticleFormulaSub = "زیرنویس",
            ShowArticleClosing = false,
            ArticleClosingHeading = "جمع‌بندی",
            ArticleClosingBody = "متن جمع‌بندی",
            ShowArticleReferences = false,
            ArticleReferencesTitle = "منابع",
            ArticleReferences =
            [
                new LandingReferenceItem("دهخدا", [new LandingReferenceLink("مدخل", "https://example.com/dehkhoda")])
            ],
            ShowArticleEditorialNote = false,
            ArticleEditorialNoteTitle = "یادداشت",
            ArticleEditorialNoteText = "متن **شفاف**"
        };

        var resolved = LandingSettingsResolver.Resolve(LandingSettingsResolver.Serialize(custom));

        Assert.False(resolved.ShowStory);
        Assert.Equal("داستان ما", resolved.StoryButtonLabel);
        Assert.Equal("ببند", resolved.StoryModalCloseLabel);
        Assert.Equal("نشان تازه", resolved.ArticleBadge);
        Assert.Equal("Sugarista", resolved.ArticleTitleLatin);
        Assert.Equal("لید **مهم**\nخط دوم", resolved.ArticleLead);
        Assert.Equal("مقدمه\nپاراگراف دوم", resolved.ArticleIntro);
        Assert.Single(resolved.ArticleSections);
        Assert.Equal("عنوان بخش", resolved.ArticleSections[0].Heading);
        Assert.Equal("متن اول\nمتن دوم", resolved.ArticleSections[0].Body);
        Assert.False(resolved.ShowArticleFormula);
        Assert.Single(resolved.ArticleFormulaTerms);
        Assert.Equal("شو", resolved.ArticleFormulaTerms[0].Word);
        Assert.Equal("شب", resolved.ArticleFormulaTerms[0].Gloss);
        Assert.Equal("نتیجه", resolved.ArticleFormulaResult);
        Assert.Equal("زیرنویس", resolved.ArticleFormulaSub);
        Assert.False(resolved.ShowArticleClosing);
        Assert.Equal("جمع‌بندی", resolved.ArticleClosingHeading);
        Assert.Equal("متن جمع‌بندی", resolved.ArticleClosingBody);
        Assert.False(resolved.ShowArticleReferences);
        Assert.Equal("منابع", resolved.ArticleReferencesTitle);
        Assert.Single(resolved.ArticleReferences);
        Assert.Equal("https://example.com/dehkhoda", resolved.ArticleReferences[0].Links[0].Url);
        Assert.False(resolved.ShowArticleEditorialNote);
        Assert.Equal("متن **شفاف**", resolved.ArticleEditorialNoteText);
    }

    [Fact]
    public void Sanitize_CleansStoryArticleListsAndUnsafeLinks()
    {
        var raw = LandingSettingsResolver.CreateDefaults() with
        {
            ArticleBadge = "<b>نشان</b>",
            ArticleLead = "خط اول <script>\r\n\r\n  خط دوم  ",
            ArticleSections = Enumerable.Range(0, LandingSettingsResolver.MaxArticleSections + 2)
                .Select(index => new LandingArticleSection($"بخش {index}", $"<p>متن {index}</p>\nخط دوم"))
                .Append(new LandingArticleSection("", "   "))
                .ToList(),
            ArticleFormulaTerms = Enumerable.Range(0, LandingSettingsResolver.MaxFormulaTerms + 2)
                .Select(index => new LandingFormulaTerm($"واژه {index}", "معنی"))
                .Append(new LandingFormulaTerm("", "بدون واژه"))
                .ToList(),
            ArticleReferences = Enumerable.Range(0, LandingSettingsResolver.MaxReferenceItems + 2)
                .Select(index => new LandingReferenceItem(
                    $"منبع {index}",
                    Enumerable.Range(0, LandingSettingsResolver.MaxReferenceLinks + 2)
                        .Select(link => new LandingReferenceLink($"لینک {link}", "https://example.com/a"))
                        .Append(new LandingReferenceLink("خطر", "javascript:alert(1)"))
                        .ToList()))
                .ToList()
        };

        var sanitized = LandingSettingsResolver.Sanitize(raw);

        Assert.Equal("bنشان/b", sanitized.ArticleBadge);
        Assert.Equal("خط اول script\nخط دوم", sanitized.ArticleLead);
        Assert.Equal(LandingSettingsResolver.MaxArticleSections, sanitized.ArticleSections.Count);
        Assert.Equal("بخش ۰", sanitized.ArticleSections[0].Heading);
        Assert.Equal("pمتن ۰/p\nخط دوم", sanitized.ArticleSections[0].Body);
        Assert.Equal(LandingSettingsResolver.MaxFormulaTerms, sanitized.ArticleFormulaTerms.Count);
        Assert.Equal("واژه ۰", sanitized.ArticleFormulaTerms[0].Word);
        Assert.Equal(LandingSettingsResolver.MaxReferenceItems, sanitized.ArticleReferences.Count);
        Assert.Equal(LandingSettingsResolver.MaxReferenceLinks, sanitized.ArticleReferences[0].Links.Count);
        Assert.DoesNotContain(sanitized.ArticleReferences, item => item.Links.Any(link => link.Url.StartsWith("javascript", StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public void Sanitize_KeepsInvisibleItemsSoTheAdminToggleSurvivesRoundTrip()
    {
        var raw = LandingSettingsResolver.CreateDefaults() with
        {
            NavLinks = [new LandingNavLink("پنهان", "#menu", false, 1)],
            MenuItems = [new LandingMenuItem("پنهان", "Hidden", "v", "assets/photo.jpg", false, 1)]
        };

        var sanitized = LandingSettingsResolver.Sanitize(raw);

        Assert.False(sanitized.NavLinks[0].Visible);
        Assert.False(sanitized.MenuItems[0].Visible);
    }
}
