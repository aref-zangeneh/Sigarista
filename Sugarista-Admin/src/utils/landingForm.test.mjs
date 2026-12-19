import assert from 'node:assert/strict'
import test from 'node:test'
import {
  EMPTY_LANDING_FORM,
  MAX_LANDING_ARTICLE_SECTIONS,
  MAX_LANDING_FORMULA_TERMS,
  MAX_LANDING_MENU_ITEMS,
  MAX_LANDING_NAV_LINKS,
  MAX_LANDING_REFERENCE_ITEMS,
  MAX_LANDING_REFERENCE_LINKS,
  buildLandingPayload,
  normalizeLandingForm,
  toPreviewImageUrl,
  toStoredImageUrl,
} from './landingForm.js'

test('EMPTY_LANDING_FORM carries the Sugarista defaults and safe fallbacks', () => {
  assert.equal(EMPTY_LANDING_FORM.logoImageUrl, 'assets/sugarista-logo.svg')
  assert.equal(EMPTY_LANDING_FORM.headerCtaUrl, '/menu')
  assert.equal(EMPTY_LANDING_FORM.primaryColor, '#0C344F')
  assert.equal(EMPTY_LANDING_FORM.showHeaderNav, true)
  assert.equal(EMPTY_LANDING_FORM.showStory, true)
  assert.equal(EMPTY_LANDING_FORM.showArticleFormula, true)
  assert.deepEqual(EMPTY_LANDING_FORM.navLinks, [])
  assert.deepEqual(EMPTY_LANDING_FORM.articleSections, [])
  assert.deepEqual(EMPTY_LANDING_FORM.articleFormulaTerms, [])
  assert.deepEqual(EMPTY_LANDING_FORM.articleReferences, [])
  assert.deepEqual(EMPTY_LANDING_FORM.menuItems, [])
})

test('normalizeLandingForm merges saved settings and guarantees arrays', () => {
  const form = normalizeLandingForm({
    wordmark: 'SUGARISTA',
    showRibbon: false,
    storyButtonLabel: 'داستان نام شوگریستا',
    articleTitleLatin: 'Sugarista',
    showArticleFormula: false,
    navLinks: [{ label: 'منو', url: '/menu' }],
    articleSections: [{ heading: 'عنوان', body: 'متن' }],
    articleFormulaTerms: [{ word: 'شو', gloss: 'شب' }],
    articleReferences: [{ label: 'منبع', links: [{ label: 'لینک', url: 'https://example.com' }] }],
  })

  assert.equal(form.wordmark, 'SUGARISTA')
  assert.equal(form.showRibbon, false)
  assert.equal(form.storyButtonLabel, 'داستان نام شوگریستا')
  assert.equal(form.articleTitleLatin, 'Sugarista')
  assert.equal(form.showArticleFormula, false)
  assert.equal(form.titleFa, EMPTY_LANDING_FORM.titleFa)
  assert.equal(form.navLinks.length, 1)
  assert.equal(form.articleSections.length, 1)
  assert.equal(form.articleFormulaTerms.length, 1)
  assert.equal(form.articleReferences[0].links.length, 1)
  assert.deepEqual(form.menuItems, [])
})

test('normalizeLandingForm never throws on broken payloads', () => {
  assert.deepEqual(normalizeLandingForm(null).navLinks, [])
  assert.deepEqual(normalizeLandingForm('nope').menuItems, [])
  assert.deepEqual(normalizeLandingForm({ navLinks: {}, menuItems: 'x' }).navLinks, [])
  assert.deepEqual(normalizeLandingForm({ articleSections: 'x' }).articleSections, [])
  assert.deepEqual(normalizeLandingForm({ articleFormulaTerms: {} }).articleFormulaTerms, [])
  assert.deepEqual(normalizeLandingForm({ articleReferences: [{ label: 'x', links: 'bad' }] }).articleReferences[0].links, [])
})

