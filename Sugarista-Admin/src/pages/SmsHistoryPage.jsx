import { useCallback, useEffect, useMemo, useState } from 'react'
import { API_BASE_URL, apiRequest, buildAuthHeaders, DEFAULT_CREDENTIALS, getReadableError } from '../utils/adminApi'
import { useAdmin } from '../context/AdminContext'
import { hasPermission, PERMISSIONS } from '../utils/adminPermissions'
import { toEnglishDigits } from '../utils/persianDigits'
import { ShamsiDateTimePicker } from '../components/ShamsiDatePicker.jsx'
import {
  SMS_KIND_LABELS,
  SMS_SEND_TYPE_LABELS,
  SMS_SOURCE_FILTER_OPTIONS,
  SMS_STATUS_LABELS,
  formatSmsDateTime,
  formatSmsSourceLabel,
  formatToman,
  toPersian,
  toPersianNumberString,
  toneClass,
} from '../utils/smsHelpers'
import './sms.css'

const EMPTY_FILTERS = {
  search: '',
  mobile: '',
  providerId: '',
  status: '',
  kind: '',
  sendType: '',
  source: '',
  hasError: '',
  onlyAutomatic: '',
  from: '',
  to: '',
}

const PRESETS = [
  { id: 'all', label: 'همه پیامک‌ها', patch: {} },
  { id: 'auto', label: 'خودکار و سیستمی', patch: { onlyAutomatic: 'true' } },
  { id: 'otp', label: 'کد تایید (OTP)', patch: { kind: 'Otp' } },
  { id: 'single', label: 'ارسال تکی', patch: { sendType: 'Single' } },
  { id: 'bulk', label: 'ارسال گروهی', patch: { sendType: 'Bulk' } },
  { id: 'errors', label: 'ناموفق / خطادار', patch: { hasError: 'true' } },
]

function buildQueryParams(filters, page, pageSize) {
  const params = new URLSearchParams()
  if (page != null) params.set('page', String(page))
  if (pageSize != null) params.set('pageSize', String(pageSize))
  if (filters.search.trim()) params.set('search', toEnglishDigits(filters.search.trim()))
  if (filters.mobile.trim()) params.set('mobile', toEnglishDigits(filters.mobile.trim()))
  if (filters.providerId) params.set('providerId', filters.providerId)
  if (filters.status) params.set('status', filters.status)
  if (filters.kind) params.set('kind', filters.kind)
  if (filters.sendType) params.set('sendType', filters.sendType)
  if (filters.source) params.set('source', filters.source)
  if (filters.hasError === 'true' || filters.hasError === 'false') params.set('hasError', filters.hasError)
  if (filters.onlyAutomatic === 'true' || filters.onlyAutomatic === 'false') params.set('onlyAutomatic', filters.onlyAutomatic)
  if (filters.from) {
    const dt = new Date(filters.from)
    if (!Number.isNaN(dt.getTime())) params.set('from', dt.toISOString())
  }
  if (filters.to) {
    const dt = new Date(filters.to)
    if (!Number.isNaN(dt.getTime())) params.set('to', dt.toISOString())
  }
  return params
}

