using Sugarista.Application.Landing;

namespace Sugarista.Application.UnitTests.Landing;

public class LandingSettingsResolverTests
{
    [Fact]
    public void CreateDefaults_MatchesSugaristaLandingCopy()
    {
        var defaults = LandingSettingsResolver.CreateDefaults();

        Assert.Equal("ریشه نام و فرهنگ کافه", defaults.ArticleBadge);
        Assert.Equal("Sugarista", defaults.ArticleTitleLatin);
        Assert.Contains("شوگریستا", defaults.ArticleTitlePrefix);
        Assert.Contains("محلی برای گذراندن شب", defaults.ArticleFormulaResult);
        Assert.Equal(3, defaults.ArticleFormulaTerms.Count);
        Assert.Equal(4, defaults.ArticleSections.Count);
        Assert.Equal(3, defaults.ArticleReferences.Count);
        Assert.Equal(3, defaults.ArticleReferences[1].Links.Count);
        Assert.Equal("assets/sugarista-logo.svg", defaults.LogoImageUrl);
        Assert.Equal("منوی جدید صبحانه", defaults.MenuTitle);
        Assert.Equal("#0C344F", defaults.PrimaryColor);
        Assert.Equal("#AA3171", defaults.AccentColor);
        Assert.Equal("#E5AA2F", defaults.GoldColor);
        Assert.Equal("#FEFDF1", defaults.BackgroundColor);
        Assert.True(defaults.ShowArticle);
        Assert.True(defaults.ShowArticleFormula);
        Assert.True(defaults.ShowArticleReferences);
        Assert.True(defaults.ShowFooter);
        Assert.Equal(3, defaults.NavLinks.Count);
        Assert.Equal(4, defaults.MenuItems.Count);
        Assert.Equal(new[] { "کروسان", "سیمیت", "خاچاپوری", "وافل" }, defaults.MenuItems.Select(item => item.TitleFa));
    }

    [Fact]
    public void Resolve_WhenJsonIsMissingOrBroken_ReturnsDefaults()
    {
        var defaultBadge = LandingSettingsResolver.CreateDefaults().ArticleBadge;

        Assert.Equal(defaultBadge, LandingSettingsResolver.Resolve(null).ArticleBadge);
        Assert.Equal(defaultBadge, LandingSettingsResolver.Resolve("   ").ArticleBadge);
        Assert.Equal(defaultBadge, LandingSettingsResolver.Resolve("{not-json").ArticleBadge);
        Assert.Equal(defaultBadge, LandingSettingsResolver.Resolve("null").ArticleBadge);
    }