test('buildLandingPayload rewrites order, visibility and caps every list', () => {
  const form = {
    ...EMPTY_LANDING_FORM,
    articleLead: 'لید **مهم**',
    articleSections: Array.from({ length: MAX_LANDING_ARTICLE_SECTIONS + 3 }, (_, index) => ({
      heading: `بخش ${index}`,
      body: `متن ${index}`,
    })),
    articleFormulaTerms: Array.from({ length: MAX_LANDING_FORMULA_TERMS + 2 }, (_, index) => ({
      word: `واژه ${index}`,
      gloss: `معنی ${index}`,
    })),
    articleReferences: Array.from({ length: MAX_LANDING_REFERENCE_ITEMS + 2 }, (_, index) => ({
      label: `منبع ${index}`,
      links: Array.from({ length: MAX_LANDING_REFERENCE_LINKS + 2 }, (_, link) => ({
        label: `پیوند ${index}-${link}`,
        url: `https://example.com/${index}/${link}`,
      })),
    })),
    navLinks: Array.from({ length: MAX_LANDING_NAV_LINKS + 3 }, (_, index) => ({
      label: `لینک ${index}`,
      url: `/page-${index}`,
    })),
    menuItems: Array.from({ length: MAX_LANDING_MENU_ITEMS + 3 }, (_, index) => ({
      titleFa: `آیتم ${index}`,
      visible: index !== 1,
    })),
  }

  const payload = buildLandingPayload(form)

  assert.equal(payload.articleLead, 'لید **مهم**')
  assert.equal(payload.articleSections.length, MAX_LANDING_ARTICLE_SECTIONS)
  assert.deepEqual(payload.articleSections[0], { heading: 'بخش 0', body: 'متن 0' })
  assert.equal(payload.articleFormulaTerms.length, MAX_LANDING_FORMULA_TERMS)
  assert.equal(payload.articleReferences.length, MAX_LANDING_REFERENCE_ITEMS)
  assert.equal(payload.articleReferences[0].links.length, MAX_LANDING_REFERENCE_LINKS)
  assert.equal(payload.navLinks.length, MAX_LANDING_NAV_LINKS)
  assert.deepEqual(payload.navLinks[0], { label: 'لینک 0', url: '/page-0', visible: true, displayOrder: 1 })
  assert.equal(payload.menuItems.length, MAX_LANDING_MENU_ITEMS)
  assert.equal(payload.menuItems[0].visible, true)
  assert.equal(payload.menuItems[1].visible, false)
  assert.equal(payload.menuItems[2].displayOrder, 3)
})

test('buildLandingPayload coerces missing nested strings to empty values', () => {
  const payload = buildLandingPayload({
    ...EMPTY_LANDING_FORM,
    articleSections: [{ heading: undefined, body: null }],
    articleFormulaTerms: [{}],
    articleReferences: [{ label: undefined, links: [{ label: 'لینک', url: undefined }] }],
  })

  assert.deepEqual(payload.articleSections, [{ heading: '', body: '' }])
  assert.deepEqual(payload.articleFormulaTerms, [{ word: '', gloss: '' }])
  assert.deepEqual(payload.articleReferences, [{ label: '', links: [{ label: 'لینک', url: '' }] }])
})

test('toStoredImageUrl keeps uploads portable and leaves third-party URLs alone', () => {
  assert.equal(
    toStoredImageUrl('http://localhost/api/files/images/logo.webp', 'http://localhost'),
    '/api/files/images/logo.webp',
  )
  assert.equal(
    toStoredImageUrl('https://sugarista.ir/api/files/images/logo.webp?v=2', 'https://sugarista.ir'),
    '/api/files/images/logo.webp?v=2',
  )
  assert.equal(
    toStoredImageUrl('https://cdn.example.com/photo.jpg', 'https://sugarista.ir'),
    'https://cdn.example.com/photo.jpg',
  )
  assert.equal(toStoredImageUrl('assets/sugarista-logo.svg', 'https://sugarista.ir'), '/assets/sugarista-logo.svg')
  assert.equal(toStoredImageUrl(''), '')
  assert.equal(toStoredImageUrl(null), '')
})

test('toPreviewImageUrl roots bundled assets without touching safe values', () => {
  assert.equal(toPreviewImageUrl('assets/photos/croissant.jpg'), '/assets/photos/croissant.jpg')
  assert.equal(toPreviewImageUrl('/api/files/images/a.webp'), '/api/files/images/a.webp')
  assert.equal(toPreviewImageUrl('https://cdn.example.com/a.jpg'), 'https://cdn.example.com/a.jpg')
  assert.equal(toPreviewImageUrl('#menu'), '#menu')
  assert.equal(toPreviewImageUrl(''), '')
})
