// Landing page contract test (dependency-free — run with plain node)
//
// The landing page is now fully admin-managed: copy, images, links, cards,
// colours and the master on/off switch. This suite locks the three things that
// can silently break that promise:
//   1. assets/js/landingCore.js filtering/URL/rich-text/palette logic
//   2. index.html hooks + landing.js actually covering them
//   3. the admin editor exposing every field the API stores, and the proxy
//      gate using the same marker file the API writes
//
// Usage: node tests/landingPage.test.mjs   (exit 1 on failure)

import { readFileSync } from "node:fs";
import { fileURLToPath } from "node:url";
import { dirname, join } from "node:path";

import {
  etymologyAriaLabel,
  isVisible,
  landingMeta,
  normalizeLandingPayload,
  paletteVariables,
  parseRichText,
  resolveUrl,
  selectArticleSections,
  selectFormulaTerms,
  selectMenuItems,
  selectNavLinks,
  selectReferenceItems,
  shouldRedirectToMenu,
  splitParagraphs,
} from "../assets/js/landingCore.js";

const root = join(dirname(fileURLToPath(import.meta.url)), "..");
const repoRoot = join(root, "..");

const failures = [];
let assertions = 0;

function check(condition, message) {
  assertions += 1;
  if (!condition) failures.push(message);
}

function equal(actual, expected, message) {
  assertions += 1;
  const a = JSON.stringify(actual);
  const e = JSON.stringify(expected);
  if (a !== e) failures.push(`${message}\n    expected: ${e}\n    actual:   ${a}`);
}

/* ── 1. Core helpers ─────────────────────────────────────────────────── */

equal(normalizeLandingPayload(null), { enabled: true, settings: {} }, "missing payload defaults to enabled with empty settings");
equal(normalizeLandingPayload({ settings: null }).settings, {}, "null settings becomes an empty object");
equal(shouldRedirectToMenu({ enabled: false, settings: {} }), true, "enabled:false redirects to /menu");
equal(shouldRedirectToMenu({ enabled: true, settings: {} }), false, "enabled:true renders the landing");
equal(shouldRedirectToMenu(null), false, "a broken payload keeps the static landing (no redirect)");

const settings = {
  navLinks: [
    { label: "دوم", url: "/two", visible: true, displayOrder: 2 },
    { label: "پنهان", url: "/hidden", visible: false, displayOrder: 1 },
    { label: "اول", url: "/one", displayOrder: 1 },
    { label: "", url: "/blank", visible: true, displayOrder: 3 },
    { label: "خطر", url: "javascript:alert(1)", visible: true, displayOrder: 0 },
  ],
  menuItems: [
    { titleFa: "دوم", titleEn: "Two", variants: "v2", imageUrl: "assets/photos/two.jpg", visible: true, displayOrder: 2 },
    { titleFa: "پنهان", titleEn: "Hidden", imageUrl: "assets/photos/h.jpg", visible: false, displayOrder: 1 },
    { titleFa: "اول", titleEn: "One", variants: "v1", imageUrl: "/api/files/one.webp", displayOrder: 1 },
    { titleFa: "", titleEn: "Blank", imageUrl: "assets/photos/b.jpg", visible: true, displayOrder: 4 },
    { titleFa: "خطر", titleEn: "Evil", imageUrl: "javascript:alert(1)", visible: true, displayOrder: 0 },
  ],
  articleSections: [
    { heading: "بخش", body: "متن **مهم**" },
    { heading: "", body: "" },
  ],
  articleFormulaTerms: [
    { word: "شو", gloss: "شب" },
    { word: "", gloss: "بدون واژه" },
  ],
  articleReferences: [
    {
      label: "منبع",
      links: [
        { label: "سالم", url: "https://example.com/a" },
        { label: "خطر", url: "javascript:alert(1)" },
        { label: "", url: "https://example.com/b" },
      ],
    },
    { label: "", links: [] },
  ],
};

equal(
  selectNavLinks(settings).map((link) => link.label),
  ["اول", "دوم"],
  "nav links: visible valid entries only, ordered by displayOrder",
);
equal(
  selectNavLinks(settings).map((link) => link.url),
  ["/one", "/two"],
  "nav links keep safe same-site paths",
);