export function SmsHistoryPage() {
  const { session } = useAdmin()
  const canManageProviders = hasPermission(session, PERMISSIONS['sms-providers'].view)
  const canExportReports = hasPermission(session, PERMISSIONS['sms-history'].exportReports)

  const [providers, setProviders] = useState([])
  const [rows, setRows] = useState({ items: [], total: 0 })
  const [filters, setFilters] = useState(EMPTY_FILTERS)
  const [debouncedSearch, setDebouncedSearch] = useState('')
  const [advancedOpen, setAdvancedOpen] = useState(false)
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(25)
  const [loading, setLoading] = useState(false)
  const [detail, setDetail] = useState(null)
  const [error, setError] = useState('')
  const [flash, setFlash] = useState('')

  useEffect(() => {
    const timer = window.setTimeout(() => {
      setDebouncedSearch(filters.search)
    }, 280)
    return () => window.clearTimeout(timer)
  }, [filters.search])

  const effectiveFilters = useMemo(
    () => ({ ...filters, search: debouncedSearch }),
    [filters, debouncedSearch],
  )

  const load = useCallback(async () => {
    setError('')
    setLoading(true)
    try {
      const params = buildQueryParams(effectiveFilters, page, pageSize)
      const data = await apiRequest(`/admin/sms/messages?${params}`, { token: session.token })
      setRows({ items: data?.items ?? [], total: data?.total ?? 0 })
    } catch (requestError) {
      setError(getReadableError(requestError))
    } finally {
      setLoading(false)
    }
  }, [session.token, page, pageSize, effectiveFilters])

  useEffect(() => {
    if (!canManageProviders) {
      setProviders([])
      return
    }
    apiRequest('/admin/sms/providers', { token: session.token }).then(setProviders).catch(() => {})
  }, [session.token, canManageProviders])

  useEffect(() => {
    if (session.token) load()
  }, [session.token, load])

  useEffect(() => {
    if (!detail) return undefined
    const onKey = (event) => {
      if (event.key === 'Escape') setDetail(null)
    }
    document.addEventListener('keydown', onKey)
    return () => document.removeEventListener('keydown', onKey)
  }, [detail])

  const updateFilter = (key, value) => {
    setFilters((prev) => ({ ...prev, [key]: value }))
    setPage(1)
  }

  const applyPreset = (preset) => {
    setFilters({ ...EMPTY_FILTERS, ...preset.patch })
    setPage(1)
  }

  const activePresetId = useMemo(() => {
    const hasExtra = Boolean(
      filters.search || filters.mobile || filters.providerId || filters.status ||
      filters.source || filters.from || filters.to,
    )
    if (hasExtra) return ''
    if (!filters.kind && !filters.sendType && !filters.hasError && !filters.onlyAutomatic) return 'all'
    if (filters.onlyAutomatic === 'true' && !filters.kind && !filters.sendType && !filters.hasError) return 'auto'
    if (filters.kind === 'Otp' && !filters.sendType && !filters.hasError && !filters.onlyAutomatic) return 'otp'
    if (filters.sendType === 'Single' && !filters.kind && !filters.hasError && !filters.onlyAutomatic) return 'single'
    if (filters.sendType === 'Bulk' && !filters.kind && !filters.hasError && !filters.onlyAutomatic) return 'bulk'
    if (filters.hasError === 'true' && !filters.kind && !filters.sendType && !filters.onlyAutomatic) return 'errors'
    return ''
  }, [filters])

  const activeFilterCount = useMemo(
    () => Object.values(filters).filter((v) => Boolean(String(v || '').trim())).length,
    [filters],
  )

  const openDetail = async (message) => {
    try {
      setDetail(await apiRequest(`/admin/sms/messages/${message.id}`, { token: session.token }))
    } catch (requestError) {
      setError(getReadableError(requestError))
    }
  }

  const refreshStatus = async (message) => {
    setError('')
    setFlash('')
    try {
      await apiRequest(`/admin/sms/messages/${message.id}/refresh-status`, { method: 'POST', token: session.token })
      setFlash('وضعیت از سرویس‌دهنده استعلام و به‌روزرسانی شد.')
      await load()
      if (detail?.id === message.id) await openDetail(message)
    } catch (requestError) {
      setError(getReadableError(requestError))
    } finally {
      setTimeout(() => setFlash(''), 6000)
    }
  }

  const exportCsv = async () => {
    if (!canExportReports) {
      setError('برای خروجی CSV به دسترسی خروجی گزارش‌های پیامک نیاز دارید.')
      return
    }
    try {
      const params = buildQueryParams(effectiveFilters, null, null)
      const response = await fetch(`${API_BASE_URL}/admin/sms/messages/export?${params}`, {
        credentials: DEFAULT_CREDENTIALS,
        headers: buildAuthHeaders(session.token),
      })
      const blob = await response.blob()
      const url = URL.createObjectURL(blob)
      const link = document.createElement('a')
      link.href = url
      link.download = 'sms-messages.csv'
      link.click()
      URL.revokeObjectURL(url)
    } catch (requestError) {
      setError(getReadableError(requestError))
    }
  }

  const totalPages = Math.max(1, Math.ceil(rows.total / pageSize))

  return (
    <div className="sms-page" dir="rtl">
      <header className="sms-page-header">
        <h1>تاریخچه و گزارش ارسال‌ها</h1>
        <p>فیلترگذاری دقیق بر اساس منبع ارسال، وضعیت، نوع، متن پیامک و بازهٔ زمانی شمسی.</p>
      </header>

      {error ? <div className="sms-error">{error}</div> : null}
      {flash ? <div className="sms-flash">{flash}</div> : null}

      {/* ── Quick Filter Presets + Compact Filter Bar ── */}
      <div className="sms-card sms-history-filter-card">
        <div className="sms-chip-group" role="group" aria-label="فیلترهای سریع تاریخچه">
          {PRESETS.map((preset) => (
            <button
              key={preset.id}
              type="button"
              className={`sms-filter-chip ${activePresetId === preset.id ? 'is-active' : ''}`}
              onClick={() => applyPreset(preset)}
            >
              {preset.label}
            </button>
          ))}
        </div>

        <div className="sms-history-toolbar">
          <input
            type="search"
            className="sms-search-input"
            placeholder="جستجو در شماره موبایل، متن پیامک، منبع یا خطا…"
            value={filters.search}
            onChange={(event) => updateFilter('search', event.target.value)}
          />

          <select
            className="sms-compact-select"
            aria-label="فیلتر منبع ارسال"
            value={filters.source}
            onChange={(event) => updateFilter('source', event.target.value)}
          >
            {SMS_SOURCE_FILTER_OPTIONS.map((opt) => (
              <option key={opt.value} value={opt.value}>{opt.label}</option>
            ))}
          </select>

          <select
            className="sms-compact-select"
            aria-label="فیلتر وضعیت"
            value={filters.status}
            onChange={(event) => updateFilter('status', event.target.value)}
          >
            <option value="">همهٔ وضعیت‌ها</option>
            {Object.entries(SMS_STATUS_LABELS).map(([value, label]) => (
              <option key={value} value={value}>{label}</option>
            ))}
          </select>

          <button
            type="button"
            className={`sms-btn sms-btn--secondary sms-btn--compact ${advancedOpen ? 'is-active' : ''}`}
            onClick={() => setAdvancedOpen((v) => !v)}
          >
            فیلتر پیشرفته
            {activeFilterCount > 0 ? (
              <span className="sms-count-pill">{toPersian(activeFilterCount)}</span>
            ) : null}
          </button>

          {activeFilterCount > 0 ? (
            <button
              type="button"
              className="sms-inline-btn sms-inline-btn--danger"
              onClick={() => {
                setFilters(EMPTY_FILTERS)
                setPage(1)
              }}
            >
              پاک کردن
            </button>
          ) : null}

          {canExportReports ? (
            <button type="button" className="sms-btn sms-btn--secondary sms-btn--compact" onClick={exportCsv}>
              خروجی CSV
            </button>
          ) : null}
        </div>

        {advancedOpen ? (
          <div className="sms-advanced-grid">
            <label>
              <span>شماره موبایل دقیق</span>
              <input
                dir="ltr"
                placeholder="0912…"
                value={filters.mobile}
                onChange={(event) => updateFilter('mobile', event.target.value)}
              />
            </label>

            <label>
              <span>نوع ارسال (تکی/گروهی/سیستمی)</span>
              <select value={filters.sendType} onChange={(event) => updateFilter('sendType', event.target.value)}>
                <option value="">همه</option>
                {Object.entries(SMS_SEND_TYPE_LABELS).map(([value, label]) => (
                  <option key={value} value={value}>{label}</option>
                ))}
              </select>
            </label>

            <label>
              <span>دسته‌بندی پیامک</span>
              <select value={filters.kind} onChange={(event) => updateFilter('kind', event.target.value)}>
                <option value="">همه</option>
                {Object.entries(SMS_KIND_LABELS).map(([value, label]) => (
                  <option key={value} value={value}>{label}</option>
                ))}
              </select>
            </label>

            <label>
              <span>سرویس‌دهنده</span>
              <select value={filters.providerId} onChange={(event) => updateFilter('providerId', event.target.value)}>
                <option value="">همه</option>
                {providers.map((provider) => (
                  <option key={provider.id} value={provider.id}>{provider.name}</option>
                ))}
              </select>
            </label>

            <label>
              <span>نتیجهٔ ارسال</span>
              <select value={filters.hasError} onChange={(event) => updateFilter('hasError', event.target.value)}>
                <option value="">همه</option>
                <option value="false">فقط موفق / تحویل‌شده</option>
                <option value="true">فقط ناموفق / خطادار</option>
              </select>
            </label>

            <label>
              <span>نوع اجرا</span>
              <select value={filters.onlyAutomatic} onChange={(event) => updateFilter('onlyAutomatic', event.target.value)}>
                <option value="">همه</option>
                <option value="true">فقط خودکار و سیستمی</option>
                <option value="false">فقط دستی و OTP</option>
              </select>
            </label>

            <label>
              <span>از تاریخ و ساعت (شمسی)</span>
              <ShamsiDateTimePicker
                value={filters.from}
                placeholder="از تاریخ و ساعت"
                onChange={(val) => updateFilter('from', val)}
              />
            </label>

            <label>
              <span>تا تاریخ و ساعت (شمسی)</span>
              <ShamsiDateTimePicker
                value={filters.to}
                placeholder="تا تاریخ و ساعت"
                onChange={(val) => updateFilter('to', val)}
              />
            </label>
          </div>
        ) : null}
      </div>

      {/* ── Results Table ── */}
      <div className="sms-card sms-table-card">
        <div className="sms-table-meta">
          <span>
            {loading ? 'در حال بارگذاری…' : `${toPersian(rows.total)} پیامک یافت شد`}
          </span>
          <label className="sms-pagesize-select">
            <span>تعداد در صفحه:</span>
            <select
              value={pageSize}
              onChange={(event) => {
                setPageSize(Number(event.target.value))
                setPage(1)
              }}
            >
              {[15, 25, 50, 100].map((size) => (
                <option key={size} value={size}>{toPersian(size)}</option>
              ))}
            </select>
          </label>
        </div>

        <div className="sms-table-scroll">
          <table className="sms-table">
            <thead>
              <tr>
                <th>گیرنده</th>
                <th>وضعیت</th>
                <th>منبع / نوع</th>
                <th>متن پیامک</th>
                <th>بخش / هزینه</th>
                <th>زمان</th>
                <th>عملیات</th>
              </tr>
            </thead>
            <tbody>
              {rows.items.map((message) => (
                <tr key={message.id}>
                  <td dir="ltr" className="sms-mono">{toPersianNumberString(message.displayMobile)}</td>
                  <td>
                    <span className={toneClass(message.status)}>
                      {SMS_STATUS_LABELS[message.status] ?? message.status}
                    </span>
                  </td>
                  <td>
                    <div className="sms-source-cell">
                      <strong>{formatSmsSourceLabel(message.requestedBy)}</strong>
                      <span>
                        {SMS_KIND_LABELS[message.kind] ?? message.kind} · {SMS_SEND_TYPE_LABELS[message.sendType] ?? message.sendType}
                      </span>
                    </div>
                  </td>
                  <td className="sms-body-cell" title={message.body}>
                    {message.body.length > 64 ? `${message.body.slice(0, 64)}…` : message.body}
                    {message.errorMessage ? (
                      <div className="sms-cell-error">{message.errorMessage}</div>
                    ) : null}
                  </td>
                  <td className="sms-compact-cell">
                    <span>{toPersian(message.segments)} بخش</span>
                    {message.cost != null ? <small>{formatToman(message.cost)}</small> : null}
                  </td>
                  <td className="sms-compact-cell">{formatSmsDateTime(message.requestedAt)}</td>
                  <td>
                    <div className="sms-cell-actions">
                      <button type="button" className="sms-inline-btn" onClick={() => openDetail(message)}>جزئیات</button>
                      <button type="button" className="sms-inline-btn" onClick={() => refreshStatus(message)}>استعلام</button>
                    </div>
                  </td>
                </tr>
              ))}
              {!rows.items.length && !loading ? (
                <tr>
                  <td colSpan={7} style={{ textAlign: 'center', color: 'var(--muted)', padding: '24px 12px' }}>
                    پیامکی با این فیلترها یافت نشد.
                  </td>
                </tr>
              ) : null}
            </tbody>
          </table>
        </div>

        <div className="sms-pagination">
          <button type="button" className="sms-inline-btn" disabled={page <= 1} onClick={() => setPage(page - 1)}>
            قبلی
          </button>
          <span>
            صفحه {toPersian(page)} از {toPersian(totalPages)} — کل {toPersian(rows.total)}
          </span>
          <button type="button" className="sms-inline-btn" disabled={page >= totalPages} onClick={() => setPage(page + 1)}>
            بعدی
          </button>
        </div>
      </div>

      {/* ── Sleek Detail Modal ── */}
      {detail ? (
        <div className="sms-modal-backdrop" role="dialog" aria-modal="true" onClick={() => setDetail(null)}>
          <div className="sms-modal" onClick={(event) => event.stopPropagation()}>
            <div className="sms-modal-head">
              <h2>جزئیات پیامک</h2>
              <button type="button" className="sms-inline-btn" onClick={() => setDetail(null)}>بستن ✕</button>
            </div>
            <div className="sms-detail-grid">
              <div><span>گیرنده</span><strong dir="ltr">{toPersianNumberString(detail.displayMobile)}</strong></div>
              <div>
                <span>وضعیت</span>
                <strong>
                  <span className={toneClass(detail.status)}>{SMS_STATUS_LABELS[detail.status] ?? detail.status}</span>
                </strong>
              </div>
              <div><span>منبع ارسال</span><strong>{formatSmsSourceLabel(detail.requestedBy)}</strong></div>
              <div><span>نوع ارسال</span><strong>{SMS_SEND_TYPE_LABELS[detail.sendType] ?? detail.sendType} ({SMS_KIND_LABELS[detail.kind] ?? detail.kind})</strong></div>
              <div><span>سرویس‌دهنده</span><strong>{detail.providerName ?? '—'}</strong></div>
              <div><span>شناسهٔ Provider</span><strong dir="ltr">{detail.providerMessageId ?? '—'}</strong></div>
              <div><span>تعداد بخش / تلاش</span><strong>{toPersian(detail.segments)} بخش · تلاش {toPersian(detail.attemptNumber + 1)}</strong></div>
              <div><span>هزینه گزارش‌شده</span><strong>{detail.cost != null ? formatToman(detail.cost) : '—'}</strong></div>
              <div><span>زمان درخواست</span><strong>{formatSmsDateTime(detail.requestedAt)}</strong></div>
              <div><span>زمان ارسال</span><strong>{formatSmsDateTime(detail.sentAt)}</strong></div>
              <div><span>آخرین تغییر وضعیت</span><strong>{formatSmsDateTime(detail.lastStatusAt)}</strong></div>
              <div><span>پاسخ Provider</span><strong>{detail.providerResponse ?? '—'}</strong></div>
            </div>
            {detail.errorMessage ? (
              <div className="sms-error" style={{ marginTop: 10 }}>{detail.errorMessage}</div>
            ) : null}
            <div className="sms-detail-body">
              <span>متن کامل پیامک</span>
              <p>{detail.body}</p>
            </div>
            <div className="sms-modal-foot">
              <button type="button" className="sms-btn sms-btn--secondary" onClick={() => refreshStatus(detail)}>
                استعلام وضعیت از سرویس‌دهنده
              </button>
              <button type="button" className="sms-btn" onClick={() => setDetail(null)}>بستن</button>
            </div>
          </div>
        </div>
      ) : null}
    </div>
  )
}