    [Fact]
    public void SerializeAndResolve_RoundTripsEveryEditableField()
    {
        var custom = LandingSettingsResolver.CreateDefaults() with
        {
            MetaTitle = "عنوان تازه",
            MetaDescription = "توضیح متا",
            ThemeColor = "#123456",
            LogoImageUrl = "uploads/images/logo.webp",
            LogoAlt = "لوگوی تازه",
            BrandTitleEn = "NEW BRAND",
            BrandSubtitle = "زیرعنوان",
            ShowHeaderNav = false,
            HeaderCtaLabel = "برو به منو",
            HeaderCtaUrl = "/menu#visit",
            NavLinks = [new LandingNavLink("لینک", "/menu", false, 4)],

            ShowArticle = false,
            ArticleBadge = "نشان مقاله",
            ArticleTitlePrefix = "پیشوند عنوان",
            ArticleTitleLatin = "Latin 2",
            ArticleTitleSuffix = "پسوند عنوان",
            ArticleLead = "**لید**\nخط دوم لید",
            ArticleIntro = "مقدمه **مقاله**\nپاراگراف دوم",
            ArticleSections =
            [
                new LandingArticleSection("عنوان بخش", "خط اول\n**خط دوم** [لینک](https://example.com/a)")
            ],
            ShowArticleFormula = false,
            ArticleFormulaTerms = [new LandingFormulaTerm("یک", "معنی یک")],
            ArticleFormulaResult = "نتیجهٔ فرمول",
            ArticleFormulaSub = "زیرنویس فرمول",
            ShowArticleClosing = false,
            ArticleClosingHeading = "عنوان پایانی",
            ArticleClosingBody = "متن پایانی",
            ShowArticleReferences = false,
            ArticleReferencesTitle = "عنوان منابع",
            ArticleReferences =
            [
                new LandingReferenceItem("منبع یک", [new LandingReferenceLink("لینک منبع", "https://example.com/ref")])
            ],
            ShowArticleEditorialNote = false,
            ArticleEditorialNoteTitle = "عنوان یادداشت",
            ArticleEditorialNoteText = "متن یادداشت شفافیت",

            ShowMenuSection = false,
            MenuKicker = "کیکر منو",
            MenuTitle = "عنوان منو",
            MenuDescription = "توضیح منو",
            MenuItems =
            [
                new LandingMenuItem("کارت", "Card", "واریانت", "uploads/images/card.webp", false, 9)
            ],

            ShowCta = false,
            CtaLabel = "سی‌تی‌ای",
            CtaUrl = "https://example.com/menu",
            CtaNote = "نوت **مهم**",
            ShowFooter = false,
            FooterBrand = "برند فوتر",
            FooterTagline = "شعار فوتر",
            PrimaryColor = "#111111",
            AccentColor = "#222222",
            GoldColor = "#333333",
            BackgroundColor = "#444444"
        };

        var resolved = LandingSettingsResolver.Resolve(LandingSettingsResolver.Serialize(custom));

        Assert.Equal("عنوان تازه", resolved.MetaTitle);
        Assert.Equal("توضیح متا", resolved.MetaDescription);
        Assert.Equal("#123456", resolved.ThemeColor);
        Assert.Equal("uploads/images/logo.webp", resolved.LogoImageUrl);
        Assert.Equal("لوگوی تازه", resolved.LogoAlt);
        Assert.Equal("NEW BRAND", resolved.BrandTitleEn);
        Assert.Equal("زیرعنوان", resolved.BrandSubtitle);
        Assert.False(resolved.ShowHeaderNav);
        Assert.Equal("برو به منو", resolved.HeaderCtaLabel);
        Assert.Equal("/menu#visit", resolved.HeaderCtaUrl);
        Assert.Single(resolved.NavLinks);
        Assert.Equal("لینک", resolved.NavLinks[0].Label);
        Assert.False(resolved.NavLinks[0].Visible);

        Assert.False(resolved.ShowArticle);
        Assert.Equal("نشان مقاله", resolved.ArticleBadge);
        Assert.Equal("پیشوند عنوان", resolved.ArticleTitlePrefix);
        Assert.Equal("Latin 2", resolved.ArticleTitleLatin);
        Assert.Equal("پسوند عنوان", resolved.ArticleTitleSuffix);
        Assert.Equal("**لید**\nخط دوم لید", resolved.ArticleLead);
        Assert.Equal("مقدمه **مقاله**\nپاراگراف دوم", resolved.ArticleIntro);
        Assert.Single(resolved.ArticleSections);
        Assert.Equal("عنوان بخش", resolved.ArticleSections[0].Heading);
        Assert.Equal("خط اول\n**خط دوم** [لینک](https://example.com/a)", resolved.ArticleSections[0].Body);
        Assert.False(resolved.ShowArticleFormula);
        Assert.Single(resolved.ArticleFormulaTerms);
        Assert.Equal("یک", resolved.ArticleFormulaTerms[0].Word);
        Assert.Equal("معنی یک", resolved.ArticleFormulaTerms[0].Gloss);
        Assert.Equal("نتیجهٔ فرمول", resolved.ArticleFormulaResult);
        Assert.Equal("زیرنویس فرمول", resolved.ArticleFormulaSub);
        Assert.False(resolved.ShowArticleClosing);
        Assert.Equal("عنوان پایانی", resolved.ArticleClosingHeading);
        Assert.Equal("متن پایانی", resolved.ArticleClosingBody);
        Assert.False(resolved.ShowArticleReferences);
        Assert.Equal("عنوان منابع", resolved.ArticleReferencesTitle);
        Assert.Single(resolved.ArticleReferences);
        Assert.Equal("منبع یک", resolved.ArticleReferences[0].Label);
        Assert.Equal("لینک منبع", resolved.ArticleReferences[0].Links[0].Label);
        Assert.Equal("https://example.com/ref", resolved.ArticleReferences[0].Links[0].Url);
        Assert.False(resolved.ShowArticleEditorialNote);
        Assert.Equal("عنوان یادداشت", resolved.ArticleEditorialNoteTitle);
        Assert.Equal("متن یادداشت شفافیت", resolved.ArticleEditorialNoteText);

        Assert.False(resolved.ShowMenuSection);
        Assert.Equal("عنوان منو", resolved.MenuTitle);
        Assert.Single(resolved.MenuItems);
        Assert.Equal("Card", resolved.MenuItems[0].TitleEn);
        Assert.False(resolved.MenuItems[0].Visible);
        Assert.False(resolved.ShowCta);
        Assert.Equal("سی‌تی‌ای", resolved.CtaLabel);
        Assert.Equal("https://example.com/menu", resolved.CtaUrl);
        Assert.Equal("نوت **مهم**", resolved.CtaNote);
        Assert.False(resolved.ShowFooter);
        Assert.Equal("برند فوتر", resolved.FooterBrand);
        Assert.Equal("شعار فوتر", resolved.FooterTagline);
        Assert.Equal("#111111", resolved.PrimaryColor);
        Assert.Equal("#222222", resolved.AccentColor);
        Assert.Equal("#333333", resolved.GoldColor);
        Assert.Equal("#444444", resolved.BackgroundColor);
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
    public void Sanitize_DropsBlankItemsAndCapsAllLists()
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
                .ToList(),
            ArticleSections = Enumerable.Range(0, 20)
                .Select(index => new LandingArticleSection($"بخش {index}", $"متن {index}"))
                .Append(new LandingArticleSection("", ""))
                .ToList(),
            ArticleFormulaTerms = Enumerable.Range(0, 10)
                .Select(index => new LandingFormulaTerm($"واژه {index}", $"معنی {index}"))
                .Append(new LandingFormulaTerm("", "بدون واژه"))
                .ToList(),
            ArticleReferences = Enumerable.Range(0, 16)
                .Select(index => new LandingReferenceItem(
                    $"منبع {index}",
                    Enumerable.Range(0, 8)
                        .Select(link => new LandingReferenceLink($"پیوند {link}", $"/ref/{index}/{link}"))
                        .Append(new LandingReferenceLink("خطر", "javascript:alert(1)"))
                        .ToList()))
                .ToList()
        };

