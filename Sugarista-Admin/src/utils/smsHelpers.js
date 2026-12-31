// Shared helpers + labels for the SMS Management Center pages (dir=rtl, Persian).

export const SMS_STATUS_LABELS = {
  Pending: 'در انتظار',
  Queued: 'در صف',
  Processing: 'در حال ارسال',
  Accepted: 'پذیرفته‌شده',
  Sent: 'ارسال‌شده',
  Delivered: 'تحویل‌شده',
  Failed: 'ناموفق',
  Rejected: 'ردشده',
  Unknown: 'نامشخص',
}

export const SMS_STATUS_TONES = {
  Pending: 'tone-neutral',
  Queued: 'tone-neutral',
  Processing: 'tone-info',
  Accepted: 'tone-info',
  Sent: 'tone-ok',
  Delivered: 'tone-ok',
  Failed: 'tone-error',
  Rejected: 'tone-error',
  Unknown: 'tone-warn',
}

export const SMS_KIND_LABELS = {
  Service: 'خدماتی',
  Marketing: 'تبلیغاتی',
  Otp: 'کد یکبار مصرف',
}

export const SMS_SEND_TYPE_LABELS = {
  Single: 'تکی',
  Bulk: 'گروهی',
  System: 'سیستمی / خودکار',
}

export const SMS_SOURCE_LABELS = {
  'auto:winback': 'خودکار · بازگردانی مشتری (Win-Back)',
  'auto:abandoned-cart': 'خودکار · سبد خرید رهاشده',
  'auto:content-reminder': 'خودکار · یادآور تقویم محتوایی',
  'content-calendar-worker': 'خودکار · یادآور تقویم محتوایی',
  'auto:post-order-cashback': 'خودکار · کش‌بک پس از سفارش',
  'auto:maintenance-reminder': 'خودکار · سرویس دوره‌ای تجهیزات',
  'maintenance-reminder': 'سیستمی · یادآوری / رویداد',
  'auto:affiliate.account_approved': 'خودکار · تایید حساب همکار فروش',
  'auto:affiliate.order_pending': 'خودکار · سفارش جدید همکار فروش',
  'auto:affiliate.commission_approved': 'خودکار · تایید پورسانت همکار',
  'auto:affiliate.payout_completed': 'خودکار · واریز تسویه همکار',
  'auto:incident-alert': 'خودکار · هشدار حادثه بحرانی/مهم',
  'auto:pickup-reschedule': 'خودکار · تغییر زمان تحویل سفارش',
  'auto:barista-kpi-late': 'خودکار · تأخیر ورود شیفت پرسنل',
  'auto:barista-kpi-log': 'خودکار · ثبت پاداش/جریمه KPI',
  'auto:barista-kpi-waste': 'خودکار · ارزیابی ضایعات ماهانه KPI',
  'auto:barista-kpi-weekly': 'خودکار · خلاصه هفتگی KPI پرسنل',
  'customer-otp': 'کد تایید ورود مشتری (OTP)',
  'order-ready': 'سفارش · آماده شدن سفارش',
  'order-preparing': 'سفارش · شروع آماده‌سازی',
  'customer-demand': 'اطلاع‌رسانی موجود شدن درخواست مشتری',
  system: 'سیستمی',
}

export const SMS_SOURCE_FILTER_OPTIONS = [
  { value: '', label: 'همهٔ منابع ارسال' },
  { value: 'auto:all', label: 'همهٔ پیامک‌های خودکار و سیستمی' },
  { value: 'manual', label: 'فقط ارسال‌های دستی (تکی و گروهی)' },
  { value: 'customer-otp', label: 'کد تایید ورود (OTP)' },
  { value: 'auto:winback', label: 'خودکار · بازگردانی مشتری (Win-Back)' },
  { value: 'auto:abandoned-cart', label: 'خودکار · سبد خرید رهاشده' },
  { value: 'auto:post-order-cashback', label: 'خودکار · کش‌بک پس از سفارش' },
  { value: 'auto:content-reminder', label: 'خودکار · تقویم محتوایی' },
  { value: 'auto:maintenance-reminder', label: 'خودکار · سرویس دوره‌ای تجهیزات' },
  { value: 'auto:affiliate.*', label: 'خودکار · همهٔ رویدادهای همکاری در فروش' },
  { value: 'auto:incident-alert', label: 'خودکار · هشدار حوادث کافه' },
  { value: 'auto:pickup-reschedule', label: 'خودکار · تغییر زمان تحویل سفارش' },
  { value: 'auto:barista-kpi-*', label: 'خودکار · همهٔ رویدادهای KPI پرسنل' },
  { value: 'order-ready', label: 'سفارش · آماده شدن سفارش' },
  { value: 'order-preparing', label: 'سفارش · شروع آماده‌سازی' },
  { value: 'customer-demand', label: 'موجود شدن درخواست مشتری' },
]

export function formatSmsSourceLabel(requestedBy) {
  if (!requestedBy) return '—'
  return SMS_SOURCE_LABELS[requestedBy] ?? requestedBy
}

export const SMS_PROVIDER_TYPES = [
  { value: 'Logging', label: 'Logging (فقط ثبت)' },
  { value: 'Kavenegar', label: 'کاوه‌نگار' },
  { value: 'SmsIr', label: 'SMS.ir' },
  { value: 'Melipayamak', label: 'ملی پیامک' },
  { value: 'Ghasedak', label: 'قاصدک' },
  { value: 'IpPanel', label: 'آی‌پنل' },
]

export const SMS_CAMPAIGN_STATUS_LABELS = {
  Pending: 'در انتظار پردازش',
  Processing: 'در حال ارسال',
  Completed: 'تکمیل‌شده',
  Cancelled: 'لغوشده',
  Failed: 'ناموفق',
}

export function campaignStatusLabel(campaign) {
  if (campaign.status === 'Pending'
      && campaign.scheduledAt
      && new Date(campaign.scheduledAt) > new Date()) {
    return 'زمان‌بندی‌شده'
  }
  return SMS_CAMPAIGN_STATUS_LABELS[campaign.status] ?? campaign.status
}

export const SMS_TEMPLATE_PLACEHOLDERS = [
  'FirstName',
  'LastName',
  'Mobile',
  'OrderNumber',
  'Amount',
  'Date',
  'TrackingCode',
  'Code',
]

export function toPersian(value) {
  return new Intl.NumberFormat('fa-IR').format(value ?? 0)
}

export function toPersianNumberString(value) {
  if (value === null || value === undefined || value === '') return '—'
  return String(value).replace(/[0-9]/g, (digit) => '۰۱۲۳۴۵۶۷۸۹'[digit])
}

export function formatSmsDateTime(iso) {
  if (!iso) return '—'
  try {
    return new Intl.DateTimeFormat('fa-IR', {
      dateStyle: 'short',
      timeStyle: 'short',
    }).format(new Date(iso))
  } catch {
    return iso
  }
}

export function formatToman(value) {
  if (value === null || value === undefined) return '—'
  return `${toPersian(Math.round(value))} تومان`
}

export const toneClass = (tone) => `sms-badge ${SMS_STATUS_TONES[tone] ?? 'tone-neutral'}`
