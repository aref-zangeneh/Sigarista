import { toEnglishDigits } from './persianDigits.js'

/**
 * Filter state for the menu-items ledger. Every key maps 1:1 to a query
 * parameter supported by GET /admin/menu-items, except `status` which is a
 * human-friendly combination of isActive/showInPublicMenu.
 */
export const EMPTY_MENU_ITEM_FILTERS = Object.freeze({
  categoryId: '',
  status: '',
  orderable: '',
  featured: '',
  bundle: '',
  stockState: '',
  hasSpecialOffer: '',
  hasImage: '',
  hasGallery: '',
  hasPriceHistory: '',
  tag: '',
  allergen: '',
  badge: '',
  volume: '',
  minPrice: '',
  maxPrice: '',
  minPurchasePrice: '',
  maxPurchasePrice: '',
  minTaxPercent: '',
  maxTaxPercent: '',
  minCalories: '',
  maxCalories: '',
  minPreparingMinutes: '',
  maxPreparingMinutes: '',
  minDisplayOrder: '',
  maxDisplayOrder: '',
})

const BOOLEAN_PARAMS = {
  orderable: 'isOrderable',
  featured: 'featured',
  bundle: 'isBundle',
  hasSpecialOffer: 'hasSpecialOffer',
  hasImage: 'hasImage',
  hasGallery: 'hasGallery',
  hasPriceHistory: 'hasPriceHistory',
}

const NUMERIC_PARAMS = [
  'minPrice',
  'maxPrice',
  'minPurchasePrice',
  'maxPurchasePrice',
  'minTaxPercent',
  'maxTaxPercent',
  'minCalories',
  'maxCalories',
  'minPreparingMinutes',
  'maxPreparingMinutes',
  'minDisplayOrder',
  'maxDisplayOrder',
]

const TEXT_PARAMS = ['tag', 'allergen', 'badge', 'volume']

function normalizeNumber(value) {
  if (value === null || value === undefined) {
    return ''
  }

  const normalized = String(toEnglishDigits(String(value))).trim()
  if (!normalized) {
    return ''
  }

  const parsed = Number(normalized)
  return Number.isFinite(parsed) ? String(parsed) : ''
}

/** Converts UI filter state into the API query parameters (empty values omitted). */
export function buildMenuItemsQueryParams(filters = {}) {
  const params = {}

  if (filters.categoryId) {
    params.categoryId = filters.categoryId
  }

  switch (filters.status) {
    case 'public':
      params.isActive = 'true'
      params.showInPublicMenu = 'true'
      break
    case 'pos-only':
      params.isActive = 'true'
      params.showInPublicMenu = 'false'
      break
    case 'inactive':
      params.isActive = 'false'
      break
    default:
      break
  }

  for (const [filterKey, paramName] of Object.entries(BOOLEAN_PARAMS)) {
    const value = filters[filterKey]
    if (value === 'true' || value === 'false') {
      params[paramName] = value
    }
  }

  if (filters.stockState) {
    params.stockState = filters.stockState
  }

  for (const key of NUMERIC_PARAMS) {
    const value = normalizeNumber(filters[key])
    if (value !== '') {
      params[key] = value
    }
  }

  for (const key of TEXT_PARAMS) {
    const value = String(filters[key] ?? '').trim()
    if (value) {
      params[key] = value
    }
  }

  return params
}

export function countActiveMenuItemsFilters(filters = {}) {
  const params = buildMenuItemsQueryParams(filters)
  let count = 0

  if (params.categoryId) count += 1
  if (params.isActive || params.showInPublicMenu || filters.status) count += 1
  if (params.stockState) count += 1

  for (const paramName of Object.values(BOOLEAN_PARAMS)) {
    if (params[paramName]) count += 1
  }

  const rangeGroups = [
    ['minPrice', 'maxPrice'],
    ['minPurchasePrice', 'maxPurchasePrice'],
    ['minTaxPercent', 'maxTaxPercent'],
    ['minCalories', 'maxCalories'],
    ['minPreparingMinutes', 'maxPreparingMinutes'],
    ['minDisplayOrder', 'maxDisplayOrder'],
  ]
  for (const [minKey, maxKey] of rangeGroups) {
    if (params[minKey] || params[maxKey]) count += 1
  }

  for (const key of TEXT_PARAMS) {
    if (params[key]) count += 1
  }

  return count
}

function formatRange(minValue, maxValue, label, format = (value) => value) {
  const hasMin = minValue !== '' && minValue !== null && minValue !== undefined
  const hasMax = maxValue !== '' && maxValue !== null && maxValue !== undefined

  if (!hasMin && !hasMax) {
    return null
  }

  if (hasMin && hasMax) {
    return { label: `${label}: ${format(minValue)} تا ${format(maxValue)}` }
  }

  return {
    label: hasMin
      ? `${label}: از ${format(minValue)}`
      : `${label}: تا ${format(maxValue)}`,
  }
}

