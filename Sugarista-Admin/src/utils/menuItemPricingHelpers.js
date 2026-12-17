import { toEnglishDigits } from './persianDigits.js'

function toOptionalNumber(value) {
  if (value === '' || value === null || value === undefined) return null
  const cleaned = toEnglishDigits(String(value)).replace(/[,،\s]/g, '')
  if (cleaned === '') return null
  const num = Number(cleaned)
  return Number.isFinite(num) ? num : null
}

function isPositive(value) {
  const num = toOptionalNumber(value)
  return num !== null && num > 0
}

/**
 * Mirrors the backend MenuItem price guard used for IsOrderable:
 * a positive base/special-offer price, any configured size price, or a
 * positive size special-offer price counts as a usable price.
 */
export function hasUsableMenuPrice(form) {
  if (!form) return false
  const hasSizePrice =
    toOptionalNumber(form.smallPrice) !== null ||
    toOptionalNumber(form.mediumPrice) !== null ||
    toOptionalNumber(form.largePrice) !== null
  return (
    isPositive(form.price) ||
    isPositive(form.specialOfferPrice) ||
    hasSizePrice ||
    isPositive(form.smallSpecialOfferPrice) ||
    isPositive(form.mediumSpecialOfferPrice) ||
    isPositive(form.largeSpecialOfferPrice)
  )
}

export function getMenuItemOrderableError(form) {
  if (!form?.isOrderable) return ''
  if (hasUsableMenuPrice(form)) return ''
  return 'برای قابل سفارش بودن آیتم، ابتدا حداقل یک قیمت وارد کنید (قیمت پایه، قیمت سایز یا قیمت پیشنهادی).'
}