const cards = selectMenuItems(settings);
equal(cards.map((card) => card.titleFa), ["خطر", "اول", "دوم"], "menu cards: visible valid titles only, ordered");
equal(cards[0].imageUrl, "", "an unsafe card image is dropped but the card stays editable");
equal(cards[1].imageUrl, "/api/files/one.webp", "absolute same-site upload paths pass through");
equal(cards[2].imageUrl, "/assets/photos/two.jpg", "bundled asset paths become root-relative");
equal(selectMenuItems({ menuItems: [settings.menuItems[3]] }).length, 0, "title-less cards are dropped");

equal(selectArticleSections(settings), [{ heading: "بخش", body: "متن **مهم**" }], "article sections keep heading/body and drop blank ones");
equal(selectFormulaTerms(settings), [{ word: "شو", gloss: "شب" }], "formula terms keep word/gloss and drop word-less entries");
equal(
  selectReferenceItems(settings),
  [{ label: "منبع", links: [{ label: "سالم", url: "https://example.com/a" }] }],
  "references drop unsafe/blank links and empty rows",
);

equal(splitParagraphs("خط اول\r\n\r\n  خط دوم  \n"), ["خط اول", "خط دوم"], "paragraphs split on line breaks and trim empties");
equal(
  parseRichText("نام **«شوگریستا»** و `Sugarista`"),
  [
    { type: "text", text: "نام " },
    {
      type: "strong",
      children: [{ type: "text", text: "«شوگریستا»" }],
    },
    { type: "text", text: " و " },
    { type: "latin", text: "Sugarista" },
  ],
  "rich text parses bold and latin runs",
);
equal(
  parseRichText("[سالم](https://example.com/a) و [خطر](javascript:alert(1))"),
  [
    {
      type: "link",
      url: "https://example.com/a",
      children: [{ type: "text", text: "سالم" }],
    },
    { type: "text", text: " و " },
    { type: "text", text: "خطر" },
  ],
  "rich text links keep safe URLs and degrade unsafe ones to plain text",
);
equal(parseRichText("*مورب* و **پررنگ**"), [
  { type: "em", children: [{ type: "text", text: "مورب" }] },
  { type: "text", text: " و " },
  { type: "strong", children: [{ type: "text", text: "پررنگ" }] },
], "rich text parses italic and bold");

equal(resolveUrl("assets/logo.svg"), "/assets/logo.svg", "relative asset path is rooted");
equal(resolveUrl("/menu#visit"), "/menu#visit", "root-relative link passes through");
equal(resolveUrl("#etymology"), "#etymology", "anchor passes through");
equal(resolveUrl("https://example.com/a"), "https://example.com/a", "https URL passes through");
equal(resolveUrl("javascript:alert(1)"), null, "javascript: is rejected");
equal(resolveUrl("data:text/html,x"), null, "data: is rejected");
equal(resolveUrl("//evil.example.com/x"), null, "protocol-relative URL is rejected");
equal(resolveUrl("a b.jpg"), null, "whitespace in a path is rejected");
equal(resolveUrl(""), null, "empty URL is rejected");

equal(
  paletteVariables({
    primaryColor: "#0c344f",
    accentColor: "#AA3171",
    goldColor: "not-a-colour",
    backgroundColor: "#FEFDF1",
  }),
  { "--ink-navy": "#0c344f", "--accent-berry": "#AA3171", "--bg-cream": "#FEFDF1" },
  "valid colours map to CSS variables, invalid ones are ignored",
);

equal(
  landingMeta({ metaTitle: "عنوان", metaDescription: "توضیح", themeColor: "#123ABC" }),
  { title: "عنوان", description: "توضیح", themeColor: "#123ABC" },
  "meta fields are forwarded when present",
);
equal(landingMeta({ metaTitle: "", themeColor: "red" }), {}, "empty/invalid meta values are ignored");

equal(isVisible({ showRibbon: false }, "showRibbon"), false, "explicit false hides a section");
equal(isVisible({ showRibbon: true }, "showRibbon"), true, "explicit true shows a section");
equal(isVisible({}, "showRibbon"), true, "missing toggle defaults to visible");

