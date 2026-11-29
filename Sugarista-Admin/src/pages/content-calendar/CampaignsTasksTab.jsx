import { useCallback, useEffect, useState } from 'react'
import { ShamsiDatePicker } from '../../components/ShamsiDatePicker'
import { CAMPAIGN_STATUS_LABELS, PRIORITY_LABELS, TASK_STATUS_LABELS } from './contentCalendarUtils.js'

const EMPTY_CAMPAIGN = {
  id: null,
  name: '',
  description: '',
  campaignType: 'مناسبتی',
  goal: '',
  occasionId: '',
  startDate: '',
  endDate: '',
  plannedBudget: '',
  status: 'Planned',
  ownerId: '',
  resultsSummary: '',
}

export function CampaignsTab({ session, apiRequest, getReadableError, bootstrap, onRefreshBootstrap }) {
  const [items, setItems] = useState([])
  const [occasions, setOccasions] = useState([])
  const [loading, setLoading] = useState(false)
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState('')
  const [drawerOpen, setDrawerOpen] = useState(false)
  const [form, setForm] = useState(EMPTY_CAMPAIGN)
  const perms = bootstrap?.permissions || {}

  const load = useCallback(async () => {
    if (!session?.token) return
    setLoading(true)
    try {
      const [cData, oData] = await Promise.all([
        apiRequest('/admin/content-planning/campaigns', { token: session.token }),
        apiRequest('/admin/content-planning/occasions?pageSize=150', { token: session.token }),
      ])
      setItems(cData || [])
      setOccasions(oData?.items || [])
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setLoading(false)
    }
  }, [session?.token, apiRequest, getReadableError])

  useEffect(() => { load() }, [load])

  const openEdit = (c) => {
    setForm({
      id: c.id,
      name: c.name || '',
      description: c.description || '',
      campaignType: c.campaignType || 'مناسبتی',
      goal: c.goal || '',
      occasionId: c.occasionId || '',
      startDate: c.startDateUtc ? String(c.startDateUtc).slice(0, 10) : '',
      endDate: c.endDateUtc ? String(c.endDateUtc).slice(0, 10) : '',
      plannedBudget: c.plannedBudget ?? '',
      status: c.status || 'Planned',
      ownerId: c.ownerId || '',
      resultsSummary: c.resultsSummary || '',
    })
    setDrawerOpen(true)
  }

  const handleSave = async (e) => {
    e.preventDefault()
    if (!form.name.trim() || !form.startDate) {
      setError('نام کمپین و تاریخ شروع الزامی هستند.')
      return
    }
    setSaving(true)
    setError('')
    try {
      const payload = {
        name: form.name.trim(),
        description: form.description.trim() || null,
        campaignType: form.campaignType,
        goal: form.goal.trim() || null,
        occasionId: form.occasionId || null,
        startDateUtc: `${form.startDate}T09:00:00Z`,
        endDateUtc: form.endDate ? `${form.endDate}T20:00:00Z` : null,
        plannedBudget: form.plannedBudget !== '' ? Number(form.plannedBudget) : null,
        status: form.status,
        ownerId: form.ownerId || null,
        memberIds: [],
        attachments: [],
        resultsSummary: form.resultsSummary.trim() || null,
      }
      if (form.id) {
        await apiRequest(`/admin/content-planning/campaigns/${form.id}`, { method: 'PUT', token: session.token, body: payload })
      } else {
        await apiRequest('/admin/content-planning/campaigns', { method: 'POST', token: session.token, body: payload })
      }
      setDrawerOpen(false)
      await load()
      onRefreshBootstrap?.()
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setSaving(false)
    }
  }

  const handleDelete = async (id) => {
    if (!window.confirm('آیا از حذف این کمپین اطمینان دارید؟')) return
    try {
      await apiRequest(`/admin/content-planning/campaigns/${id}`, { method: 'DELETE', token: session.token })
      await load()
      onRefreshBootstrap?.()
    } catch (err) {
      setError(getReadableError(err))
    }
  }

  const userName = (id) => bootstrap?.users?.find((u) => u.id === id)?.displayName || '—'

  return (
    <div className="cc-card">
      <div className="cc-card-head">
        <h2>کمپین‌های بازاریابی</h2>
        {perms.canManageCampaigns ? (
          <button type="button" className="cc-btn cc-btn-primary cc-btn-sm" onClick={() => { setForm(EMPTY_CAMPAIGN); setDrawerOpen(true) }}>
            + کمپین جدید
          </button>
        ) : null}
      </div>
      {error ? <p className="feedback error">{error}</p> : null}
      {loading ? <p className="cc-empty">در حال بارگذاری...</p> : items.length === 0 ? (
        <div className="cc-empty">کمپین بازاریابی ثبت نشده است.</div>
      ) : (
        <div className="cc-table-wrap">
          <table className="cc-table">
            <thead>
              <tr>
                <th>نام کمپین</th>
                <th>مناسبت</th>
                <th>بازه زمانی</th>
                <th>مسئول</th>
                <th>محتوا / وظایف</th>
                <th>وضعیت</th>
                <th>عملیات</th>
              </tr>
            </thead>
            <tbody>
              {items.map((c) => {
                const st = CAMPAIGN_STATUS_LABELS[c.status] || { label: c.status, tone: '' }
                return (
                  <tr key={c.id}>
                    <td>
                      <strong>{c.name}</strong>
                      {c.goal ? <div style={{ fontSize: '0.72rem', color: 'var(--muted)' }}>{c.goal}</div> : null}
                    </td>
                    <td>{c.occasionTitle || '—'}</td>
                    <td>{c.jalaliStartDate}{c.jalaliEndDate ? ` تا ${c.jalaliEndDate}` : ''}</td>
                    <td>{userName(c.ownerId)}</td>
                    <td style={{ fontSize: '0.76rem' }}>
                      {c.contentPublished}/{c.contentTotal} محتوا • {c.taskDone}/{c.taskTotal} وظیفه
                    </td>
                    <td><span className={`cc-badge ${st.tone}`}>{st.label}</span></td>
                    <td>
                      {perms.canManageCampaigns ? (
                        <div style={{ display: 'flex', gap: '0.3rem' }}>
                          <button type="button" className="cc-btn cc-btn-sm" onClick={() => openEdit(c)}>ویرایش</button>
                          <button type="button" className="cc-btn cc-btn-sm cc-btn-danger" onClick={() => handleDelete(c.id)}>حذف</button>
                        </div>
                      ) : null}
                    </td>
                  </tr>
                )
              })}
            </tbody>
          </table>
        </div>
      )}

      {drawerOpen ? (
        <div className="cc-drawer-backdrop" onClick={() => setDrawerOpen(false)}>
          <form className="cc-drawer" onClick={(e) => e.stopPropagation()} onSubmit={handleSave}>
            <div className="cc-drawer-head">
              <h3>{form.id ? 'ویرایش کمپین' : 'کمپین جدید'}</h3>
              <button type="button" className="cc-btn cc-btn-sm" onClick={() => setDrawerOpen(false)}>بستن</button>
            </div>
            <div className="cc-drawer-body">
              <div className="cc-field">
                <label>نام کمپین *</label>
                <input className="cc-input" required value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} />
              </div>
              <div className="cc-grid-2">
                <div className="cc-field">
                  <label>مناسبت مرتبط</label>
                  <select className="cc-select" value={form.occasionId} onChange={(e) => setForm({ ...form, occasionId: e.target.value })}>
                    <option value="">بدون مناسبت</option>
                    {occasions.map((o) => <option key={o.id} value={o.id}>{o.title}</option>)}
                  </select>
                </div>
                <div className="cc-field">
                  <label>وضعیت</label>
                  <select className="cc-select" value={form.status} onChange={(e) => setForm({ ...form, status: e.target.value })}>
                    {Object.entries(CAMPAIGN_STATUS_LABELS).map(([k, v]) => <option key={k} value={k}>{v.label}</option>)}
                  </select>
                </div>
              </div>
              <div className="cc-grid-2">
                <div className="cc-field">
                  <label>تاریخ شروع *</label>
                  <ShamsiDatePicker value={form.startDate} showHint={false} onChange={(iso) => setForm({ ...form, startDate: iso || '' })} />
                </div>
                <div className="cc-field">
                  <label>تاریخ پایان</label>
                  <ShamsiDatePicker value={form.endDate} showHint={false} onChange={(iso) => setForm({ ...form, endDate: iso || '' })} />
                </div>
              </div>
              <div className="cc-grid-2">
                <div className="cc-field">
                  <label>مسئول کمپین</label>
                  <select className="cc-select" value={form.ownerId} onChange={(e) => setForm({ ...form, ownerId: e.target.value })}>
                    <option value="">انتخاب کنید</option>
                    {(bootstrap?.users || []).map((u) => <option key={u.id} value={u.id}>{u.displayName}</option>)}
                  </select>
                </div>
                <div className="cc-field">
                  <label>بودجه پیش‌بینی‌شده (تومان - اختیاری)</label>
                  <input className="cc-input" type="number" min="0" value={form.plannedBudget} onChange={(e) => setForm({ ...form, plannedBudget: e.target.value })} />
                </div>
              </div>
              <div className="cc-field">
                <label>هدف کمپین</label>
                <input className="cc-input" value={form.goal} onChange={(e) => setForm({ ...form, goal: e.target.value })} />
              </div>
              <div className="cc-field">
                <label>توضیحات</label>
                <textarea className="cc-textarea" value={form.description} onChange={(e) => setForm({ ...form, description: e.target.value })} />
              </div>
              <div className="cc-field">
                <label>نتایج و گزارش نهایی</label>
                <textarea className="cc-textarea" value={form.resultsSummary} onChange={(e) => setForm({ ...form, resultsSummary: e.target.value })} />
              </div>
            </div>
            <div className="cc-drawer-foot">
              <button type="button" className="cc-btn" onClick={() => setDrawerOpen(false)}>انصراف</button>
              <button type="submit" className="cc-btn cc-btn-primary" disabled={saving}>{saving ? 'در حال ذخیره...' : 'ذخیره کمپین'}</button>
            </div>
          </form>
        </div>
      ) : null}
    </div>
  )
}

