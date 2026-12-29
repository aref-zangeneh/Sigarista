import { toEnglishDigits } from './persianDigits.js'

export const EMPTY_ORDER_FILTERS = {
  status: '',
  fulfillment: '',
  channel: '',
  serviceType: '',
  paymentMethod: '',
  orderKind: '',
  excludedFromAccounting: '',
  fromDate: '',
  toDate: '',
  minAmount: '',
  maxAmount: '',
  hasDiscount: '',
  isSplitBill: '',
  hasNote: '',
  hasManagerNote: '',
  menuItemQuery: '',
  tableQuery: '',
  deliveryMethodId: '',
  hasDebt: '',
  sortBy: 'newest',
}

export function toIsoLocalDate(date = new Date()) {
  const y = date.getFullYear()
  const m = String(date.getMonth() + 1).padStart(2, '0')
  const d = String(date.getDate()).padStart(2, '0')
  return `${y}-${m}-${d}`
}

export function getOrderDatePresetRange(preset, now = new Date()) {
  const today = new Date(now.getFullYear(), now.getMonth(), now.getDate())
  if (preset === 'today') {
    const iso = toIsoLocalDate(today)
    return { fromDate: iso, toDate: iso }
  }
  if (preset === 'yesterday') {
    const y = new Date(today)
    y.setDate(y.getDate() - 1)
    const iso = toIsoLocalDate(y)
    return { fromDate: iso, toDate: iso }
  }
  if (preset === '7d') {
    const start = new Date(today)
    start.setDate(start.getDate() - 6)
    return { fromDate: toIsoLocalDate(start), toDate: toIsoLocalDate(today) }
  }
  if (preset === '30d') {
    const start = new Date(today)
    start.setDate(start.getDate() - 29)
    return { fromDate: toIsoLocalDate(start), toDate: toIsoLocalDate(today) }
  }
  return { fromDate: '', toDate: '' }
}

export function countActiveOrderFilters(filters = {}) {
  let count = 0
  for (const [key, value] of Object.entries(filters)) {
    if (key === 'sortBy') {
      if (value && value !== 'newest') count++
      continue
    }
    if (String(value ?? '').trim() !== '') {
      count++
    }
  }
  return count
}

export function buildOrdersApiPath(filters = {}) {
  const params = new URLSearchParams()

  const setIfPresent = (key, val) => {
    const clean = String(val ?? '').trim()
    if (clean) params.set(key, clean)
  }

  setIfPresent('status', filters.status)
  setIfPresent('fulfillment', filters.fulfillment)
  setIfPresent('channel', filters.channel)
  setIfPresent('serviceType', filters.serviceType)
  setIfPresent('paymentMethod', filters.paymentMethod)
  setIfPresent('orderKind', filters.orderKind)
  setIfPresent('excludedFromAccounting', filters.excludedFromAccounting)
  setIfPresent('fromDate', filters.fromDate)
  setIfPresent('toDate', filters.toDate)

  const minAmt = toEnglishDigits(String(filters.minAmount ?? '')).replace(/[^\d.]/g, '')
  const maxAmt = toEnglishDigits(String(filters.maxAmount ?? '')).replace(/[^\d.]/g, '')
  if (minAmt) params.set('minAmount', minAmt)
  if (maxAmt) params.set('maxAmount', maxAmt)

  setIfPresent('hasDiscount', filters.hasDiscount)
  setIfPresent('isSplitBill', filters.isSplitBill)
  setIfPresent('hasNote', filters.hasNote)
  setIfPresent('hasManagerNote', filters.hasManagerNote)
  setIfPresent('menuItemQuery', filters.menuItemQuery)
  setIfPresent('tableQuery', filters.tableQuery)
  setIfPresent('deliveryMethodId', filters.deliveryMethodId)
  setIfPresent('hasDebt', filters.hasDebt)

  if (filters.sortBy && filters.sortBy !== 'newest') {
    params.set('sortBy', filters.sortBy)
  }

  const qs = params.toString()
  return qs ? `/admin/orders?${qs}` : '/admin/orders'
}

const STATUS_LABELS = {
  Paid: 'پرداخت‌شده',
  PendingPayment: 'در انتظار پرداخت',
  PartiallyPaid: 'پرداخت جزئی',
  Held: 'نگه‌داشت‌شده',
  Failed: 'ناموفق',
  Cancelled: 'لغوشده',
}

const FULFILLMENT_LABELS = {
  Registered: 'ثبت‌شده',
  Preparing: 'در حال آماده‌سازی',
  Ready: 'آماده تحویل',
  OutForDelivery: 'در مسیر پیک',
  Completed: 'تحویل‌شده',
  None: 'تعیین‌نشده',
}

const CHANNEL_LABELS = {
  Pos: 'صندوق (POS)',
  Online: 'منوی آنلاین',
}

const PAYMENT_LABELS = {
  Card: 'کارتخوان',
  Cash: 'نقد',
  CardToCard: 'کارت به کارت',
  OnlineGateway: 'درگاه آنلاین',
  Split: 'ترکیبی',
  Complimentary: 'مهمان / رایگان',
  Wallet: 'کیف پول',
}

const ORDER_KIND_LABELS = {
  Standard: 'فروش عادی',
  InternalUse: 'مصرف داخلی',
  Complimentary: 'مهمان / رایگان',
}

const SERVICE_TYPE_LABELS = {
  DineIn: 'سالن',
  TakeAway: 'بیرون‌بر',
}

