import { useEffect, useRef, useState } from 'react'
import { NavLink, Outlet, useLocation, useNavigate } from 'react-router-dom'
import { OrderAlertsBar } from '../components/OrderAlertsBar'
import { LowStockAlertBar } from '../components/LowStockAlertBar'
import { OrderEditorModal } from '../components/OrderEditorModal'
import { HeaderAttendancePill } from '../components/HeaderAttendancePill.jsx'
import { StaffTaskToastStack } from '../components/StaffTaskToastStack.jsx'
import { MoqAlertToastStack } from '../components/MoqAlertToastStack.jsx'
import { adminRoutes, routeForPath } from '../adminRoutes'
import { API_BASE_URL, apiRequest } from '../utils/adminApi'
import { toPersianNumber } from '../utils/adminFormatters'
import { getAccessibleRoutes, hasPermission, PERMISSIONS } from '../utils/adminPermissions'
import { playOrderAlertSound } from '../utils/orderAlertSound'
import { useAdmin } from '../context/AdminContext'
import brandLogo from '../assets/brand-logo.svg'

/* ── Minimal stroke icons (Tabler-style) ───────────────── */
const icon = (paths) => (
  <svg
    className="nav-link-icon"
    viewBox="0 0 24 24"
    fill="none"
    stroke="currentColor"
    strokeWidth="1.7"
    strokeLinecap="round"
    strokeLinejoin="round"
    aria-hidden="true"
  >
    {paths}
  </svg>
)

