/**
 * Admin-side helpers for the landing editor. Kept free of React and browser
 * globals (callers pass the origin) so the node test suite can verify them.
 */

export const MAX_LANDING_NAV_LINKS = 8
export const MAX_LANDING_MENU_ITEMS = 8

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

export function normalizeLandingForm(settings) {
  const source = settings && typeof settings === 'object' ? settings : {}
  return {
    ...EMPTY_LANDING_FORM,
    ...source,
    navLinks: Array.isArray(source.navLinks) ? source.navLinks : [],
    menuItems: Array.isArray(source.menuItems) ? source.menuItems : [],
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
  const navLinks = Array.isArray(form.navLinks) ? form.navLinks : []
  const menuItems = Array.isArray(form.menuItems) ? form.menuItems : []

  return {
    ...form,
    navLinks: navLinks.slice(0, MAX_LANDING_NAV_LINKS).map((link, index) => ({
      ...link,
      visible: link.visible !== false,
      displayOrder: index + 1,
    })),
    menuItems: menuItems.slice(0, MAX_LANDING_MENU_ITEMS).map((item, index) => ({
      ...item,
      visible: item.visible !== false,
      displayOrder: index + 1,
    })),
  }
}
