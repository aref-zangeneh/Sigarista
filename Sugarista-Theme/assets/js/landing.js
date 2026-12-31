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
  parseRichText,
  resolveUrl,
  selectArticleSections,
  selectFormulaTerms,
  selectMenuItems,
  selectNavLinks,
  selectReferenceItems,
  shouldRedirectToMenu,
  splitParagraphs,
} from "./landingCore.js"

const API_BASE_URL = window.SUGARISTA_API_BASE_URL || "/api"
const EXTERNAL_URL = /^https?:\/\//i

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

/* ── Safe rich-text renderer for the story modal (DOM nodes only) ─── */

function appendRichNodes(parent, nodes) {
  for (const node of nodes) {
    if (!node) continue

    if (node.type === "text") {
      parent.append(document.createTextNode(node.text || ""))
      continue
    }

    if (node.type === "strong" || node.type === "em") {
      const element = document.createElement(node.type)
      appendRichNodes(element, node.children || [])
      parent.append(element)
      continue
    }

    if (node.type === "latin") {
      const element = document.createElement("span")
      element.className = "en-term"
      element.setAttribute("lang", "en")
      element.textContent = node.text || ""
      parent.append(element)
      continue
    }

    if (node.type === "link") {
      const safeUrl = resolveUrl(node.url)
      if (!safeUrl) {
        appendRichNodes(parent, node.children || [])
        continue
      }
      const anchor = document.createElement("a")
      anchor.setAttribute("href", safeUrl)
      if (EXTERNAL_URL.test(safeUrl)) {
        anchor.setAttribute("target", "_blank")
        anchor.setAttribute("rel", "noopener noreferrer")
      }
      appendRichNodes(anchor, node.children || [])
      parent.append(anchor)
    }
  }
}

function renderRichInline(element, value) {
  if (!element) return
  const fragment = document.createDocumentFragment()
  const lines = splitParagraphs(value)
  lines.forEach((line, index) => {
    if (index > 0) fragment.append(document.createElement("br"))
    appendRichNodes(fragment, parseRichText(line))
  })
  element.replaceChildren(fragment)
}

function renderRichParagraphs(container, value) {
  if (!container) return
  const fragment = document.createDocumentFragment()
  for (const line of splitParagraphs(value)) {
    const paragraph = document.createElement("p")
    appendRichNodes(paragraph, parseRichText(line))
    fragment.append(paragraph)
  }
  container.replaceChildren(fragment)
}

function renderStorySections(settings) {
  const container = byId("lp-story-sections")
  if (!container) return

  const fragment = document.createDocumentFragment()
  for (const section of selectArticleSections(settings)) {
    const wrap = document.createElement("section")
    wrap.className = "article-section"

    if (section.heading) {
      const heading = document.createElement("h2")
      heading.textContent = section.heading
      wrap.append(heading)
    }

    if (section.body) {
      const body = document.createElement("div")
      body.className = "article-rich"
      renderRichParagraphs(body, section.body)
      wrap.append(body)
    }

    if (wrap.childNodes.length > 0) fragment.append(wrap)
  }
  container.replaceChildren(fragment)
}

function renderStoryFormula(settings) {
  const main = byId("lp-story-formula-main")
  if (!main) return

  const fragment = document.createDocumentFragment()
  const terms = selectFormulaTerms(settings)
  terms.forEach((term, index) => {
    if (index > 0) fragment.append(document.createTextNode(" + "))
    const word = document.createElement("span")
    word.className = "formula-word"
    word.textContent = term.word
    fragment.append(word)
    if (term.gloss) fragment.append(document.createTextNode(` (${term.gloss})`))
  })

  const result = typeof settings.articleFormulaResult === "string"
    ? settings.articleFormulaResult.trim()
    : ""
  if (result) {
    if (terms.length > 0) fragment.append(document.createTextNode(" = "))
    const resultSpan = document.createElement("span")
    resultSpan.className = "formula-result"
    resultSpan.textContent = result
    fragment.append(resultSpan)
  }
  main.replaceChildren(fragment)
  setText("lp-story-formula-sub", settings.articleFormulaSub)
}

function renderStoryReferences(settings) {
  const list = byId("lp-story-references-list")
  if (!list) return

  const fragment = document.createDocumentFragment()
  for (const item of selectReferenceItems(settings)) {
    const row = document.createElement("li")
    if (item.label) {
      const label = document.createElement("strong")
      label.textContent = item.label
      row.append(label)
      if (item.links.length > 0) row.append(document.createTextNode(" "))
    }
    item.links.forEach((link, index) => {
      if (index > 0) row.append(document.createTextNode(" | "))
      const anchor = document.createElement("a")
      anchor.setAttribute("href", link.url)
      if (EXTERNAL_URL.test(link.url)) {
        anchor.setAttribute("target", "_blank")
        anchor.setAttribute("rel", "noopener noreferrer")
      }
      anchor.textContent = link.label
      row.append(anchor)
    })
    fragment.append(row)
  }
  list.replaceChildren(fragment)
}