        var sanitized = LandingSettingsResolver.Sanitize(raw);

        Assert.Equal(LandingSettingsResolver.MaxNavLinks, sanitized.NavLinks.Count);
        Assert.Equal(LandingSettingsResolver.MaxMenuItems, sanitized.MenuItems.Count);
        Assert.Equal(LandingSettingsResolver.MaxArticleSections, sanitized.ArticleSections.Count);
        Assert.Equal(LandingSettingsResolver.MaxFormulaTerms, sanitized.ArticleFormulaTerms.Count);
        Assert.Equal(LandingSettingsResolver.MaxReferenceItems, sanitized.ArticleReferences.Count);
        Assert.All(sanitized.ArticleReferences, item =>
            Assert.Equal(LandingSettingsResolver.MaxReferenceLinks, item.Links.Count));
        Assert.DoesNotContain(sanitized.NavLinks, link => link.Label.Length == 0);
        Assert.DoesNotContain(sanitized.NavLinks, link => link.Url.StartsWith("javascript", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(sanitized.MenuItems, item => item.TitleFa.Length == 0);
        Assert.DoesNotContain(sanitized.ArticleSections, section => section.Heading.Length == 0 && section.Body.Length == 0);
        Assert.DoesNotContain(sanitized.ArticleFormulaTerms, term => term.Word.Length == 0);
        Assert.All(sanitized.ArticleReferences, item =>
            Assert.DoesNotContain(item.Links, link => link.Url.StartsWith("javascript", StringComparison.OrdinalIgnoreCase)));
        Assert.Equal("لینک ۰", sanitized.NavLinks[0].Label);
        Assert.Equal("آیتم ۰", sanitized.MenuItems[0].TitleFa);
        Assert.Equal("بخش ۰", sanitized.ArticleSections[0].Heading);
        Assert.Equal("واژه ۰", sanitized.ArticleFormulaTerms[0].Word);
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
            ArticleBadge = new string('B', 160),
            ArticleLead = new string('L', 1400),
            MenuDescription = new string('D', 900)
        };

        var sanitized = LandingSettingsResolver.Sanitize(raw);

        Assert.Equal("#ABCDEF", sanitized.PrimaryColor);
        Assert.Equal(LandingSettingsResolver.CreateDefaults().AccentColor, sanitized.AccentColor);
        Assert.Equal(LandingSettingsResolver.CreateDefaults().GoldColor, sanitized.GoldColor);
        Assert.Equal(LandingSettingsResolver.CreateDefaults().BackgroundColor, sanitized.BackgroundColor);
        Assert.Equal(120, sanitized.ArticleBadge.Length);
        Assert.Equal(1200, sanitized.ArticleLead.Length);
        Assert.Equal(400, sanitized.MenuDescription.Length);
    }