const SORT_LABELS = {
  oldest: 'قدیمی‌ترین اول',
  amount_desc: 'بیشترین مبلغ',
  amount_asc: 'کمترین مبلغ',
}

/**
 * Returns human-readable Persian chips for every active order filter so users
 * can inspect and clear any individual filter in one click.
 */
export function describeActiveOrderFilters(filters = {}, deliveryMethods = []) {
  const chips = []

  if (filters.hasDebt === 'true') {
    chips.push({ key: 'hasDebt', label: 'فقط بدهکار / تسویه‌نشده', tone: 'danger', clearPatch: { hasDebt: '' } })
  }
  if (filters.fromDate || filters.toDate) {
    const label =
      filters.fromDate && filters.toDate
        ? filters.fromDate === filters.toDate
          ? `تاریخ: ${filters.fromDate}`
          : `بازه: ${filters.fromDate} تا ${filters.toDate}`
        : filters.fromDate
          ? `از تاریخ: ${filters.fromDate}`
          : `تا تاریخ: ${filters.toDate}`
    chips.push({ key: 'dateRange', label, clearPatch: { fromDate: '', toDate: '' } })
  }
  if (filters.status) {
    chips.push({ key: 'status', label: `پرداخت: ${STATUS_LABELS[filters.status] ?? filters.status}`, clearPatch: { status: '' } })
  }
  if (filters.fulfillment) {
    chips.push({ key: 'fulfillment', label: `آماده‌سازی: ${FULFILLMENT_LABELS[filters.fulfillment] ?? filters.fulfillment}`, clearPatch: { fulfillment: '' } })
  }
  if (filters.channel) {
    chips.push({ key: 'channel', label: `کانال: ${CHANNEL_LABELS[filters.channel] ?? filters.channel}`, clearPatch: { channel: '' } })
  }
  if (filters.paymentMethod) {
    chips.push({ key: 'paymentMethod', label: `روش: ${PAYMENT_LABELS[filters.paymentMethod] ?? filters.paymentMethod}`, clearPatch: { paymentMethod: '' } })
  }
  if (filters.menuItemQuery?.trim()) {
    chips.push({ key: 'menuItemQuery', label: `آیتم: ${filters.menuItemQuery.trim()}`, clearPatch: { menuItemQuery: '' } })
  }
  if (filters.tableQuery?.trim()) {
    chips.push({ key: 'tableQuery', label: `میز: ${filters.tableQuery.trim()}`, clearPatch: { tableQuery: '' } })
  }
  if (String(filters.minAmount ?? '').trim()) {
    chips.push({ key: 'minAmount', label: `حداقل مبلغ: ${filters.minAmount}`, clearPatch: { minAmount: '' } })
  }
  if (String(filters.maxAmount ?? '').trim()) {
    chips.push({ key: 'maxAmount', label: `حداکثر مبلغ: ${filters.maxAmount}`, clearPatch: { maxAmount: '' } })
  }
  if (filters.orderKind) {
    chips.push({ key: 'orderKind', label: `نوع: ${ORDER_KIND_LABELS[filters.orderKind] ?? filters.orderKind}`, clearPatch: { orderKind: '' } })
  }
  if (filters.serviceType) {
    chips.push({ key: 'serviceType', label: `سرویس: ${SERVICE_TYPE_LABELS[filters.serviceType] ?? filters.serviceType}`, clearPatch: { serviceType: '' } })
  }
  if (filters.deliveryMethodId) {
    const dm = (deliveryMethods ?? []).find((d) => String(d.id) === String(filters.deliveryMethodId))
    chips.push({
      key: 'deliveryMethodId',
      label: `تحویل: ${dm?.persianName || dm?.name || 'روش انتخاب‌شده'}`,
      clearPatch: { deliveryMethodId: '' },
    })
  }
  if (filters.excludedFromAccounting) {
    chips.push({
      key: 'excludedFromAccounting',
      label: filters.excludedFromAccounting === 'true' ? 'خارج از حسابداری' : 'لحاظ در حسابداری',
      clearPatch: { excludedFromAccounting: '' },
    })
  }
  if (filters.hasDiscount) {
    chips.push({
      key: 'hasDiscount',
      label: filters.hasDiscount === 'true' ? 'دارای تخفیف' : 'بدون تخفیف',
      clearPatch: { hasDiscount: '' },
    })
  }
  if (filters.isSplitBill) {
    chips.push({
      key: 'isSplitBill',
      label: filters.isSplitBill === 'true' ? 'تقسیم دنگ' : 'تک‌فاکتور',
      clearPatch: { isSplitBill: '' },
    })
  }
  if (filters.hasNote) {
    chips.push({
      key: 'hasNote',
      label: filters.hasNote === 'true' ? 'دارای یادداشت' : 'بدون یادداشت',
      clearPatch: { hasNote: '' },
    })
  }
  if (filters.hasManagerNote) {
    chips.push({
      key: 'hasManagerNote',
      label: filters.hasManagerNote === 'true' ? 'دارای یادداشت مدیریت' : 'بدون یادداشت مدیریت',
      clearPatch: { hasManagerNote: '' },
    })
  }
  if (filters.sortBy && filters.sortBy !== 'newest') {
    chips.push({
      key: 'sortBy',
      label: `مرتب‌سازی: ${SORT_LABELS[filters.sortBy] ?? filters.sortBy}`,
      clearPatch: { sortBy: 'newest' },
    })
  }

  return chips
}
