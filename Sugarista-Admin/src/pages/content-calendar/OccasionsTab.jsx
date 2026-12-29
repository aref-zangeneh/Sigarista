import { useCallback, useEffect, useRef, useState } from 'react'
import { ShamsiDatePicker } from '../../components/ShamsiDatePicker'
import { buildAuthHeaders, DEFAULT_CREDENTIALS } from '../../utils/adminApi'
import { PRIORITY_LABELS } from './contentCalendarUtils.js'

const EMPTY_FORM = {
  id: null,
  title: '',
  description: '',
  internalNotes: '',
  categoryId: '',
  startDate: '',
  endDate: '',
  calendarSource: 'Jalali',
  isRecurringYearly: false,
  priority: 'Medium',
  isActive: true,
  prepLeadDays: 7,
  posterUrl: '',
  primaryOwnerId: '',
  coOwnerIds: [],
  campaignId: '',
}

export function OccasionsTab({
  session,
  apiRequest,
  getReadableError,
  bootstrap,
  quickDateIso,
  onClearQuickDate,
}) {
  const [items, setItems] = useState([])
  const [loading, setLoading] = useState(false)
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState('')
  const [feedback, setFeedback] = useState('')
  const [search, setSearch] = useState('')
  const [categoryId, setCategoryId] = useState('')
  const [priority, setPriority] = useState('')
  const [drawerOpen, setDrawerOpen] = useState(false)
  const [form, setForm] = useState(EMPTY_FORM)
  const [selectedIds, setSelectedIds] = useState([])
  const [bulkPriority, setBulkPriority] = useState('')
  const [bulkActive, setBulkActive] = useState('')
  const fileRef = useRef(null)

  const perms = bootstrap?.permissions || {}

  const loadOccasions = useCallback(async () => {
    if (!session?.token) return
    setLoading(true)
    setError('')
    try {
      const p = new URLSearchParams()
      if (search.trim()) p.set('search', search.trim())
      if (categoryId) p.set('categoryId', categoryId)
      if (priority) p.set('priority', priority)
      p.set('pageSize', '150')
      const data = await apiRequest(`/admin/content-planning/occasions?${p.toString()}`, {
        token: session.token,
      })
      setItems(data?.items || [])
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setLoading(false)
    }
  }, [session?.token, apiRequest, getReadableError, search, categoryId, priority])

  useEffect(() => {
    loadOccasions()
  }, [loadOccasions])

  useEffect(() => {
    if (quickDateIso) {
      setForm({
        ...EMPTY_FORM,
        categoryId: bootstrap?.categories?.[0]?.id || '',
        startDate: quickDateIso,
      })
      setDrawerOpen(true)
      onClearQuickDate?.()
    }
  }, [quickDateIso, bootstrap?.categories, onClearQuickDate])

  const openCreate = () => {
    setForm({
      ...EMPTY_FORM,
      categoryId: bootstrap?.categories?.[0]?.id || '',
    })
    setDrawerOpen(true)
  }

  const openEdit = (row) => {
    setForm({
      id: row.id,
      title: row.title || '',
      description: row.description || '',
      internalNotes: row.internalNotes || '',
      categoryId: row.categoryId || '',
      startDate: row.startDateUtc ? String(row.startDateUtc).slice(0, 10) : '',
      endDate: row.endDateUtc ? String(row.endDateUtc).slice(0, 10) : '',
      calendarSource: row.calendarSource || 'Jalali',
      isRecurringYearly: Boolean(row.isRecurringYearly),
      priority: row.priority || 'Medium',
      isActive: row.isActive !== false,
      prepLeadDays: row.prepLeadDays ?? 7,
      posterUrl: row.posterUrl || '',
      primaryOwnerId: row.primaryOwnerId || '',
      coOwnerIds: row.coOwnerIds || [],
      campaignId: row.campaignId || '',
    })
    setDrawerOpen(true)
  }

  const handleSave = async (e) => {
    e.preventDefault()
    if (!form.title.trim() || !form.startDate || !form.categoryId) {
      setError('عنوان، دسته‌بندی و تاریخ شروع الزامی هستند.')
      return
    }
    setSaving(true)
    setError('')
    setFeedback('')
    try {
      const payload = {
        title: form.title.trim(),
        description: form.description.trim() || null,
        internalNotes: form.internalNotes.trim() || null,
        categoryId: form.categoryId,
        startDateUtc: `${form.startDate}T09:00:00Z`,
        endDateUtc: form.endDate ? `${form.endDate}T18:00:00Z` : null,
        calendarSource: form.calendarSource,
        jalaliMonth: null,
        jalaliDay: null,
        isRecurringYearly: form.isRecurringYearly,
        priority: form.priority,
        isActive: form.isActive,
        prepLeadDays: Number(form.prepLeadDays) || 7,
        posterUrl: form.posterUrl.trim() || null,
        primaryOwnerId: form.primaryOwnerId || null,
        coOwnerIds: form.coOwnerIds || [],
        campaignId: form.campaignId || null,
      }
      if (form.id) {
        await apiRequest(`/admin/content-planning/occasions/${form.id}`, {
          method: 'PUT',
          token: session.token,
          body: payload,
        })
        setFeedback('مناسبت به‌روزرسانی شد.')
      } else {
        await apiRequest('/admin/content-planning/occasions', {
          method: 'POST',
          token: session.token,
          body: payload,
        })
        setFeedback('مناسبت جدید ثبت شد.')
      }
      setDrawerOpen(false)
      await loadOccasions()
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setSaving(false)
    }
  }

  const handleDelete = async (id) => {
    if (!window.confirm('آیا از حذف این مناسبت اطمینان دارید؟')) return
    setError('')
    try {
      await apiRequest(`/admin/content-planning/occasions/${id}`, {
        method: 'DELETE',
        token: session.token,
      })
      await loadOccasions()
    } catch (err) {
      setError(getReadableError(err))
    }
  }

  const handleSeedDefaults = async () => {
    setError('')
    setFeedback('')
    try {
      const res = await apiRequest('/admin/content-planning/occasions/seed-defaults', {
        method: 'POST',
        token: session.token,
      })
      setFeedback(res?.message || 'مناسبت‌های پیش‌فرض بارگذاری شد.')
      await loadOccasions()
    } catch (err) {
      setError(getReadableError(err))
    }
  }

  const handleBulkApply = async () => {
    if (selectedIds.length === 0) return
    setError('')
    try {
      await apiRequest('/admin/content-planning/occasions/bulk-update', {
        method: 'POST',
        token: session.token,
        body: {
          ids: selectedIds,
          priority: bulkPriority || null,
          isActive: bulkActive === '' ? null : bulkActive === 'true',
        },
      })
      setSelectedIds([])
      setBulkPriority('')
      setBulkActive('')
      setFeedback('ویرایش گروهی اعمال شد.')
      await loadOccasions()
    } catch (err) {
      setError(getReadableError(err))
    }
  }

  const handleExport = async (format) => {
    try {
      const base = window.SUGARISTA_API_BASE_URL || '/api'
      const resp = await fetch(`${base}/admin/content-planning/occasions/export?format=${format}`, {
        credentials: DEFAULT_CREDENTIALS,
        headers: buildAuthHeaders(session.token),
      })
      if (!resp.ok) throw new Error('خطا در دریافت خروجی')
      const blob = await resp.blob()
      const url = URL.createObjectURL(blob)
      const a = document.createElement('a')
      a.href = url
      a.download = `occasions.${format}`
      a.click()
      URL.revokeObjectURL(url)
    } catch (err) {
      setError(getReadableError(err))
    }
  }

  const handleImportFile = async (e) => {
    const file = e.target.files?.[0]
    if (!file) return
    setError('')
    setFeedback('')
    try {
      const fd = new FormData()
      fd.append('file', file)
      const base = window.SUGARISTA_API_BASE_URL || '/api'
      const resp = await fetch(`${base}/admin/content-planning/occasions/import`, {
        method: 'POST',
        credentials: DEFAULT_CREDENTIALS,
        headers: buildAuthHeaders(session.token),
        body: fd,
      })
      const data = await resp.json()
      if (!resp.ok) throw new Error(data?.message || 'خطا در ورود فایل')
      setFeedback(data.message)
      await loadOccasions()
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      e.target.value = ''
    }
  }

  const toggleSelect = (id) => {
    setSelectedIds((prev) => (prev.includes(id) ? prev.filter((x) => x !== id) : [...prev, id]))
  }

  const userName = (id) => bootstrap?.users?.find((u) => u.id === id)?.displayName || '—'

  return (
    <div className="cc-card">
      <div className="cc-card-head">
        <h2>مدیریت مناسبت‌ها</h2>
        <div style={{ display: 'flex', gap: '0.4rem', flexWrap: 'wrap' }}>
          {perms.canCreateOccasion ? (
            <>
              <button type="button" className="cc-btn cc-btn-sm" onClick={handleSeedDefaults}>
                بارگذاری مناسبت‌های پیش‌فرض
              </button>
              <button type="button" className="cc-btn cc-btn-sm" onClick={() => fileRef.current?.click()}>
                ورود اکسل / CSV
              </button>
              <input ref={fileRef} type="file" accept=".xlsx,.csv" hidden onChange={handleImportFile} />
            </>
          ) : null}
          <button type="button" className="cc-btn cc-btn-sm" onClick={() => handleExport('xlsx')}>
            خروجی اکسل
          </button>
          <button type="button" className="cc-btn cc-btn-sm" onClick={() => handleExport('csv')}>
            CSV
          </button>
          {perms.canCreateOccasion ? (
            <button type="button" className="cc-btn cc-btn-primary cc-btn-sm" onClick={openCreate}>
              + مناسبت جدید
            </button>
          ) : null}
        </div>
      </div>

      <div className="cc-filters" style={{ marginBottom: '0.8rem' }}>
        <input
          className="cc-input"
          placeholder="جستجوی عنوان یا توضیح..."
          value={search}
          onChange={(e) => setSearch(e.target.value)}
        />
        <select className="cc-select" value={categoryId} onChange={(e) => setCategoryId(e.target.value)}>
          <option value="">همه دسته‌ها</option>
          {(bootstrap?.categories || []).map((c) => (
            <option key={c.id} value={c.id}>{c.name}</option>
          ))}
        </select>
        <select className="cc-select" value={priority} onChange={(e) => setPriority(e.target.value)}>
          <option value="">همه اولویت‌ها</option>
          <option value="Critical">بحرانی</option>
          <option value="High">بالا</option>
          <option value="Medium">متوسط</option>
          <option value="Low">کم</option>
        </select>
      </div>

      {selectedIds.length > 0 && perms.canUpdateOccasion ? (
        <div className="cc-toolbar" style={{ padding: '0.55rem 0.75rem', borderRadius: '10px', background: 'var(--surface-soft)', marginBottom: '0.75rem' }}>
          <span style={{ fontSize: '0.78rem', fontWeight: 600 }}>{selectedIds.length} مناسبت انتخاب شده</span>
          <div style={{ display: 'flex', gap: '0.4rem', flexWrap: 'wrap' }}>
            <select className="cc-select" value={bulkPriority} onChange={(e) => setBulkPriority(e.target.value)}>
              <option value="">تغییر اولویت...</option>
              <option value="Critical">بحرانی</option>
              <option value="High">بالا</option>
              <option value="Medium">متوسط</option>
              <option value="Low">کم</option>
            </select>
            <select className="cc-select" value={bulkActive} onChange={(e) => setBulkActive(e.target.value)}>
              <option value="">تغییر وضعیت...</option>
              <option value="true">فعال</option>
              <option value="false">غیرفعال</option>
            </select>
            <button type="button" className="cc-btn cc-btn-primary cc-btn-sm" onClick={handleBulkApply}>
              اعمال گروهی
            </button>
          </div>
        </div>
      ) : null}

      {feedback ? <p className="feedback success">{feedback}</p> : null}
      {error ? <p className="feedback error">{error}</p> : null}

      {loading ? (
        <p className="cc-empty">در حال بارگذاری...</p>
      ) : items.length === 0 ? (
        <div className="cc-empty">
          هنوز مناسبتی ثبت نشده است. می‌توانید روی «بارگذاری مناسبت‌های پیش‌فرض» کلیک کنید.
        </div>
      ) : (
        <div className="cc-table-wrap">
          <table className="cc-table">
            <thead>
              <tr>
                <th style={{ width: '30px' }} />
                <th>عنوان</th>
                <th>دسته</th>
                <th>تاریخ شمسی</th>
                <th>تکرار</th>
                <th>اولویت</th>
                <th>آماده‌سازی</th>
                <th>مسئول</th>
                <th>وضعیت</th>
                <th>عملیات</th>
              </tr>
            </thead>
            <tbody>
              {items.map((o) => (
                <tr key={o.id}>
                  <td>
                    <input
                      type="checkbox"
                      checked={selectedIds.includes(o.id)}
                      onChange={() => toggleSelect(o.id)}
                    />
                  </td>
                  <td>
                    <strong>{o.title}</strong>
                    {o.description ? (
                      <div style={{ fontSize: '0.72rem', color: 'var(--muted)' }}>{o.description.slice(0, 75)}</div>
                    ) : null}
                  </td>
                  <td>
                    <span className="cc-badge" style={{ borderRight: `3px solid ${o.categoryColor}` }}>
                      {o.categoryName}
                    </span>
                  </td>
                  <td>{o.jalaliStartDate}</td>
                  <td>{o.isRecurringYearly ? 'سالانه' : 'یک‌باره'}</td>
                  <td>
                    <span className={`cc-badge ${PRIORITY_LABELS[o.priority]?.tone || ''}`}>
                      {PRIORITY_LABELS[o.priority]?.label || o.priority}
                    </span>
                  </td>
                  <td>{o.prepLeadDays} روز قبل</td>
                  <td>{userName(o.primaryOwnerId)}</td>
                  <td>
                    <span className={`cc-badge ${o.isActive ? 'is-success' : ''}`}>
                      {o.isActive ? 'فعال' : 'غیرفعال'}
                    </span>
                  </td>
                  <td>
                    <div style={{ display: 'flex', gap: '0.3rem' }}>
                      {perms.canUpdateOccasion ? (
                        <button type="button" className="cc-btn cc-btn-sm" onClick={() => openEdit(o)}>ویرایش</button>
                      ) : null}
                      {perms.canDeleteOccasion ? (
                        <button type="button" className="cc-btn cc-btn-sm cc-btn-danger" onClick={() => handleDelete(o.id)}>حذف</button>
                      ) : null}
                    </div>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {drawerOpen ? (
        <div className="cc-drawer-backdrop" onClick={() => setDrawerOpen(false)}>
          <form className="cc-drawer" onClick={(e) => e.stopPropagation()} onSubmit={handleSave}>
            <div className="cc-drawer-head">
              <h3>{form.id ? 'ویرایش مناسبت' : 'ثبت مناسبت جدید'}</h3>
              <button type="button" className="cc-btn cc-btn-sm" onClick={() => setDrawerOpen(false)}>بستن</button>
            </div>
            <div className="cc-drawer-body">
              <div className="cc-field">
                <label>عنوان مناسبت *</label>
                <input className="cc-input" required value={form.title} onChange={(e) => setForm({ ...form, title: e.target.value })} />
              </div>
              <div className="cc-grid-2">
                <div className="cc-field">
                  <label>دسته‌بندی *</label>
                  <select className="cc-select" required value={form.categoryId} onChange={(e) => setForm({ ...form, categoryId: e.target.value })}>
                    {(bootstrap?.categories || []).map((c) => (
                      <option key={c.id} value={c.id}>{c.name}</option>
                    ))}
                  </select>
                </div>
                <div className="cc-field">
                  <label>اولویت</label>
                  <select className="cc-select" value={form.priority} onChange={(e) => setForm({ ...form, priority: e.target.value })}>
                    <option value="Low">کم</option>
                    <option value="Medium">متوسط</option>
                    <option value="High">بالا</option>
                    <option value="Critical">بحرانی</option>
                  </select>
                </div>
              </div>
              <div className="cc-grid-2">
                <div className="cc-field">
                  <label>تاریخ شروع (شمسی) *</label>
                  <ShamsiDatePicker value={form.startDate} showHint={false} onChange={(iso) => setForm({ ...form, startDate: iso || '' })} />
                </div>
                <div className="cc-field">
                  <label>تاریخ پایان (اختیاری)</label>
                  <ShamsiDatePicker value={form.endDate} showHint={false} onChange={(iso) => setForm({ ...form, endDate: iso || '' })} />
                </div>
              </div>
              <div className="cc-grid-2">
                <div className="cc-field">
                  <label>مبنای تقویم</label>
                  <select className="cc-select" value={form.calendarSource} onChange={(e) => setForm({ ...form, calendarSource: e.target.value })}>
                    <option value="Jalali">شمسی (جلالی)</option>
                    <option value="Gregorian">میلادی</option>
                    <option value="LunarHijri">قمری (قابل تنظیم سالانه)</option>
                  </select>
                </div>
                <div className="cc-field">
                  <label>تعداد روز آماده‌سازی قبل از موعد</label>
                  <input className="cc-input" type="number" min="0" max="180" value={form.prepLeadDays} onChange={(e) => setForm({ ...form, prepLeadDays: e.target.value })} />
                </div>
              </div>
              <div className="cc-grid-2">
                <div className="cc-field">
                  <label>مسئول اصلی</label>
                  <select className="cc-select" value={form.primaryOwnerId} onChange={(e) => setForm({ ...form, primaryOwnerId: e.target.value })}>
                    <option value="">تعیین‌نشده</option>
                    {(bootstrap?.users || []).map((u) => (
                      <option key={u.id} value={u.id}>{u.displayName}</option>
                    ))}
                  </select>
                </div>
                <div className="cc-field">
                  <label>کمپین مرتبط</label>
                  <select className="cc-select" value={form.campaignId} onChange={(e) => setForm({ ...form, campaignId: e.target.value })}>
                    <option value="">بدون کمپین</option>
                    {(bootstrap?.campaigns || []).map((c) => (
                      <option key={c.id} value={c.id}>{c.name}</option>
                    ))}
                  </select>
                </div>
              </div>
              <div style={{ display: 'flex', gap: '1rem' }}>
                <label style={{ display: 'flex', alignItems: 'center', gap: '0.35rem', fontSize: '0.8rem' }}>
                  <input type="checkbox" checked={form.isRecurringYearly} onChange={(e) => setForm({ ...form, isRecurringYearly: e.target.checked })} />
                  تکرار سالانه
                </label>
                <label style={{ display: 'flex', alignItems: 'center', gap: '0.35rem', fontSize: '0.8rem' }}>
                  <input type="checkbox" checked={form.isActive} onChange={(e) => setForm({ ...form, isActive: e.target.checked })} />
                  فعال
                </label>
              </div>
              <div className="cc-field">
                <label>لینک تصویر / پوستر (اختیاری)</label>
                <input className="cc-input" dir="ltr" value={form.posterUrl} onChange={(e) => setForm({ ...form, posterUrl: e.target.value })} />
              </div>
              <div className="cc-field">
                <label>توضیحات</label>
                <textarea className="cc-textarea" value={form.description} onChange={(e) => setForm({ ...form, description: e.target.value })} />
              </div>
              <div className="cc-field">
                <label>یادداشت داخلی تیم</label>
                <textarea className="cc-textarea" value={form.internalNotes} onChange={(e) => setForm({ ...form, internalNotes: e.target.value })} />
              </div>
            </div>
            <div className="cc-drawer-foot">
              <button type="button" className="cc-btn" onClick={() => setDrawerOpen(false)}>انصراف</button>
              <button type="submit" className="cc-btn cc-btn-primary" disabled={saving}>
                {saving ? 'در حال ذخیره...' : 'ذخیره مناسبت'}
              </button>
            </div>
          </form>
        </div>
      ) : null}
    </div>
  )
}