function renderStory(settings) {
  setText("lp-story-badge", settings.articleBadge)
  setText("lp-story-title-prefix", settings.articleTitlePrefix)
  setText("lp-story-title-latin", settings.articleTitleLatin)
  setText("lp-story-title-suffix", settings.articleTitleSuffix)
  renderRichInline(byId("lp-story-lead"), settings.articleLead)
  renderRichParagraphs(byId("lp-story-intro"), settings.articleIntro)
  renderStorySections(settings)

  setHidden("lp-story-formula", !isVisible(settings, "showArticleFormula"))
  renderStoryFormula(settings)

  setHidden("lp-story-closing", !isVisible(settings, "showArticleClosing"))
  setText("lp-story-closing-heading", settings.articleClosingHeading)
  renderRichParagraphs(byId("lp-story-closing-body"), settings.articleClosingBody)

  setHidden("lp-story-references", !isVisible(settings, "showArticleReferences"))
  setText("lp-story-references-title", settings.articleReferencesTitle)
  renderStoryReferences(settings)
  setHidden("lp-story-editorial-note", !isVisible(settings, "showArticleEditorialNote"))
  setText("lp-story-editorial-note-title", settings.articleEditorialNoteTitle)
  renderRichInline(byId("lp-story-editorial-note-text"), settings.articleEditorialNoteText)
}

/* ── Story modal open / close / accessibility ───────────────────── */

let storyReturnFocus = null

function isStoryOpen() {
  const modal = byId("lp-story-modal")
  return Boolean(modal && !modal.classList.contains("lp-hidden"))
}

function openStory() {
  const modal = byId("lp-story-modal")
  if (!modal) return
  storyReturnFocus = document.activeElement
  modal.classList.remove("lp-hidden")
  modal.setAttribute("aria-hidden", "false")
  document.body.classList.add("story-open")
  const closeButton = byId("lp-story-close")
  if (closeButton) closeButton.focus()
}

function closeStory() {
  const modal = byId("lp-story-modal")
  if (!modal || modal.classList.contains("lp-hidden")) return
  modal.classList.add("lp-hidden")
  modal.setAttribute("aria-hidden", "true")
  document.body.classList.remove("story-open")
  if (storyReturnFocus && typeof storyReturnFocus.focus === "function") {
    storyReturnFocus.focus()
  }
  storyReturnFocus = null
}

function initStoryModal() {
  const modal = byId("lp-story-modal")
  const openButton = byId("lp-story-btn")
  if (!modal || !openButton || modal.dataset.storyBound === "true") return
  modal.dataset.storyBound = "true"

  openButton.addEventListener("click", openStory)
  const closeButton = byId("lp-story-close")
  if (closeButton) closeButton.addEventListener("click", closeStory)
  const backdrop = byId("lp-story-backdrop")
  if (backdrop) backdrop.addEventListener("click", closeStory)
  document.addEventListener("keydown", (event) => {
    if (event.key === "Escape" && isStoryOpen()) closeStory()
  })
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

  // Story modal trigger + article
  const storyVisible = isVisible(settings, "showStory")
  setHidden("lp-story-btn", !storyVisible)
  if (!storyVisible) closeStory()
  setText("lp-story-btn-label", settings.storyButtonLabel)
  setText("lp-story-close-label", settings.storyModalCloseLabel)
  renderStory(settings)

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

  // Hydrate optional Neshan & Google Maps routing pills in footer
  try {
    const locRes = await fetch(`${API_BASE_URL}/locations/public-config`, {
      cache: "no-store",
      headers: { Accept: "application/json" },
    })
    if (locRes.ok) {
      const loc = await locRes.json()
      const show = loc && loc.showMapRoutingInFooter !== false
      const neshanEl = byId("lp-footer-neshan")
      const gmapsEl = byId("lp-footer-gmaps")
      if (neshanEl && show && loc.neshanNavigationUrl) {
        neshanEl.href = loc.neshanNavigationUrl
        neshanEl.classList.remove("lp-hidden")
      }
      if (gmapsEl && show && loc.googleMapsNavigationUrl) {
        gmapsEl.href = loc.googleMapsNavigationUrl
        gmapsEl.classList.remove("lp-hidden")
      }
    }
  } catch {
    // Non-fatal
  }
}

if (typeof document !== "undefined") {
  initStoryModal()
  if (document.readyState === "loading") {
    document.addEventListener("DOMContentLoaded", loadLanding, { once: true })
  } else {
    loadLanding()
  }
}