const ROUTE_ICONS = {
  overview: icon(
    <>
      <rect x="3" y="3" width="7" height="7" rx="1.5" />
      <rect x="14" y="3" width="7" height="7" rx="1.5" />
      <rect x="3" y="14" width="7" height="7" rx="1.5" />
      <rect x="14" y="14" width="7" height="7" rx="1.5" />
    </>,
  ),
  salon: icon(
    <>
      <rect x="3" y="4" width="18" height="6" rx="2" />
      <path d="M6 14h12M8 20h8" />
    </>,
  ),
  categories: icon(
    <>
      <path d="M3 7a2 2 0 0 1 2-2h4l2 2h8a2 2 0 0 1 2 2v8a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z" />
    </>,
  ),
  'menu-items': icon(
    <>
      <path d="M4 6h16M4 12h16M4 18h10" />
    </>,
  ),
  'quick-stock': icon(
    <>
      <path d="M13 3L4 14h7l-1 7 9-11h-7l1-7z" />
    </>,
  ),
  'option-templates': icon(
    <>
      <rect x="3" y="4" width="18" height="6" rx="1.5" />
      <rect x="3" y="14" width="18" height="6" rx="1.5" />
      <circle cx="8" cy="7" r="1" />
      <circle cx="8" cy="17" r="1" />
      <path d="M12 7h5M12 17h5" />
    </>,
  ),
  'cost-dashboard': icon(
    <>
      <path d="M3 17l6-6 4 4 8-8" />
      <path d="M15 7h6v6" />
    </>,
  ),
  addons: icon(
    <>
      <circle cx="12" cy="12" r="9" />
      <path d="M12 8v8M8 12h8" />
    </>,
  ),
  discounts: icon(
    <>
      <path d="M9 15 15 9" />
      <circle cx="9.5" cy="9.5" r="1.2" />
      <circle cx="14.5" cy="14.5" r="1.2" />
      <path d="M12 3l2.1 1.6 2.6-.3.9 2.5 2.4 1.1-.4 2.6 1.5 2.1-1.5 2.1.4 2.6-2.4 1.1-.9 2.5-2.6-.3L12 21l-2.1-1.6-2.6.3-.9-2.5-2.4-1.1.4-2.6L2.9 12l1.5-2.1-.4-2.6 2.4-1.1.9-2.5 2.6.3L12 3z" />
    </>,
  ),
  modifiers: icon(
    <>
      <path d="M4 7h10M18 7h2M4 17h4M12 17h8" />
      <circle cx="16" cy="7" r="2" />
      <circle cx="10" cy="17" r="2" />
    </>,
  ),
  'drink-builder': icon(
    <>
      <path d="M7 3h10l-1 5H8z" />
      <path d="M8 8c0 6 1 13 4 13s4-7 4-13" />
      <path d="M9 13h6" />
    </>,
  ),
  ingredients: icon(
    <>
      <path d="M12 3 4 7v10l8 4 8-4V7z" />
      <path d="M4 7l8 4 8-4M12 11v10" />
    </>,
  ),
  recipes: icon(
    <>
      <path d="M6 3h9l4 4v14H6z" />
      <path d="M14 3v5h5M9 13h6M9 17h6" />
    </>,
  ),
  'product-wiki': icon(
    <>
      <path d="M4 5a2 2 0 0 1 2-2h13v16H6a2 2 0 0 0-2 2z" />
      <path d="M4 19a2 2 0 0 1 2-2h13" />
    </>,
  ),
  blog: icon(
    <>
      <path d="M4 5a2 2 0 0 1 2-2h10l4 4v12a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2z" />
      <path d="M14 3v5h5M8 11h8M8 15h8M8 19h5" />
    </>,
  ),
  inventory: icon(
    <>
      <rect x="3" y="4" width="18" height="5" rx="1.5" />
      <path d="M5 9v10a1 1 0 0 0 1 1h12a1 1 0 0 0 1-1V9M10 14h4" />
    </>,
  ),
  'inventory-purchases': icon(
    <>
      <path d="M3 4h2l2.5 11h10L20 7H6.5" />
      <circle cx="9" cy="19" r="1.5" />
      <circle cx="17" cy="19" r="1.5" />
    </>,
  ),
  warehouses: icon(
    <>
      <path d="M3 21V9l9-5 9 5v12" />
      <path d="M7 21v-6h10v6M3 21h18M12 4v5M9 9h6" />
    </>,
  ),
  'warehouse-vouchers': icon(
    <>
      <path d="M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8z" />
      <path d="M14 3v5h5" />
      <path d="M9 13h6M9 17h4" />
    </>,
  ),
  production: icon(
    <>
      <path d="M4 20V10l5 3V10l5 3V10l5 3v7z" />
      <path d="M4 20h16" />
    </>,
  ),
  'record-sale': icon(
    <>
      <path d="M6 3h12v18l-3-2-3 2-3-2-3 2z" />
      <path d="M9 8h6M9 12h6" />
    </>,
  ),
  pos: icon(
    <>
      <rect x="3" y="5" width="18" height="12" rx="2" />
      <path d="M7 21h10M8 9h8M8 13h5" />
    </>,
  ),
  accounting: icon(
    <>
      <rect x="3" y="6" width="18" height="13" rx="2" />
      <path d="M3 10h18M16 15h2" />
    </>,
  ),
  orders: icon(
    <>
      <path d="M8 4h8a1 1 0 0 1 1 1v1H7V5a1 1 0 0 1 1-1z" />
      <path d="M7 6H5.5A1.5 1.5 0 0 0 4 7.5v11A1.5 1.5 0 0 0 5.5 20h13a1.5 1.5 0 0 0 1.5-1.5v-11A1.5 1.5 0 0 0 18.5 6H17" />
      <path d="M9 11h6M9 15h4" />
    </>,
  ),
  'site-settings': icon(
    <>
      <circle cx="12" cy="12" r="3" />
      <path d="M19 12a7 7 0 0 0-.14-1.4l2-1.56-2-3.46-2.36 1a7 7 0 0 0-2.42-1.4L13.6 2h-3.2l-.08 2.68a7 7 0 0 0-2.42 1.4l-2.36-1-2 3.46 2 1.56A7 7 0 0 0 5 12c0 .48.05.94.14 1.4l-2 1.56 2 3.46 2.36-1a7 7 0 0 0 2.42 1.4l.08 2.68h3.2l.08-2.68a7 7 0 0 0 2.42-1.4l2.36 1 2-3.46-2-1.56c.09-.46.14-.92.14-1.4z" />
    </>,
  ),
  landing: icon(
    <>
      <rect x="3" y="4" width="18" height="16" rx="2" />
      <path d="M3 9h18" />
      <path d="M7 6.5h.01M10 6.5h.01" />
      <path d="M7 13h6M7 16.5h4M16 13h1M16 16.5h1" />
    </>,
  ),
  hr: icon(

    <>
      <circle cx="8" cy="7.5" r="3" />
      <path d="M2.5 19a5.5 5.5 0 0 1 11 0" />
      <path d="M14.5 4.5a3 3 0 0 1 0 6M13.5 13.8a5.5 5.5 0 0 1 3.9 5.2" />
      <path d="M20 9.5v5M17.5 12h5" />
    </>,
  ),
  'staff-tasks': icon(
    <>
      <rect x="4" y="4" width="16" height="16" rx="3" />
      <path d="M8.5 12.2l2.3 2.3 4.8-5" />
    </>,
  ),
  assets: icon(
    <>
      <rect x="4" y="7" width="16" height="13" rx="2" />
      <path d="M9 7V5a3 3 0 0 1 6 0v2" />
      <path d="M4 12h16" />
    </>,
  ),
  maintenance: icon(
    <>
      <path d="M14.7 6.3a4 4 0 0 0-5.4 5.3L4 17l3 3 5.4-5.3a4 4 0 0 0 5.3-5.4l-2.6 2.6-2.7-2.7 2.3-2.9Z" />
      <path d="M5 20.5 4 19.5" />
    </>,
  ),
  'activity-log': icon(
    <>
      <path d="M9 4h6a2 2 0 0 1 2 2v1" />
      <rect x="4" y="5" width="16" height="16" rx="3" />
      <path d="M8 10h8M8 14h8M8 18h5" />
    </>,
  ),
  'admin-users': icon(
    <>
      <circle cx="9" cy="8" r="3.2" />
      <path d="M3.5 19a5.5 5.5 0 0 1 11 0M16 5.5a3.2 3.2 0 0 1 0 5M17 13.6a5.5 5.5 0 0 1 3.5 5.4" />
    </>,
  ),
  wallets: icon(
    <>
      <path d="M3 7a2 2 0 0 1 2-2h12a2 2 0 0 1 2 2v2H5a2 2 0 0 0-2 2V7z" />
      <rect x="3" y="9" width="18" height="11" rx="2" />
      <circle cx="16.5" cy="14.5" r="1.2" />
    </>,
  ),
  'moq-alerts': icon(
    <>
      <path d="M10.29 3.86 1.82 18a2 2 0 0 0 1.71 3h16.94a2 2 0 0 0 1.71-3L13.71 3.86a2 2 0 0 0-3.42 0Z" />
      <path d="M12 9v4M12 17h.01" />
    </>,
  ),
  affiliates: icon(
    <>
      <circle cx="18" cy="5" r="3" />
      <circle cx="6" cy="12" r="3" />
      <circle cx="18" cy="19" r="3" />
      <path d="m8.6 13.5 6.8 4M15.4 6.5l-6.8 4" />
    </>,
  ),
  'order-list': icon(
    <>
      <path d="M9 5H7a2 2 0 0 0-2 2v12a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V7a2 2 0 0 0-2-2h-2" />
      <rect x="9" y="3" width="6" height="4" rx="1" />
      <path d="M9 12h6M9 16h4" />
    </>,
  ),
  incidents: icon(
    <>
      <path d="M13 2 3 14h9l-1 8 10-12h-9l1-8Z" />
    </>,
  ),
  'live-visitors': icon(
    <>
      <circle cx="12" cy="12" r="3" />
      <path d="M2 12s3.5-7 10-7 10 7 10 7-3.5 7-10 7-10-7-10-7Z" />
    </>,
  ),
  'customer-demands': icon(
    <>
      <path d="M9 18h6M10 22h4M12 2a7 7 0 0 0-4 12.7V17h8v-2.3A7 7 0 0 0 12 2Z" />
    </>,
  ),
  monitoring: icon(
    <>
      <polyline points="22 12 18 12 15 21 9 3 6 12 2 12" />
    </>,
  ),
  backups: icon(
    <>
      <ellipse cx="12" cy="5" rx="9" ry="3" />
      <path d="M3 5v14c0 1.66 4.03 3 9 3s9-1.34 9-3V5" />
      <path d="M3 12c0 1.66 4.03 3 9 3s9-1.34 9-3" />
    </>,
  ),
  'content-calendar': icon(
    <>
      <rect x="3" y="4" width="18" height="18" rx="2" />
      <line x1="16" y1="2" x2="16" y2="6" />
      <line x1="8" y1="2" x2="8" y2="6" />
      <line x1="3" y1="10" x2="21" y2="10" />
    </>,
  ),
  'external-sources': icon(
    <>
      <path d="M12 2 2 7l10 5 10-5-10-5Z" />
      <path d="m2 17 10 5 10-5" />
      <path d="m2 12 10 5 10-5" />
    </>,
  ),
  'smart-packaging': icon(
    <>
      <path d="M21 8a2 2 0 0 0-1-1.73l-7-4a2 2 0 0 0-2 0l-7 4A2 2 0 0 0 3 8v8a2 2 0 0 0 1 1.73l7 4a2 2 0 0 0 2 0l7-4A2 2 0 0 0 21 16Z" />
      <path d="m3.3 7 8.7 5 8.7-5" />
      <path d="M12 22V12" />
    </>,
  ),
  'barista-kpi': icon(
    <>
      <path d="M12 2l2.9 6.26L22 9.27l-5 4.87 1.18 6.88L12 17.77l-6.18 3.25L7 14.14 2 9.27l7.1-1.01L12 2z" />
    </>,
  ),
  'my-portal': icon(
    <>
      <circle cx="12" cy="8" r="4" />
      <path d="M4 20a8 8 0 0 1 16 0" />
    </>,
  ),
  'ai-assistant': icon(
    <>
      <path d="M12 3l1.8 4.6L18.5 9.5l-4.7 1.8L12 16l-1.8-4.7L5.5 9.5l4.7-1.9L12 3z" />
      <path d="M18.5 16l.9 2.1L21.5 19l-2.1.9-.9 2.1-.9-2.1L15.5 19l2.1-.9.9-2.1z" />
    </>,
  ),
  customers: icon(
    <>
      <path d="M12 20s-7-4.4-9-9.1C1.8 7.8 4 4.5 7.4 4.5c2 0 3.5 1.1 4.6 2.6 1.1-1.5 2.6-2.6 4.6-2.6 3.4 0 5.6 3.3 4.4 6.4C19 15.6 12 20 12 20z" />
    </>,
  ),
  'delivery-methods': icon(
    <>
      <rect x="2" y="6" width="13" height="10" rx="1.5" />
      <path d="M15 9h3.5L22 12.5V16h-7" />
      <circle cx="7" cy="17.5" r="2" />
      <circle cx="18" cy="17.5" r="2" />
    </>,
  ),
  suppliers: icon(
    <>
      <path d="M3 10h18v9a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z" />
      <path d="M3 10l2-6h14l2 6M9 21v-6h6v6" />
    </>,
  ),
  exports: icon(
    <>
      <path d="M12 3v12M7 10l5 5 5-5" />
      <path d="M4 17v2a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2v-2" />
    </>,
  ),
  'special-routes': icon(
    <>
      <path d="M10 13a5 5 0 0 0 7.1.1l2.8-2.8a5 5 0 0 0-7.1-7.1l-1.5 1.5" />
      <path d="M14 11a5 5 0 0 0-7.1-.1L4.1 13.7a5 5 0 0 0 7.1 7.1l1.5-1.5" />
    </>,
  ),
  'discount-reports': icon(
    <>
      <path d="M4 20V10M10 20V4M16 20v-7M22 20H2" />
    </>,
  ),
  'discount-security': icon(
    <>
      <path d="M12 3l7 3v6c0 4.5-3 7.8-7 9-4-1.2-7-4.5-7-9V6l7-3z" />
      <path d="M9.5 12l1.8 1.8L15 10" />
    </>,
  ),
  'customer-groups': icon(
    <>
      <circle cx="9" cy="8" r="3" />
      <circle cx="16.5" cy="9" r="2.5" />
      <path d="M3 19a6 6 0 0 1 12 0M15.5 14a4.5 4.5 0 0 1 5.5 4.4" />
    </>,
  ),
  'subscription-packages': icon(
    <>
      <rect x="3" y="5" width="18" height="14" rx="2.5" />
      <path d="M3 10h18M7 15h4M15 15h2" />
    </>,
  ),
  'payment-methods': icon(
    <>
      <rect x="2.5" y="5" width="19" height="14" rx="2.5" />
      <path d="M2.5 10h19M6.5 14.5h4M14.5 14.5h3" />
    </>,
  ),
  badges: icon(
    <>
      <circle cx="12" cy="9" r="5" />
      <path d="M8.5 13.5 7 21l5-2.6L17 21l-1.5-7.5" />
    </>,
  ),
  'my-hr': icon(
    <>
      <rect x="4" y="3" width="16" height="18" rx="2.5" />
      <circle cx="12" cy="9" r="2.5" />
      <path d="M8 16a4 4 0 0 1 8 0" />
    </>,
  ),
  tooltips: icon(
    <>
      <circle cx="12" cy="12" r="9" />
      <path d="M9.5 9.5a2.5 2.5 0 1 1 3.5 2.3c-.6.3-1 .8-1 1.5V14M12 17h.01" />
    </>,
  ),
  'system-logs': icon(
    <>
      <rect x="3" y="4" width="18" height="16" rx="2" />
      <path d="M7 9l3 3-3 3M13 15h4" />
    </>,
  ),
  'sms-center': icon(
    <>
      <path d="M21 15a2 2 0 0 1-2 2H7l-4 4V5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2z" />
      <path d="M8 9h8M8 13h5" />
    </>,
  ),
  'sms-dashboard': icon(
    <>
      <path d="M21 15a2 2 0 0 1-2 2H7l-4 4V5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2z" />
      <path d="M8 9h8M8 13h5" />
    </>,
  ),
  'sms-send': icon(
    <>
      <path d="M22 2 11 13" />
      <path d="M22 2 15 22l-4-9-9-4 20-7z" />
    </>,
  ),
  'sms-bulk': icon(
    <>
      <path d="M21 11.5a7.5 7.5 0 0 1-7.5 7.5H6l-3 2v-9.5a7.5 7.5 0 0 1 15 0" />
      <path d="M17 4h4M19 2v4" />
    </>,
  ),
  'sms-contacts': icon(
    <>
      <rect x="4" y="3" width="16" height="18" rx="2" />
      <circle cx="12" cy="10" r="2.5" />
      <path d="M8.5 16.5a3.5 3.5 0 0 1 7 0M2 8h2M2 12h2M2 16h2" />
    </>,
  ),
  'sms-groups': icon(
    <>
      <path d="M4 6h16M4 12h10M4 18h7" />
      <circle cx="18" cy="15" r="3" />
      <path d="M20.2 17.2 22 19" />
    </>,
  ),
  'sms-templates': icon(
    <>
      <rect x="3" y="4" width="18" height="16" rx="2" />
      <path d="M7 8h10M7 12h10M7 16h6" />
    </>,
  ),
  'sms-history': icon(
    <>
      <circle cx="12" cy="12" r="9" />
      <path d="M12 7v5l3 2" />
    </>,
  ),
  'sms-providers': icon(
    <>
      <rect x="3" y="4" width="18" height="7" rx="1.5" />
      <rect x="3" y="13" width="18" height="7" rx="1.5" />
      <circle cx="7" cy="7.5" r=".8" />
      <circle cx="7" cy="16.5" r=".8" />
    </>,
  ),
  'sms-settings': icon(
    <>
      <path d="M21 12a8 8 0 0 1-8 8H6l-3 2v-10a8 8 0 0 1 18 0z" />
      <circle cx="12" cy="12" r="2" />
    </>,
  ),
}

