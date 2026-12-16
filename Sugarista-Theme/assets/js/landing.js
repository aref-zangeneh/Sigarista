/* ─────────────────────────────────────────────────────────────
   Sugarista landing — renders every element from the admin panel.
   The HTML ships with the Sugarista defaults so the page stays
   readable if the API is briefly unreachable; this script then
   replaces each hook with the saved content.
   ───────────────────────────────────────────────────────────── */
import {
  etymologyAriaLabel,
  isVisible,
  landingMeta,
  normalizeLandingPayload,
  paletteVariables,
  resolveUrl,
  selectMenuItems,
  selectNavLinks,
  shouldRedirectToMenu,
} from "./landingCore.js"

const API_BASE_URL = window.SUGARISTA_API_BASE_URL || "/api"

function byId(id) {
  return document.getElementById(id)
}

function setText(id, value) {
  const element = byId(id)
  if (element && typeof value === "string") {
    element.textContent = value
  }
}

function setOptionalText(id, value) {
  setText(id, value)
}

function setLink(id, url, label) {
  const element = byId(id)
  if (!element) return
  const safeUrl = resolveUrl(url)
  if (safeUrl) element.setAttribute("href", safeUrl)
  if (typeof label === "string") element.textContent = label
}

function setHref(id, url) {
  const element = byId(id)
  const safeUrl = resolveUrl(url)
  if (element && safeUrl) element.setAttribute("href", safeUrl)
}

function setImage(id, url, alt) {
  const element = byId(id)
  if (!element) return
  const safeUrl = resolveUrl(url)
  if (safeUrl) element.setAttribute("src", safeUrl)
  if (typeof alt === "string") element.setAttribute("alt", alt)
}

function setHidden(id, hidden) {
  const element = byId(id)
  if (element) element.classList.toggle("lp-hidden", hidden)
}

function renderNavLinks(settings) {
  const nav = byId("lp-nav")
  if (!nav) return

  const links = selectNavLinks(settings)
  if (!links.length) {
    nav.replaceChildren()
    return
  }

  const fragment = document.createDocumentFragment()
  for (const link of links) {
    const anchor = document.createElement("a")
    anchor.setAttribute("href", link.url)
    anchor.textContent = link.label
    fragment.append(anchor)
  }
  nav.replaceChildren(fragment)
}

function renderMenuCards(settings) {
  const grid = byId("lp-menu-grid")
  if (!grid) return

  const fragment = document.createDocumentFragment()
  for (const item of selectMenuItems(settings)) {
    const card = document.createElement("article")
    card.className = "menu-card"

    const art = document.createElement("div")
    art.className = "menu-card-art"
    art.setAttribute("aria-hidden", "true")

    if (item.imageUrl) {
      const image = document.createElement("img")
      image.setAttribute("src", item.imageUrl)
      image.setAttribute("width", "560")
      image.setAttribute("height", "360")
      image.setAttribute("alt", "")
      image.setAttribute("loading", "lazy")
      image.setAttribute("decoding", "async")
      art.append(image)
    }

    const body = document.createElement("div")
    body.className = "menu-card-body"

    if (item.titleEn) {
      const english = document.createElement("p")
      english.className = "menu-card-en"
      english.setAttribute("lang", "en")
      english.textContent = item.titleEn
      body.append(english)
    }

    const title = document.createElement("h3")
    title.className = "menu-card-title"
    title.textContent = item.titleFa
    body.append(title)

    if (item.variants) {
      const variants = document.createElement("p")
      variants.className = "menu-card-variants"
      variants.textContent = item.variants
      body.append(variants)
    }

    card.append(art, body)
    fragment.append(card)
  }

  grid.replaceChildren(fragment)
}

function applyMeta(settings) {
  const meta = landingMeta(settings)
  if (meta.title) document.title = meta.title
  if (meta.description) {
    const description = document.querySelector('meta[name="description"]')
    if (description) description.setAttribute("content", meta.description)
  }
  if (meta.themeColor) {
    const themeColor = document.querySelector('meta[name="theme-color"]')
    if (themeColor) themeColor.setAttribute("content", meta.themeColor)
  }
}

