import { useCallback, useEffect, useState } from 'react'
import { ShamsiDatePicker } from '../../components/ShamsiDatePicker'
import { CONTENT_STATUS_FLOW, PRIORITY_LABELS } from './contentCalendarUtils.js'

const EMPTY_PLAN = {
  id: null,
  title: '',
  occasionId: '',
  campaignId: '',
  contentTypeId: '',
  platform: 'Instagram',
  brief: '',
  initialIdea: '',
  draftCopy: '',
  creatorUserId: '',
  approverUserId: '',
  productionStartDate: '',
  dueDate: '',
  publishDate: '',
  publishedUrl: '',
  priority: 'Medium',
  status: 'Draft',
}

export function ProductionTab({ session, apiRequest, getReadableError, bootstrap }) {
  const [items, setItems] = useState([])
  const [occasions, setOccasions] = useState([])
  const [viewMode, setViewMode] = useState('list')
  const [statusFilter, setStatusFilter] = useState('')
  const [search, setSearch] = useState('')
  const [loading, setLoading] = useState(false)
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState('')
  const [feedback, setFeedback] = useState('')
  const [drawerOpen, setDrawerOpen] = useState(false)
  const [form, setForm] = useState(EMPTY_PLAN)
  const [revisionModal, setRevisionModal] = useState(null)
  const [revisionNote, setRevisionNote] = useState('')

  const perms = bootstrap?.permissions || {}

  const loadData = useCallback(async () => {
    if (!session?.token) return
    setLoading(true)
    setError('')
    try {
      const p = new URLSearchParams()
      if (statusFilter) p.set('status', statusFilter)
      if (search.trim()) p.set('search', search.trim())
      p.set('pageSize', '150')
      const [planData, occData] = await Promise.all([
        apiRequest(`/admin/content-planning/content-items?${p.toString()}`, { token: session.token }),
        apiRequest('/admin/content-planning/occasions?pageSize=150', { token: session.token }),
      ])
      setItems(planData?.items || [])
      setOccasions(occData?.items || [])
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setLoading(false)
    }
  }, [session?.token, apiRequest, getReadableError, statusFilter, search])

  useEffect(() => {
    loadData()
  }, [loadData])

  const openCreate = () => {
    setForm({
      ...EMPTY_PLAN,
      contentTypeId: bootstrap?.contentTypes?.[0]?.id || '',
      creatorUserId: bootstrap?.currentUserId || '',
    })
    setDrawerOpen(true)
  }

  const openEdit = (row) => {
    setForm({
      id: row.id,
      title: row.title || '',
      occasionId: row.occasionId || '',
      campaignId: row.campaignId || '',
      contentTypeId: row.contentTypeId || '',
      platform: row.platform || 'Instagram',
      brief: row.brief || '',
      initialIdea: row.initialIdea || '',
      draftCopy: row.draftCopy || '',
      creatorUserId: row.creatorUserId || '',
      approverUserId: row.approverUserId || '',
      productionStartDate: row.productionStartUtc ? String(row.productionStartUtc).slice(0, 10) : '',
      dueDate: row.dueDateUtc ? String(row.dueDateUtc).slice(0, 10) : '',
      publishDate: row.publishAtUtc ? String(row.publishAtUtc).slice(0, 10) : '',
      publishedUrl: row.publishedUrl || '',
      priority: row.priority || 'Medium',
      status: row.status || 'Draft',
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
        occasionId: form.occasionId || null,
        campaignId: form.campaignId || null,
        contentTypeId: form.contentTypeId || null,
        platform: form.platform,
        brief: form.brief.trim() || null,
        initialIdea: form.initialIdea.trim() || null,
        draftCopy: form.draftCopy.trim() || null,
        creatorUserId: form.creatorUserId || null,
        approverUserId: form.approverUserId || null,
        productionStartUtc: form.productionStartDate ? `${form.productionStartDate}T09:00:00Z` : null,
        dueDateUtc: form.dueDate ? `${form.dueDate}T16:00:00Z` : null,
        publishAtUtc: form.publishDate ? `${form.publishDate}T12:00:00Z` : null,
        publishedUrl: form.publishedUrl.trim() || null,
        attachments: [],
        priority: form.priority,
        status: form.status,
      }
      if (form.id) {
        await apiRequest(`/admin/content-planning/content-items/${form.id}`, {
          method: 'PUT',
          token: session.token,
          body: payload,
        })
      } else {
        await apiRequest('/admin/content-planning/content-items', {
          method: 'POST',
          token: session.token,
          body: payload,
        })
      }
      setDrawerOpen(false)
      setFeedback('برنامه محتوا ذخیره شد.')
      await loadData()
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setSaving(false)
    }
  }

  const handleTransition = async (itemId, newStatus, note = null) => {
    setError('')
    try {
      await apiRequest(`/admin/content-planning/content-items/${itemId}/transition`, {
        method: 'POST',
        token: session.token,
        body: { newStatus, note },
      })
      setRevisionModal(null)
      setRevisionNote('')
      await loadData()
    } catch (err) {
      setError(getReadableError(err))
    }
  }

  const handleDelete = async (id) => {
    if (!window.confirm('آیا از حذف این برنامه محتوا اطمینان دارید؟')) return
    try {
      await apiRequest(`/admin/content-planning/content-items/${id}`, {
        method: 'DELETE',
        token: session.token,
      })
      await loadData()
    } catch (err) {
      setError(getReadableError(err))
    }
  }

  const statusMeta = (key) => CONTENT_STATUS_FLOW.find((s) => s.key === key) || { label: key, tone: '' }
  const userName = (id) => bootstrap?.users?.find((u) => u.id === id)?.displayName || '—'

  return (
    <div className="cc-card">
      <div className="cc-card-head">
        <h2>برنامه‌ریزی و گردش کار تولید محتوا</h2>
        <div style={{ display: 'flex', gap: '0.45rem', alignItems: 'center' }}>
          <div className="cc-segmented">
            <button type="button" className={viewMode === 'list' ? 'is-active' : ''} onClick={() => setViewMode('list')}>لیست</button>
            <button type="button" className={viewMode === 'kanban' ? 'is-active' : ''} onClick={() => setViewMode('kanban')}>بورد وضعیت</button>
          </div>
          {perms.canCreateContent ? (
            <button type="button" className="cc-btn cc-btn-primary cc-btn-sm" onClick={openCreate}>+ محتوای جدید</button>
          ) : null}
        </div>
      </div>

      <div className="cc-filters" style={{ marginBottom: '0.85rem' }}>
        <input className="cc-input" placeholder="جستجوی محتوا..." value={search} onChange={(e) => setSearch(e.target.value)} />
        <select className="cc-select" value={statusFilter} onChange={(e) => setStatusFilter(e.target.value)}>
          <option value="">همه وضعیت‌ها</option>
          {CONTENT_STATUS_FLOW.map((s) => (
            <option key={s.key} value={s.key}>{s.label}</option>
          ))}
        </select>
      </div>

      {feedback ? <p className="feedback success">{feedback}</p> : null}
      {error ? <p className="feedback error">{error}</p> : null}

      {loading ? (
        <p className="cc-empty">در حال بارگذاری...</p>
      ) : items.length === 0 ? (
        <div className="cc-empty">برنامه تولید محتوایی ثبت نشده است.</div>
      ) : viewMode === 'list' ? (
        <div className="cc-table-wrap">
          <table className="cc-table">
            <thead>
              <tr>
                <th>عنوان</th>
                <th>نوع / پلتفرم</th>
                <th>مناسبت / کمپین</th>
                <th>مسئول تولید</th>
                <th>انتشار</th>
                <th>وضعیت</th>
                <th>گردش کار</th>
              </tr>
            </thead>
            <tbody>
              {items.map((c) => {
                const st = statusMeta(c.status)
                return (
                  <tr key={c.id}>
                    <td>
                      <strong>{c.title}</strong>
                      {c.revisionNote ? (
                        <div style={{ fontSize: '0.72rem', color: '#dc2626', marginTop: '2px' }}>
                          اصلاحیه: {c.revisionNote}
                        </div>
                      ) : null}
                    </td>
                    <td>
                      <span className="cc-badge" style={{ borderRight: `3px solid ${c.contentTypeColor}` }}>
                        {c.contentTypeName || c.platform}
                      </span>
                    </td>
                    <td style={{ fontSize: '0.76rem', color: 'var(--muted)' }}>
                      {[c.occasionTitle, c.campaignName].filter(Boolean).join(' • ') || '—'}
                    </td>
                    <td>{userName(c.creatorUserId)}</td>
                    <td>{c.jalaliPublishDate || c.jalaliDueDate || '—'}</td>
                    <td><span className={`cc-badge ${st.tone}`}>{st.label}</span></td>
                    <td>
                      <div style={{ display: 'flex', gap: '0.28rem', flexWrap: 'wrap' }}>
                        {perms.canUpdateContent ? (
                          <select
                            className="cc-select"
                            style={{ padding: '0.22rem 0.45rem', fontSize: '0.73rem' }}
                            value={c.status}
                            onChange={(e) => {
                              const next = e.target.value
                              if (next === 'RevisionRequired') {
                                setRevisionModal({ id: c.id, title: c.title })
                              } else {
                                handleTransition(c.id, next)
                              }
                            }}
                          >
                            {CONTENT_STATUS_FLOW.map((s) => (
                              <option
                                key={s.key}
                                value={s.key}
                                disabled={(s.key === 'Approved' || s.key === 'RevisionRequired') && !perms.canApproveContent}
                              >
                                {s.label}
                              </option>
                            ))}
                          </select>
                        ) : null}
                        {perms.canUpdateContent ? (
                          <button type="button" className="cc-btn cc-btn-sm" onClick={() => openEdit(c)}>ویرایش</button>
                        ) : null}
                        {perms.canUpdateContent ? (
                          <button type="button" className="cc-btn cc-btn-sm cc-btn-danger" onClick={() => handleDelete(c.id)}>حذف</button>
                        ) : null}
                      </div>
                    </td>
                  </tr>
                )
              })}
            </tbody>
          </table>
        </div>
      ) : (
        <div className="cc-kanban">
          {CONTENT_STATUS_FLOW.filter((s) => s.key !== 'Cancelled').map((col) => {
            const colItems = items.filter((x) => x.status === col.key)
            return (
              <div key={col.key} className="cc-kanban-col">
                <div className="cc-toolbar" style={{ marginBottom: '0.25rem' }}>
                  <span style={{ fontSize: '0.77rem', fontWeight: 700 }}>{col.label}</span>
                  <span className="cc-badge">{colItems.length}</span>
                </div>
                {colItems.map((c) => (
                  <div key={c.id} className="cc-kanban-card" onClick={() => openEdit(c)}>
                    <div style={{ fontSize: '0.8rem', fontWeight: 600 }}>{c.title}</div>
                    <div style={{ fontSize: '0.71rem', color: 'var(--muted)' }}>
                      {c.contentTypeName || c.platform} • {c.jalaliPublishDate || c.jalaliDueDate || 'بدون تاریخ'}
                    </div>
                    <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
                      <span className={`cc-badge ${PRIORITY_LABELS[c.priority]?.tone || ''}`}>
                        {PRIORITY_LABELS[c.priority]?.label || c.priority}
                      </span>
                      <span style={{ fontSize: '0.7rem', color: 'var(--muted)' }}>{userName(c.creatorUserId)}</span>
                    </div>
                  </div>
                ))}
              </div>
            )
          })}
        </div>
      )}

      {revisionModal ? (
        <div className="cc-drawer-backdrop" onClick={() => setRevisionModal(null)}>
          <div className="cc-drawer" style={{ width: 'min(400px, 100vw)' }} onClick={(e) => e.stopPropagation()}>
            <div className="cc-drawer-head">
              <h3>ثبت توضیحات اصلاحی</h3>
              <button type="button" className="cc-btn cc-btn-sm" onClick={() => setRevisionModal(null)}>بستن</button>
            </div>
            <div className="cc-drawer-body">
              <p style={{ margin: 0, fontSize: '0.82rem' }}>محتوا: <strong>{revisionModal.title}</strong></p>
              <div className="cc-field">
                <label>توضیحات مورد نیاز برای اصلاح</label>
                <textarea className="cc-textarea" value={revisionNote} onChange={(e) => setRevisionNote(e.target.value)} placeholder="مثلاً کپشن کوتاه‌تر شود و رنگ لوگو اصلاح گردد..." />
              </div>
            </div>
            <div className="cc-drawer-foot">
              <button type="button" className="cc-btn" onClick={() => setRevisionModal(null)}>انصراف</button>
              <button type="button" className="cc-btn cc-btn-primary" onClick={() => handleTransition(revisionModal.id, 'RevisionRequired', revisionNote)}>
                ثبت درخواست اصلاح
              </button>
            </div>
          </div>
        </div>
      ) : null}

      {drawerOpen ? (
        <div className="cc-drawer-backdrop" onClick={() => setDrawerOpen(false)}>
          <form className="cc-drawer" onClick={(e) => e.stopPropagation()} onSubmit={handleSave}>
            <div className="cc-drawer-head">
              <h3>{form.id ? 'ویرایش برنامه محتوا' : 'ایجاد برنامه محتوا'}</h3>
              <button type="button" className="cc-btn cc-btn-sm" onClick={() => setDrawerOpen(false)}>بستن</button>
            </div>
            <div className="cc-drawer-body">
              <div className="cc-field">
                <label>عنوان محتوا *</label>
                <input className="cc-input" required value={form.title} onChange={(e) => setForm({ ...form, title: e.target.value })} />
              </div>
              <div className="cc-grid-2">
                <div className="cc-field">
                  <label>نوع محتوا</label>
                  <select className="cc-select" value={form.contentTypeId} onChange={(e) => setForm({ ...form, contentTypeId: e.target.value })}>
                    <option value="">انتخاب کنید</option>
                    {(bootstrap?.contentTypes || []).map((t) => (
                      <option key={t.id} value={t.id}>{t.name}</option>
                    ))}
                  </select>
                </div>
                <div className="cc-field">
                  <label>پلتفرم انتشار</label>
                  <input className="cc-input" value={form.platform} onChange={(e) => setForm({ ...form, platform: e.target.value })} />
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
                  <label>مسئول تولید</label>
                  <select className="cc-select" value={form.creatorUserId} onChange={(e) => setForm({ ...form, creatorUserId: e.target.value })}>
                    <option value="">انتخاب کنید</option>
                    {(bootstrap?.users || []).map((u) => <option key={u.id} value={u.id}>{u.displayName}</option>)}
                  </select>
                </div>
                <div className="cc-field">
                  <label>مسئول تأیید</label>
                  <select className="cc-select" value={form.approverUserId} onChange={(e) => setForm({ ...form, approverUserId: e.target.value })}>
                    <option value="">انتخاب کنید</option>
                    {(bootstrap?.users || []).map((u) => <option key={u.id} value={u.id}>{u.displayName}</option>)}
                  </select>
                </div>
              </div>
              <div className="cc-grid-2">
                <div className="cc-field">
                  <label>مهلت تحویل (شمسی)</label>
                  <ShamsiDatePicker value={form.dueDate} showHint={false} onChange={(iso) => setForm({ ...form, dueDate: iso || '' })} />
                </div>
                <div className="cc-field">
                  <label>تاریخ انتشار (شمسی)</label>
                  <ShamsiDatePicker value={form.publishDate} showHint={false} onChange={(iso) => setForm({ ...form, publishDate: iso || '' })} />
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
                  <label>لینک محتوای منتشرشده</label>
                  <input className="cc-input" dir="ltr" value={form.publishedUrl} onChange={(e) => setForm({ ...form, publishedUrl: e.target.value })} />
                </div>
              </div>
              <div className="cc-field">
                <label>Brief تولید محتوا</label>
                <textarea className="cc-textarea" value={form.brief} onChange={(e) => setForm({ ...form, brief: e.target.value })} />
              </div>
              <div className="cc-field">
                <label>ایده اولیه</label>
                <textarea className="cc-textarea" value={form.initialIdea} onChange={(e) => setForm({ ...form, initialIdea: e.target.value })} />
              </div>
              <div className="cc-field">
                <label>متن پیشنهادی / کپشن</label>
                <textarea className="cc-textarea" value={form.draftCopy} onChange={(e) => setForm({ ...form, draftCopy: e.target.value })} />
              </div>
            </div>
            <div className="cc-drawer-foot">
              <button type="button" className="cc-btn" onClick={() => setDrawerOpen(false)}>انصراف</button>
              <button type="submit" className="cc-btn cc-btn-primary" disabled={saving}>{saving ? 'در حال ذخیره...' : 'ذخیره'}</button>
            </div>
          </form>
        </div>
      ) : null}
    </div>
  )
}
