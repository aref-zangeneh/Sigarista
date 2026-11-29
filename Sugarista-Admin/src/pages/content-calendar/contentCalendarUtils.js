import DateObject from 'react-date-object'
import persian from 'react-date-object/calendars/persian'
import persianFa from 'react-date-object/locales/persian_fa'
import gregorian from 'react-date-object/calendars/gregorian'
import gregorianEn from 'react-date-object/locales/gregorian_en'

export const JALALI_WEEKDAYS = ['شنبه', 'یکشنبه', 'دوشنبه', 'سه‌شنبه', 'چهارشنبه', 'پنجشنبه', 'جمعه']

export const PRIORITY_LABELS = {
  Low: { label: 'کم', tone: '' },
  Medium: { label: 'متوسط', tone: 'is-info' },
  High: { label: 'بالا', tone: 'is-warning' },
  Critical: { label: 'بحرانی', tone: 'is-danger' },
}

export const CONTENT_STATUS_FLOW = [
  { key: 'Draft', label: 'پیش‌نویس', tone: '' },
  { key: 'Planned', label: 'برنامه‌ریزی‌شده', tone: 'is-info' },
  { key: 'InProgress', label: 'در حال تولید', tone: 'is-warning' },
  { key: 'PendingReview', label: 'در انتظار بررسی', tone: 'is-warning' },
  { key: 'RevisionRequired', label: 'نیازمند اصلاح', tone: 'is-danger' },
  { key: 'Approved', label: 'تأییدشده', tone: 'is-success' },
  { key: 'Scheduled', label: 'زمان‌بندی‌شده', tone: 'is-info' },
  { key: 'Published', label: 'منتشرشده', tone: 'is-success' },
  { key: 'Cancelled', label: 'لغوشده', tone: '' },
]

export const TASK_STATUS_LABELS = {
  Todo: { label: 'در صف انجام', tone: '' },
  InProgress: { label: 'در حال انجام', tone: 'is-info' },
  InReview: { label: 'در حال بررسی', tone: 'is-warning' },
  Blocked: { label: 'متوقف / مسدود', tone: 'is-danger' },
  Completed: { label: 'انجام‌شده', tone: 'is-success' },
  Cancelled: { label: 'لغوشده', tone: '' },
}

export const CAMPAIGN_STATUS_LABELS = {
  Draft: { label: 'پیش‌نویس', tone: '' },
  Planned: { label: 'برنامه‌ریزی‌شده', tone: 'is-info' },
  Active: { label: 'فعال', tone: 'is-success' },
  Paused: { label: 'متوقف', tone: 'is-warning' },
  Completed: { label: 'پایان‌یافته', tone: 'is-success' },
  Cancelled: { label: 'لغوشده', tone: 'is-danger' },
}

export const REMINDER_STATUS_LABELS = {
  Pending: { label: 'در صف ارسال', tone: 'is-info' },
  Processing: { label: 'در حال ارسال', tone: 'is-warning' },
  Sent: { label: 'ارسال‌شده', tone: 'is-success' },
  RetryScheduled: { label: 'تلاش مجدد', tone: 'is-warning' },
  Failed: { label: 'ناموفق', tone: 'is-danger' },
  Cancelled: { label: 'لغوشده', tone: '' },
  Skipped: { label: 'ردشده', tone: '' },
}

export const SMS_VARIABLES = [
  '{OccasionTitle}',
  '{EventDate}',
  '{DaysRemaining}',
  '{TaskTitle}',
  '{TaskDescription}',
  '{DueDate}',
  '{AssigneeName}',
  '{CampaignName}',
  '{CafeName}',
]

export function getTodayJalali() {
  return new DateObject({ calendar: persian, locale: persianFa })
}

export function isoFromJalaliDateObject(jObj) {
  return jObj.convert(gregorian, gregorianEn).format('YYYY-MM-DD')
}

export function jalaliFromIso(iso) {
  if (!iso) return null
  try {
    return new DateObject({
      date: String(iso).slice(0, 10),
      calendar: gregorian,
      locale: gregorianEn,
    }).convert(persian, persianFa)
  } catch {
    return null
  }
}

export function buildJalaliMonthCells(jYear, jMonth) {
  const firstDay = new DateObject({
    calendar: persian,
    locale: persianFa,
    year: jYear,
    month: jMonth,
    day: 1,
  })
  const startOffset = firstDay.weekDay.index // 0 = Saturday in persian calendar
  const gridStart = new DateObject(firstDay).subtract(startOffset, 'days')
  const cells = []
  for (let i = 0; i < 42; i++) {
    const d = new DateObject(gridStart).add(i, 'days')
    const iso = new DateObject(d).convert(gregorian, gregorianEn).format('YYYY-MM-DD')
    cells.push({
      jalali: d,
      dayNumber: d.day,
      jalaliLabel: d.format('YYYY/MM/DD'),
      iso,
      isCurrentMonth: d.month.number === jMonth,
    })
  }
  return cells
}

export function buildJalaliWeekCells(anchorJalali) {
  const startOffset = anchorJalali.weekDay.index
  const start = new DateObject(anchorJalali).subtract(startOffset, 'days')
  const cells = []
  for (let i = 0; i < 7; i++) {
    const d = new DateObject(start).add(i, 'days')
    const iso = new DateObject(d).convert(gregorian, gregorianEn).format('YYYY-MM-DD')
    cells.push({
      jalali: d,
      dayNumber: d.day,
      weekdayName: JALALI_WEEKDAYS[i],
      jalaliLabel: d.format('YYYY/MM/DD'),
      iso,
      isCurrentMonth: true,
    })
  }
  return cells
}
