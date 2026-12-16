import assert from 'node:assert/strict'
import test from 'node:test'
import {
  EMPTY_LANDING_FORM,
  MAX_LANDING_MENU_ITEMS,
  MAX_LANDING_NAV_LINKS,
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
  assert.deepEqual(EMPTY_LANDING_FORM.navLinks, [])
  assert.deepEqual(EMPTY_LANDING_FORM.menuItems, [])
})

test('normalizeLandingForm merges saved settings and guarantees arrays', () => {
  const form = normalizeLandingForm({
    wordmark: 'SUGARISTA',
    showRibbon: false,
    navLinks: [{ label: 'منو', url: '/menu' }],
  })

  assert.equal(form.wordmark, 'SUGARISTA')
  assert.equal(form.showRibbon, false)
  assert.equal(form.titleFa, EMPTY_LANDING_FORM.titleFa)
  assert.equal(form.navLinks.length, 1)
  assert.deepEqual(form.menuItems, [])
})

test('normalizeLandingForm never throws on broken payloads', () => {
  assert.deepEqual(normalizeLandingForm(null).navLinks, [])
  assert.deepEqual(normalizeLandingForm('nope').menuItems, [])
  assert.deepEqual(normalizeLandingForm({ navLinks: {}, menuItems: 'x' }).navLinks, [])
})

test('buildLandingPayload rewrites order, visibility and caps the lists', () => {
  const form = {
    ...EMPTY_LANDING_FORM,
    eyebrowText: 'از ساعت ۸ صبح',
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

  assert.equal(payload.eyebrowText, 'از ساعت ۸ صبح')
  assert.equal(payload.navLinks.length, MAX_LANDING_NAV_LINKS)
  assert.deepEqual(payload.navLinks[0], { label: 'لینک 0', url: '/page-0', visible: true, displayOrder: 1 })
  assert.equal(payload.menuItems.length, MAX_LANDING_MENU_ITEMS)
  assert.equal(payload.menuItems[0].visible, true)
  assert.equal(payload.menuItems[1].visible, false)
  assert.equal(payload.menuItems[2].displayOrder, 3)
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
