/**
 * Admin-side helpers for the landing editor. Kept free of React and browser
 * globals (callers pass the origin) so the node test suite can verify them.
 */

export const MAX_LANDING_NAV_LINKS = 8
export const MAX_LANDING_MENU_ITEMS = 8
export const MAX_LANDING_ARTICLE_SECTIONS = 16
export const MAX_LANDING_FORMULA_TERMS = 6
export const MAX_LANDING_REFERENCE_ITEMS = 12
export const MAX_LANDING_REFERENCE_LINKS = 4

export const EMPTY_LANDING_FORM = {
  metaTitle: '',
  metaDescription: '',
  themeColor: '#FEFDF1',
  logoImageUrl: 'assets/sugarista-logo.svg',
  logoAlt: '',
  brandTitleEn: '',
  brandSubtitle: '',
  showHeaderNav: true,
  headerCtaLabel: '',
  headerCtaUrl: '/menu',
  navLinks: [],
  eyebrowText: '',
  wordmark: '',
  subtitleEn: '',
  titleFa: '',
  showRibbon: true,
  ribbonText: '',
  showEtymology: true,
  etymologyKicker: '',
  etymologyTitle: '',
  etymologyWordOne: '',
  etymologyWordTwo: '',
  etymologyWordThree: '',
  etymologyMeaning: '',
  etymologyDescription: '',
  showStory: true,
  storyButtonLabel: '',
  storyModalCloseLabel: '',
  articleBadge: '',
  articleTitlePrefix: '',
  articleTitleLatin: '',
  articleTitleSuffix: '',
  articleLead: '',
  articleIntro: '',
  articleSections: [],
  showArticleFormula: true,
  articleFormulaTerms: [],
  articleFormulaResult: '',
  articleFormulaSub: '',
  showArticleClosing: true,
  articleClosingHeading: '',
  articleClosingBody: '',
  showArticleReferences: true,
  articleReferencesTitle: '',
  articleReferences: [],
  showArticleEditorialNote: true,
  articleEditorialNoteTitle: '',
  articleEditorialNoteText: '',
  showMenuSection: true,
  menuKicker: '',
  menuTitle: '',
  menuDescription: '',
  menuItems: [],
  showCta: true,
  ctaLabel: '',
  ctaUrl: '/menu',
  ctaNote: '',
  showFooter: true,
  footerBrand: '',
  footerTagline: '',
  primaryColor: '#0C344F',
  accentColor: '#AA3171',
  goldColor: '#E5AA2F',
  backgroundColor: '#FEFDF1',
}

function asArray(value) {
  return Array.isArray(value) ? value : []
}

export function normalizeLandingForm(settings) {
  const source = settings && typeof settings === 'object' ? settings : {}
  return {
    ...EMPTY_LANDING_FORM,
    ...source,
    navLinks: asArray(source.navLinks),
    articleSections: asArray(source.articleSections),
    articleFormulaTerms: asArray(source.articleFormulaTerms),
    articleReferences: asArray(source.articleReferences).map((item) => ({
      ...item,
      links: asArray(item?.links),
    })),
    menuItems: asArray(source.menuItems),
  }
}

/**
 * Uploads come back as absolute URLs. Same-site images are stored as portable
 * root-relative paths so a database dumped on localhost still works in
 * production; third-party URLs are kept untouched.
 */
export function toStoredImageUrl(value, origin = '') {
  if (!value) return ''

  try {
    const url = new URL(value, origin || undefined)
    if (origin && url.origin === new URL(origin).origin) {
      return `${url.pathname}${url.search}`
    }
  } catch {
    // Not a URL — keep the raw value.
  }

  return value
}

/** Bundled assets are stored without a leading slash; previews need one. */
export function toPreviewImageUrl(value) {
  if (!value) return ''
  if (/^(https?:)?\/\//i.test(value) || value.startsWith('/') || value.startsWith('#')) {
    return value
  }
  return `/${value}`
}

/** Shapes the editor state into the exact API contract (order + visibility). */
export function buildLandingPayload(form = {}) {
  const navLinks = asArray(form.navLinks)
  const articleSections = asArray(form.articleSections)
  const articleFormulaTerms = asArray(form.articleFormulaTerms)
  const articleReferences = asArray(form.articleReferences)
  const menuItems = asArray(form.menuItems)

  return {
    ...form,
    navLinks: navLinks.slice(0, MAX_LANDING_NAV_LINKS).map((link, index) => ({
      ...link,
      visible: link.visible !== false,
      displayOrder: index + 1,
    })),
    articleSections: articleSections
      .slice(0, MAX_LANDING_ARTICLE_SECTIONS)
      .map((section) => ({
        heading: String(section?.heading ?? ''),
        body: String(section?.body ?? ''),
      })),
    articleFormulaTerms: articleFormulaTerms
      .slice(0, MAX_LANDING_FORMULA_TERMS)
      .map((term) => ({
        word: String(term?.word ?? ''),
        gloss: String(term?.gloss ?? ''),
      })),
    articleReferences: articleReferences
      .slice(0, MAX_LANDING_REFERENCE_ITEMS)
      .map((item) => ({
        label: String(item?.label ?? ''),
        links: asArray(item?.links)
          .slice(0, MAX_LANDING_REFERENCE_LINKS)
          .map((link) => ({
            label: String(link?.label ?? ''),
            url: String(link?.url ?? ''),
          })),
      })),
    menuItems: menuItems.slice(0, MAX_LANDING_MENU_ITEMS).map((item, index) => ({
      ...item,
      visible: item.visible !== false,
      displayOrder: index + 1,
    })),
  }
}