/* ── Vibrant per-route icon accents ────────────────────── */
const ROUTE_ICON_COLORS = {
  // اصلی
  overview: '#6366f1',
  'live-visitors': '#10b981',
  'cost-dashboard': '#8b5cf6',
  orders: '#f59e0b',
  pos: '#16a34a',
  'external-sources': '#f97316',
  'delivery-methods': '#0ea5e9',
  'smart-packaging': '#14b8a6',
  customers: '#ec4899',
  wallets: '#22c55e',
  salon: '#06b6d4',
  incidents: '#ef4444',
  'customer-demands': '#eab308',
  // هوش مصنوعی
  'ai-assistant': '#a855f7',
  // منو و محصولات
  categories: '#3b82f6',
  'menu-items': '#fb7185',
  'quick-stock': '#f59e0b',
  'order-list': '#6366f1',
  'option-templates': '#14b8a6',
  addons: '#10b981',
  'drink-builder': '#06b6d4',
  discounts: '#f43f5e',
  'discount-reports': '#f97316',
  'discount-security': '#ef4444',
  modifiers: '#8b5cf6',
  blog: '#0ea5e9',
  'content-calendar': '#f97316',
  // آشپزخانه و تولید
  ingredients: '#65a30d',
  recipes: '#d97706',
  production: '#ea580c',
  'product-wiki': '#2563eb',
  // انبار
  warehouses: '#6366f1',
  'warehouse-vouchers': '#0d9488',
  inventory: '#0284c7',
  'moq-alerts': '#ef4444',
  'inventory-purchases': '#059669',
  suppliers: '#7c3aed',
  assets: '#d97706',
  maintenance: '#0891b2',
  // فروش و مالی
  'record-sale': '#10b981',
  accounting: '#3b82f6',
  'payment-methods': '#0ea5e9',
  exports: '#16a34a',
  affiliates: '#ec4899',
  'customer-groups': '#d946ef',
  'subscription-packages': '#8b5cf6',
  badges: '#eab308',
  // منابع انسانی
  hr: '#4f46e5',
  'barista-kpi': '#eab308',
  'my-portal': '#8b5cf6',
  'my-hr': '#0ea5e9',
  'staff-tasks': '#14b8a6',
  // مدیریت پیامک
  'sms-center': '#06b6d4',
  'sms-dashboard': '#06b6d4',
  'sms-send': '#10b981',
  'sms-bulk': '#f97316',
  'sms-contacts': '#3b82f6',
  'sms-groups': '#8b5cf6',
  'sms-templates': '#f59e0b',
  'sms-history': '#6366f1',
  'sms-providers': '#14b8a6',
  'sms-settings': '#f43f5e',
  // سیستم
  monitoring: '#10b981',
  backups: '#0ea5e9',
  'site-settings': '#7c3aed',
  landing: '#d946ef',
  'special-routes': '#f59e0b',
  tooltips: '#06b6d4',
  'system-logs': '#f97316',
  'admin-users': '#ec4899',
  'activity-log': '#6366f1',
}

