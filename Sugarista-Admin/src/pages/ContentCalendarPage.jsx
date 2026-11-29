import { useCallback, useEffect, useState } from 'react'
import { useAdmin } from '../context/AdminContext'
import { CalendarBoardTab } from './content-calendar/CalendarBoardTab.jsx'
import { OccasionsTab } from './content-calendar/OccasionsTab.jsx'
import { ProductionTab } from './content-calendar/ProductionTab.jsx'
import { CampaignsTab, TasksTab } from './content-calendar/CampaignsTasksTab.jsx'
import { DashboardTab, RemindersTab, ReportsTab, SettingsTab } from './content-calendar/RemindersSettingsTab.jsx'
import './ContentCalendarPage.css'

const TABS = [
  { id: 'dashboard', label: 'داشبورد' },
  { id: 'calendar', label: 'تقویم' },
  { id: 'occasions', label: 'مناسبت‌ها' },
  { id: 'content', label: 'تولید محتوا' },
  { id: 'campaigns', label: 'کمپین‌ها' },
  { id: 'tasks', label: 'وظایف' },
  { id: 'reminders', label: 'یادآوری و پیامک' },
  { id: 'reports', label: 'گزارش‌ها و تاریخچه' },
  { id: 'settings', label: 'تنظیمات' },
]

export function ContentCalendarPage() {
  const { session, apiRequest, getReadableError } = useAdmin()
  const [activeTab, setActiveTab] = useState('calendar')
  const [bootstrap, setBootstrap] = useState(null)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [quickDateIso, setQuickDateIso] = useState('')

  const loadBootstrap = useCallback(async () => {
    if (!session?.token) return
    setLoading(true)
    setError('')
    try {
      const data = await apiRequest('/admin/content-planning/bootstrap', { token: session.token })
      setBootstrap(data)
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setLoading(false)
    }
  }, [session?.token, apiRequest, getReadableError])

  useEffect(() => {
    loadBootstrap()
  }, [loadBootstrap])

  const handleQuickCreateOccasion = (isoDate) => {
    setQuickDateIso(isoDate)
    setActiveTab('occasions')
  }

  const visibleTabs = TABS.filter((t) => {
    if (t.id === 'reports' && bootstrap && !bootstrap.permissions?.canViewReports) return false
    if (t.id === 'settings' && bootstrap && !bootstrap.permissions?.canManageSettings) return false
    return true
  })

  return (
    <div className="cc-page">
      <div className="cc-header">
        <div className="cc-title-group">
          <h1>تقویم محتوایی و برنامه‌ریزی بازاریابی</h1>
          <p>مدیریت مناسبت‌ها، کمپین‌ها، تولید محتوا، وظایف تیم و یادآوری هوشمند پیامکی</p>
        </div>
        {bootstrap?.setting && !bootstrap.setting.isEnabled ? (
          <span className="cc-badge is-warning">ماژول در حالت غیرفعال است</span>
        ) : null}
      </div>

      <div className="cc-tabs" role="tablist">
        {visibleTabs.map((t) => (
          <button
            key={t.id}
            type="button"
            role="tab"
            aria-selected={activeTab === t.id}
            className={`cc-tab ${activeTab === t.id ? 'is-active' : ''}`}
            onClick={() => setActiveTab(t.id)}
          >
            {t.label}
          </button>
        ))}
      </div>

      {error ? <p className="feedback error">{error}</p> : null}

      {loading && !bootstrap ? (
        <div className="cc-card"><p className="cc-empty">در حال آماده‌سازی تقویم محتوایی...</p></div>
      ) : (
        <>
          {activeTab === 'dashboard' ? (
            <DashboardTab
              session={session}
              apiRequest={apiRequest}
              getReadableError={getReadableError}
              onNavigateTab={setActiveTab}
            />
          ) : null}

          {activeTab === 'calendar' ? (
            <CalendarBoardTab
              session={session}
              apiRequest={apiRequest}
              getReadableError={getReadableError}
              bootstrap={bootstrap}
              defaultView={bootstrap?.setting?.defaultCalendarView || 'month'}
              onQuickCreateOccasion={handleQuickCreateOccasion}
              onNavigateTab={setActiveTab}
            />
          ) : null}

          {activeTab === 'occasions' ? (
            <OccasionsTab
              session={session}
              apiRequest={apiRequest}
              getReadableError={getReadableError}
              bootstrap={bootstrap}
              quickDateIso={quickDateIso}
              onClearQuickDate={() => setQuickDateIso('')}
            />
          ) : null}

          {activeTab === 'content' ? (
            <ProductionTab
              session={session}
              apiRequest={apiRequest}
              getReadableError={getReadableError}
              bootstrap={bootstrap}
            />
          ) : null}

          {activeTab === 'campaigns' ? (
            <CampaignsTab
              session={session}
              apiRequest={apiRequest}
              getReadableError={getReadableError}
              bootstrap={bootstrap}
              onRefreshBootstrap={loadBootstrap}
            />
          ) : null}

          {activeTab === 'tasks' ? (
            <TasksTab
              session={session}
              apiRequest={apiRequest}
              getReadableError={getReadableError}
              bootstrap={bootstrap}
            />
          ) : null}

          {activeTab === 'reminders' ? (
            <RemindersTab
              session={session}
              apiRequest={apiRequest}
              getReadableError={getReadableError}
              bootstrap={bootstrap}
            />
          ) : null}

          {activeTab === 'reports' ? (
            <ReportsTab
              session={session}
              apiRequest={apiRequest}
              getReadableError={getReadableError}
            />
          ) : null}

          {activeTab === 'settings' ? (
            <SettingsTab
              session={session}
              apiRequest={apiRequest}
              getReadableError={getReadableError}
              bootstrap={bootstrap}
              onRefreshBootstrap={loadBootstrap}
            />
          ) : null}
        </>
      )}
    </div>
  )
}
