/* ─────────────────────────────────────────────────────────────
   Sugarista landing — pure helpers shared by the page and its tests.
   No DOM access here: everything below is a plain function so the
   node test suite can verify the dynamic behaviour without a browser.
   ───────────────────────────────────────────────────────────── */

/** The public site owns all its images; only http(s) + same-site paths are allowed. */
const SAFE_URL = /^(?:https?:\/\/|\/|#|[a-z0-9._~!$&'()*+,;=:@%-]+\/)/i
const UNSAFE_SCHEME = /^(?:javascript|data|vbscript|file|blob):/i
const MAX_RICH_DEPTH = 4

/**
 * Turns the API response into a predictable shape. The API always sends the
 * full document, but a stale/partial payload must never break the page.
 */
export function normalizeLandingPayload(payload) {
  const source = payload && typeof payload === "object" ? payload : {}
  const settings =
    source.settings && typeof source.settings === "object" ? source.settings : {}

  return {
    enabled: source.enabled !== false,
    settings,
  }
}

/** Visible header links, already ordered by the admin panel. */
export function selectNavLinks(settings = {}) {
  const links = Array.isArray(settings.navLinks) ? settings.navLinks : []
  return links
    .filter((link) => link && link.visible !== false && nonEmpty(link.label) && safeUrl(link.url))
    .map((link, index) => ({
      label: String(link.label).trim(),
      url: resolveUrl(link.url),
      order: Number.isFinite(link.displayOrder) ? link.displayOrder : index,
    }))
    .sort((a, b) => a.order - b.order)
}

/** Visible breakfast cards, already ordered by the admin panel. */
export function selectMenuItems(settings = {}) {
  const items = Array.isArray(settings.menuItems) ? settings.menuItems : []
  return items
    .filter((item) => item && item.visible !== false && nonEmpty(item.titleFa))
    .map((item, index) => ({
      titleFa: String(item.titleFa).trim(),
      titleEn: nonEmpty(item.titleEn) ? String(item.titleEn).trim() : "",
      variants: nonEmpty(item.variants) ? String(item.variants).trim() : "",
      imageUrl: safeUrl(item.imageUrl) ? resolveUrl(item.imageUrl) : "",
      order: Number.isFinite(item.displayOrder) ? item.displayOrder : index,
    }))
    .sort((a, b) => a.order - b.order)
}

/**
 * Makes any accepted image/anchor path safe to drop into an attribute.
 * Returns null for empty or dangerous values so callers keep their fallback.
 */
export function resolveUrl(rawUrl) {
  if (!nonEmpty(rawUrl)) return null

  const url = String(rawUrl).trim()
  if (UNSAFE_SCHEME.test(url)) return null

  if (url.startsWith("#")) return url
  if (url.startsWith("//")) return null
  if (/^https?:\/\//i.test(url)) return url
  if (url.startsWith("/")) return url

  // Same-site relative path: assets/photo.jpg, uploads/images/a.webp
  if (!SAFE_URL.test(url)) return null
  if (/[\s<>"'\\]/.test(url)) return null
  return `/${url}`
}

/** CSS custom properties for the four editable brand colours. */
export function paletteVariables(settings = {}) {
  const mapping = {
    "--ink-navy": settings.primaryColor,
    "--accent-berry": settings.accentColor,
    "--accent-gold": settings.goldColor,
    "--bg-cream": settings.backgroundColor,
  }

  const variables = {}
  for (const [name, value] of Object.entries(mapping)) {
    if (typeof value === "string" && /^#[0-9a-f]{6}$/i.test(value.trim())) {
      variables[name] = value.trim()
    }
  }
  return variables
}

/** Document metadata driven by the same settings. */
export function landingMeta(settings = {}) {
  const meta = {}
  if (nonEmpty(settings.metaTitle)) meta.title = String(settings.metaTitle).trim()
  if (nonEmpty(settings.metaDescription)) meta.description = String(settings.metaDescription).trim()
  if (typeof settings.themeColor === "string" && /^#[0-9a-f]{6}$/i.test(settings.themeColor.trim())) {
    meta.themeColor = settings.themeColor.trim()
  }
  return meta
}

/** Sections can be switched off individually; only an explicit false hides them. */
export function isVisible(settings = {}, key) {
  return settings[key] !== false
}

/** The accessible label of the etymology formula follows the edited words. */
export function etymologyAriaLabel(settings = {}) {
  const words = [settings.etymologyWordOne, settings.etymologyWordTwo, settings.etymologyWordThree]
    .map((word) => (nonEmpty(word) ? String(word).trim() : ""))
    .filter(Boolean)
  const meaning = nonEmpty(settings.etymologyMeaning) ? String(settings.etymologyMeaning).trim() : ""

  if (!words.length) return ""
  return `${words.join(" به‌علاوه ")}${meaning ? `، به معنای ${meaning}` : ""}`
}

/** Article sections for the «داستان نام شوگریستا» modal. */
export function selectArticleSections(settings = {}) {
  const sections = Array.isArray(settings.articleSections) ? settings.articleSections : []
  return sections
    .filter((section) => section && (nonEmpty(section.heading) || nonEmpty(section.body)))
    .map((section) => ({
      heading: nonEmpty(section.heading) ? String(section.heading).trim() : "",
      body: nonEmpty(section.body) ? String(section.body).trim() : "",
    }))
}

/** Formula card terms: word + optional gloss. */
export function selectFormulaTerms(settings = {}) {
  const terms = Array.isArray(settings.articleFormulaTerms) ? settings.articleFormulaTerms : []
  return terms
    .filter((term) => term && nonEmpty(term.word))
    .map((term) => ({
      word: String(term.word).trim(),
      gloss: nonEmpty(term.gloss) ? String(term.gloss).trim() : "",
    }))
}

/** References box rows, with unsafe link URLs dropped. */
export function selectReferenceItems(settings = {}) {
  const items = Array.isArray(settings.articleReferences) ? settings.articleReferences : []
  return items
    .filter((item) => item && (nonEmpty(item.label) || Array.isArray(item.links)))
    .map((item) => {
      const links = (Array.isArray(item.links) ? item.links : [])
        .filter((link) => link && nonEmpty(link.label) && safeUrl(link.url))
        .map((link) => ({ label: String(link.label).trim(), url: resolveUrl(link.url) }))
      return {
        label: nonEmpty(item.label) ? String(item.label).trim() : "",
        links,
      }
    })
    .filter((item) => item.label || item.links.length > 0)
}

/** Textarea copy is line-based: every non-empty line is one paragraph. */
export function splitParagraphs(value) {
  if (typeof value !== "string") return []
  return value
    .split(/\r?\n/)
    .map((line) => line.trim())
    .filter(Boolean)
}

/**
 * Safe inline markup used by the story modal:
 *   **bold**   *italic*   `Latin term`   [label](url)
 * Returns a tiny AST; landing.js builds DOM nodes with textContent so admin
 * copy can never inject HTML. Unsafe link URLs degrade to plain label text.
 */
export function parseRichText(input, depth = 0) {
  if (typeof input !== "string" || input.length === 0) return []
  if (depth > MAX_RICH_DEPTH) return [{ type: "text", text: input }]

  const nodes = []
  let buffer = ""
  let index = 0

  const flush = () => {
    if (buffer) {
      nodes.push({ type: "text", text: buffer })
      buffer = ""
    }
  }

  while (index < input.length) {
    if (input.startsWith("**", index)) {
      const end = input.indexOf("**", index + 2)
      if (end > index + 2) {
        flush()
        nodes.push({
          type: "strong",
          children: parseRichText(input.slice(index + 2, end), depth + 1),
        })
        index = end + 2
        continue
      }
    }

    const char = input[index]

    if (char === "`") {
      const end = input.indexOf("`", index + 1)
      if (end > index + 1) {
        flush()
        nodes.push({ type: "latin", text: input.slice(index + 1, end) })
        index = end + 1
        continue
      }
    }

    if (char === "[") {
      const close = input.indexOf("]", index + 1)
      if (close > index + 1 && input[close + 1] === "(") {
        let end = -1
        let nesting = 0
        for (let cursor = close + 1; cursor < input.length; cursor += 1) {
          const mark = input[cursor]
          if (mark === "(") nesting += 1
          else if (mark === ")") {
            nesting -= 1
            if (nesting === 0) {
              end = cursor
              break
            }
          }
        }
        if (end > close + 2) {
          const label = input.slice(index + 1, close)
          const url = resolveUrl(input.slice(close + 2, end).trim())
          flush()
          if (url) {
            nodes.push({
              type: "link",
              url,
              children: parseRichText(label, depth + 1),
            })
          } else {
            nodes.push({ type: "text", text: label })
          }
          index = end + 1
          continue
        }
      }
    }

    if (char === "*") {
      const end = input.indexOf("*", index + 1)
      if (end > index + 1) {
        const inner = input.slice(index + 1, end)
        if (!inner.includes("*")) {
          flush()
          nodes.push({
            type: "em",
            children: parseRichText(inner, depth + 1),
          })
          index = end + 1
          continue
        }
      }
    }

    buffer += char
    index += 1
  }

  flush()
  return nodes
}

/** The proxy already routes "/" when the switch is off; this catches stale HTML. */
export function shouldRedirectToMenu(payload) {
  return !normalizeLandingPayload(payload).enabled
}

function nonEmpty(value) {
  return typeof value === "string" && value.trim().length > 0
}

function safeUrl(value) {
  return resolveUrl(value) !== null
}