/* ── Sidebar groups (world-class admin nav pattern) ─────── */
const NAV_GROUPS = [
  { title: 'اصلی', routes: ['overview', 'live-visitors', 'cost-dashboard', 'orders', 'pos', 'external-sources', 'delivery-methods', 'smart-packaging', 'customers', 'wallets', 'salon', 'incidents', 'customer-demands'] },
  { title: 'هوش مصنوعی', routes: ['ai-assistant'] },
  { title: 'منو و محصولات', routes: ['categories', 'menu-items', 'quick-stock', 'order-list', 'option-templates', 'addons', 'drink-builder', 'discounts', 'modifiers', 'blog', 'content-calendar'] },
  { title: 'آشپزخانه و تولید', routes: ['ingredients', 'recipes', 'production', 'product-wiki'] },
  { title: 'انبار', routes: ['warehouses', 'warehouse-vouchers', 'inventory', 'moq-alerts', 'inventory-purchases', 'suppliers', 'assets', 'maintenance'] },
  { title: 'فروش و مالی', routes: ['record-sale', 'accounting', 'payment-methods', 'exports', 'affiliates'] },
  { title: 'منابع انسانی', routes: ['hr', 'barista-kpi', 'my-portal', 'staff-tasks'] },
  { title: 'مدیریت پیامک', routes: ['sms-center'] },
  { title: 'سیستم', routes: ['monitoring', 'backups', 'site-settings', 'landing', 'special-routes', 'admin-users', 'activity-log'] },
]

