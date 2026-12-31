import { viewPermissionForRoute } from './utils/adminPermissions.js'

export const adminRoutes = [
  { id: 'overview', path: 'dashboard', label: 'نمای کلی' },
  { id: 'cost-dashboard', path: 'cost-dashboard', label: 'کاست کنترل و قیمت‌گذاری' },
  { id: 'salon', path: 'salon-state', label: 'وضعیت سالن' },
  { id: 'incidents', path: 'incidents', label: 'ثبت و مدیریت حوادث' },
  { id: 'customer-demands', path: 'customer-demands', label: 'نیازمندی‌های مشتریان' },
  { id: 'live-visitors', path: 'live-visitors', label: 'بازدیدکنندگان آنلاین' },
  { id: 'content-calendar', path: 'content-calendar', label: 'تقویم محتوایی' },
  { id: 'categories', path: 'category', label: 'دسته‌بندی‌ها' },
  { id: 'menu-items', path: 'menu-items', label: 'آیتم‌های منو' },
  { id: 'quick-stock', path: 'quick-stock', label: 'موجودی و انقضا سریع' },
  { id: 'order-list', path: 'order-list', label: 'لیست سفارش تأمین‌کننده' },
  { id: 'option-templates', path: 'option-templates', label: 'قالب‌های آپشن' },
  { id: 'addons', path: 'addons', label: 'افزودنی‌ها (اضافات)' },
  { id: 'discounts', path: 'discounts', label: 'تخفیف‌ها' },
  { id: 'discount-reports', path: 'discount-reports', label: 'گزارش تخفیف‌ها' },
  { id: 'discount-security', path: 'discount-security', label: 'امنیت تخفیف‌ها' },
  { id: 'modifiers', path: 'modifiers', label: 'تغییرات سفارش' },
  { id: 'drink-builder', path: 'drink-builder', label: 'سازندهٔ نوشیدنی' },
  { id: 'ingredients', path: 'ingredients', label: 'مواد اولیه' },
  { id: 'suppliers', path: 'suppliers', label: 'تامین‌کنندگان' },
  { id: 'recipes', path: 'recipes', label: 'دستور پخت' },
  { id: 'product-wiki', path: 'product-wiki', label: 'ویکی محصولات' },
  { id: 'blog', path: 'blog', label: 'مجله و بلاگ (SEO)' },
  { id: 'inventory', path: 'inventory', label: 'انبار موجودی' },
  { id: 'moq-alerts', path: 'moq-alerts', label: 'هشدارهای MOQ' },
  { id: 'inventory-purchases', path: 'inventory-purchases', label: 'خرید مواد اولیه' },
  { id: 'warehouses', path: 'warehouses', label: 'انبارها' },
  { id: 'warehouse-vouchers', path: 'warehouse-vouchers', label: 'رسید ورود و سند خروج' },
  { id: 'production', path: 'production', label: 'تولید' },
  { id: 'record-sale', path: 'record-sale', label: 'ثبت فروش' },
  { id: 'pos', path: 'pos', label: 'صندوق فروش' },
  { id: 'external-sources', path: 'external-sources', label: 'منابع سفارش (اسنپ و ...)' },
  { id: 'delivery-methods', path: 'delivery-methods', label: 'روش‌های تحویل' },
  { id: 'smart-packaging', path: 'smart-packaging', label: 'بسته‌بندی هوشمند' },
  { id: 'accounting', path: 'accounting', label: 'حسابداری' },
  { id: 'payment-methods', path: 'payment-methods', label: 'روش‌های پرداخت و درگاه‌ها' },
  { id: 'exports', path: 'exports', label: 'خروجی اکسل' },
  { id: 'affiliates', path: 'affiliates', label: 'همکاری در فروش' },
  { id: 'orders', path: 'orders', label: 'سفارش‌ها' },
  { id: 'customers', path: 'customers', label: 'باشگاه مشتریان' },
  { id: 'wallets', path: 'wallets', label: 'کیف پول مشتریان' },
  { id: 'customer-groups', path: 'customer-groups', label: 'گروه‌های مشتری' },
  { id: 'subscription-packages', path: 'subscription-packages', label: 'اشتراک ماهانه' },
  { id: 'badges', path: 'badges', label: 'بج‌های باشگاه' },
  { id: 'assets', path: 'assets-registry', label: 'اموال و تجهیزات' },
  { id: 'maintenance', path: 'equipment-maintenance', label: 'سرویس دوره‌ای تجهیزات' },
  { id: 'hr', path: 'hr', label: 'منابع انسانی' },
  { id: 'barista-kpi', path: 'barista-kpi', label: 'عملکرد و KPI باریستاها' },
  { id: 'my-portal', path: 'my-portal', label: 'پورتال شخصی من' },
  { id: 'my-hr', path: 'my-hr', label: 'پرونده من (HR)' },
  { id: 'staff-tasks', path: 'staff-tasks', label: 'تسک‌های پرسنل' },
  { id: 'site-settings', path: 'site-settings', label: 'تنظیمات سایت' },
  { id: 'landing', path: 'landing', label: 'صفحهٔ فرود (لندینگ)' },
  { id: 'monitoring', path: 'monitoring', label: 'مانیتورینگ هوشمند' },
  { id: 'backups', path: 'backups', label: 'مدیریت و مانیتورینگ بکاپ' },
  { id: 'tooltips', path: 'tooltips', label: 'راهنماهای صفحه‌ها' },
  { id: 'special-routes', path: 'special-routes', label: 'مسیرهای متفرقه' },
  { id: 'system-logs', path: 'system-logs', label: 'لاگ‌ها و سلامت سیستم' },
  { id: 'sms-center', path: 'sms', label: 'مدیریت پیامک' },
  { id: 'sms-dashboard', path: 'sms-dashboard', label: 'مدیریت پیامک · نمای کلی', hiddenFromSidebar: true },
  { id: 'sms-send', path: 'sms-send', label: 'مدیریت پیامک · ارسال تکی', hiddenFromSidebar: true },
  { id: 'sms-bulk', path: 'sms-bulk', label: 'مدیریت پیامک · ارسال گروهی', hiddenFromSidebar: true },
  { id: 'sms-contacts', path: 'sms-contacts', label: 'مدیریت پیامک · مخاطبین', hiddenFromSidebar: true },
  { id: 'sms-groups', path: 'sms-groups', label: 'مدیریت پیامک · گروه‌ها', hiddenFromSidebar: true },
  { id: 'sms-templates', path: 'sms-templates', label: 'مدیریت پیامک · قالب‌ها', hiddenFromSidebar: true },
  { id: 'sms-history', path: 'sms-history', label: 'مدیریت پیامک · تاریخچه', hiddenFromSidebar: true },
  { id: 'sms-providers', path: 'sms-providers', label: 'مدیریت پیامک · سرویس‌دهندگان', hiddenFromSidebar: true },
  { id: 'sms-settings', path: 'sms-settings', label: 'مدیریت پیامک · تنظیمات', hiddenFromSidebar: true },
  { id: 'admin-users', path: 'admin-users', label: 'مدیریت کاربران' },
  { id: 'activity-log', path: 'activity-log', label: 'لاگ فعالیت‌ها' },
  { id: 'ai-assistant', path: 'ai-assistant', label: 'هوش مصنوعی و ایجنت' },
].map((route) => ({
  ...route,
  viewPermission: viewPermissionForRoute(route.id),
}))