function applyPalette(settings) {
  const root = document.documentElement
  for (const [name, value] of Object.entries(paletteVariables(settings))) {
    root.style.setProperty(name, value)
  }
}

export function applyLandingSettings(settings = {}) {
  applyMeta(settings)
  applyPalette(settings)

  // Header
  setImage("lp-logo", settings.logoImageUrl, settings.logoAlt)
  setImage("lp-footer-logo", settings.logoImageUrl, settings.logoAlt)
  const brandLink = byId("lp-brand-link")
  if (brandLink && typeof settings.logoAlt === "string" && settings.logoAlt.length > 0) {
    brandLink.setAttribute("aria-label", settings.logoAlt)
  }
  const favicon = byId("lp-favicon")
  const logoUrl = resolveUrl(settings.logoImageUrl)
  if (favicon && logoUrl) favicon.setAttribute("href", logoUrl)

  setText("lp-brand-title", settings.brandTitleEn)
  setOptionalText("lp-brand-sub", settings.brandSubtitle)
  setHidden("lp-nav", settings.showHeaderNav === false)
  renderNavLinks(settings)
  setLink("lp-header-cta", settings.headerCtaUrl, settings.headerCtaLabel)

  // Hero
  setOptionalText("lp-eyebrow-text", settings.eyebrowText)
  setText("lp-wordmark", settings.wordmark)
  setOptionalText("lp-subtitle", settings.subtitleEn)
  setText("lp-title-fa", settings.titleFa)
  setHidden("lp-ribbon", !isVisible(settings, "showRibbon"))
  setText("lp-ribbon-text", settings.ribbonText)

  // Etymology
  const etymologyVisible = isVisible(settings, "showEtymology")
  setHidden("lp-etymology", !etymologyVisible)
  setOptionalText("lp-etymology-kicker", settings.etymologyKicker)
  setText("lp-etymology-title", settings.etymologyTitle)
  setOptionalText("lp-word-one", settings.etymologyWordOne)
  setOptionalText("lp-word-two", settings.etymologyWordTwo)
  setOptionalText("lp-word-three", settings.etymologyWordThree)
  setOptionalText("lp-etymology-meaning", settings.etymologyMeaning)
  setOptionalText("lp-etymology-desc", settings.etymologyDescription)
  const formula = byId("lp-etymology-formula")
  if (formula) {
    const label = etymologyAriaLabel(settings)
    if (label) formula.setAttribute("aria-label", label)
  }

  // Breakfast menu
  setHidden("lp-menu-section", !isVisible(settings, "showMenuSection"))
  setOptionalText("lp-menu-kicker", settings.menuKicker)
  setText("lp-menu-title", settings.menuTitle)
  setOptionalText("lp-menu-desc", settings.menuDescription)
  renderMenuCards(settings)

  // Closing CTA
  setHidden("lp-cta", !isVisible(settings, "showCta"))
  setHref("lp-cta-link", settings.ctaUrl)
  setText("lp-cta-label", settings.ctaLabel)
  setOptionalText("lp-cta-note-text", settings.ctaNote)

  // Footer
  setHidden("lp-footer", !isVisible(settings, "showFooter"))
  setOptionalText("lp-footer-brand", settings.footerBrand)
  setOptionalText("lp-footer-tagline", settings.footerTagline)
}

async function loadLanding() {
  let payload
  try {
    const response = await fetch(`${API_BASE_URL}/landing`, {
      cache: "no-store",
      headers: { Accept: "application/json" },
    })
    if (!response.ok) return
    payload = await response.json()
  } catch {
    // Offline or API restart: keep the static Sugarista defaults.
    return
  }

  if (shouldRedirectToMenu(payload)) {
    window.location.replace("/menu")
    return
  }

  applyLandingSettings(normalizeLandingPayload(payload).settings)
}

if (typeof document !== "undefined") {
  if (document.readyState === "loading") {
    document.addEventListener("DOMContentLoaded", loadLanding, { once: true })
  } else {
    loadLanding()
  }
}