export function AdminLayout() {
  const navigate = useNavigate()
  const location = useLocation()
  const [mobileNavOpen, setMobileNavOpen] = useState(false)
  const burgerRef = useRef(null)
  const sidebarCloseRef = useRef(null)
  const wasMobileNavOpen = useRef(false)
  const [theme, setTheme] = useState(() => (document.documentElement.dataset.theme === 'dark' ? 'dark' : 'light'))

  const toggleTheme = () => {
    const next = theme === 'dark' ? 'light' : 'dark'
    document.documentElement.dataset.theme = next
    localStorage.setItem('sugarista.admin.theme', next)
    setTheme(next)
  }
  const {
    session,
    handleLogout,
    orderAlerts,
    busyAlertOrders,
    orderAlertSoundSettings,
    orderAlertSoundSaving,
    updateOrderAlertSoundSettings,
    lowStockAlert,
    orderAlertPulse,
    openOrderEditor,
    dismissOrderAlert,
    message,
    error,
    loading,
    loadAdminData,
  } = useAdmin()

  const [moqAlertCount, setMoqAlertCount] = useState(0)
  const [portalUnreadCount, setPortalUnreadCount] = useState(0)
  const [navSearch, setNavSearch] = useState('')
  const visibleRoutes = getAccessibleRoutes(session, adminRoutes)
  const canViewOrders = hasPermission(session, PERMISSIONS.orders.view)
  const canViewInventory = hasPermission(session, PERMISSIONS.inventory.view)
  const canViewMoqAlerts = hasPermission(session, PERMISSIONS['moq-alerts']?.view)
  const canViewMyPortal = hasPermission(session, PERMISSIONS.hr.myPortal)

  useEffect(() => {
    if (!session?.token || !canViewMyPortal) {
      setPortalUnreadCount(0)
      return undefined
    }
    let cancelled = false
    const fetchUnread = async () => {
      try {
        const res = await apiRequest('/admin/kpi/me/unread-count', { token: session.token })
        if (!cancelled) setPortalUnreadCount(Number(res?.unreadCount) || 0)
      } catch {
        // ignore transient network errors
      }
    }
    fetchUnread()
    const timer = window.setInterval(fetchUnread, 45000)
    const onRead = () => fetchUnread()
    window.addEventListener('sugarista:kpi-notif-read', onRead)
    return () => {
      cancelled = true
      window.clearInterval(timer)
      window.removeEventListener('sugarista:kpi-notif-read', onRead)
    }
  }, [session?.token, canViewMyPortal, location.pathname])
  const currentRoute = routeForPath(location.pathname)
  const isPosRoute = location.pathname.includes('/pos')

  const [openGroups, setOpenGroups] = useState(() => {
    try {
      const saved = JSON.parse(localStorage.getItem('sugarista.admin.sidebar.openGroups') || 'null')
      if (Array.isArray(saved) && saved.length > 0) {
        return new Set(saved)
      }
    } catch {
      // ignore storage errors
    }
    const activeGroup = NAV_GROUPS.find((g) => g.routes.includes(currentRoute?.id))
    return new Set([activeGroup?.title || 'اصلی'])
  })

  useEffect(() => {
    const activeGroup = NAV_GROUPS.find((g) => g.routes.includes(currentRoute?.id))
    if (!activeGroup) return
    setOpenGroups((prev) => {
      if (prev.has(activeGroup.title)) return prev
      const next = new Set(prev)
      next.add(activeGroup.title)
      try {
        localStorage.setItem('sugarista.admin.sidebar.openGroups', JSON.stringify([...next]))
      } catch {
        // ignore
      }
      return next
    })
  }, [currentRoute?.id])

  const toggleGroup = (title) => {
    setOpenGroups((prev) => {
      const next = new Set(prev)
      if (next.has(title)) {
        next.delete(title)
      } else {
        next.add(title)
      }
      try {
        localStorage.setItem('sugarista.admin.sidebar.openGroups', JSON.stringify([...next]))
      } catch {
        // ignore
      }
      return next
    })
  }

  const groupedIds = new Set(NAV_GROUPS.flatMap((group) => group.routes))
  const extraRoutes = visibleRoutes.filter(
    (route) => !groupedIds.has(route.id) && !route.hiddenFromSidebar,
  )

  useEffect(() => {
    setMobileNavOpen(false)
  }, [location.pathname])

  useEffect(() => {
    if (!mobileNavOpen) return undefined
    const onKeyDown = (event) => {
      if (event.key === 'Escape') setMobileNavOpen(false)
    }
    window.addEventListener('keydown', onKeyDown)
    return () => window.removeEventListener('keydown', onKeyDown)
  }, [mobileNavOpen])

  useEffect(() => {
    if (mobileNavOpen) {
      wasMobileNavOpen.current = true
      sidebarCloseRef.current?.focus()
      return undefined
    }

    if (wasMobileNavOpen.current) {
      wasMobileNavOpen.current = false
      burgerRef.current?.focus()
    }

    return undefined
  }, [mobileNavOpen])

  if (isPosRoute) {
    return (
      <div className="pos-layout">
        <Outlet />
        <OrderEditorModal />
      </div>
    )
  }

  const renderNavLink = (route) => {
    const accent = ROUTE_ICON_COLORS[route.id] ?? '#6366f1'
    return (
      <NavLink
        key={route.id}
        to={`/${route.path}`}
        style={{ '--nav-icon-color': accent }}
        className={({ isActive }) => {
          const isSmsAlias = route.id === 'sms-center' && Boolean(currentRoute?.id?.startsWith('sms-'))
          return isActive || isSmsAlias ? 'nav-link nav-link--active' : 'nav-link'
        }}
        onClick={() => setMobileNavOpen(false)}
      >
        <span className="nav-link-icon-badge" aria-hidden="true">
          {ROUTE_ICONS[route.id] ?? ROUTE_ICONS.overview}
        </span>
        <span className="nav-link-label">{route.label}</span>
        {route.id === 'orders' && orderAlerts?.pendingKitchenCount > 0 ? (
          <span className="nav-badge">{toPersianNumber(orderAlerts.pendingKitchenCount)}</span>
        ) : null}
        {route.id === 'moq-alerts' && moqAlertCount > 0 ? (
          <span className="nav-badge">{toPersianNumber(moqAlertCount)}</span>
        ) : null}
      </NavLink>
    )
  }

  const mobileQuickRoutes = (() => {
    const priorityIds = ['overview', 'pos', 'orders', 'menu-items', 'inventory', 'customers', 'my-portal', 'accounting']
    const shortLabels = {
      overview: 'داشبورد',
      pos: 'صندوق',
      orders: 'سفارش‌ها',
      'menu-items': 'منو',
      inventory: 'انبار',
      customers: 'مشتریان',
      'my-portal': 'پورتال من',
      accounting: 'حسابداری',
    }
    const picked = []
    for (const id of priorityIds) {
      if (picked.length >= 4) break
      const route = visibleRoutes.find((r) => r.id === id)
      if (route) {
        picked.push({ ...route, shortLabel: shortLabels[id] || route.label })
      }
    }
    return picked
  })()

  return (
    <div className="admin-shell">
      <a className="skip-link" href="#admin-main">
        رفتن به محتوای اصلی
      </a>
      <aside
        className={mobileNavOpen ? 'sidebar sidebar--open' : 'sidebar'}
        aria-label="ناوبری مدیریت"
      >
        <div className="sidebar-head">
          <img className="sidebar-logo" src={brandLogo} alt="" width="34" height="43" />
          <span className="sidebar-brand-text">Sugarista</span>
          <button
            type="button"
            className="topbar-icon-btn sidebar-refresh-btn"
            onClick={() => {
              loadAdminData()
              setMobileNavOpen(false)
            }}
            title="تازه‌سازی اطلاعات"
            aria-label="تازه‌سازی اطلاعات"
          >
            <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8">
              <path d="M20 11a8 8 0 1 0-.7 4.3" />
              <path d="M20 5v6h-6" />
            </svg>
          </button>
          <button
            ref={sidebarCloseRef}
            type="button"
            className="topbar-icon-btn sidebar-close"
            onClick={() => setMobileNavOpen(false)}
            aria-label="بستن منو"
          >
            <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8">
              <path d="M6 6l12 12M18 6L6 18" />
            </svg>
          </button>
        </div>

        <div className="sidebar-search-wrap">
          <input
            type="search"
            className="sidebar-search"
            placeholder="جستجوی سریع منو..."
            value={navSearch}
            onChange={(e) => setNavSearch(e.target.value)}
            aria-label="جستجوی منو"
          />
        </div>

        <nav className="sidebar-nav">
          {NAV_GROUPS.map((group) => {
            const term = navSearch.trim().toLowerCase()
            const items = visibleRoutes.filter(
              (route) =>
                group.routes.includes(route.id) &&
                (!term || route.label.toLowerCase().includes(term) || route.path.toLowerCase().includes(term)),
            )
            if (items.length === 0) return null

            const isOpen = Boolean(term) || openGroups.has(group.title)
            const hasActiveChild = items.some(
              (route) =>
                route.id === currentRoute?.id ||
                (route.id === 'sms-center' && Boolean(currentRoute?.id?.startsWith('sms-'))),
            )
            const groupBadgeCount =
              (group.routes.includes('orders') ? orderAlerts?.pendingKitchenCount || 0 : 0) +
              (group.routes.includes('moq-alerts') ? moqAlertCount || 0 : 0)

            return (
              <div
                key={group.title}
                className={`nav-group ${isOpen ? 'nav-group--open' : ''} ${hasActiveChild ? 'nav-group--has-active' : ''}`}
              >
                <button
                  type="button"
                  className="nav-group-toggle"
                  aria-expanded={isOpen}
                  onClick={() => toggleGroup(group.title)}
                >
                  <span className="nav-group-title-text">{group.title}</span>
                  <span className="nav-group-meta">
                    {!isOpen && groupBadgeCount > 0 ? (
                      <span className="nav-badge nav-badge--mini">{toPersianNumber(groupBadgeCount)}</span>
                    ) : null}
                    <svg
                      className="nav-group-chevron"
                      viewBox="0 0 24 24"
                      fill="none"
                      stroke="currentColor"
                      strokeWidth="2"
                      strokeLinecap="round"
                      strokeLinejoin="round"
                      aria-hidden="true"
                    >
                      <path d="M6 9l6 6 6-6" />
                    </svg>
                  </span>
                </button>
                <div className="nav-group-collapse">
                  <div className="nav-group-items">
                    {items.map(renderNavLink)}
                  </div>
                </div>
              </div>
            )
          })}
          {extraRoutes.length > 0 ? (
            <div className="nav-group nav-group--open">
              <div className="nav-group-items">
                {extraRoutes.map(renderNavLink)}
              </div>
            </div>
          ) : null}
        </nav>

        <div className="sidebar-footer">
          <div className="sidebar-user">
            <span className="sidebar-avatar">
              {(session?.displayName || session?.username || 'S').trim().charAt(0)}
            </span>
            <div className="sidebar-user-meta">
              <strong>{session?.displayName || 'کاربر'}</strong>
              <small className="ltr-text">@{session?.username}</small>
            </div>
          </div>
          {session?.isSuperAdmin ? <span className="session-role">مدیر ارشد</span> : null}
          <button type="button" className="logout-button" onClick={handleLogout}>
            خروج
          </button>
        </div>
      </aside>

      {mobileNavOpen ? (
        <button
          type="button"
          className="sidebar-overlay"
          onClick={() => setMobileNavOpen(false)}
          aria-label="بستن منو"
        />
      ) : null}

      <div className="main-wrap" inert={mobileNavOpen ? true : undefined}>
        <header className="topbar">
          <div className="topbar-start">
            <button
              ref={burgerRef}
              type="button"
              className="topbar-burger"
              onClick={() => setMobileNavOpen((open) => !open)}
              aria-label="باز کردن منو"
            >
              <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8">
                <path d="M4 7h16M4 12h16M4 17h16" />
              </svg>
            </button>
            <div className="topbar-heading">
              <h1 className="topbar-title">{currentRoute?.label ?? 'پنل مدیریت'}</h1>
              <p className="topbar-sub">پنل مدیریت شوگریستا</p>
            </div>
          </div>

          <div className="topbar-end">
            <HeaderAttendancePill />
            {canViewMyPortal ? (
              <NavLink
                to="/my-portal"
                className={({ isActive }) =>
                  `topbar-portal-pill${isActive ? ' active' : ''}`
                }
                title="پورتال شخصی من — حقوق، اضافه‌کاری، KPI و جریمه‌ها"
              >
                <svg
                  width="15"
                  height="15"
                  viewBox="0 0 24 24"
                  fill="none"
                  stroke="currentColor"
                  strokeWidth="2"
                  strokeLinecap="round"
                  strokeLinejoin="round"
                  aria-hidden="true"
                >
                  <circle cx="12" cy="8" r="4" />
                  <path d="M4 20a8 8 0 0 1 16 0" />
                </svg>
                <span>پورتال من</span>
                {portalUnreadCount > 0 ? (
                  <span className="topbar-portal-badge" aria-label={`${portalUnreadCount} اعلان خوانده‌نشده`}>
                    {toPersianNumber(portalUnreadCount)}
                  </span>
                ) : null}
              </NavLink>
            ) : null}
            <code className="topbar-chip ltr-text">{API_BASE_URL}</code>
            {canViewOrders ? (
              <button
                type="button"
                className="topbar-icon-btn"
                disabled={orderAlertSoundSaving}
                onClick={() => {
                  const nextEnabled = !orderAlertSoundSettings.enabled
                  if (nextEnabled) {
                    playOrderAlertSound({ force: true })
                  }
                  updateOrderAlertSoundSettings({ enabled: nextEnabled })
                }}
                title={
                  orderAlertSoundSettings.enabled
                    ? 'صدای اعلان سفارش روشن است (کلیک برای خاموش کردن)'
                    : 'صدای اعلان سفارش خاموش است (کلیک برای روشن کردن)'
                }
                aria-label={
                  orderAlertSoundSettings.enabled
                    ? 'خاموش کردن صدای اعلان سفارش'
                    : 'روشن کردن صدای اعلان سفارش'
                }
                aria-pressed={orderAlertSoundSettings.enabled}
              >
                {orderAlertSoundSettings.enabled ? (
                  <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round">
                    <polygon points="11 5 6 9 2 9 2 15 6 15 11 19 11 5" />
                    <path d="M15.54 8.46a5 5 0 0 1 0 7.07" />
                    <path d="M19.07 4.93a10 10 0 0 1 0 14.14" />
                  </svg>
                ) : (
                  <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round">
                    <polygon points="11 5 6 9 2 9 2 15 6 15 11 19 11 5" />
                    <line x1="23" y1="9" x2="17" y2="15" />
                    <line x1="17" y1="9" x2="23" y2="15" />
                  </svg>
                )}
              </button>
            ) : null}
            <button
              type="button"
              className="topbar-icon-btn"
              onClick={toggleTheme}
              title={theme === 'dark' ? 'تم روشن' : 'تم تیره'}
              aria-label={theme === 'dark' ? 'فعال‌سازی تم روشن' : 'فعال‌سازی تم تیره'}
            >
              {theme === 'dark' ? (
                <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round">
                  <circle cx="12" cy="12" r="4.2" />
                  <path d="M12 2.5v2M12 19.5v2M2.5 12h2M19.5 12h2M5.2 5.2l1.4 1.4M17.4 17.4l1.4 1.4M18.8 5.2l-1.4 1.4M6.6 17.4l-1.4 1.4" />
                </svg>
              ) : (
                <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round">
                  <path d="M20.4 14.2A8.4 8.4 0 0 1 9.8 3.6a8.5 8.5 0 1 0 10.6 10.6Z" />
                </svg>
              )}
            </button>
            <button
              type="button"
              className="topbar-icon-btn topbar-refresh-btn"
              onClick={() => loadAdminData()}
              title="تازه‌سازی اطلاعات"
              aria-label="تازه‌سازی اطلاعات"
            >
              <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8">
                <path d="M20 11a8 8 0 1 0-.7 4.3" />
                <path d="M20 5v6h-6" />
              </svg>
            </button>
            <span className="topbar-user">
              <span className="topbar-avatar">
                {(session?.displayName || session?.username || 'S').trim().charAt(0)}
              </span>
              <span className="topbar-user-meta">
                <span className="topbar-username">{session?.displayName || 'کاربر'}</span>
                <span className="topbar-role">
                  {session?.isSuperAdmin ? 'مدیر ارشد' : 'کاربر'}
                </span>
              </span>
            </span>
          </div>
        </header>

        <main className="content" id="admin-main" tabIndex={-1}>
          {message ? (
            <p className="feedback feedback-success" role="status" aria-live="polite">
              {message}
            </p>
          ) : null}
          {error ? (
            <p className="feedback feedback-error" role="alert" aria-live="assertive">
              {error}
            </p>
          ) : null}
          {loading ? (
            <p className="feedback" role="status" aria-live="polite">
              در حال بارگذاری جدیدترین اطلاعات...
            </p>
          ) : null}

          {canViewOrders ? (
            <OrderAlertsBar
              alerts={orderAlerts}
              busyOrders={busyAlertOrders}
              pulse={orderAlertPulse}
              soundSettings={orderAlertSoundSettings}
              soundSaving={orderAlertSoundSaving}
              onUpdateSoundSettings={updateOrderAlertSoundSettings}
              onOpenOrders={() => navigate('/orders')}
              onOpenOrder={(order) => {
                if (busyAlertOrders?.[String(order.id)]) {
                  return
                }
                navigate('/orders')
                openOrderEditor(order)
              }}
              onDismissNew={dismissOrderAlert}
            />
          ) : null}

          {canViewInventory ? (
            <LowStockAlertBar alert={lowStockAlert} onOpenInventory={() => navigate('/inventory')} />
          ) : null}

          <Outlet />
          <OrderEditorModal />
          <StaffTaskToastStack
            token={session?.token}
            onOpenStaffTasks={
              hasPermission(session, PERMISSIONS['staff-tasks']?.view)
                ? () => navigate('/staff-tasks')
                : undefined
            }
          />
          <MoqAlertToastStack
            token={session?.token}
            enabled={canViewMoqAlerts}
            onOpenMoqPage={() => navigate('/moq-alerts')}
            onSnapshotChange={(snap) => setMoqAlertCount(snap?.totalAlertsCount ?? 0)}
          />
        </main>

        <nav className="mobile-bottom-nav" aria-label="ناوبری سریع موبایل">
          {mobileQuickRoutes.map((route) => (
            <NavLink
              key={route.id}
              to={`/${route.path}`}
              className={({ isActive }) =>
                `mobile-bottom-nav-item${isActive ? ' is-active' : ''}`
              }
              onClick={() => setMobileNavOpen(false)}
            >
              <span className="mobile-bottom-nav-icon-wrap">
                {ROUTE_ICONS[route.id] ?? ROUTE_ICONS.overview}
                {route.id === 'orders' && orderAlerts?.pendingKitchenCount > 0 ? (
                  <span className="mobile-bottom-nav-badge">
                    {toPersianNumber(orderAlerts.pendingKitchenCount)}
                  </span>
                ) : null}
              </span>
              <span className="mobile-bottom-nav-label">{route.shortLabel}</span>
            </NavLink>
          ))}
          <button
            type="button"
            className={`mobile-bottom-nav-item${mobileNavOpen ? ' is-active' : ''}`}
            onClick={() => setMobileNavOpen((open) => !open)}
            aria-label="باز کردن منوی کامل"
          >
            <span className="mobile-bottom-nav-icon-wrap">
              <svg
                className="nav-link-icon"
                viewBox="0 0 24 24"
                fill="none"
                stroke="currentColor"
                strokeWidth="1.8"
                strokeLinecap="round"
                strokeLinejoin="round"
                aria-hidden="true"
              >
                <path d="M4 7h16M4 12h16M4 17h16" />
              </svg>
              {moqAlertCount > 0 ? (
                <span className="mobile-bottom-nav-dot" aria-hidden="true" />
              ) : null}
            </span>
            <span className="mobile-bottom-nav-label">همه بخش‌ها</span>
          </button>
        </nav>
      </div>
    </div>
  )
}