equal(
  etymologyAriaLabel({ etymologyWordOne: "شو", etymologyWordTwo: "گر", etymologyWordThree: "ایستا", etymologyMeaning: "محلی برای گذراندن شب" }),
  "شو به‌علاوه گر به‌علاوه ایستا، به معنای محلی برای گذراندن شب",
  "etymology aria label follows the edited words",
);

/* ── 2. index.html + landing.js cover every hook ─────────────────────── */

const indexHtml = readFileSync(join(root, "index.html"), "utf8");
const landingJs = readFileSync(join(root, "assets", "js", "landing.js"), "utf8");
const landingCss = readFileSync(join(root, "assets", "css", "landing.css"), "utf8");

check(indexHtml.includes('src="assets/js/landing.js"'), "index.html loads the landing renderer");
check(indexHtml.includes('src="assets/js/config.js"'), "index.html loads the API base URL config");

const hookIds = [
  ...landingJs.matchAll(/(?:byId|setText|setOptionalText|setLink|setHref|setImage|setHidden)\("([^"]+)"/g),
].map((match) => match[1]);
check(hookIds.length > 25, `landing.js should drive many hooks (found ${hookIds.length})`);
for (const id of new Set(hookIds)) {
  check(indexHtml.includes(`id="${id}"`), `index.html exposes the hook id="${id}" used by landing.js`);
}

check(landingJs.includes("textContent"), "landing.js writes text with textContent (no HTML injection)");
check(!landingJs.includes("innerHTML"), "landing.js must never use innerHTML for admin copy");
check(landingJs.includes("createElement"), "landing.js renders rich story markup with DOM APIs");
check(landingJs.includes('window.location.replace("/menu")'), "a disabled payload redirects stale HTML to /menu");
check(landingJs.includes("/landing"), "landing.js reads the public landing endpoint");
check(landingCss.includes(".lp-hidden"), "CSS provides a strong hide class for admin toggles");
check(indexHtml.includes('id="lp-menu-grid"'), "menu grid hook exists");
check(indexHtml.includes('id="lp-etymology"'), "etymology section hook exists");
check(indexHtml.includes('id="lp-story-btn"'), "story modal trigger button exists");
check(indexHtml.includes('id="lp-story-modal"'), "story modal exists");
check(indexHtml.includes('id="lp-story-sections"'), "story article sections hook exists");
check(indexHtml.includes('id="lp-story-formula"'), "story formula card hook exists");
check(indexHtml.includes('id="lp-story-references-list"'), "story references list hook exists");
check(indexHtml.includes('id="lp-story-editorial-note"'), "story editorial note hook exists");
check(indexHtml.includes('role="dialog"'), "story modal exposes dialog semantics");
check(landingJs.includes("Escape"), "story modal closes with Escape");
check(indexHtml.includes('id="lp-footer"'), "footer hook exists");
check(indexHtml.includes('id="lp-nav"'), "header nav hook exists");

