import DateObjectImport from 'react-date-object'
import persian from 'react-date-object/calendars/persian.js'
import persianFa from 'react-date-object/locales/persian_fa.js'
import persianEn from 'react-date-object/locales/persian_en.js'
import gregorian from 'react-date-object/calendars/gregorian.js'
import gregorianEn from 'react-date-object/locales/gregorian_en.js'

const DateObject = DateObjectImport?.default ?? DateObjectImport

const PERSIAN_DIGITS = '۰۱۲۳۴۵۶۷۸۹'
const ARABIC_DIGITS = '٠١٢٣٤٥٦٧٨٩'

export function toAsciiDigits(value) {
  if (value === null || value === undefined) {
    return ''
  }

  return String(value)
    .replace(/[۰-۹]/g, (ch) => String(PERSIAN_DIGITS.indexOf(ch)))
    .replace(/[٠-٩]/g, (ch) => String(ARABIC_DIGITS.indexOf(ch)))
}

function normalizeGregorianInput(isoDate) {
  if (!isoDate) {
    return null
  }

  if (typeof isoDate === 'string') {
    const trimmed = toAsciiDigits(isoDate).trim()
    const match = trimmed.match(/^(\d{4}-\d{2}-\d{2})/)
    return match ? match[1] : null
  }

  if (typeof isoDate === 'object' && isoDate.year && isoDate.month && isoDate.day) {
    const month = String(isoDate.month).padStart(2, '0')
    const day = String(isoDate.day).padStart(2, '0')
    return `${isoDate.year}-${month}-${day}`
  }

  return null
}

function extractGregorianDateTimeParts(isoDateTime) {
  if (!isoDateTime) {
    return null
  }

  if (isoDateTime instanceof Date) {
    if (Number.isNaN(isoDateTime.getTime())) {
      return null
    }
    const y = isoDateTime.getFullYear()
    const mo = String(isoDateTime.getMonth() + 1).padStart(2, '0')
    const d = String(isoDateTime.getDate()).padStart(2, '0')
    const h = String(isoDateTime.getHours()).padStart(2, '0')
    const mi = String(isoDateTime.getMinutes()).padStart(2, '0')
    return { date: `${y}-${mo}-${d}`, time: `${h}:${mi}` }
  }

  const text = toAsciiDigits(String(isoDateTime)).trim()
  if (!text) {
    return null
  }

  // Full ISO timestamp with timezone (e.g. ...Z or +03:30) -> convert to local wall-clock time
  if (/(Z|[+-]\d{2}:?\d{2})$/i.test(text)) {
    const parsed = new Date(text)
    if (!Number.isNaN(parsed.getTime())) {
      return extractGregorianDateTimeParts(parsed)
    }
  }

  const match = text.match(/^(\d{4}-\d{2}-\d{2})(?:[T\s](\d{1,2}):(\d{2}))?/)
  if (!match) {
    return null
  }

  const date = match[1]
  const hour = match[2] !== undefined ? match[2].padStart(2, '0') : '00'
  const minute = match[3] !== undefined ? match[3].padStart(2, '0') : '00'
  return { date, time: `${hour}:${minute}` }
}

export function gregorianIsoToShamsiLabel(isoDate) {
  const normalized = normalizeGregorianInput(isoDate)
  if (!normalized) {
    return '—'
  }

  try {
    const date = new DateObject({
      date: normalized,
      calendar: gregorian,
      locale: gregorianEn,
    }).convert(persian, persianFa)

    return date.format('YYYY/MM/DD')
  } catch {
    return normalized
  }
}

/**
 * Formats a Gregorian YYYY-MM-DD value as ASCII Jalali YYYY/MM/DD so
 * @majidh1/jalalidatepicker can parse and highlight the active date on reopen.
 */
export function gregorianIsoToShamsiInput(isoDate) {
  const normalized = normalizeGregorianInput(isoDate)
  if (!normalized) {
    return ''
  }

  try {
    const date = new DateObject({
      date: normalized,
      calendar: gregorian,
      locale: gregorianEn,
    }).convert(persian, persianEn)

    return date.format('YYYY/MM/DD')
  } catch {
    return ''
  }
}

