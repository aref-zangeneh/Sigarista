import { toEnglishDigits } from './persianDigits'

export function toPersianNumber(value) {
  if (value === null || value === undefined || value === '') {
    return '۰'
  }
  const normalized = typeof value === 'string' ? Number(toEnglishDigits(value)) : Number(value)
  if (!Number.isFinite(normalized)) {
    return String(value)
  }
  return new Intl.NumberFormat('fa-IR').format(normalized)
}

const PERSIAN_DIGITS = ['۰', '۱', '۲', '۳', '۴', '۵', '۶', '۷', '۸', '۹']

/**
 * Formats a phone number for RTL Persian UI without stripping leading zeros
 * or inserting thousand-separator commas.
 */
export function formatPhoneNumber(value) {
  if (value === null || value === undefined) return '—'
  const raw = String(value).trim()
  if (!raw || raw.toUpperCase() === 'POS') return '—'
  let ascii = toEnglishDigits(raw).replace(/[\s-]+/g, '')
  if (/^\+?989\d{9}$/.test(ascii)) {
    ascii = '0' + ascii.replace(/^\+?98/, '')
  } else if (/^9\d{9}$/.test(ascii)) {
    ascii = '0' + ascii
  }
  return ascii.replace(/[0-9]/g, (d) => PERSIAN_DIGITS[Number(d)])
}

export function formatDuration(minutes) {
  if (!minutes) {
    return 'کمتر از ۱ دقیقه'
  }

  const hours = Math.floor(minutes / 60)
  const remainingMinutes = minutes % 60

  if (hours === 0) {
    return `${toPersianNumber(remainingMinutes)} دقیقه`
  }

  if (remainingMinutes === 0) {
    return `${toPersianNumber(hours)} ساعت`
  }

  return `${toPersianNumber(hours)} ساعت و ${toPersianNumber(remainingMinutes)} دقیقه`
}

export function formatDateTime(value) {
  if (!value) {
    return 'ثبت نشده'
  }

  return new Intl.DateTimeFormat('fa-IR', {
    dateStyle: 'short',
    timeStyle: 'short',
    calendar: 'persian',
    numberingSystem: 'arabext',
    timeZone: 'Asia/Tehran',
  }).format(new Date(value))
}
