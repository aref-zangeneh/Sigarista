import test from 'node:test'
import assert from 'node:assert/strict'
import {
  EMPTY_MENU_ITEM_FILTERS,
  buildMenuItemsQueryParams,
  clearMenuItemsFilter,
  countActiveMenuItemsFilters,
  describeMenuItemsFilters,
} from './menuItemsFilters.js'

test('buildMenuItemsQueryParams omits empty filters', () => {
  assert.deepEqual(buildMenuItemsQueryParams(EMPTY_MENU_ITEM_FILTERS), {})
  assert.equal(countActiveMenuItemsFilters(EMPTY_MENU_ITEM_FILTERS), 0)
})

test('buildMenuItemsQueryParams maps every menu-item attribute filter', () => {
  const filters = {
    ...EMPTY_MENU_ITEM_FILTERS,
    categoryId: 'cat-1',
    status: 'pos-only',
    orderable: 'true',
    featured: 'false',
    bundle: 'true',
    stockState: 'low',
    hasSpecialOffer: 'true',
    hasImage: 'true',
    hasGallery: 'false',
    hasPriceHistory: 'true',
    tag: 'پرفروش',
    allergen: 'گلوتن',
    badge: 'پیشنهاد باریستا',
    volume: '۳۵۰',
    minPrice: '۱۰۰٬۰۰۰'.replace('٬', ''),
    maxPrice: '50000',
    minPurchasePrice: '۰',
    maxPurchasePrice: '40000',
    minTaxPercent: '۹',
    maxTaxPercent: '10',
    minCalories: '100',
    maxCalories: '۴۵۰',
    minPreparingMinutes: '2',
    maxPreparingMinutes: '8',
    minDisplayOrder: '1',
    maxDisplayOrder: '20',
  }

  assert.deepEqual(buildMenuItemsQueryParams(filters), {
    categoryId: 'cat-1',
    isActive: 'true',
    showInPublicMenu: 'false',
    isOrderable: 'true',
    featured: 'false',
    isBundle: 'true',
    stockState: 'low',
    hasSpecialOffer: 'true',
    hasImage: 'true',
    hasGallery: 'false',
    hasPriceHistory: 'true',
    tag: 'پرفروش',
    allergen: 'گلوتن',
    badge: 'پیشنهاد باریستا',
    volume: '۳۵۰',
    minPrice: '100000',
    maxPrice: '50000',
    minPurchasePrice: '0',
    maxPurchasePrice: '40000',
    minTaxPercent: '9',
    maxTaxPercent: '10',
    minCalories: '100',
    maxCalories: '450',
    minPreparingMinutes: '2',
    maxPreparingMinutes: '8',
    minDisplayOrder: '1',
    maxDisplayOrder: '20',
  })
  assert.equal(countActiveMenuItemsFilters(filters), 20)
})

test('status mapping separates public menu, POS-only and inactive items', () => {
  assert.deepEqual(
    buildMenuItemsQueryParams({ ...EMPTY_MENU_ITEM_FILTERS, status: 'public' }),
    { isActive: 'true', showInPublicMenu: 'true' },
  )
  assert.deepEqual(
    buildMenuItemsQueryParams({ ...EMPTY_MENU_ITEM_FILTERS, status: 'inactive' }),
    { isActive: 'false' },
  )
})

test('describeMenuItemsFilters creates readable chips and clear removes ranges', () => {
  const filters = {
    ...EMPTY_MENU_ITEM_FILTERS,
    categoryId: 'cat-1',
    status: 'public',
    minPrice: '100000',
    maxPrice: '200000',
    tag: 'پرفروش',
  }

  const chips = describeMenuItemsFilters(filters, {
    categories: [{ id: 'cat-1', label: 'نوشیدنی گرم' }],
  })

  assert.deepEqual(
    chips.map((chip) => chip.key),
    ['categoryId', 'status', 'price', 'tag'],
  )
  assert.equal(chips[0].label, 'دسته: نوشیدنی گرم')

  const cleared = clearMenuItemsFilter(filters, 'price')
  assert.equal(cleared.minPrice, '')
  assert.equal(cleared.maxPrice, '')
  assert.equal(cleared.tag, 'پرفروش')

  const clearedTag = clearMenuItemsFilter(filters, 'tag')
  assert.equal(clearedTag.tag, '')
})