const routeById = Object.fromEntries(adminRoutes.map((route) => [route.id, route]))
const routeByPath = Object.fromEntries(adminRoutes.map((route) => [route.path, route]))

export function pathForTab(tabId) {
  return routeById[tabId]?.path ?? 'dashboard'
}

export function tabForPath(pathname) {
  const normalized = (pathname ?? '').replace(/\/+$/, '')
  const segment = normalized.split('/').filter(Boolean).pop() ?? 'dashboard'
  return routeByPath[segment]?.id ?? 'overview'
}

export function isKnownAdminPath(pathname) {
  const normalized = (pathname ?? '').replace(/\/+$/, '')
  if (!normalized || normalized === '/') {
    return true
  }

  const segment = normalized.split('/').filter(Boolean).pop()
  return Boolean(routeByPath[segment])
}

export function routeForPath(pathname) {
  const normalized = (pathname ?? '').replace(/\/+$/, '')
  const segment = normalized.split('/').filter(Boolean).pop() ?? 'dashboard'
  return routeByPath[segment] ?? routeById.overview
}

export const ADMIN_TITLE_BRAND = 'شوگریستا'

export function getAdminPageTitle(
  pathname,
  { isAuthenticated = true, hasAnyAccess = true } = {},
) {
  if (!isAuthenticated) {
    return `ورود به پنل | ${ADMIN_TITLE_BRAND}`
  }

  if (!hasAnyAccess) {
    return `دسترسی محدود | ${ADMIN_TITLE_BRAND}`
  }

  const route = routeForPath(pathname)
  return route?.label ? `${route.label} | ${ADMIN_TITLE_BRAND}` : `پنل مدیریت ${ADMIN_TITLE_BRAND}`
}