const STATUS_LABELS = {
  public: 'نمایش در منو و POS',
  'pos-only': 'فعال، فقط POS',
  inactive: 'غیرفعال / مخفی',
}

const BOOLEAN_LABELS = {
  orderable: 'قابل سفارش',
  featured: 'آیتم ویژه',
  bundle: 'باندل',
  hasSpecialOffer: 'قیمت پیشنهادی',
  hasImage: 'تصویر اصلی',
  hasGallery: 'گالری تصاویر',
  hasPriceHistory: 'تاریخچه قیمت',
}

const STOCK_STATE_LABELS = {
  tracked: 'دارای موجودی',
  untracked: 'بدون موجودی',
  out: 'ناموجود',
  low: 'کم‌موجود',
  ok: 'موجودی سالم',
}

function yesNo(value) {
  return value === 'true' ? 'بله' : 'خیر'
}

/**
 * Human-readable chips for the active-filter strip. Each chip keeps the state
 * key so the UI can remove that one filter.
 */
export function describeMenuItemsFilters(filters = {}, { categories = [], facets } = {}) {
  const chips = []

  if (filters.categoryId) {
    const category = categories.find((entry) => entry.id === filters.categoryId)
    chips.push({
      key: 'categoryId',
      label: `دسته: ${category?.label ?? category?.name ?? 'انتخاب‌شده'}`,
    })
  }

  if (filters.status && STATUS_LABELS[filters.status]) {
    chips.push({ key: 'status', label: `وضعیت: ${STATUS_LABELS[filters.status]}` })
  }

  for (const [key, label] of Object.entries(BOOLEAN_LABELS)) {
    if (filters[key] === 'true' || filters[key] === 'false') {
      chips.push({ key, label: `${label}: ${yesNo(filters[key])}` })
    }
  }

  if (filters.stockState && STOCK_STATE_LABELS[filters.stockState]) {
    chips.push({
      key: 'stockState',
      label: `موجودی: ${STOCK_STATE_LABELS[filters.stockState]}`,
    })
  }

  const priceChip = formatRange(filters.minPrice, filters.maxPrice, 'قیمت پایه', (value) =>
    new Intl.NumberFormat('fa-IR').format(Number(value)),
  )
  if (priceChip) chips.push({ key: 'price', ...priceChip })

  const purchaseChip = formatRange(
    filters.minPurchasePrice,
    filters.maxPurchasePrice,
    'قیمت خرید',
    (value) => new Intl.NumberFormat('fa-IR').format(Number(value)),
  )
  if (purchaseChip) chips.push({ key: 'purchasePrice', ...purchaseChip })

  const taxChip = formatRange(filters.minTaxPercent, filters.maxTaxPercent, 'مالیات', (value) => `${value}٪`)
  if (taxChip) chips.push({ key: 'tax', ...taxChip })

  const caloriesChip = formatRange(filters.minCalories, filters.maxCalories, 'کالری')
  if (caloriesChip) chips.push({ key: 'calories', ...caloriesChip })

  const prepChip = formatRange(
    filters.minPreparingMinutes,
    filters.maxPreparingMinutes,
    'زمان آماده‌سازی',
    (value) => `${value} دقیقه`,
  )
  if (prepChip) chips.push({ key: 'preparing', ...prepChip })

  const orderChip = formatRange(filters.minDisplayOrder, filters.maxDisplayOrder, 'ترتیب نمایش')
  if (orderChip) chips.push({ key: 'displayOrder', ...orderChip })

  const textChips = [
    ['tag', 'برچسب'],
    ['allergen', 'آلرژن'],
    ['badge', 'نشان'],
    ['volume', 'حجم'],
  ]
  for (const [key, label] of textChips) {
    const value = String(filters[key] ?? '').trim()
    if (value) {
      chips.push({ key, label: `${label}: ${value}` })
    }
  }

  // facets is accepted for future labels (e.g. category names) and to keep the
  // signature stable for callers that already loaded facet data.
  void facets

  return chips
}

/** Removes a whole range filter from the state (used by chip remove buttons). */
export function clearMenuItemsFilter(filters, chipKey) {
  const next = { ...filters }

  switch (chipKey) {
    case 'price':
      next.minPrice = ''
      next.maxPrice = ''
      break
    case 'purchasePrice':
      next.minPurchasePrice = ''
      next.maxPurchasePrice = ''
      break
    case 'tax':
      next.minTaxPercent = ''
      next.maxTaxPercent = ''
      break
    case 'calories':
      next.minCalories = ''
      next.maxCalories = ''
      break
    case 'preparing':
      next.minPreparingMinutes = ''
      next.maxPreparingMinutes = ''
      break
    case 'displayOrder':
      next.minDisplayOrder = ''
      next.maxDisplayOrder = ''
      break
    default:
      if (Object.prototype.hasOwnProperty.call(next, chipKey)) {
        next[chipKey] = ''
      }
      break
  }

  return next
}