    [Fact]
    public void Sanitize_StripsAngleBracketsAndKeepsSafeArticleLineBreaks()
    {
        var sanitized = LandingSettingsResolver.Sanitize(
            LandingSettingsResolver.CreateDefaults() with
            {
                ArticleLead = "<script>alert(1)</script>",
                ArticleIntro = "خط اول\r\n\r\n  خط دوم <b>متن</b>\n\n",
                ArticleSections =
                [
                    new LandingArticleSection("<b>عنوان</b>", "پاراگراف اول\n\nپاراگراف دوم <i>مورب</i>"),
                ],
                ArticleClosingBody = "<img src=x onerror=alert(1)>",
                ArticleEditorialNoteText = "یادداشت <b>شفاف</b>",
                MenuItems =
                [
                    new LandingMenuItem("<b>کروسان</b>", "Croissant", "<i>موز</i>", "assets/photo.jpg", true, 1)
                ]
            });

        Assert.DoesNotContain('<', sanitized.ArticleLead);
        Assert.DoesNotContain('>', sanitized.ArticleLead);
        Assert.Equal("خط اول\nخط دوم bمتن/b", sanitized.ArticleIntro);
        Assert.DoesNotContain('<', sanitized.ArticleSections[0].Heading);
        Assert.Equal("پاراگراف اول\nپاراگراف دوم iمورب/i", sanitized.ArticleSections[0].Body);
        Assert.DoesNotContain('<', sanitized.ArticleClosingBody);
        Assert.DoesNotContain('>', sanitized.ArticleClosingBody);
        Assert.DoesNotContain('<', sanitized.ArticleEditorialNoteText);
        Assert.DoesNotContain('<', sanitized.MenuItems[0].TitleFa);
        Assert.DoesNotContain('<', sanitized.MenuItems[0].Variants);
    }

    [Fact]
    public void Sanitize_PreservesInlineMarkupForTheArticleRenderer()
    {
        var sanitized = LandingSettingsResolver.Sanitize(
            LandingSettingsResolver.CreateDefaults() with
            {
                ArticleLead = "نام **«شوگریستا»** و `Sugarista`",
                ArticleSections =
                [
                    new LandingArticleSection(
                        "عنوان",
                        "متن *مورب* و [پیوند](https://example.com/a) **پررنگ**")
                ]
            });

        Assert.Equal("نام **«شوگریستا»** و `Sugarista`", sanitized.ArticleLead);
        Assert.Equal(
            "متن *مورب* و [پیوند](https://example.com/a) **پررنگ**",
            sanitized.ArticleSections[0].Body);
    }