// Zero runtime internet dependency: no external styles/scripts/fonts/images.
const externalRefs = [...indexHtml.matchAll(/(?:src|href)="([^"]+)"/g)]
  .map((match) => match[1])
  .filter((url) => /^(https?:)?\/\//i.test(url));
equal(externalRefs, [], "index.html must not reference external URLs");
check(!landingCss.includes("fonts.googleapis.com"), "landing CSS self-hosts fonts");
const landingJsSources = [landingJs, readFileSync(join(root, "assets", "js", "landingCore.js"), "utf8")];
for (const source of landingJsSources) {
  check(!/https?:\/\//.test(source), "landing scripts contain no external URLs");
}

/* ── 3. Admin editor covers the API contract ─────────────────────────── */

const settingsSource = readFileSync(
  join(repoRoot, "Sugarista", "src", "Sugarista.Application", "Landing", "LandingPageSettings.cs"),
  "utf8",
);
const adminPage = readFileSync(join(repoRoot, "Sugarista-Admin", "src", "pages", "LandingPage.jsx"), "utf8");

const settingFields = [
  ...settingsSource.matchAll(/public\s+(?:string|bool|IReadOnlyList<[^>]+>)\s+(\w+)\s*\{\s*get;\s*init;\s*\}/g),
].map((match) => match[1]);

check(settingFields.length > 30, `expected the full landing schema (found ${settingFields.length} fields)`);
for (const field of settingFields) {
  const camel = field.charAt(0).toLowerCase() + field.slice(1);
  check(adminPage.includes(camel), `admin editor exposes the API field "${camel}"`);
}

check(adminPage.includes("/admin/landing"), "admin page loads the landing endpoint");
check(adminPage.includes("normalizeDigits: false"), "landing copy keeps Persian digits (no ASCII normalisation)");
check(adminPage.includes("/admin/landing/visibility"), "admin page wires the master switch endpoint");
check(adminPage.includes("/admin/landing/reset"), "admin page wires the reset endpoint");
check(adminPage.includes("PERMISSIONS.landing.update"), "admin page checks the landing update permission");
check(adminPage.includes("ImageUploader"), "admin page can replace the logo and card photos");
check(adminPage.includes("navLinks"), "admin page edits header navigation");
check(adminPage.includes("menuItems"), "admin page edits breakfast cards");
check(adminPage.includes("showStory"), "admin page exposes the story modal toggle");
check(adminPage.includes("storyButtonLabel"), "admin page edits the story button label");
check(adminPage.includes("articleSections"), "admin page edits article sections");
check(adminPage.includes("articleFormulaTerms"), "admin page edits formula terms");
check(adminPage.includes("articleReferences"), "admin page edits references");

const adminRoutes = readFileSync(join(repoRoot, "Sugarista-Admin", "src", "adminRoutes.js"), "utf8");
check(adminRoutes.includes("id: 'landing'"), "the admin panel registers a dedicated landing route");
const adminLayout = readFileSync(join(repoRoot, "Sugarista-Admin", "src", "layout", "AdminLayout.jsx"), "utf8");
check(adminLayout.includes("'landing'"), "the landing route appears in the sidebar");
const appSource = readFileSync(join(repoRoot, "Sugarista-Admin", "src", "App.jsx"), "utf8");
check(appSource.includes("LandingPage"), "App.jsx mounts the landing page component");

/* ── 4. Backend + proxy contract ─────────────────────────────────────── */

const landingController = readFileSync(
  join(repoRoot, "Sugarista", "src", "Sugarista.Api", "Controllers", "LandingController.cs"),
  "utf8",
);
check(landingController.includes('"api/landing"'), "public API exposes GET /api/landing");

const adminController = readFileSync(
  join(repoRoot, "Sugarista", "src", "Sugarista.Api", "Controllers", "AdminLandingController.cs"),
  "utf8",
);
for (const marker of ['[HttpPut]', '[HttpPatch("visibility")]', '[HttpPost("reset")]', "SetLandingEnabled"]) {
  check(adminController.includes(marker), `admin landing controller contains ${marker}`);
}

const appSetupStore = readFileSync(
  join(repoRoot, "Sugarista", "src", "Sugarista.Infrastructure", "Settings", "AppSetupStore.cs"),
  "utf8",
);
check(appSetupStore.includes("route-flag-landing-disabled"), "AppSetupStore writes the landing marker");

const digitMiddleware = readFileSync(
  join(repoRoot, "Sugarista", "src", "Sugarista.Api", "Middleware", "DigitNormalizationMiddleware.cs"),
  "utf8",
);
check(
  digitMiddleware.includes('path.StartsWithSegments("/api/admin/landing")'),
  "digit normalisation skips landing copy so Persian numerals survive",
);

const nginx = readFileSync(join(repoRoot, "deploy", "nginx", "default.conf"), "utf8");
check(nginx.includes("route-flag-landing-disabled"), "nginx reads the same landing marker");
check(nginx.includes("@landing_disabled"), "nginx has a named landing-off location");
check(nginx.includes("proxy_pass http://$public_upstream/menu;"), "nginx serves the digital menu when the landing is off");
check(!nginx.includes("/menu.html;"), "the landing-off path avoids the /menu.html → /menu redirect");
check(nginx.includes("location = /index.html"), "direct /index.html follows the switch");

/* ── Report ──────────────────────────────────────────────────────────── */

if (failures.length > 0) {
  console.error(`\n✗ landingPage: ${failures.length} of ${assertions} checks failed\n`);
  for (const failure of failures) console.error(`  • ${failure}`);
  process.exit(1);
}

console.log(`✓ landingPage: ${assertions} checks passed`);
