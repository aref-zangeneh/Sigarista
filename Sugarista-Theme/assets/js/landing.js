/* ─────────────────────────────────────────────────────────────
   Sugarista landing — renders every element from the admin panel.
   The HTML ships with the Sugarista defaults so the page stays
   readable if the API is briefly unreachable; this script then
   replaces each hook with the saved content.
   ───────────────────────────────────────────────────────────── */
import {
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

/* ── Safe rich-text renderer (DOM nodes only, never raw markup) ───── */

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

/* ── Admin-driven article blocks ───────────────────────────────────── */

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

function renderArticleSections(settings) {
  const container = byId("lp-article-sections")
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

function renderFormula(settings) {
  const main = byId("lp-formula-main")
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
  setText("lp-formula-sub", settings.articleFormulaSub)
}

function renderReferences(settings) {
  const list = byId("lp-references-list")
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

  // Hero etymology article
  setHidden("lp-article", !isVisible(settings, "showArticle"))
  setText("lp-article-badge", settings.articleBadge)
  setText("lp-article-title-prefix", settings.articleTitlePrefix)
  setText("lp-article-title-latin", settings.articleTitleLatin)
  setText("lp-article-title-suffix", settings.articleTitleSuffix)
  renderRichInline(byId("lp-article-lead"), settings.articleLead)
  renderRichParagraphs(byId("lp-article-intro"), settings.articleIntro)
  renderArticleSections(settings)

  setHidden("lp-article-formula", !isVisible(settings, "showArticleFormula"))
  renderFormula(settings)

  setHidden("lp-article-closing", !isVisible(settings, "showArticleClosing"))
  setText("lp-closing-heading", settings.articleClosingHeading)
  renderRichParagraphs(byId("lp-closing-body"), settings.articleClosingBody)

  setHidden("lp-article-references", !isVisible(settings, "showArticleReferences"))
  setText("lp-references-title", settings.articleReferencesTitle)
  renderReferences(settings)
  setHidden("lp-editorial-note", !isVisible(settings, "showArticleEditorialNote"))
  setText("lp-editorial-note-title", settings.articleEditorialNoteTitle)
  renderRichInline(byId("lp-editorial-note-text"), settings.articleEditorialNoteText)

  // Breakfast menu highlight
  setHidden("lp-menu-section", !isVisible(settings, "showMenuSection"))
  setOptionalText("lp-menu-kicker", settings.menuKicker)
  setText("lp-menu-title", settings.menuTitle)
  setOptionalText("lp-menu-desc", settings.menuDescription)
  renderMenuCards(settings)

  // Closing CTA strip
  setHidden("lp-cta", !isVisible(settings, "showCta"))
  renderRichInline(byId("lp-cta-note"), settings.ctaNote)
  setHref("lp-cta-link", settings.ctaUrl)
  setText("lp-cta-label", settings.ctaLabel)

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
