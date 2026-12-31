import { useCallback, useEffect, useState } from 'react'
import { ShamsiTimePicker } from '../../components/ShamsiDatePicker.jsx'
import { PRIORITY_LABELS, REMINDER_STATUS_LABELS, SMS_VARIABLES } from './contentCalendarUtils.js'

export function DashboardTab({ session, apiRequest, getReadableError, onNavigateTab }) {
  const [data, setData] = useState(null)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')

  const load = useCallback(async () => {
    if (!session?.token) return
    setLoading(true)
    try {
      const res = await apiRequest('/admin/content-planning/dashboard', { token: session.token })
      setData(res)
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setLoading(false)
    }
  }, [session?.token, apiRequest, getReadableError])

  useEffect(() => { load() }, [load])

  if (loading) return <div className="cc-card"><p className="cc-empty">در حال بارگذاری داشبورد...</p></div>
  if (error) return <div className="cc-card"><p className="feedback error">{error}</p></div>

  const k = data?.kpis || {}

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: '0.95rem' }}>
      <div className="cc-kpi-grid">
        <button type="button" className="cc-kpi" onClick={() => onNavigateTab('calendar')}>
          <span className="cc-kpi-label">رویدادهای ۷ روز آینده</span>
          <span className="cc-kpi-val">{k.eventsNext7Days ?? 0}</span>
        </button>
        <button type="button" className="cc-kpi" onClick={() => onNavigateTab('occasions')}>
          <span className="cc-kpi-label">مناسبت‌های ۳۰ روز آینده</span>
          <span className="cc-kpi-val">{k.eventsNext30Days ?? 0}</span>
        </button>
        <button type="button" className="cc-kpi" onClick={() => onNavigateTab('tasks')}>
          <span className="cc-kpi-label">وظایف انجام‌نشده</span>
          <span className="cc-kpi-val">{k.openTasks ?? 0}</span>
        </button>
        <button type="button" className={`cc-kpi ${(k.overdueTasks ?? 0) > 0 ? 'is-danger' : ''}`} onClick={() => onNavigateTab('tasks')}>
          <span className="cc-kpi-label">وظایف دارای تأخیر</span>
          <span className="cc-kpi-val">{k.overdueTasks ?? 0}</span>
        </button>
        <button type="button" className="cc-kpi" onClick={() => onNavigateTab('content')}>
          <span className="cc-kpi-label">در انتظار تأیید</span>
          <span className="cc-kpi-val">{k.pendingReviewContent ?? 0}</span>
        </button>
        <button type="button" className="cc-kpi" onClick={() => onNavigateTab('content')}>
          <span className="cc-kpi-label">آماده انتشار</span>
          <span className="cc-kpi-val">{k.readyContent ?? 0}</span>
        </button>
        <button type="button" className="cc-kpi is-success" onClick={() => onNavigateTab('content')}>
          <span className="cc-kpi-label">محتواهای منتشرشده</span>
          <span className="cc-kpi-val">{k.publishedContent ?? 0}</span>
        </button>
        <button type="button" className="cc-kpi" onClick={() => onNavigateTab('campaigns')}>
          <span className="cc-kpi-label">کمپین‌های فعال</span>
          <span className="cc-kpi-val">{k.activeCampaigns ?? 0}</span>
        </button>
        <button type="button" className="cc-kpi is-success" onClick={() => onNavigateTab('reminders')}>
          <span className="cc-kpi-label">یادآوری‌های ارسال‌شده</span>
          <span className="cc-kpi-val">{k.sentReminders ?? 0}</span>
        </button>
        <button type="button" className={`cc-kpi ${(k.failedReminders ?? 0) > 0 ? 'is-danger' : ''}`} onClick={() => onNavigateTab('reminders')}>
          <span className="cc-kpi-label">یادآوری‌های ناموفق</span>
          <span className="cc-kpi-val">{k.failedReminders ?? 0}</span>
        </button>
      </div>

      <div className="cc-grid-2">
        <div className="cc-card">
          <div className="cc-card-head">
            <h3>مناسبت‌های نزدیک (۳۰ روز آینده)</h3>
            <button type="button" className="cc-btn cc-btn-sm" onClick={() => onNavigateTab('occasions')}>مشاهده همه</button>
          </div>
          {(data?.upcomingOccasions || []).length === 0 ? (
            <p className="cc-empty">مناسبتی در ۳۰ روز آینده ثبت نشده است.</p>
          ) : (
            <div className="cc-table-wrap">
              <table className="cc-table">
                <thead>
                  <tr>
                    <th>مناسبت</th>
                    <th>تاریخ</th>
                    <th>باقی‌مانده</th>
                    <th>اولویت</th>
                  </tr>
                </thead>
                <tbody>
                  {data.upcomingOccasions.map((o) => (
                    <tr key={o.id}>
                      <td>
                        <span className="cc-dot" style={{ background: o.categoryColor, display: 'inline-block', marginLeft: '6px' }} />
                        <strong>{o.title}</strong>
                      </td>
                      <td>{o.jalaliDate}</td>
                      <td><span className="cc-badge">{o.daysRemaining === 0 ? 'امروز' : `${o.daysRemaining} روز`}</span></td>
                      <td>
                        <span className={`cc-badge ${PRIORITY_LABELS[o.priority]?.tone || ''}`}>
                          {PRIORITY_LABELS[o.priority]?.label || o.priority}
                        </span>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </div>

        <div className="cc-card">
          <div className="cc-card-head">
            <h3>وظایف به تفکیک مسئول</h3>
            <button type="button" className="cc-btn cc-btn-sm" onClick={() => onNavigateTab('tasks')}>مدیریت وظایف</button>
          </div>
          {(data?.tasksByAssignee || []).length === 0 ? (
            <p className="cc-empty">هنوز وظیفه‌ای ثبت نشده است.</p>
          ) : (
            <div className="cc-table-wrap">
              <table className="cc-table">
                <thead>
                  <tr>
                    <th>مسئول</th>
                    <th>باز</th>
                    <th>تأخیر</th>
                    <th>انجام‌شده</th>
                  </tr>
                </thead>
                <tbody>
                  {data.tasksByAssignee.map((row, idx) => (
                    <tr key={row.assigneeUserId || idx}>
                      <td><strong>{row.assigneeName}</strong></td>
                      <td>{row.open}</td>
                      <td>{row.overdue > 0 ? <span className="cc-badge is-danger">{row.overdue}</span> : 0}</td>
                      <td><span className="cc-badge is-success">{row.completed}</span></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </div>
      </div>
    </div>
  )
}

export function RemindersTab({ session, apiRequest, getReadableError, bootstrap }) {
  const [sub, setSub] = useState('rules')
  const [rules, setRules] = useState([])
  const [templates, setTemplates] = useState([])
  const [history, setHistory] = useState([])
  const [error, setError] = useState('')
  const [feedback, setFeedback] = useState('')
  const [ruleForm, setRuleForm] = useState({
    name: '',
    scopeType: 'GlobalDefault',
    daysBefore: 7,
    sendTimeLocal: '10:00',
    includeOwner: true,
    includeCoOwners: false,
    customPhones: '',
    templateId: '',
    repeatIfIncomplete: false,
    repeatIntervalHours: 24,
    isActive: true,
  })
  const [tplForm, setTplForm] = useState({ name: '', category: 'Occasion', body: '' })
  const [testPhone, setTestPhone] = useState('')
  const [testTplId, setTestTplId] = useState('')
  const [busy, setBusy] = useState(false)
  const perms = bootstrap?.permissions || {}

  const load = useCallback(async () => {
    if (!session?.token) return
    try {
      const [rData, tData, hData] = await Promise.all([
        apiRequest('/admin/content-planning/reminder-rules', { token: session.token }),
        apiRequest('/admin/content-planning/sms-templates', { token: session.token }),
        apiRequest('/admin/content-planning/reminders?pageSize=60', { token: session.token }),
      ])
      setRules(rData || [])
      setTemplates(tData || [])
      setHistory(hData?.items || [])
    } catch (err) {
      setError(getReadableError(err))
    }
  }, [session?.token, apiRequest, getReadableError])

  useEffect(() => { load() }, [load])

  const handleAddRule = async (e) => {
    e.preventDefault()
    if (!ruleForm.name.trim()) return
    setBusy(true)
    setError('')
    try {
      await apiRequest('/admin/content-planning/reminder-rules', {
        method: 'POST',
        token: session.token,
        body: {
          name: ruleForm.name.trim(),
          scopeType: ruleForm.scopeType,
          daysBefore: Number(ruleForm.daysBefore) || 0,
          sendTimeLocal: ruleForm.sendTimeLocal || '10:00',
          recipientUserIds: [],
          customPhoneNumbers: ruleForm.customPhones.split(',').map((s) => s.trim()).filter(Boolean),
          includeOwner: ruleForm.includeOwner,
          includeCoOwners: ruleForm.includeCoOwners,
          templateId: ruleForm.templateId || null,
          repeatIfIncomplete: ruleForm.repeatIfIncomplete,
          repeatIntervalHours: Number(ruleForm.repeatIntervalHours) || 24,
          isActive: ruleForm.isActive,
        },
      })
      setRuleForm({ ...ruleForm, name: '', customPhones: '' })
      setFeedback('قانون یادآوری اضافه شد.')
      await load()
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setBusy(false)
    }
  }

  const handleDeleteRule = async (id) => {
    try {
      await apiRequest(`/admin/content-planning/reminder-rules/${id}`, { method: 'DELETE', token: session.token })
      await load()
    } catch (err) {
      setError(getReadableError(err))
    }
  }

  const handleAddTemplate = async (e) => {
    e.preventDefault()
    if (!tplForm.name.trim() || !tplForm.body.trim()) return
    setBusy(true)
    try {
      await apiRequest('/admin/content-planning/sms-templates', {
        method: 'POST',
        token: session.token,
        body: { name: tplForm.name.trim(), category: tplForm.category, body: tplForm.body.trim(), isActive: true },
      })
      setTplForm({ name: '', category: 'Occasion', body: '' })
      setFeedback('قالب پیامک ذخیره شد.')
      await load()
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setBusy(false)
    }
  }

  const handleRunEngine = async () => {
    setBusy(true)
    setError('')
    try {
      const res = await apiRequest('/admin/content-planning/reminders/run-now', { method: 'POST', token: session.token })
      setFeedback(`موتور اجرا شد: ${res.materializedCount} زمان‌بندی جدید، ${res.sentCount} ارسال موفق، ${res.failedCount} ناموفق.`)
      await load()
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setBusy(false)
    }
  }

  const handleTestSms = async (e) => {
    e.preventDefault()
    if (!testPhone.trim()) return
    setBusy(true)
    setError('')
    try {
      const res = await apiRequest('/admin/content-planning/reminders/test-sms', {
        method: 'POST',
        token: session.token,
        body: { phoneNumber: testPhone.trim(), templateId: testTplId || null },
      })
      if (res.success) setFeedback(`پیامک آزمایشی ارسال شد: «${res.renderedMessage}»`)
      else setError(res.error || 'ارسال پیامک آزمایشی ناموفق بود.')
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setBusy(false)
    }
  }

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: '0.85rem' }}>
      <div className="cc-toolbar">
        <div className="cc-segmented">
          <button type="button" className={sub === 'rules' ? 'is-active' : ''} onClick={() => setSub('rules')}>قوانین یادآوری ({rules.length})</button>
          <button type="button" className={sub === 'templates' ? 'is-active' : ''} onClick={() => setSub('templates')}>قالب‌های پیامک ({templates.length})</button>
          <button type="button" className={sub === 'history' ? 'is-active' : ''} onClick={() => setSub('history')}>تاریخچه ارسال ({history.length})</button>
        </div>
        {perms.canManageSms ? (
          <button type="button" className="cc-btn cc-btn-sm" disabled={busy} onClick={handleRunEngine}>
            اجرای دستی موتور یادآوری
          </button>
        ) : null}
      </div>

      {feedback ? <p className="feedback success">{feedback}</p> : null}
      {error ? <p className="feedback error">{error}</p> : null}

      {sub === 'rules' ? (
        <div className="cc-card">
          <div className="cc-card-head"><h3>قوانین یادآوری خودکار</h3></div>
          {perms.canManageSms ? (
            <form onSubmit={handleAddRule} style={{ display: 'flex', flexDirection: 'column', gap: '0.65rem', marginBottom: '1rem', paddingBottom: '1rem', borderBottom: '1px solid var(--border)' }}>
              <div className="cc-grid-2">
                <input className="cc-input" required placeholder="عنوان قانون (مثلاً ۷ روز قبل از مناسبت)" value={ruleForm.name} onChange={(e) => setRuleForm({ ...ruleForm, name: e.target.value })} />
                <select className="cc-select" value={ruleForm.scopeType} onChange={(e) => setRuleForm({ ...ruleForm, scopeType: e.target.value })}>
                  <option value="GlobalDefault">همه مناسبت‌ها (سراسری)</option>
                  <option value="Task">وظایف (Task)</option>
                  <option value="ContentPlan">برنامه‌های محتوا</option>
                  <option value="Campaign">کمپین‌ها</option>
                </select>
              </div>
              <div className="cc-grid-2">
                <div style={{ display: 'flex', gap: '0.45rem' }}>
                  <input className="cc-input" type="number" min="0" max="180" style={{ width: '110px' }} value={ruleForm.daysBefore} onChange={(e) => setRuleForm({ ...ruleForm, daysBefore: e.target.value })} title="چند روز قبل" />
                  <ShamsiTimePicker
                    style={{ width: '108px', flex: '0 0 auto' }}
                    value={ruleForm.sendTimeLocal}
                    placeholder="ساعت"
                    onChange={(val) => setRuleForm({ ...ruleForm, sendTimeLocal: val })}
                  />
                  <select className="cc-select" style={{ flex: 1 }} value={ruleForm.templateId} onChange={(e) => setRuleForm({ ...ruleForm, templateId: e.target.value })}>
                    <option value="">قالب پیش‌فرض</option>
                    {templates.map((t) => <option key={t.id} value={t.id}>{t.name}</option>)}
                  </select>
                </div>
                <input className="cc-input" dir="ltr" data-latin-digits="true" placeholder="شماره دلخواه (جدا با کاما: 0912..., 0935...)" value={ruleForm.customPhones} onChange={(e) => setRuleForm({ ...ruleForm, customPhones: e.target.value })} />
              </div>
              <div className="cc-toolbar">
                <div style={{ display: 'flex', gap: '0.9rem', flexWrap: 'wrap', fontSize: '0.78rem' }}>
                  <label><input type="checkbox" checked={ruleForm.includeOwner} onChange={(e) => setRuleForm({ ...ruleForm, includeOwner: e.target.checked })} /> ارسال به مسئول اصلی</label>
                  <label><input type="checkbox" checked={ruleForm.includeCoOwners} onChange={(e) => setRuleForm({ ...ruleForm, includeCoOwners: e.target.checked })} /> ارسال به همکاران</label>
                  <label><input type="checkbox" checked={ruleForm.repeatIfIncomplete} onChange={(e) => setRuleForm({ ...ruleForm, repeatIfIncomplete: e.target.checked })} /> تکرار در صورت انجام نشدن وظیفه</label>
                </div>
                <button type="submit" className="cc-btn cc-btn-primary cc-btn-sm" disabled={busy}>+ افزودن قانون</button>
              </div>
            </form>
          ) : null}

          {rules.length === 0 ? <p className="cc-empty">قانون یادآوری تعریف نشده است.</p> : (
            <div className="cc-table-wrap">
              <table className="cc-table">
                <thead>
                  <tr><th>عنوان</th><th>دامنه</th><th>زمان‌بندی</th><th>قالب</th><th>وضعیت</th><th /></tr>
                </thead>
                <tbody>
                  {rules.map((r) => (
                    <tr key={r.id}>
                      <td><strong>{r.name}</strong></td>
                      <td>{r.scopeType}</td>
                      <td>{r.daysBefore === 0 ? 'روز موعد' : `${r.daysBefore} روز قبل`} • ساعت {r.sendTimeLocal}</td>
                      <td>{r.templateName || 'پیش‌فرض'}</td>
                      <td><span className={`cc-badge ${r.isActive ? 'is-success' : ''}`}>{r.isActive ? 'فعال' : 'غیرفعال'}</span></td>
                      <td>
                        {perms.canManageSms ? (
                          <button type="button" className="cc-btn cc-btn-sm cc-btn-danger" onClick={() => handleDeleteRule(r.id)}>حذف</button>
                        ) : null}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </div>
      ) : null}

      {sub === 'templates' ? (
        <div className="cc-grid-2">
          <div className="cc-card">
            <div className="cc-card-head"><h3>قالب‌های پیامک</h3></div>
            {perms.canManageSms ? (
              <form onSubmit={handleAddTemplate} style={{ display: 'flex', flexDirection: 'column', gap: '0.55rem', marginBottom: '0.9rem' }}>
                <input className="cc-input" required placeholder="نام قالب" value={tplForm.name} onChange={(e) => setTplForm({ ...tplForm, name: e.target.value })} />
                <div style={{ display: 'flex', flexWrap: 'wrap', gap: '0.25rem' }}>
                  {SMS_VARIABLES.map((v) => (
                    <button key={v} type="button" className="cc-btn cc-btn-sm" style={{ fontSize: '0.7rem' }} onClick={() => setTplForm((f) => ({ ...f, body: `${f.body} ${v}`.trim() }))}>
                      {v}
                    </button>
                  ))}
                </div>
                <textarea className="cc-textarea" required placeholder="متن پیامک با متغیرها..." value={tplForm.body} onChange={(e) => setTplForm({ ...tplForm, body: e.target.value })} />
                <button type="submit" className="cc-btn cc-btn-primary cc-btn-sm" disabled={busy}>+ ذخیره قالب</button>
              </form>
            ) : null}
            <div style={{ display: 'flex', flexDirection: 'column', gap: '0.5rem' }}>
              {templates.map((t) => (
                <div key={t.id} style={{ padding: '0.6rem', borderRadius: '9px', border: '1px solid var(--border)' }}>
                  <strong style={{ fontSize: '0.82rem' }}>{t.name}</strong>
                  <p style={{ margin: '0.25rem 0 0', fontSize: '0.76rem', color: 'var(--muted)' }}>{t.body}</p>
                </div>
              ))}
            </div>
          </div>

          <div className="cc-card">
            <div className="cc-card-head"><h3>ارسال پیامک آزمایشی (Test SMS)</h3></div>
            <form onSubmit={handleTestSms} style={{ display: 'flex', flexDirection: 'column', gap: '0.65rem' }}>
              <div className="cc-field">
                <label>شماره موبایل گیرنده</label>
                <input className="cc-input" dir="ltr" data-latin-digits="true" required placeholder="09123456789" value={testPhone} onChange={(e) => setTestPhone(e.target.value)} />
              </div>
              <div className="cc-field">
                <label>انتخاب قالب</label>
                <select className="cc-select" value={testTplId} onChange={(e) => setTestTplId(e.target.value)}>
                  <option value="">قالب نمونه پیش‌فرض</option>
                  {templates.map((t) => <option key={t.id} value={t.id}>{t.name}</option>)}
                </select>
              </div>
              <button type="submit" className="cc-btn cc-btn-primary" disabled={busy || !perms.canManageSms}>
                ارسال پیامک آزمایشی
              </button>
            </form>
          </div>
        </div>
      ) : null}

      {sub === 'history' ? (
        <div className="cc-card">
          <div className="cc-card-head"><h3>تاریخچه یادآوری‌های پیامکی</h3></div>
          {history.length === 0 ? <p className="cc-empty">هنوز یادآوری پیامکی ثبت نشده است.</p> : (
            <div className="cc-table-wrap">
              <table className="cc-table">
                <thead>
                  <tr><th>عنوان</th><th>گیرنده</th><th>تاریخ زمان‌بندی</th><th>وضعیت</th><th>تلاش</th><th>شناسه / خطا</th><th /></tr>
                </thead>
                <tbody>
                  {history.map((h) => {
                    const st = REMINDER_STATUS_LABELS[h.status] || { label: h.status, tone: '' }
                    return (
                      <tr key={h.id}>
                        <td><strong>{h.targetTitle}</strong></td>
                        <td dir="ltr">{h.recipientPhone} {h.recipientName ? `(${h.recipientName})` : ''}</td>
                        <td>{h.jalaliScheduledFor}</td>
                        <td><span className={`cc-badge ${st.tone}`}>{st.label}</span></td>
                        <td>{h.retryCount}</td>
                        <td style={{ fontSize: '0.72rem', color: h.lastError ? '#dc2626' : 'var(--muted)' }}>
                          {h.lastError || h.providerMessageId || '—'}
                        </td>
                        <td>
                          {perms.canManageSms && (h.status === 'Failed' || h.status === 'Cancelled') ? (
                            <button
                              type="button"
                              className="cc-btn cc-btn-sm"
                              onClick={async () => {
                                await apiRequest(`/admin/content-planning/reminders/${h.id}/retry`, { method: 'POST', token: session.token })
                                await load()
                              }}
                            >
                              تلاش مجدد
                            </button>
                          ) : null}
                        </td>
                      </tr>
                    )
                  })}
                </tbody>
              </table>
            </div>
          )}
        </div>
      ) : null}
    </div>
  )
}

export function ReportsTab({ session, apiRequest, getReadableError }) {
  const [reports, setReports] = useState(null)
  const [logs, setLogs] = useState([])
  const [entityFilter, setEntityFilter] = useState('')
  const [error, setError] = useState('')

  const load = useCallback(async () => {
    if (!session?.token) return
    try {
      const p = new URLSearchParams()
      if (entityFilter) p.set('entityType', entityFilter)
      const [rep, act] = await Promise.all([
        apiRequest('/admin/content-planning/reports', { token: session.token }),
        apiRequest(`/admin/content-planning/activity-logs?${p.toString()}`, { token: session.token }),
      ])
      setReports(rep)
      setLogs(act?.items || [])
    } catch (err) {
      setError(getReadableError(err))
    }
  }, [session?.token, apiRequest, getReadableError, entityFilter])

  useEffect(() => { load() }, [load])

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: '0.85rem' }}>
      {error ? <p className="feedback error">{error}</p> : null}

      {reports ? (
        <div className="cc-grid-2">
          <div className="cc-card">
            <div className="cc-card-head"><h3>عملکرد کمپین‌ها</h3></div>
            {(reports.campaigns || []).length === 0 ? <p className="cc-empty">کمپینی ثبت نشده است.</p> : (
              <div className="cc-table-wrap">
                <table className="cc-table">
                  <thead><tr><th>کمپین</th><th>محتوا</th><th>وظایف</th></tr></thead>
                  <tbody>
                    {reports.campaigns.map((c) => (
                      <tr key={c.id}>
                        <td><strong>{c.name}</strong></td>
                        <td>{c.contentPublished} / {c.contentTotal}</td>
                        <td>{c.tasksCompleted} / {c.tasksTotal}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </div>
          <div className="cc-card">
            <div className="cc-card-head"><h3>خلاصه پیامک‌ها و وظایف</h3></div>
            <div style={{ display: 'flex', flexWrap: 'wrap', gap: '0.45rem', marginBottom: '0.7rem' }}>
              {(reports.smsByStatus || []).map((s) => (
                <span key={s.status} className="cc-badge">{REMINDER_STATUS_LABELS[s.status]?.label || s.status}: {s.count}</span>
              ))}
            </div>
            <div style={{ fontSize: '0.8rem', color: 'var(--muted)' }}>
              کل وظایف: <strong>{reports.tasksSummary?.total ?? 0}</strong> • انجام‌شده: <strong>{reports.tasksSummary?.completed ?? 0}</strong> • عقب‌افتاده: <strong style={{ color: '#dc2626' }}>{reports.tasksSummary?.overdue ?? 0}</strong>
            </div>
          </div>
        </div>
      ) : null}

      <div className="cc-card">
        <div className="cc-card-head">
          <h3>تاریخچه فعالیت‌ها (Audit Log)</h3>
          <select className="cc-select" value={entityFilter} onChange={(e) => setEntityFilter(e.target.value)}>
            <option value="">همه بخش‌ها</option>
            <option value="Occasion">مناسبت‌ها</option>
            <option value="ContentPlan">محتوا</option>
            <option value="Campaign">کمپین‌ها</option>
            <option value="Task">وظایف</option>
            <option value="Settings">تنظیمات</option>
          </select>
        </div>
        {logs.length === 0 ? <p className="cc-empty">فعالیتی ثبت نشده است.</p> : (
          <div className="cc-table-wrap">
            <table className="cc-table">
              <thead><tr><th>تاریخ</th><th>کاربر</th><th>بخش</th><th>عملیات</th><th>عنوان / تغییر</th></tr></thead>
              <tbody>
                {logs.map((l) => (
                  <tr key={l.id}>
                    <td>{l.jalaliDate}</td>
                    <td><strong>{l.actorName}</strong></td>
                    <td><span className="cc-badge">{l.entityType}</span></td>
                    <td>{l.action}</td>
                    <td style={{ fontSize: '0.77rem' }}>
                      {l.entityTitle}
                      {l.oldValue || l.newValue ? ` (${l.oldValue || '—'} ← ${l.newValue || '—'})` : ''}
                      {l.note ? ` — ${l.note}` : ''}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>
    </div>
  )
}

export function SettingsTab({ session, apiRequest, getReadableError, bootstrap, onRefreshBootstrap }) {
  const [form, setForm] = useState(bootstrap?.setting || {})
  const [saving, setSaving] = useState(false)
  const [feedback, setFeedback] = useState('')
  const [error, setError] = useState('')
  const [newCat, setNewCat] = useState({ name: '', colorHex: '#8b5cf6' })
  const [newType, setNewType] = useState({ name: '', defaultPlatform: 'Instagram', colorHex: '#0ea5e9' })
  const [phoneEdits, setPhoneEdits] = useState({})
  const perms = bootstrap?.permissions || {}

  useEffect(() => {
    if (bootstrap?.setting) setForm(bootstrap.setting)
  }, [bootstrap?.setting])

  const handleSave = async (e) => {
    e.preventDefault()
    setSaving(true)
    setError('')
    setFeedback('')
    try {
      await apiRequest('/admin/content-planning/settings', {
        method: 'PUT',
        token: session.token,
        body: {
          isEnabled: Boolean(form.isEnabled),
          smsRemindersEnabled: Boolean(form.smsRemindersEnabled),
          timeZoneId: form.timeZoneId || 'Asia/Tehran',
          defaultCalendarType: form.defaultCalendarType || 'Jalali',
          defaultSendTime: form.defaultSendTime || '10:00',
          defaultLeadDaysJson: form.defaultLeadDaysJson || '[14,7,3,1,0]',
          defaultRecipientUserIdsJson: form.defaultRecipientUserIdsJson || '[]',
          defaultCustomPhonesJson: form.defaultCustomPhonesJson || '[]',
          defaultSmsTemplateId: form.defaultSmsTemplateId || null,
          maxRetryCount: Number(form.maxRetryCount) || 3,
          retryDelayMinutes: Number(form.retryDelayMinutes) || 15,
          taskRemindersEnabled: Boolean(form.taskRemindersEnabled),
          internalNotificationsEnabled: Boolean(form.internalNotificationsEnabled),
          restrictUsersToAssignedOnly: Boolean(form.restrictUsersToAssignedOnly),
          defaultCalendarView: form.defaultCalendarView || 'month',
          campaignTypesJson: form.campaignTypesJson,
          workflowStatusesJson: form.workflowStatusesJson,
          requireApprovalBeforeSchedule: Boolean(form.requireApprovalBeforeSchedule),
          blockDeleteLinkedOccasion: Boolean(form.blockDeleteLinkedOccasion),
          workerBatchSize: Number(form.workerBatchSize) || 25,
        },
      })
      setFeedback('تنظیمات ماژول با موفقیت ذخیره و بدون نیاز به Deploy اعمال شد.')
      onRefreshBootstrap?.()
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setSaving(false)
    }
  }

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: '0.9rem' }}>
      <form className="cc-card" onSubmit={handleSave} style={{ display: 'flex', flexDirection: 'column', gap: '0.8rem' }}>
        <div className="cc-card-head">
          <h3>تنظیمات جامع ماژول تقویم محتوایی</h3>
          <button type="submit" className="cc-btn cc-btn-primary cc-btn-sm" disabled={saving || !perms.canManageSettings}>
            {saving ? 'در حال ذخیره...' : 'ذخیره تنظیمات'}
          </button>
        </div>

        {feedback ? <p className="feedback success">{feedback}</p> : null}
        {error ? <p className="feedback error">{error}</p> : null}

        <div style={{ display: 'flex', flexWrap: 'wrap', gap: '1rem', fontSize: '0.8rem' }}>
          <label><input type="checkbox" checked={Boolean(form.isEnabled)} onChange={(e) => setForm({ ...form, isEnabled: e.target.checked })} /> فعال بودن کل ماژول</label>
          <label><input type="checkbox" checked={Boolean(form.smsRemindersEnabled)} onChange={(e) => setForm({ ...form, smsRemindersEnabled: e.target.checked })} /> ارسال خودکار یادآوری پیامکی</label>
          <label><input type="checkbox" checked={Boolean(form.taskRemindersEnabled)} onChange={(e) => setForm({ ...form, taskRemindersEnabled: e.target.checked })} /> یادآوری وظایف</label>
          <label><input type="checkbox" checked={Boolean(form.requireApprovalBeforeSchedule)} onChange={(e) => setForm({ ...form, requireApprovalBeforeSchedule: e.target.checked })} /> الزام تأیید پیش از انتشار</label>
          <label><input type="checkbox" checked={Boolean(form.blockDeleteLinkedOccasion)} onChange={(e) => setForm({ ...form, blockDeleteLinkedOccasion: e.target.checked })} /> جلوگیری از حذف مناسبت متصل به کمپین/محتوا</label>
          <label><input type="checkbox" checked={Boolean(form.restrictUsersToAssignedOnly)} onChange={(e) => setForm({ ...form, restrictUsersToAssignedOnly: e.target.checked })} /> محدودیت مشاهده کاربران به موارد خود</label>
        </div>

        <div className="cc-grid-2">
          <div className="cc-field">
            <label>منطقه زمانی سیستم</label>
            <input className="cc-input" dir="ltr" value={form.timeZoneId || 'Asia/Tehran'} onChange={(e) => setForm({ ...form, timeZoneId: e.target.value })} />
          </div>
          <div className="cc-field">
            <label>نمای پیش‌فرض تقویم</label>
            <select className="cc-select" value={form.defaultCalendarView || 'month'} onChange={(e) => setForm({ ...form, defaultCalendarView: e.target.value })}>
              <option value="month">ماهانه</option>
              <option value="week">هفتگی</option>
              <option value="day">روزانه</option>
              <option value="agenda">فهرست رویدادها</option>
              <option value="timeline">خط زمانی</option>
            </select>
          </div>
          <div className="cc-field">
            <label>ساعت پیش‌فرض ارسال پیامک</label>
            <ShamsiTimePicker
              value={form.defaultSendTime || '10:00'}
              placeholder="ساعت ارسال"
              onChange={(val) => setForm({ ...form, defaultSendTime: val })}
            />
          </div>
          <div className="cc-field">
            <label>روزهای یادآوری پیش‌فرض (JSON)</label>
            <input className="cc-input" dir="ltr" value={form.defaultLeadDaysJson || '[14,7,3,1,0]'} onChange={(e) => setForm({ ...form, defaultLeadDaysJson: e.target.value })} />
          </div>
          <div className="cc-field">
            <label>حداکثر تلاش مجدد ارسال پیامک (Retry)</label>
            <input className="cc-input" type="number" min="0" max="10" value={form.maxRetryCount ?? 3} onChange={(e) => setForm({ ...form, maxRetryCount: e.target.value })} />
          </div>
          <div className="cc-field">
            <label>فاصله بین تلاش‌های مجدد (دقیقه)</label>
            <input className="cc-input" type="number" min="1" max="1440" value={form.retryDelayMinutes ?? 15} onChange={(e) => setForm({ ...form, retryDelayMinutes: e.target.value })} />
          </div>
        </div>
      </form>

      <div className="cc-grid-2">
        <div className="cc-card">
          <div className="cc-card-head"><h3>دسته‌بندی مناسبت‌ها</h3></div>
          {perms.canManageSettings ? (
            <div style={{ display: 'flex', gap: '0.4rem', marginBottom: '0.7rem' }}>
              <input className="cc-input" style={{ flex: 1 }} placeholder="نام دسته جدید..." value={newCat.name} onChange={(e) => setNewCat({ ...newCat, name: e.target.value })} />
              <input type="color" value={newCat.colorHex} onChange={(e) => setNewCat({ ...newCat, colorHex: e.target.value })} style={{ width: '36px', border: 'none', background: 'transparent' }} />
              <button
                type="button"
                className="cc-btn cc-btn-sm"
                onClick={async () => {
                  if (!newCat.name.trim()) return
                  await apiRequest('/admin/content-planning/categories', { method: 'POST', token: session.token, body: { ...newCat, isActive: true, sortOrder: 20 } })
                  setNewCat({ name: '', colorHex: '#8b5cf6' })
                  onRefreshBootstrap?.()
                }}
              >
                افزودن
              </button>
            </div>
          ) : null}
          <div style={{ display: 'flex', flexWrap: 'wrap', gap: '0.35rem' }}>
            {(bootstrap?.categories || []).map((c) => (
              <span key={c.id} className="cc-badge" style={{ borderRight: `3px solid ${c.colorHex}` }}>{c.name}</span>
            ))}
          </div>
        </div>

        <div className="cc-card">
          <div className="cc-card-head"><h3>انواع محتوا</h3></div>
          {perms.canManageSettings ? (
            <div style={{ display: 'flex', gap: '0.4rem', marginBottom: '0.7rem' }}>
              <input className="cc-input" style={{ flex: 1 }} placeholder="نام نوع محتوا..." value={newType.name} onChange={(e) => setNewType({ ...newType, name: e.target.value })} />
              <button
                type="button"
                className="cc-btn cc-btn-sm"
                onClick={async () => {
                  if (!newType.name.trim()) return
                  await apiRequest('/admin/content-planning/content-types', { method: 'POST', token: session.token, body: { ...newType, isActive: true, sortOrder: 20 } })
                  setNewType({ name: '', defaultPlatform: 'Instagram', colorHex: '#0ea5e9' })
                  onRefreshBootstrap?.()
                }}
              >
                افزودن
              </button>
            </div>
          ) : null}
          <div style={{ display: 'flex', flexWrap: 'wrap', gap: '0.35rem' }}>
            {(bootstrap?.contentTypes || []).map((t) => (
              <span key={t.id} className="cc-badge" style={{ borderRight: `3px solid ${t.colorHex}` }}>{t.name}</span>
            ))}
          </div>
        </div>
      </div>

      <div className="cc-card">
        <div className="cc-card-head"><h3>شماره موبایل اعضای تیم (جهت دریافت یادآوری پیامکی)</h3></div>
        <div className="cc-table-wrap">
          <table className="cc-table">
            <thead><tr><th>نام</th><th>نقش</th><th>شماره موبایل</th><th /></tr></thead>
            <tbody>
              {(bootstrap?.users || []).map((u) => (
                <tr key={u.id}>
                  <td><strong>{u.displayName}</strong></td>
                  <td>{u.role}</td>
                  <td>
                    <input
                      className="cc-input"
                      dir="ltr"
                      data-latin-digits="true"
                      placeholder="0912..."
                      value={phoneEdits[u.id] ?? u.phoneNumber ?? ''}
                      onChange={(e) => setPhoneEdits((p) => ({ ...p, [u.id]: e.target.value }))}
                    />
                  </td>
                  <td>
                    {perms.canManageSettings ? (
                      <button
                        type="button"
                        className="cc-btn cc-btn-sm"
                        onClick={async () => {
                          await apiRequest(`/admin/content-planning/users/${u.id}/phone`, {
                            method: 'PUT',
                            token: session.token,
                            body: { phoneNumber: phoneEdits[u.id] ?? u.phoneNumber ?? '' },
                          })
                          setFeedback(`شماره ${u.displayName} ذخیره شد.`)
                          onRefreshBootstrap?.()
                        }}
                      >
                        ذخیره
                      </button>
                    ) : null}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </div>
    </div>
  )
}