export function shamsiTextToGregorianIso(text) {
  const ascii = toAsciiDigits(text).trim()
  if (!ascii) {
    return ''
  }

  const normalized = ascii.replace(/-/g, '/')
  const match = normalized.match(/^(\d{4})\/(\d{1,2})\/(\d{1,2})/)
  if (!match) {
    return ''
  }

  const padded = `${match[1]}/${match[2].padStart(2, '0')}/${match[3].padStart(2, '0')}`

  try {
    const date = new DateObject({
      date: padded,
      calendar: persian,
      locale: persianEn,
      format: 'YYYY/MM/DD',
    })

    if (!date.isValid) {
      return ''
    }

    return date.convert(gregorian, gregorianEn).format('YYYY-MM-DD')
  } catch {
    return ''
  }
}

/**
 * Formats a Gregorian local datetime (YYYY-MM-DDTHH:mm or ISO) as ASCII Jalali
 * "YYYY/MM/DD HH:mm" for @majidh1/jalalidatepicker inputs.
 */
export function gregorianDateTimeToShamsiInput(isoDateTime) {
  const parts = extractGregorianDateTimeParts(isoDateTime)
  if (!parts) {
    return ''
  }

  const shamsiDate = gregorianIsoToShamsiInput(parts.date)
  if (!shamsiDate) {
    return ''
  }

  return `${shamsiDate} ${parts.time}`
}

export function gregorianDateTimeToShamsiLabel(isoDateTime) {
  const parts = extractGregorianDateTimeParts(isoDateTime)
  if (!parts) {
    return '—'
  }

  const shamsiDate = gregorianIsoToShamsiLabel(parts.date)
  if (!shamsiDate || shamsiDate === '—') {
    return '—'
  }

  const persianTime = parts.time.replace(/\d/g, (d) => PERSIAN_DIGITS[Number(d)])
  return `${shamsiDate} ${persianTime}`
}

/**
 * Parses a Jalali datetime string ("1405/10/10 14:30" or Persian digits) into
 * local Gregorian "YYYY-MM-DDTHH:mm" matching native <input type="datetime-local">.
 */
export function shamsiDateTimeTextToGregorianLocal(text) {
  const ascii = toAsciiDigits(text).trim()
  if (!ascii) {
    return ''
  }

  const normalized = ascii.replace(/-/g, '/')
  const match = normalized.match(/^(\d{4}\/\d{1,2}\/\d{1,2})(?:[T\s]+(\d{1,2}):(\d{2}))?/)
  if (!match) {
    return ''
  }

  const isoDate = shamsiTextToGregorianIso(match[1])
  if (!isoDate) {
    return ''
  }

  const hour = match[2] !== undefined ? Math.min(23, Math.max(0, Number(match[2]))) : 0
  const minute = match[3] !== undefined ? Math.min(59, Math.max(0, Number(match[3]))) : 0
  return `${isoDate}T${String(hour).padStart(2, '0')}:${String(minute).padStart(2, '0')}`
}

/**
 * Normalizes a 24-hour time value ("9:30", "09:30:00", "۰۹:۳۰") into "HH:mm".
 */
export function normalizeTimeHHmm(value) {
  const ascii = toAsciiDigits(value).trim()
  if (!ascii) {
    return ''
  }

  const match = ascii.match(/^(\d{1,2}):(\d{2})(?::\d{2})?$/)
  if (!match) {
    return ''
  }

  const hour = Number(match[1])
  const minute = Number(match[2])
  if (hour < 0 || hour > 23 || minute < 0 || minute > 59) {
    return ''
  }

  return `${String(hour).padStart(2, '0')}:${String(minute).padStart(2, '0')}`
}

export function gregorianIsoFromShamsiDateObject(dateObject) {
  if (!dateObject) {
    return ''
  }

  try {
    return dateObject.convert(gregorian, gregorianEn).format('YYYY-MM-DD')
  } catch {
    return ''
  }
}

export function shamsiDateObjectFromGregorianIso(isoDate) {
  const normalized = normalizeGregorianInput(isoDate)
  if (!normalized) {
    return undefined
  }

  try {
    return new DateObject({
      date: normalized,
      calendar: gregorian,
      locale: gregorianEn,
    }).convert(persian, persianFa)
  } catch {
    return undefined
  }
}

export { persian, persianFa, persianEn }