const EMPTY_TASK = {
  id: null,
  title: '',
  description: '',
  occasionId: '',
  campaignId: '',
  parentTaskId: '',
  assigneeUserId: '',
  dueDate: '',
  priority: 'Medium',
  status: 'Todo',
  progressPercent: 0,
  notes: '',
}

export function TasksTab({ session, apiRequest, getReadableError, bootstrap }) {
  const [items, setItems] = useState([])
  const [occasions, setOccasions] = useState([])
  const [myTasksOnly, setMyTasksOnly] = useState(false)
  const [overdueOnly, setOverdueOnly] = useState(false)
  const [loading, setLoading] = useState(false)
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState('')
  const [drawerOpen, setDrawerOpen] = useState(false)
  const [form, setForm] = useState(EMPTY_TASK)
  const perms = bootstrap?.permissions || {}

  const load = useCallback(async () => {
    if (!session?.token) return
    setLoading(true)
    try {
      const p = new URLSearchParams()
      if (myTasksOnly) p.set('myTasksOnly', 'true')
      if (overdueOnly) p.set('overdueOnly', 'true')
      const [tData, oData] = await Promise.all([
        apiRequest(`/admin/content-planning/tasks?${p.toString()}`, { token: session.token }),
        apiRequest('/admin/content-planning/occasions?pageSize=150', { token: session.token }),
      ])
      setItems(tData || [])
      setOccasions(oData?.items || [])
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setLoading(false)
    }
  }, [session?.token, apiRequest, getReadableError, myTasksOnly, overdueOnly])

  useEffect(() => { load() }, [load])

  const openEdit = (t) => {
    setForm({
      id: t.id,
      title: t.title || '',
      description: t.description || '',
      occasionId: t.occasionId || '',
      campaignId: t.campaignId || '',
      parentTaskId: t.parentTaskId || '',
      assigneeUserId: t.assigneeUserId || '',
      dueDate: t.dueDateUtc ? String(t.dueDateUtc).slice(0, 10) : '',
      priority: t.priority || 'Medium',
      status: t.status || 'Todo',
      progressPercent: t.progressPercent ?? 0,
      notes: t.notes || '',
    })
    setDrawerOpen(true)
  }

  const handleSave = async (e) => {
    e.preventDefault()
    if (!form.title.trim()) return
    setSaving(true)
    setError('')
    try {
      const payload = {
        title: form.title.trim(),
        description: form.description.trim() || null,
        occasionId: form.occasionId || null,
        campaignId: form.campaignId || null,
        contentPlanItemId: null,
        parentTaskId: form.parentTaskId || null,
        assigneeUserId: form.assigneeUserId || null,
        collaboratorIds: [],
        dependencyTaskIds: [],
        startDateUtc: null,
        dueDateUtc: form.dueDate ? `${form.dueDate}T16:00:00Z` : null,
        priority: form.priority,
        status: form.status,
        progressPercent: Number(form.progressPercent) || 0,
        attachments: [],
        notes: form.notes.trim() || null,
      }
      if (form.id) {
        await apiRequest(`/admin/content-planning/tasks/${form.id}`, { method: 'PUT', token: session.token, body: payload })
      } else {
        await apiRequest('/admin/content-planning/tasks', { method: 'POST', token: session.token, body: payload })
      }
      setDrawerOpen(false)
      await load()
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setSaving(false)
    }
  }

  const handleDelete = async (id) => {
    if (!window.confirm('آیا از حذف این وظیفه اطمینان دارید؟')) return
    try {
      await apiRequest(`/admin/content-planning/tasks/${id}`, { method: 'DELETE', token: session.token })
      await load()
    } catch (err) {
      setError(getReadableError(err))
    }
  }

  const userName = (id) => bootstrap?.users?.find((u) => u.id === id)?.displayName || '—'

  return (
    <div className="cc-card">
      <div className="cc-card-head">
        <h2>وظایف و مسئولیت‌ها</h2>
        <div style={{ display: 'flex', gap: '0.45rem', flexWrap: 'wrap', alignItems: 'center' }}>
          <label style={{ display: 'flex', alignItems: 'center', gap: '0.3rem', fontSize: '0.78rem' }}>
            <input type="checkbox" checked={myTasksOnly} onChange={(e) => setMyTasksOnly(e.target.checked)} />
            فقط وظایف من
          </label>
          <label style={{ display: 'flex', alignItems: 'center', gap: '0.3rem', fontSize: '0.78rem' }}>
            <input type="checkbox" checked={overdueOnly} onChange={(e) => setOverdueOnly(e.target.checked)} />
            عقب‌افتاده
          </label>
          {perms.canManageTasks ? (
            <button type="button" className="cc-btn cc-btn-primary cc-btn-sm" onClick={() => { setForm(EMPTY_TASK); setDrawerOpen(true) }}>
              + وظیفه جدید
            </button>
          ) : null}
        </div>
      </div>

      {error ? <p className="feedback error">{error}</p> : null}
      {loading ? <p className="cc-empty">در حال بارگذاری...</p> : items.length === 0 ? (
        <div className="cc-empty">وظیفه‌ای مطابق این فیلتر یافت نشد.</div>
      ) : (
        <div className="cc-table-wrap">
          <table className="cc-table">
            <thead>
              <tr>
                <th>عنوان وظیفه</th>
                <th>مرتبط با</th>
                <th>مسئول</th>
                <th>مهلت</th>
                <th>پیشرفت</th>
                <th>اولویت</th>
                <th>وضعیت</th>
                <th>عملیات</th>
              </tr>
            </thead>
            <tbody>
              {items.map((t) => {
                const st = TASK_STATUS_LABELS[t.status] || { label: t.status, tone: '' }
                return (
                  <tr key={t.id}>
                    <td>
                      <strong>{t.parentTaskId ? '↳ ' : ''}{t.title}</strong>
                      {t.isOverdue ? <span className="cc-badge is-danger" style={{ marginRight: '6px' }}>تأخیر</span> : null}
                    </td>
                    <td style={{ fontSize: '0.76rem', color: 'var(--muted)' }}>
                      {[t.occasionTitle, t.campaignName].filter(Boolean).join(' • ') || '—'}
                    </td>
                    <td>{userName(t.assigneeUserId)}</td>
                    <td>{t.jalaliDueDate || '—'}</td>
                    <td>{t.progressPercent}%</td>
                    <td>
                      <span className={`cc-badge ${PRIORITY_LABELS[t.priority]?.tone || ''}`}>
                        {PRIORITY_LABELS[t.priority]?.label || t.priority}
                      </span>
                    </td>
                    <td><span className={`cc-badge ${st.tone}`}>{st.label}</span></td>
                    <td>
                      {perms.canManageTasks ? (
                        <div style={{ display: 'flex', gap: '0.3rem' }}>
                          <button type="button" className="cc-btn cc-btn-sm" onClick={() => openEdit(t)}>ویرایش</button>
                          <button type="button" className="cc-btn cc-btn-sm cc-btn-danger" onClick={() => handleDelete(t.id)}>حذف</button>
                        </div>
                      ) : null}
                    </td>
                  </tr>
                )
              })}
            </tbody>
          </table>
        </div>
      )}

      {drawerOpen ? (
        <div className="cc-drawer-backdrop" onClick={() => setDrawerOpen(false)}>
          <form className="cc-drawer" onClick={(e) => e.stopPropagation()} onSubmit={handleSave}>
            <div className="cc-drawer-head">
              <h3>{form.id ? 'ویرایش وظیفه' : 'ثبت وظیفه جدید'}</h3>
              <button type="button" className="cc-btn cc-btn-sm" onClick={() => setDrawerOpen(false)}>بستن</button>
            </div>
            <div className="cc-drawer-body">
              <div className="cc-field">
                <label>عنوان وظیفه *</label>
                <input className="cc-input" required value={form.title} onChange={(e) => setForm({ ...form, title: e.target.value })} />
              </div>
              <div className="cc-grid-2">
                <div className="cc-field">
                  <label>مسئول انجام</label>
                  <select className="cc-select" value={form.assigneeUserId} onChange={(e) => setForm({ ...form, assigneeUserId: e.target.value })}>
                    <option value="">تعیین‌نشده</option>
                    {(bootstrap?.users || []).map((u) => <option key={u.id} value={u.id}>{u.displayName}</option>)}
                  </select>
                </div>
                <div className="cc-field">
                  <label>مهلت انجام (شمسی)</label>
                  <ShamsiDatePicker value={form.dueDate} showHint={false} onChange={(iso) => setForm({ ...form, dueDate: iso || '' })} />
                </div>
              </div>
              <div className="cc-grid-2">
                <div className="cc-field">
                  <label>مناسبت مرتبط</label>
                  <select className="cc-select" value={form.occasionId} onChange={(e) => setForm({ ...form, occasionId: e.target.value })}>
                    <option value="">بدون مناسبت</option>
                    {occasions.map((o) => <option key={o.id} value={o.id}>{o.title}</option>)}
                  </select>
                </div>
                <div className="cc-field">
                  <label>کمپین مرتبط</label>
                  <select className="cc-select" value={form.campaignId} onChange={(e) => setForm({ ...form, campaignId: e.target.value })}>
                    <option value="">بدون کمپین</option>
                    {(bootstrap?.campaigns || []).map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
                  </select>
                </div>
              </div>
              <div className="cc-grid-2">
                <div className="cc-field">
                  <label>زیرمجموعه وظیفه (Subtask)</label>
                  <select className="cc-select" value={form.parentTaskId} onChange={(e) => setForm({ ...form, parentTaskId: e.target.value })}>
                    <option value="">وظیفه اصلی</option>
                    {items.filter((x) => x.id !== form.id && !x.parentTaskId).map((x) => (
                      <option key={x.id} value={x.id}>{x.title}</option>
                    ))}
                  </select>
                </div>
                <div className="cc-field">
                  <label>وضعیت</label>
                  <select className="cc-select" value={form.status} onChange={(e) => setForm({ ...form, status: e.target.value })}>
                    {Object.entries(TASK_STATUS_LABELS).map(([k, v]) => <option key={k} value={k}>{v.label}</option>)}
                  </select>
                </div>
              </div>
              <div className="cc-grid-2">
                <div className="cc-field">
                  <label>اولویت</label>
                  <select className="cc-select" value={form.priority} onChange={(e) => setForm({ ...form, priority: e.target.value })}>
                    <option value="Low">کم</option>
                    <option value="Medium">متوسط</option>
                    <option value="High">بالا</option>
                    <option value="Critical">بحرانی</option>
                  </select>
                </div>
                <div className="cc-field">
                  <label>درصد پیشرفت ({form.progressPercent}%)</label>
                  <input type="range" min="0" max="100" step="5" value={form.progressPercent} onChange={(e) => setForm({ ...form, progressPercent: e.target.value })} />
                </div>
              </div>
              <div className="cc-field">
                <label>توضیحات</label>
                <textarea className="cc-textarea" value={form.description} onChange={(e) => setForm({ ...form, description: e.target.value })} />
              </div>
            </div>
            <div className="cc-drawer-foot">
              <button type="button" className="cc-btn" onClick={() => setDrawerOpen(false)}>انصراف</button>
              <button type="submit" className="cc-btn cc-btn-primary" disabled={saving}>{saving ? 'در حال ذخیره...' : 'ذخیره وظیفه'}</button>
            </div>
          </form>
        </div>
      ) : null}
    </div>
  )
}
