import { useCallback, useEffect, useMemo, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { apiRequest } from '../utils/adminApi'
import { useAdmin } from '../context/AdminContext'
import { hasPermission, PERMISSIONS } from '../utils/adminPermissions'
import { SmsDashboardPage } from './SmsDashboardPage'
import { SmsAutomationsTab } from './SmsAutomationsTab.jsx'
import { SmsSendPage } from './SmsSendPage'
import { SmsBulkPage } from './SmsBulkPage'
import { SmsHistoryPage } from './SmsHistoryPage'
import { SmsContactsHubTab } from './SmsContactsHubTab.jsx'
import { SmsTemplatesPage } from './SmsTemplatesPage'
import { SmsProvidersPage } from './SmsProvidersPage'
import { SmsSettingsPage } from './SmsSettingsPage'
import { toPersian } from '../utils/smsHelpers'
import './sms.css'

const TAB_ICONS = {
  dashboard: (
    <svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round">
      <rect x="3" y="3" width="7" height="7" rx="1.5" />
      <rect x="14" y="3" width="7" height="7" rx="1.5" />
      <rect x="3" y="14" width="7" height="7" rx="1.5" />
      <rect x="14" y="14" width="7" height="7" rx="1.5" />
    </svg>
  ),
  automations: (
    <svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round">
      <path d="M13 2 3 14h9l-1 8 10-12h-9l1-8z" />
    </svg>
  ),
  send: (
    <svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round">
      <path d="M22 2 11 13" />
      <path d="M22 2 15 22l-4-9-9-4 20-7z" />
    </svg>
  ),
  bulk: (
    <svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round">
      <path d="M21 11.5a7.5 7.5 0 0 1-7.5 7.5H6l-3 2v-9.5a7.5 7.5 0 0 1 15 0" />
      <path d="M17 4h4M19 2v4" />
    </svg>
  ),
  history: (
    <svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round">
      <circle cx="12" cy="12" r="9" />
      <path d="M12 7v5l3 2" />
    </svg>
  ),
  contacts: (
    <svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round">
      <circle cx="9" cy="8" r="3" />
      <path d="M3.5 19a5.5 5.5 0 0 1 11 0M16 7a3 3 0 0 1 0 5.5M17.5 14a5 5 0 0 1 3 5" />
    </svg>
  ),
  templates: (
    <svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round">
      <path d="M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8z" />
      <path d="M14 3v5h5M9 13h6M9 17h4" />
    </svg>
  ),
  providers: (
    <svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round">
      <rect x="3" y="4" width="18" height="6" rx="1.5" />
      <rect x="3" y="14" width="18" height="6" rx="1.5" />
      <circle cx="7" cy="7" r="1" fill="currentColor" />
      <circle cx="7" cy="17" r="1" fill="currentColor" />
    </svg>
  ),
  settings: (
    <svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round">
      <circle cx="12" cy="12" r="3" />
      <path d="M19.4 15a1.65 1.65 0 0 0 .33 1.82l.06.06a2 2 0 1 1-2.83 2.83l-.06-.06a1.65 1.65 0 0 0-1.82-.33 1.65 1.65 0 0 0-1 1.51V21a2 2 0 1 1-4 0v-.09a1.65 1.65 0 0 0-1-1.51 1.65 1.65 0 0 0-1.82.33l-.06.06a2 2 0 1 1-2.83-2.83l.06-.06a1.65 1.65 0 0 0 .33-1.82 1.65 1.65 0 0 0-1.51-1H3a2 2 0 1 1 0-4h.09a1.65 1.65 0 0 0 1.51-1 1.65 1.65 0 0 0-.33-1.82l-.06-.06a2 2 0 1 1 2.83-2.83l.06.06a1.65 1.65 0 0 0 1.82.33h.01a1.65 1.65 0 0 0 1-1.51V3a2 2 0 1 1 4 0v.09a1.65 1.65 0 0 0 1 1.51 1.65 1.65 0 0 0 1.82-.33l.06-.06a2 2 0 1 1 2.83 2.83l-.06.06a1.65 1.65 0 0 0-.33 1.82v.01a1.65 1.65 0 0 0 1.51 1H21a2 2 0 1 1 0 4h-.09a1.65 1.65 0 0 0-1.51 1z" />
    </svg>
  ),
}

export function SmsCenterPage({ initialTab = 'dashboard', initialContactsSubTab = 'contacts' }) {
  const { session } = useAdmin()
  const [searchParams, setSearchParams] = useSearchParams()
  const [autoSummary, setAutoSummary] = useState(null)

  const canManageSettings = hasPermission(session, PERMISSIONS['sms-settings'].view)

  const tabs = useMemo(() => {
    const list = [
      {
        id: 'dashboard',
        label: 'نمای کلی',
        allowed: hasPermission(session, PERMISSIONS['sms-dashboard'].view),
      },
      {
        id: 'automations',
        label: 'ارسال خودکار',
        allowed: canManageSettings,
      },
      {
        id: 'send',
        label: 'ارسال تکی',
        allowed: hasPermission(session, PERMISSIONS['sms-send'].view),
      },
      {
        id: 'bulk',
        label: 'ارسال گروهی',
        allowed: hasPermission(session, PERMISSIONS['sms-bulk'].view),
      },
      {
        id: 'history',
        label: 'تاریخچه و گزارش',
        allowed: hasPermission(session, PERMISSIONS['sms-history'].view),
      },
      {
        id: 'contacts',
        label: 'مخاطبین و گروه‌ها',
        allowed:
          hasPermission(session, PERMISSIONS['sms-contacts'].view) ||
          hasPermission(session, PERMISSIONS['sms-groups'].view),
      },
      {
        id: 'templates',
        label: 'قالب‌ها',
        allowed: hasPermission(session, PERMISSIONS['sms-templates'].view),
      },
      {
        id: 'providers',
        label: 'سرویس‌دهندگان',
        allowed: hasPermission(session, PERMISSIONS['sms-providers'].view),
      },
      {
        id: 'settings',
        label: 'تنظیمات عمومی',
        allowed: canManageSettings,
      },
    ]
    return list.filter((tab) => tab.allowed)
  }, [session, canManageSettings])

  const queryTab = searchParams.get('tab')
  const resolveTab = useCallback(
    (preferred) => {
      if (preferred && tabs.some((t) => t.id === preferred)) {
        return preferred
      }
      return tabs[0]?.id ?? 'dashboard'
    },
    [tabs],
  )

  const [activeTab, setActiveTab] = useState(() => resolveTab(queryTab || initialTab))

  useEffect(() => {
    const next = resolveTab(queryTab || initialTab)
    setActiveTab(next)
  }, [queryTab, initialTab, resolveTab])

  // Fetch lightweight automation summary once so the header status pill is always live
  useEffect(() => {
    if (!session?.token || !canManageSettings) return
    let active = true
    apiRequest('/admin/sms/automations', { token: session.token })
      .then((data) => {
        if (!active || !data?.policy) return
        const p = data.policy
        const ruleKeys = Object.keys(p).filter(
          (k) =>
            k.endsWith('Enabled') &&
            k !== 'masterEnabled' &&
            k !== 'respectQuietHours' &&
            k !== 'respectOptOuts',
        )
        const enabledCount = ruleKeys.filter((k) => Boolean(p[k])).length
        setAutoSummary({
          masterEnabled: Boolean(p.masterEnabled),
          enabledCount,
          totalCount: ruleKeys.length,
        })
      })
      .catch(() => {})
    return () => {
      active = false
    }
  }, [session?.token, canManageSettings])

  const selectTab = (tabId) => {
    setActiveTab(tabId)
    setSearchParams({ tab: tabId }, { replace: true })
  }

  return (
    <div className="sms-center-shell" dir="rtl">
      <header className="sms-center-header">
        <div className="sms-center-title-group">
          <h1>مرکز مدیریت پیامک</h1>
          <p>کنترل کامل ارسال‌های خودکار، ارسال تکی و گروهی، گزارش دقیق، مخاطبین و درگاه‌های پیامکی در یکجا</p>
        </div>

        {autoSummary && canManageSettings ? (
          <button
            type="button"
            className={`sms-auto-status-pill ${autoSummary.masterEnabled ? 'is-on' : 'is-off'}`}
            onClick={() => selectTab('automations')}
            title="مدیریت پیامک‌های خودکار"
          >
            <span className="sms-status-dot" aria-hidden="true" />
            <span>
              {autoSummary.masterEnabled
                ? `ارسال خودکار: فعال (${toPersian(autoSummary.enabledCount)} سناریو)`
                : 'ارسال خودکار: خاموش'}
            </span>
          </button>
        ) : null}
      </header>

      <nav className="sms-center-tabs" role="tablist" aria-label="بخش‌های مدیریت پیامک">
        {tabs.map((tab) => {
          const isActive = activeTab === tab.id
          return (
            <button
              key={tab.id}
              type="button"
              role="tab"
              aria-selected={isActive}
              className={`sms-center-tab ${isActive ? 'is-active' : ''}`}
              onClick={() => selectTab(tab.id)}
            >
              <span className="sms-center-tab-icon" aria-hidden="true">
                {TAB_ICONS[tab.id]}
              </span>
              <span>{tab.label}</span>
              {tab.id === 'automations' && autoSummary ? (
                <span
                  className={`sms-tab-indicator ${autoSummary.masterEnabled ? 'is-on' : 'is-off'}`}
                  aria-hidden="true"
                />
              ) : null}
            </button>
          )
        })}
      </nav>

      <div className="sms-center-content sms-center-embedded" role="tabpanel">
        {activeTab === 'dashboard' ? <SmsDashboardPage /> : null}
        {activeTab === 'automations' ? (
          <SmsAutomationsTab onPolicySummaryChange={setAutoSummary} />
        ) : null}
        {activeTab === 'send' ? <SmsSendPage /> : null}
        {activeTab === 'bulk' ? <SmsBulkPage /> : null}
        {activeTab === 'history' ? <SmsHistoryPage /> : null}
        {activeTab === 'contacts' ? (
          <SmsContactsHubTab initialSubTab={initialContactsSubTab} />
        ) : null}
        {activeTab === 'templates' ? <SmsTemplatesPage /> : null}
        {activeTab === 'providers' ? <SmsProvidersPage /> : null}
        {activeTab === 'settings' ? <SmsSettingsPage /> : null}
      </div>
    </div>
  )
}