    [Fact]
    public void Sanitize_LocalizesDigitsInPersianCopyButLeavesLatinFieldsAlone()
    {
        var sanitized = LandingSettingsResolver.Sanitize(
            LandingSettingsResolver.CreateDefaults() with
            {
                ArticleIntro = "بخش 2 مقاله از ساعت 8",
                ArticleClosingHeading = "صبح‌های 8 کافه",
                ArticleFormulaSub = "از ساعت 8 صبح",
                CtaNote = "منو هر روز از ساعت 8 صبح",
                MetaTitle = "از 8 صبح",
                BrandSubtitle = "از ٨ صبح",
                ArticleTitleLatin = "Sugarista 2",
                BrandTitleEn = "SUGARISTA CAFÉ 2",
                MenuItems =
                [
                    new LandingMenuItem("کارت 3", "Card 3", "۲ عدد", "assets/photo.jpg", true, 1)
                ]
            });

        Assert.Equal("بخش ۲ مقاله از ساعت ۸", sanitized.ArticleIntro);
        Assert.Equal("صبح‌های ۸ کافه", sanitized.ArticleClosingHeading);
        Assert.Equal("از ساعت ۸ صبح", sanitized.ArticleFormulaSub);
        Assert.Equal("منو هر روز از ساعت ۸ صبح", sanitized.CtaNote);
        Assert.Equal("از ۸ صبح", sanitized.MetaTitle);
        Assert.Equal("از ۸ صبح", sanitized.BrandSubtitle);
        Assert.Equal("کارت ۳", sanitized.MenuItems[0].TitleFa);

        // Latin-facing fields keep their digits untouched.
        Assert.Equal("Sugarista 2", sanitized.ArticleTitleLatin);
        Assert.Equal("SUGARISTA CAFÉ 2", sanitized.BrandTitleEn);
        Assert.Equal("Card 3", sanitized.MenuItems[0].TitleEn);

        // URLs never contain localized digits.
        Assert.Equal("assets/photo.jpg", sanitized.MenuItems[0].ImageUrl);
    }

    [Fact]
    public void Sanitize_IsIdempotentForLocalizedDigits()
    {
        var once = LandingSettingsResolver.Sanitize(
            LandingSettingsResolver.CreateDefaults() with { ArticleFormulaSub = "از 8 صبح" });

        var twice = LandingSettingsResolver.Sanitize(once);

        Assert.Equal("از ۸ صبح", once.ArticleFormulaSub);
        Assert.Equal(once.ArticleFormulaSub, twice.ArticleFormulaSub);
    }

    [Fact]
    public void Sanitize_PreservesExplicitlyClearedTextFields()
    {
        var raw = LandingSettingsResolver.CreateDefaults() with
        {
            BrandTitleEn = "",
            ArticleBadge = "   ",
            ArticleClosingHeading = "",
            MenuTitle = ""
        };

        var sanitized = LandingSettingsResolver.Sanitize(raw);
        var resolved = LandingSettingsResolver.Resolve(LandingSettingsResolver.Serialize(raw));

        // Clearing fields in the admin must stay empty instead of silently
        // snapping back to the default copy.
        Assert.Equal(string.Empty, sanitized.BrandTitleEn);
        Assert.Equal(string.Empty, sanitized.ArticleBadge);
        Assert.Equal(string.Empty, sanitized.ArticleClosingHeading);
        Assert.Equal(string.Empty, sanitized.MenuTitle);
        Assert.Equal(string.Empty, resolved.BrandTitleEn);
        Assert.Equal(string.Empty, resolved.ArticleBadge);
        Assert.Equal(string.Empty, resolved.ArticleClosingHeading);
        Assert.Equal(string.Empty, resolved.MenuTitle);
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
