import assert from 'node:assert/strict'
import test from 'node:test'
import { getMenuItemOrderableError, hasUsableMenuPrice } from './menuItemPricingHelpers.js'

test('hasUsableMenuPrice accepts base, size, and special-offer prices', () => {
  assert.equal(hasUsableMenuPrice({ price: '150000' }), true)
  assert.equal(hasUsableMenuPrice({ price: 150000 }), true)
  assert.equal(hasUsableMenuPrice({ price: '', specialOfferPrice: '120000' }), true)
  assert.equal(hasUsableMenuPrice({ smallPrice: '0' }), true)
  assert.equal(hasUsableMenuPrice({ mediumPrice: '180,000' }), true)
  assert.equal(hasUsableMenuPrice({ price: '', smallSpecialOfferPrice: '90000' }), true)
  assert.equal(hasUsableMenuPrice({ price: '۱۵۰۰۰۰' }), true)
})

test('hasUsableMenuPrice rejects empty, zero, and invalid prices', () => {
  assert.equal(hasUsableMenuPrice({}), false)
  assert.equal(hasUsableMenuPrice({ price: '', smallPrice: '', mediumPrice: '', largePrice: '' }), false)
  assert.equal(hasUsableMenuPrice({ price: '0', specialOfferPrice: '0' }), false)
  assert.equal(hasUsableMenuPrice({ price: 'abc' }), false)
})

test('getMenuItemOrderableError guides users only when enabling an unpriced item', () => {
  assert.equal(getMenuItemOrderableError({ isOrderable: false }), '')
  assert.equal(getMenuItemOrderableError({ isOrderable: true, price: '150000' }), '')
  assert.equal(getMenuItemOrderableError({ isOrderable: true, specialOfferPrice: '120000' }), '')
  assert.match(
    getMenuItemOrderableError({ isOrderable: true, price: '0', smallPrice: '' }),
    /قیمت/,
  )
})
