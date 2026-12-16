import { useCallback, useEffect, useState } from 'react'
import { hasPermission, PERMISSIONS } from '../utils/adminPermissions'

const PROPOSAL_STATUSES = [
  { key: '', label: 'همه' },
  { key: 'New', label: 'جدید', color: '#2563eb' },
  { key: 'Reviewing', label: 'در حال بررسی', color: '#d97706' },
  { key: 'SampleRequested', label: 'درخواست نمونه', color: '#7c3aed' },
  { key: 'Shortlisted', label: 'ذخیره برای آینده', color: '#0d9488' },
  { key: 'Converted', label: 'تبدیل به فعال', color: '#16a34a' },
  { key: 'Rejected', label: 'رد شده', color: '#dc2626' },
]

const STATUS_MAP = Object.fromEntries(PROPOSAL_STATUSES.filter((s) => s.key).map((s) => [s.key, s]))

export function SupplierProposalsPanel({
  session,
  apiRequest,
  getReadableError,
  onConvertedSupplier,
  onNewCountChange,
}) {
  const [items, setItems] = useState([])
  const [counts, setCounts] = useState({})
  const [statusFilter, setStatusFilter] = useState('')
  const [search, setSearch] = useState('')
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [feedback, setFeedback] = useState('')
  const [selected, setSelected] = useState(null)
  const [editStatus, setEditStatus] = useState('New')
  const [editRating, setEditRating] = useState('')
  const [editNotes, setEditNotes] = useState('')
  const [busy, setBusy] = useState(false)
  const canCreate = hasPermission(session, PERMISSIONS.suppliers.create)
  const canUpdate = hasPermission(session, PERMISSIONS.suppliers.update)
  const canDelete = hasPermission(session, PERMISSIONS.suppliers.delete)

  const load = useCallback(async () => {
    if (!session?.token) return
    setLoading(true)
    setError('')
    try {
      const p = new URLSearchParams()
      if (statusFilter) p.set('status', statusFilter)
      if (search.trim()) p.set('search', search.trim())
      p.set('pageSize', '80')
      const data = await apiRequest(`/admin/supplier-proposals?${p.toString()}`, { token: session.token })
      setItems(data?.items || [])
      setCounts(data?.counts || {})
      onNewCountChange?.(data?.counts?.New ?? 0)
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setLoading(false)
    }
  }, [session?.token, apiRequest, getReadableError, statusFilter, search, onNewCountChange])

  useEffect(() => {
    load()
  }, [load])

  const openDetail = (row) => {
    setSelected(row)
    setEditStatus(row.status || 'New')
    setEditRating(row.rating ? String(row.rating) : '')
    setEditNotes(row.adminNotes || '')
  }

  const handleSaveDetail = async (e) => {
    e.preventDefault()
    if (!canUpdate) {
      setError('برای ذخیرهٔ بررسی پیشنهاد به دسترسی ویرایش تأمین‌کنندگان نیاز دارید.')
      return
    }
    if (!selected) return
    setBusy(true)
    setError('')
    setFeedback('')
    try {
      await apiRequest(`/admin/supplier-proposals/${selected.id}`, {
        method: 'PUT',
        token: session.token,
        body: {
          status: editStatus,
          rating: editRating ? Number(editRating) : null,
          adminNotes: editNotes.trim() || null,
        },
      })
      setFeedback('وضعیت و یادداشت بررسی ذخیره شد.')
      setSelected(null)
      await load()
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setBusy(false)
    }
  }

  const handleConvert = async (row) => {
    if (!canCreate) {
      setError('برای تبدیل پیشنهاد به تأمین‌کننده به دسترسی ایجاد تأمین‌کننده نیاز دارید.')
      return
    }
    if (!window.confirm(`آیا «${row.companyOrBrandName}» به فهرست تأمین‌کنندگان فعال اضافه شود؟`)) return
    setBusy(true)
    setError('')
    setFeedback('')
    try {
      const res = await apiRequest(`/admin/supplier-proposals/${row.id}/convert`, {
        method: 'POST',
        token: session.token,
      })
      setFeedback(res?.message || 'به تأمین‌کنندگان فعال اضافه شد.')
      setSelected(null)
      await load()
      onConvertedSupplier?.()
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setBusy(false)
    }
  }

  const handleDelete = async (row) => {
    if (!canDelete) {
      setError('برای حذف پیشنهاد به دسترسی حذف تأمین‌کننده نیاز دارید.')
      return
    }
    if (!window.confirm(`حذف پیشنهاد «${row.companyOrBrandName}»؟`)) return
    setBusy(true)
    setError('')
    try {
      await apiRequest(`/admin/supplier-proposals/${row.id}`, {
        method: 'DELETE',
        token: session.token,
      })
      if (selected?.id === row.id) setSelected(null)
      await load()
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setBusy(false)
    }
  }

  const copyPublicFormLink = async () => {
    const url = `${window.location.origin}/supplier-apply/`
    try {
      await navigator.clipboard.writeText(url)
      setFeedback(`لینک فرم ثبت تأمین‌کننده کپی شد: ${url}`)
    } catch {
      setFeedback(`لینک فرم: ${url}`)
    }
  }

  return (
    <section className="panel" style={{ display: 'flex', flexDirection: 'column', gap: '0.9rem' }}>
      <div className="panel-head">
        <div>
          <h3>بانک پیشنهادهای تأمین‌کنندگان (غیرفعال / در حال بررسی)</h3>
          <p>اطلاعات تأمین‌کنندگانی که از طریق فرم سایت محصول خود را معرفی کرده‌اند، اینجا نگهداری می‌شود تا در زمان نیاز بررسی یا فعال شوند.</p>
        </div>
        <div style={{ display: 'flex', gap: '0.45rem', flexWrap: 'wrap' }}>
          <button type="button" className="ghost-button" onClick={copyPublicFormLink}>
            کپی لینک فرم معرفی محصول
          </button>
          <a href="/supplier-apply/" target="_blank" rel="noreferrer" className="ghost-button" style={{ textDecoration: 'none' }}>
            مشاهده فرم در سایت
          </a>
        </div>
      </div>

      <div style={{ display: 'flex', flexWrap: 'wrap', gap: '0.35rem', alignItems: 'center' }}>
        {PROPOSAL_STATUSES.map((s) => {
          const cnt = s.key ? (counts[s.key] || 0) : Object.values(counts).reduce((a, b) => a + b, 0)
          const active = statusFilter === s.key
          return (
            <button
              key={s.key || 'all'}
              type="button"
              onClick={() => setStatusFilter(s.key)}
              style={{
                border: '1px solid var(--border, rgba(0,0,0,0.1))',
                background: active ? 'var(--heading, #18181b)' : 'transparent',
                color: active ? '#fff' : 'var(--heading, #18181b)',
                borderRadius: '999px',
                padding: '0.28rem 0.72rem',
                fontSize: '0.76rem',
                fontWeight: 600,
                cursor: 'pointer',
              }}
            >
              {s.label} ({cnt})
            </button>
          )
        })}
        <input
          style={{ marginRight: 'auto', minWidth: '210px', padding: '0.4rem 0.65rem', borderRadius: '9px', border: '1px solid var(--border, rgba(0,0,0,0.12))', fontSize: '0.8rem' }}
          placeholder="جستجو نام برند، محصول، موبایل یا کد پیگیری..."
          value={search}
          onChange={(e) => setSearch(e.target.value)}
        />
      </div>

      {feedback ? <p className="feedback success">{feedback}</p> : null}
      {error ? <p className="feedback error">{error}</p> : null}

      {loading ? (
        <p style={{ color: 'var(--muted)', fontSize: '0.84rem' }}>در حال بارگذاری پیشنهادها...</p>
      ) : items.length === 0 ? (
        <p style={{ color: 'var(--muted)', fontSize: '0.84rem', textAlign: 'center', padding: '1.8rem 0' }}>
          هنوز پیشنهادی از سوی تأمین‌کنندگان جدید ثبت نشده است.
        </p>
      ) : (
        <div style={{ overflowX: 'auto' }}>
          <table>
            <thead>
              <tr>
                <th>تاریخ / کد</th>
                <th>برند و رابط</th>
                <th>محصول و دسته‌بندی</th>
                <th>شماره تماس</th>
                <th>نمونه / قیمت</th>
                <th>وضعیت</th>
                <th>عملیات</th>
              </tr>
            </thead>
            <tbody>
              {items.map((p) => {
                const st = STATUS_MAP[p.status] || { label: p.status, color: '#64748b' }
                return (
                  <tr key={p.id}>
                    <td style={{ whiteSpace: 'nowrap', fontSize: '0.78rem' }}>
                      <div>{p.jalaliDate}</div>
                      <small style={{ color: 'var(--muted)' }} dir="ltr">{p.trackingCode}</small>
                    </td>
                    <td>
                      <strong>{p.companyOrBrandName}</strong>
                      <div style={{ fontSize: '0.75rem', color: 'var(--muted)' }}>
                        {p.contactName}{p.city ? ` • ${p.city}` : ''}
                      </div>
                    </td>
                    <td>
                      <strong>{p.productTitle}</strong>
                      <div style={{ fontSize: '0.74rem', color: 'var(--muted)' }}>{p.productCategory}</div>
                    </td>
                    <td dir="ltr" style={{ whiteSpace: 'nowrap', fontSize: '0.8rem' }}>
                      <a href={`tel:${p.phoneNumber}`} style={{ color: 'inherit', textDecoration: 'none' }}>
                        {p.phoneNumber}
                      </a>
                    </td>
                    <td style={{ fontSize: '0.76rem' }}>
                      <div>{p.priceRangeOrUnitPrice || '—'}</div>
                      {p.sampleAvailable ? <small style={{ color: '#16a34a' }}>نمونه تست دارد</small> : null}
                    </td>
                    <td>
                      <span
                        style={{
                          display: 'inline-block',
                          fontSize: '0.72rem',
                          fontWeight: 600,
                          padding: '0.15rem 0.55rem',
                          borderRadius: '999px',
                          border: `1px solid ${st.color}40`,
                          color: st.color,
                        }}
                      >
                        {st.label}
                      </span>
                      {p.rating ? <div style={{ fontSize: '0.72rem', marginTop: '2px' }}>★ {p.rating}/5</div> : null}
                    </td>
                    <td>
                      <div style={{ display: 'flex', gap: '0.35rem', flexWrap: 'wrap' }}>
                        <button type="button" className="link-button" onClick={() => openDetail(p)}>
                          جزئیات و پرزنت
                        </button>
                        {canCreate && p.status !== 'Converted' ? (
                          <button type="button" className="link-button" style={{ color: '#16a34a' }} disabled={busy} onClick={() => handleConvert(p)}>
                            فعال‌سازی
                          </button>
                        ) : null}
                        {canDelete ? (
                          <button type="button" className="link-button link-danger" disabled={busy} onClick={() => handleDelete(p)}>
                            حذف
                          </button>
                        ) : null}
                      </div>
                    </td>
                  </tr>
                )
              })}
            </tbody>
          </table>
        </div>
      )}

      {selected ? (
        <div
          style={{
            position: 'fixed',
            inset: 0,
            background: 'rgba(15,23,42,0.35)',
            backdropFilter: 'blur(2px)',
            zIndex: 1200,
            display: 'flex',
            justifyContent: 'flex-end',
          }}
          onClick={() => setSelected(null)}
        >
          <form
            onClick={(e) => e.stopPropagation()}
            onSubmit={handleSaveDetail}
            style={{
              width: 'min(520px, 100vw)',
              height: '100%',
              background: 'var(--surface, #fff)',
              display: 'flex',
              flexDirection: 'column',
              boxShadow: '-8px 0 30px rgba(0,0,0,0.12)',
            }}
          >
            <div style={{ padding: '1rem 1.2rem', borderBottom: '1px solid var(--border, rgba(0,0,0,0.08))', display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
              <div>
                <h3 style={{ margin: 0, fontSize: '1rem' }}>{selected.companyOrBrandName}</h3>
                <small style={{ color: 'var(--muted)' }}>{selected.trackingCode} • {selected.jalaliDate}</small>
              </div>
              <button type="button" className="ghost-button" onClick={() => setSelected(null)}>بستن</button>
            </div>

            <div style={{ padding: '1.1rem 1.2rem', overflowY: 'auto', flex: 1, display: 'flex', flexDirection: 'column', gap: '0.85rem', fontSize: '0.83rem' }}>
              <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '0.6rem' }}>
                <div><strong>رابط:</strong> {selected.contactName}</div>
                <div><strong>شهر:</strong> {selected.city || '—'}</div>
                <div><strong>تماس:</strong> <span dir="ltr">{selected.phoneNumber}</span></div>
                <div><strong>شماره دوم:</strong> <span dir="ltr">{selected.secondaryPhone || '—'}</span></div>
                {selected.websiteOrInstagram ? (
                  <div style={{ gridColumn: '1 / -1' }}><strong>وب‌سایت / اینستاگرام:</strong> <span dir="ltr">{selected.websiteOrInstagram}</span></div>
                ) : null}
              </div>

              <div style={{ padding: '0.85rem', borderRadius: '11px', background: 'var(--surface-soft, rgba(0,0,0,0.03))', border: '1px solid var(--border, rgba(0,0,0,0.06))' }}>
                <div style={{ fontWeight: 700, marginBottom: '0.3rem' }}>{selected.productTitle} ({selected.productCategory})</div>
                <p style={{ margin: 0, whiteSpace: 'pre-wrap', lineHeight: 1.75 }}>{selected.productPresentation}</p>
                <div style={{ marginTop: '0.65rem', display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '0.45rem', fontSize: '0.78rem', color: 'var(--muted)' }}>
                  <div>حدود قیمت: <strong style={{ color: 'var(--heading)' }}>{selected.priceRangeOrUnitPrice || '—'}</strong></div>
                  <div>حداقل سفارش: <strong style={{ color: 'var(--heading)' }}>{selected.minimumOrderQuantity || '—'}</strong></div>
                  <div>شرایط ارسال: <strong style={{ color: 'var(--heading)' }}>{selected.deliveryTerms || '—'}</strong></div>
                  <div>نمونه تست: <strong style={{ color: 'var(--heading)' }}>{selected.sampleAvailable ? 'دارد' : 'ندارد'}</strong></div>
                </div>
                {selected.catalogOrSampleLink ? (
                  <div style={{ marginTop: '0.5rem' }}>
                    <a href={selected.catalogOrSampleLink} target="_blank" rel="noreferrer" dir="ltr">
                      مشاهده کاتالوگ / لینک نمونه
                    </a>
                  </div>
                ) : null}
              </div>

              <div style={{ display: 'grid', gridTemplateColumns: '1fr 120px', gap: '0.6rem' }}>
                <label style={{ display: 'flex', flexDirection: 'column', gap: '0.25rem' }}>
                  <span>وضعیت بررسی</span>
                  <select value={editStatus} onChange={(e) => setEditStatus(e.target.value)}>
                    {PROPOSAL_STATUSES.filter((s) => s.key).map((s) => (
                      <option key={s.key} value={s.key}>{s.label}</option>
                    ))}
                  </select>
                </label>
                <label style={{ display: 'flex', flexDirection: 'column', gap: '0.25rem' }}>
                  <span>امتیاز (۱ تا ۵)</span>
                  <select value={editRating} onChange={(e) => setEditRating(e.target.value)}>
                    <option value="">بدون امتیاز</option>
                    <option value="5">۵ - عالی</option>
                    <option value="4">۴ - خوب</option>
                    <option value="3">۳ - متوسط</option>
                    <option value="2">۲ - ضعیف</option>
                    <option value="1">۱ - نامناسب</option>
                  </select>
                </label>
              </div>

              <label style={{ display: 'flex', flexDirection: 'column', gap: '0.25rem' }}>
                <span>یادداشت داخلی تیم خرید</span>
                <textarea rows={3} value={editNotes} onChange={(e) => setEditNotes(e.target.value)} placeholder="نتیجه تست نمونه، مقایسه قیمت، زمان مناسب برای تماس مجدد..." />
              </label>
            </div>

            <div style={{ padding: '0.85rem 1.2rem', borderTop: '1px solid var(--border, rgba(0,0,0,0.08))', display: 'flex', justifyContent: 'space-between', gap: '0.5rem' }}>
              {canCreate && selected.status !== 'Converted' ? (
                <button type="button" className="ghost-button" style={{ color: '#16a34a' }} disabled={busy} onClick={() => handleConvert(selected)}>
                  تبدیل به تأمین‌کننده فعال
                </button>
              ) : <span />}
              {canUpdate ? (
                <button type="submit" className="primary-button" disabled={busy}>
                  {busy ? 'در حال ذخیره...' : 'ذخیره بررسی'}
                </button>
              ) : (
                <span className="table-subtext">فقط مشاهده — ویرایش بررسی نیازمند دسترسی ویرایش تأمین‌کنندگان است.</span>
              )}
            </div>
          </form>
        </div>
      ) : null}
    </section>
  )
}
