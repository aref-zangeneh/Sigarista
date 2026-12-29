import { useCallback, useEffect, useMemo, useState } from 'react'
import { Link } from 'react-router-dom'
import { useAdmin } from '../context/AdminContext'
import { apiRequest } from '../utils/adminApi'
import { formatDateTime, toPersianNumber } from '../utils/adminFormatters'
import { hasPermission, PERMISSIONS } from '../utils/adminPermissions'
import { toEnglishDigits } from '../utils/persianDigits'
import './DiscountSecurityPage.css'

const KIND_OPTIONS = [
  { value: 'Phone', label: 'شمارهٔ تلفن', short: 'تلفن' },
  { value: 'IpAddress', label: 'آدرس IP', short: 'IP' },
]

function ShieldIcon() {
  return (
    <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
      <path d="M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z" />
      <path d="m9 12 2 2 4-4" />
    </svg>
  )
}

function RefreshIcon() {
  return (
    <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
      <path d="M21 12a9 9 0 1 1-2.64-6.36" />
      <polyline points="21 3 21 9 15 9" />
    </svg>
  )
}

function SlidersIcon() {
  return (
    <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
      <line x1="4" y1="21" x2="4" y2="14" />
      <line x1="4" y1="10" x2="4" y2="3" />
      <line x1="12" y1="21" x2="12" y2="12" />
      <line x1="12" y1="8" x2="12" y2="3" />
      <line x1="20" y1="21" x2="20" y2="16" />
      <line x1="20" y1="12" x2="20" y2="3" />
      <line x1="1" y1="14" x2="7" y2="14" />
      <line x1="9" y1="8" x2="15" y2="8" />
      <line x1="17" y1="16" x2="23" y2="16" />
    </svg>
  )
}

function LockIcon() {
  return (
    <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
      <rect x="3" y="11" width="18" height="11" rx="2" ry="2" />
      <path d="M7 11V7a5 5 0 0 1 10 0v4" />
    </svg>
  )
}

function ClockIcon() {
  return (
    <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
      <circle cx="12" cy="12" r="10" />
      <polyline points="12 6 12 12 16 14" />
    </svg>
  )
}

function AlertTriangleIcon() {
  return (
    <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
      <path d="M10.29 3.86 1.82 18a2 2 0 0 0 1.71 3h16.94a2 2 0 0 0 1.71-3L13.71 3.86a2 2 0 0 0-3.42 0z" />
      <line x1="12" y1="9" x2="12" y2="13" />
      <line x1="12" y1="17" x2="12.01" y2="17" />
    </svg>
  )
}

function CapIcon() {
  return (
    <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
      <line x1="12" y1="1" x2="12" y2="23" />
      <path d="M17 5H9.5a3.5 3.5 0 0 0 0 7h5a3.5 3.5 0 0 1 0 7H6" />
    </svg>
  )
}

function CloseIcon() {
  return (
    <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
      <line x1="18" y1="6" x2="6" y2="18" />
      <line x1="6" y1="6" x2="18" y2="18" />
    </svg>
  )
}

function EmptyShieldIcon() {
  return (
    <svg width="32" height="32" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.5" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
      <path d="M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z" />
    </svg>
  )
}

function looksLikeIp(raw) {
  if (!raw) return false
  return raw.includes('.') || raw.includes(':')
}

function isValidIpBasic(raw) {
  if (!raw) return false
  const ipv4 = /^(25[0-5]|2[0-4]\d|1?\d?\d)(\.(25[0-5]|2[0-4]\d|1?\d?\d)){3}$/
  if (ipv4.test(raw)) return true
  if (raw.includes(':') && /^[0-9a-fA-F:]+$/.test(raw)) return true
  return false
}

export function DiscountSecurityPage() {
  const { session, siteSettings, setSiteSettings, getReadableError } = useAdmin()
  const token = session?.token
  const canUpdate = hasPermission(session, PERMISSIONS.discounts.update)
  const canUpdateSettings = hasPermission(session, PERMISSIONS['site-settings']?.update)
  const canManageRateBlocks =
    hasPermission(session, PERMISSIONS.security?.manage) || canUpdate

  const [entries, setEntries] = useState([])
  const [attempts, setAttempts] = useState([])
  const [rateBlocks, setRateBlocks] = useState([])
  const [loading, setLoading] = useState(false)

  // Blacklist form state
  const [kind, setKind] = useState('Phone')
  const [value, setValue] = useState('')
  const [reason, setReason] = useState('')
  const [blacklistFilter, setBlacklistFilter] = useState('all')

  // Attempts filter state (separate input vs applied filter so we don't spam API per keystroke)
  const [identifierInput, setIdentifierInput] = useState('')
  const [appliedIdentifier, setAppliedIdentifier] = useState('')
  const [attemptResultFilter, setAttemptResultFilter] = useState('all')

  // Inline threshold editor state
  const [settingsOpen, setSettingsOpen] = useState(false)
  const [savingSettings, setSavingSettings] = useState(false)
  const [settingsDraft, setSettingsDraft] = useState({
    discountAbuseProtectionEnabled: true,
    discountMaxFailedAttempts: 5,
    discountLockoutMinutes: 15,
    discountDailyCapPerCustomer: 0,
  })

  const [busyKey, setBusyKey] = useState('')
  const [error, setError] = useState('')
  const [message, setMessage] = useState('')

  const protectionEnabled = siteSettings?.discountAbuseProtectionEnabled !== false
  const maxFailedAttempts = siteSettings?.discountMaxFailedAttempts ?? 5
  const lockoutMinutes = siteSettings?.discountLockoutMinutes ?? 15
  const dailyCap = siteSettings?.discountDailyCapPerCustomer ?? 0

  useEffect(() => {
    setSettingsDraft({
      discountAbuseProtectionEnabled: siteSettings?.discountAbuseProtectionEnabled !== false,
      discountMaxFailedAttempts: Number(siteSettings?.discountMaxFailedAttempts ?? 5),
      discountLockoutMinutes: Number(siteSettings?.discountLockoutMinutes ?? 15),
      discountDailyCapPerCustomer: Number(siteSettings?.discountDailyCapPerCustomer ?? 0),
    })
  }, [
    siteSettings?.discountAbuseProtectionEnabled,
    siteSettings?.discountMaxFailedAttempts,
    siteSettings?.discountLockoutMinutes,
    siteSettings?.discountDailyCapPerCustomer,
  ])

  const loadEntries = useCallback(async () => {
    if (!token) return
    try {
      const data = await apiRequest('/admin/discount-security/blacklist', { token })
      setEntries(Array.isArray(data) ? data : [])
    } catch (requestError) {
      setError(getReadableError(requestError))
    }
  }, [getReadableError, token])

  const loadAttempts = useCallback(
    async (filterValue = appliedIdentifier) => {
      if (!token) return
      try {
        const trimmed = toEnglishDigits(filterValue || '').trim()
        const query = trimmed ? `?identifier=${encodeURIComponent(trimmed)}` : ''
        const data = await apiRequest(`/admin/discount-security/attempts${query}`, { token })
        setAttempts(Array.isArray(data) ? data : [])
      } catch (requestError) {
        setError(getReadableError(requestError))
      }
    },
    [appliedIdentifier, getReadableError, token],
  )

  const loadRateBlocks = useCallback(async () => {
    if (!token) return
    try {
      const data = await apiRequest('/admin/security/rate-limit-blocks', { token })
      setRateBlocks(Array.isArray(data) ? data : [])
    } catch {
      // Non-fatal if caller doesn't hold security.view
    }
  }, [token])

  const refreshAll = useCallback(async () => {
    if (!token) return
    setLoading(true)
    setError('')
    try {
      await Promise.all([loadEntries(), loadAttempts(appliedIdentifier), loadRateBlocks()])
    } finally {
      setLoading(false)
    }
  }, [appliedIdentifier, loadAttempts, loadEntries, loadRateBlocks, token])

  useEffect(() => {
    loadEntries()
  }, [loadEntries])

  useEffect(() => {
    loadAttempts(appliedIdentifier)
  }, [appliedIdentifier, loadAttempts])

  useEffect(() => {
    loadRateBlocks()
  }, [loadRateBlocks])

  const unblockRateLimit = async (block) => {
    if (!canManageRateBlocks || !token || busyKey) return
    setBusyKey(`unblock-rl-${block.id}`)
    setError('')
    setMessage('')
    try {
      await apiRequest(`/admin/security/rate-limit-blocks/${block.id}/unblock`, {
        method: 'POST',
        token,
      })
      await loadRateBlocks()
      setMessage(`مسدودیت «${block.subjectLabel}» برداشته شد و شمارنده تخلفات صفر شد.`)
    } catch (requestError) {
      setError(getReadableError(requestError))
    } finally {
      setBusyKey('')
    }
  }

  const deleteRateLimit = async (block) => {
    if (!canManageRateBlocks || !token || busyKey) return
    if (!window.confirm(`آیا رکورد مسدودیت «${block.subjectLabel}» حذف شود؟`)) return
    setBusyKey(`del-rl-${block.id}`)
    setError('')
    setMessage('')
    try {
      await apiRequest(`/admin/security/rate-limit-blocks/${block.id}`, {
        method: 'DELETE',
        token,
      })
      await loadRateBlocks()
      setMessage('رکورد مسدودیت حذف شد.')
    } catch (requestError) {
      setError(getReadableError(requestError))
    } finally {
      setBusyKey('')
    }
  }

  const activeBlacklistSet = useMemo(() => {
    const phones = new Set()
    const ips = new Set()
    for (const entry of entries) {
      if (!entry.isActive) continue
      if (entry.kind === 'IpAddress') ips.add(String(entry.value).toLowerCase())
      else phones.add(String(entry.value))
    }
    return { phones, ips }
  }, [entries])

  const filteredEntries = useMemo(() => {
    if (blacklistFilter === 'active') return entries.filter((entry) => entry.isActive)
    if (blacklistFilter === 'inactive') return entries.filter((entry) => !entry.isActive)
    return entries
  }, [blacklistFilter, entries])

  const attemptStats = useMemo(() => {
    let failed = 0
    let succeeded = 0
    for (const item of attempts) {
      if (item.succeeded) succeeded += 1
      else failed += 1
    }
    return { total: attempts.length, failed, succeeded }
  }, [attempts])

  const filteredAttempts = useMemo(() => {
    if (attemptResultFilter === 'failed') return attempts.filter((item) => !item.succeeded)
    if (attemptResultFilter === 'succeeded') return attempts.filter((item) => item.succeeded)
    return attempts
  }, [attemptResultFilter, attempts])

  const handleSaveSettings = async (event) => {
    event.preventDefault()
    if (!canUpdateSettings || !token || savingSettings) return

    const payload = {
      discountAbuseProtectionEnabled: Boolean(settingsDraft.discountAbuseProtectionEnabled),
      discountMaxFailedAttempts: Math.max(1, Math.floor(Number(settingsDraft.discountMaxFailedAttempts) || 1)),
      discountLockoutMinutes: Math.max(1, Math.floor(Number(settingsDraft.discountLockoutMinutes) || 1)),
      discountDailyCapPerCustomer: Math.max(0, Number(settingsDraft.discountDailyCapPerCustomer) || 0),
    }

    setSavingSettings(true)
    setError('')
    setMessage('')
    try {
      await apiRequest('/admin/site-settings/section', {
        method: 'PATCH',
        token,
        body: payload,
      })
      if (typeof setSiteSettings === 'function') {
        setSiteSettings((prev) => ({ ...(prev || {}), ...payload }))
      }
      setMessage('تنظیمات محافظت از تخفیف‌ها ذخیره شد و بلافاصله اعمال می‌شود.')
      setSettingsOpen(false)
    } catch (requestError) {
      setError(getReadableError(requestError))
    } finally {
      setSavingSettings(false)
    }
  }

  const addEntry = async (event) => {
    event?.preventDefault?.()
    if (!canUpdate) {
      setError('برای مدیریت لیست سیاه به دسترسی ویرایش تخفیف‌ها نیاز دارید.')
      return
    }
    if (!token || busyKey) return

    const raw = toEnglishDigits(value).trim()
    if (!raw) {
      setError(kind === 'Phone' ? 'شمارهٔ تلفن را وارد کنید.' : 'آدرس IP را وارد کنید.')
      return
    }

    if (kind === 'Phone') {
      const digits = raw.replace(/\D/g, '')
      if (!digits) {
        setError('شمارهٔ تلفن باید شامل ارقام معتبر باشد.')
        return
      }
    } else if (!isValidIpBasic(raw)) {
      setError('فرمت آدرس IP معتبر نیست. نمونه: 203.0.113.10')
      return
    }

    setBusyKey('add-entry')
    setError('')
    setMessage('')
    try {
      await apiRequest('/admin/discount-security/blacklist', {
        method: 'POST',
        token,
        body: { kind, value: raw, reason: reason.trim() || null },
      })
      setValue('')
      setReason('')
      await loadEntries()
      setMessage('ورودی به لیست سیاه اضافه شد و از همین لحظه اعمال می‌شود.')
    } catch (requestError) {
      setError(getReadableError(requestError))
    } finally {
      setBusyKey('')
    }
  }

  const quickBlockFromAttempt = async (attempt) => {
    if (!canUpdate || !token || busyKey) return
    const target = String(attempt.identifier || '').trim()
    if (!target || target === 'unknown') {
      setError('این رکورد شناسهٔ معتبری برای مسدودسازی ندارد.')
      return
    }
    const targetKind = looksLikeIp(target) ? 'IpAddress' : 'Phone'
    if (targetKind === 'IpAddress' && !isValidIpBasic(target)) {
      setError('آدرس IP این رکورد معتبر نیست.')
      return
    }
    const confirmed = window.confirm(
      `آیا ${targetKind === 'Phone' ? 'شمارهٔ' : 'آدرس IP'} «${target}» به لیست سیاه اضافه شود؟`,
    )
    if (!confirmed) return

    setBusyKey(`block-${attempt.id}`)
    setError('')
    setMessage('')
    try {
      await apiRequest('/admin/discount-security/blacklist', {
        method: 'POST',
        token,
        body: {
          kind: targetKind,
          value: target,
          reason: 'مسدودسازی سریع از تاریخچهٔ تلاش‌های کد تخفیف',
        },
      })
      await loadEntries()
      setMessage(`«${target}» با موفقیت به لیست سیاه اضافه شد.`)
    } catch (requestError) {
      setError(getReadableError(requestError))
    } finally {
      setBusyKey('')
    }
  }

  const toggleEntry = async (entry) => {
    if (!canUpdate) {
      setError('برای تغییر وضعیت لیست سیاه به دسترسی ویرایش تخفیف‌ها نیاز دارید.')
      return
    }
    if (!token || busyKey) return
    setBusyKey(`toggle-${entry.id}`)
    setError('')
    setMessage('')
    try {
      await apiRequest(`/admin/discount-security/blacklist/${entry.id}/active`, {
        method: 'PATCH',
        token,
        body: { isActive: !entry.isActive },
      })
      await loadEntries()
      setMessage(
        !entry.isActive
          ? `مسدودسازی «${entry.value}» دوباره فعال شد.`
          : `مسدودسازی «${entry.value}» موقتاً غیرفعال شد.`,
      )
    } catch (requestError) {
      setError(getReadableError(requestError))
    } finally {
      setBusyKey('')
    }
  }

  const deleteEntry = async (entry) => {
    if (!canUpdate) {
      setError('برای حذف از لیست سیاه به دسترسی ویرایش تخفیف‌ها نیاز دارید.')
      return
    }
    if (!token || busyKey) return
    const confirmed = window.confirm(`آیا «${entry.value}» به‌طور کامل از لیست سیاه حذف شود؟`)
    if (!confirmed) return

    setBusyKey(`delete-${entry.id}`)
    setError('')
    setMessage('')
    try {
      await apiRequest(`/admin/discount-security/blacklist/${entry.id}`, { method: 'DELETE', token })
      await loadEntries()
      setMessage('ورودی از لیست سیاه حذف شد.')
    } catch (requestError) {
      setError(getReadableError(requestError))
    } finally {
      setBusyKey('')
    }
  }

  const handleFilterSubmit = (event) => {
    event.preventDefault()
    const normalized = toEnglishDigits(identifierInput).trim()
    setError('')
    if (normalized === appliedIdentifier) {
      loadAttempts(normalized)
    } else {
      setAppliedIdentifier(normalized)
    }
  }

  const handleResetFilter = () => {
    setIdentifierInput('')
    setAppliedIdentifier('')
    setError('')
  }

  const clearAttemptsFor = async (targetIdentifier, busyId) => {
    if (!canUpdate) {
      setError('برای پاک کردن تلاش‌ها به دسترسی ویرایش تخفیف‌ها نیاز دارید.')
      return
    }
    if (!token || busyKey) return

    const trimmed = toEnglishDigits(targetIdentifier || '').trim()
    const confirmed = trimmed
      ? window.confirm(`تلاش‌های ثبت‌شده برای «${trimmed}» پاک شده و قفل موقت برداشته می‌شود. ادامه می‌دهید؟`)
      : window.confirm('هشدار: همهٔ تاریخچهٔ تلاش‌های کد تخفیف پاک می‌شود. آیا مطمئن هستید؟')
    if (!confirmed) return

    setBusyKey(busyId)
    setError('')
    setMessage('')
    try {
      const result = await apiRequest(
        `/admin/discount-security/attempts${trimmed ? `?identifier=${encodeURIComponent(trimmed)}` : ''}`,
        { method: 'DELETE', token },
      )
      await loadAttempts(appliedIdentifier)
      setMessage(`${toPersianNumber(result?.removed ?? 0)} رکورد تلاش پاک شد و قفل موقت برداشته می‌شود.`)
    } catch (requestError) {
      setError(getReadableError(requestError))
    } finally {
      setBusyKey('')
    }
  }

  const isAttemptBlacklisted = (attempt) => {
    const id = String(attempt.identifier || '').toLowerCase()
    const ip = String(attempt.ipAddress || '').toLowerCase()
    if (id && (activeBlacklistSet.phones.has(id) || activeBlacklistSet.ips.has(id))) {
      return true
    }
    if (ip && activeBlacklistSet.ips.has(ip)) {
      return true
    }
    return false
  }

  const activeBlacklistCount = entries.filter((entry) => entry.isActive).length

  return (
    <section className="ds-page">
      {/* Top Bar */}
      <header className="ds-top-bar">
        <div className="ds-page-title">
          <span className="ds-page-icon">
            <ShieldIcon />
          </span>
          <div>
            <h2>امنیت تخفیف‌ها</h2>
            <p className="ds-page-subtitle">
              مدیریت لیست سیاه شماره و IP، بررسی تلاش‌های ناموفق و رفع قفل موقت کاربران
            </p>
          </div>
        </div>
        <div className="ds-top-actions">
          {canUpdateSettings ? (
            <button
              type="button"
              className={`ds-btn ${settingsOpen ? 'is-active' : ''}`}
              onClick={() => setSettingsOpen((open) => !open)}
            >
              <SlidersIcon />
              <span>تنظیمات محافظت</span>
            </button>
          ) : (
            <Link to="/admin/site-settings" className="ds-btn">
              <SlidersIcon />
              <span>تنظیمات سایت</span>
            </Link>
          )}
          <button type="button" className="ds-btn" onClick={refreshAll} disabled={loading}>
            <RefreshIcon />
            <span>{loading ? 'در حال بروزرسانی...' : 'بروزرسانی'}</span>
          </button>
        </div>
      </header>

      {/* Alerts */}
      {error ? (
        <div className="ds-alert ds-alert-error" role="alert">
          <span>{error}</span>
          <button type="button" className="ds-alert-close" onClick={() => setError('')} aria-label="بستن">
            <CloseIcon />
          </button>
        </div>
      ) : null}
      {message ? (
        <div className="ds-alert ds-alert-success" role="status">
          <span>{message}</span>
          <button type="button" className="ds-alert-close" onClick={() => setMessage('')} aria-label="بستن">
            <CloseIcon />
          </button>
        </div>
      ) : null}

      {/* 4 Summary KPI Cards */}
      <section className="ds-kpi-grid" aria-label="خلاصه وضعیت محافظت">
        <div className="ds-kpi-card">
          <span className={`ds-kpi-icon ${protectionEnabled ? 'ds-kpi-icon--ok' : 'ds-kpi-icon--bad'}`}>
            <ShieldIcon />
          </span>
          <div className="ds-kpi-body">
            <span className="ds-kpi-label">وضعیت محافظت</span>
            <strong className="ds-kpi-value">{protectionEnabled ? 'فعال' : 'غیرفعال'}</strong>
          </div>
        </div>
        <div className="ds-kpi-card">
          <span className="ds-kpi-icon ds-kpi-icon--warn">
            <AlertTriangleIcon />
          </span>
          <div className="ds-kpi-body">
            <span className="ds-kpi-label">حداکثر تلاش ناموفق</span>
            <strong className="ds-kpi-value">{toPersianNumber(maxFailedAttempts)} تلاش</strong>
          </div>
        </div>
        <div className="ds-kpi-card">
          <span className="ds-kpi-icon ds-kpi-icon--info">
            <ClockIcon />
          </span>
          <div className="ds-kpi-body">
            <span className="ds-kpi-label">مدت قفل موقت</span>
            <strong className="ds-kpi-value">{toPersianNumber(lockoutMinutes)} دقیقه</strong>
          </div>
        </div>
        <div className="ds-kpi-card">
          <span className="ds-kpi-icon ds-kpi-icon--accent">
            <CapIcon />
          </span>
          <div className="ds-kpi-body">
            <span className="ds-kpi-label">سقف تخفیف روزانه</span>
            <strong className="ds-kpi-value">
              {Number(dailyCap) > 0
                ? `${Number(dailyCap).toLocaleString('fa-IR')} تومان`
                : 'نامحدود'}
            </strong>
          </div>
        </div>
      </section>

      {/* Collapsible Inline Threshold Settings */}
      {settingsOpen && canUpdateSettings ? (
        <section className="ds-card">
          <div className="ds-card-head">
            <div>
              <h3>تنظیمات آستانه و قفل خودکار</h3>
              <p>تغییرات مستقیماً در تنظیمات سایت ذخیره شده و بدون نیاز به راه‌اندازی مجدد اعمال می‌شوند.</p>
            </div>
            <Link to="/admin/site-settings" className="ds-btn ds-btn-sm">
              باز کردن در تنظیمات سایت
            </Link>
          </div>
          <form onSubmit={handleSaveSettings}>
            <div className="ds-settings-grid">
              <div className="ds-field">
                <span>وضعیت</span>
                <label className="ds-toggle-row">
                  <input
                    type="checkbox"
                    checked={settingsDraft.discountAbuseProtectionEnabled}
                    onChange={(event) =>
                      setSettingsDraft((prev) => ({
                        ...prev,
                        discountAbuseProtectionEnabled: event.target.checked,
                      }))
                    }
                  />
                  <span>{settingsDraft.discountAbuseProtectionEnabled ? 'محافظت فعال است' : 'محافظت غیرفعال'}</span>
                </label>
              </div>
              <label className="ds-field">
                <span>حداکثر تلاش ناموفق</span>
                <input
                  type="number"
                  min="1"
                  max="100"
                  className="ds-input"
                  dir="ltr"
                  value={settingsDraft.discountMaxFailedAttempts}
                  onChange={(event) =>
                    setSettingsDraft((prev) => ({
                      ...prev,
                      discountMaxFailedAttempts: event.target.value,
                    }))
                  }
                />
              </label>
              <label className="ds-field">
                <span>مدت قفل موقت (دقیقه)</span>
                <input
                  type="number"
                  min="1"
                  max="1440"
                  className="ds-input"
                  dir="ltr"
                  value={settingsDraft.discountLockoutMinutes}
                  onChange={(event) =>
                    setSettingsDraft((prev) => ({
                      ...prev,
                      discountLockoutMinutes: event.target.value,
                    }))
                  }
                />
              </label>
              <label className="ds-field">
                <span>سقف روزانه هر کاربر (تومان، ۰ = نامحدود)</span>
                <input
                  type="number"
                  min="0"
                  step="1000"
                  className="ds-input"
                  dir="ltr"
                  value={settingsDraft.discountDailyCapPerCustomer}
                  onChange={(event) =>
                    setSettingsDraft((prev) => ({
                      ...prev,
                      discountDailyCapPerCustomer: event.target.value,
                    }))
                  }
                />
              </label>
            </div>
            <div className="ds-settings-footer">
              <button type="button" className="ds-btn" onClick={() => setSettingsOpen(false)}>
                انصراف
              </button>
              <button type="submit" className="ds-btn ds-btn-primary" disabled={savingSettings}>
                {savingSettings ? 'در حال ذخیره...' : 'ذخیره تنظیمات'}
              </button>
            </div>
          </form>
        </section>
      ) : null}

      {/* Blacklist Section */}
      <section className="ds-card">
        <div className="ds-card-head">
          <div>
            <div className="ds-card-title-row">
              <h3>لیست سیاه شماره و IP</h3>
              <span className="ds-count-badge">{toPersianNumber(activeBlacklistCount)} فعال</span>
            </div>
            <p>شماره‌ها و آدرس‌های IP مسدودشده اجازهٔ استفاده از هیچ کد تخفیفی را ندارند.</p>
          </div>
          <div className="ds-segmented" role="tablist" aria-label="فیلتر وضعیت لیست سیاه">
            <button
              type="button"
              role="tab"
              aria-selected={blacklistFilter === 'all'}
              className={`ds-seg-btn ${blacklistFilter === 'all' ? 'is-active' : ''}`}
              onClick={() => setBlacklistFilter('all')}
            >
              همه ({toPersianNumber(entries.length)})
            </button>
            <button
              type="button"
              role="tab"
              aria-selected={blacklistFilter === 'active'}
              className={`ds-seg-btn ${blacklistFilter === 'active' ? 'is-active' : ''}`}
              onClick={() => setBlacklistFilter('active')}
            >
              فعال ({toPersianNumber(activeBlacklistCount)})
            </button>
            <button
              type="button"
              role="tab"
              aria-selected={blacklistFilter === 'inactive'}
              className={`ds-seg-btn ${blacklistFilter === 'inactive' ? 'is-active' : ''}`}
              onClick={() => setBlacklistFilter('inactive')}
            >
              غیرفعال ({toPersianNumber(entries.length - activeBlacklistCount)})
            </button>
          </div>
        </div>

        {canUpdate ? (
          <form className="ds-add-form" onSubmit={addEntry}>
            <div className="ds-field">
              <span>نوع مسدودسازی</span>
              <div className="ds-segmented" role="group" aria-label="انتخاب نوع ورودی">
                {KIND_OPTIONS.map((option) => (
                  <button
                    key={option.value}
                    type="button"
                    className={`ds-seg-btn ${kind === option.value ? 'is-active' : ''}`}
                    onClick={() => setKind(option.value)}
                  >
                    {option.label}
                  </button>
                ))}
              </div>
            </div>
            <label className="ds-field">
              <span>{kind === 'Phone' ? 'شمارهٔ تلفن' : 'آدرس IP'}</span>
              <input
                className="ds-input"
                dir="ltr"
                value={value}
                placeholder={kind === 'Phone' ? '09120000000' : '203.0.113.10'}
                onChange={(event) => setValue(event.target.value)}
              />
            </label>
            <label className="ds-field">
              <span>دلیل (اختیاری)</span>
              <input
                className="ds-input"
                value={reason}
                placeholder="مثلاً: تلاش مکرر برای حدس کد"
                onChange={(event) => setReason(event.target.value)}
              />
            </label>
            <button type="submit" className="ds-btn ds-btn-primary" disabled={busyKey === 'add-entry'}>
              {busyKey === 'add-entry' ? 'در حال ثبت...' : 'افزودن به لیست سیاه'}
            </button>
          </form>
        ) : (
          <p className="ds-readonly-note">
            <LockIcon />
            <span>حالت فقط مشاهده — مدیریت لیست سیاه نیازمند دسترسی ویرایش تخفیف‌ها است.</span>
          </p>
        )}

        {filteredEntries.length === 0 ? (
          <div className="ds-empty">
            <EmptyShieldIcon />
            <span>{entries.length === 0 ? 'لیست سیاه خالی است.' : 'موردی با این فیلتر پیدا نشد.'}</span>
          </div>
        ) : (
          <>
            {/* Desktop / Tablet table */}
            <div className="ds-table-wrap">
              <table className="ds-table">
                <thead>
                  <tr>
                    <th>نوع</th>
                    <th>مقدار</th>
                    <th>دلیل</th>
                    <th>وضعیت</th>
                    <th>تاریخ ثبت</th>
                    <th>عملیات</th>
                  </tr>
                </thead>
                <tbody>
                  {filteredEntries.map((entry) => {
                    const isIp = entry.kind === 'IpAddress'
                    const kindLabel = KIND_OPTIONS.find((option) => option.value === entry.kind)?.short ?? entry.kind
                    const isToggling = busyKey === `toggle-${entry.id}`
                    const isDeleting = busyKey === `delete-${entry.id}`
                    return (
                      <tr key={entry.id}>
                        <td>
                          <span className={`ds-pill ${isIp ? 'ds-pill--ip' : 'ds-pill--phone'}`}>
                            {kindLabel}
                          </span>
                        </td>
                        <td>
                          <span className="ds-mono">{entry.value}</span>
                        </td>
                        <td>{entry.reason || '—'}</td>
                        <td>
                          <span className={`ds-pill ${entry.isActive ? 'ds-pill--blocked' : 'ds-pill--muted'}`}>
                            <span className="ds-pill-dot" />
                            {entry.isActive ? 'مسدود (فعال)' : 'غیرفعال'}
                          </span>
                        </td>
                        <td>{formatDateTime(entry.createdAt)}</td>
                        <td>
                          {canUpdate ? (
                            <div className="ds-row-actions">
                              <button
                                type="button"
                                className={`ds-btn ds-btn-sm ${entry.isActive ? '' : 'ds-btn-ok'}`}
                                disabled={Boolean(busyKey)}
                                onClick={() => toggleEntry(entry)}
                              >
                                {isToggling ? '...' : entry.isActive ? 'غیرفعال' : 'فعال'}
                              </button>
                              <button
                                type="button"
                                className="ds-btn ds-btn-sm ds-btn-danger"
                                disabled={Boolean(busyKey)}
                                onClick={() => deleteEntry(entry)}
                              >
                                {isDeleting ? '...' : 'حذف'}
                              </button>
                            </div>
                          ) : (
                            <span className="table-subtext">—</span>
                          )}
                        </td>
                      </tr>
                    )
                  })}
                </tbody>
              </table>
            </div>

            {/* Mobile stacked cards */}
            <div className="ds-mobile-list">
              {filteredEntries.map((entry) => {
                const isIp = entry.kind === 'IpAddress'
                const kindLabel = KIND_OPTIONS.find((option) => option.value === entry.kind)?.short ?? entry.kind
                return (
                  <div className="ds-mobile-card" key={entry.id}>
                    <div className="ds-mobile-card-head">
                      <span className="ds-mono">{entry.value}</span>
                      <span className={`ds-pill ${entry.isActive ? 'ds-pill--blocked' : 'ds-pill--muted'}`}>
                        <span className="ds-pill-dot" />
                        {entry.isActive ? 'مسدود' : 'غیرفعال'}
                      </span>
                    </div>
                    <div className="ds-mobile-card-meta">
                      <div className="ds-mobile-meta-row">
                        <span>نوع</span>
                        <span className={`ds-pill ${isIp ? 'ds-pill--ip' : 'ds-pill--phone'}`}>{kindLabel}</span>
                      </div>
                      <div className="ds-mobile-meta-row">
                        <span>دلیل</span>
                        <span>{entry.reason || '—'}</span>
                      </div>
                      <div className="ds-mobile-meta-row">
                        <span>تاریخ ثبت</span>
                        <span>{formatDateTime(entry.createdAt)}</span>
                      </div>
                    </div>
                    {canUpdate ? (
                      <div className="ds-mobile-card-actions">
                        <button
                          type="button"
                          className={`ds-btn ds-btn-sm ${entry.isActive ? '' : 'ds-btn-ok'}`}
                          disabled={Boolean(busyKey)}
                          onClick={() => toggleEntry(entry)}
                        >
                          {entry.isActive ? 'غیرفعال کردن' : 'فعال کردن'}
                        </button>
                        <button
                          type="button"
                          className="ds-btn ds-btn-sm ds-btn-danger"
                          disabled={Boolean(busyKey)}
                          onClick={() => deleteEntry(entry)}
                        >
                          حذف
                        </button>
                      </div>
                    ) : null}
                  </div>
                )
              })}
            </div>
          </>
        )}
      </section>

      {/* Attempts Log Section */}
      <section className="ds-card">
        <div className="ds-card-head">
          <div>
            <div className="ds-card-title-row">
              <h3>تاریخچهٔ تلاش‌های کد تخفیف</h3>
              <span className="ds-count-badge">{toPersianNumber(attemptStats.total)}</span>
            </div>
            <p>تلاش‌های ناموفق در بازهٔ قفل، موجب قفل موقت می‌شوند. می‌توانید برای هر شناسه قفل را بردارید یا آن را مسدود کنید.</p>
          </div>
          {canUpdate && attempts.length > 0 ? (
            <button
              type="button"
              className="ds-btn ds-btn-sm ds-btn-danger"
              disabled={Boolean(busyKey)}
              onClick={() => clearAttemptsFor(appliedIdentifier, 'clear-attempts')}
            >
              {busyKey === 'clear-attempts'
                ? 'در حال پاک‌سازی...'
                : appliedIdentifier
                  ? `پاک کردن تلاش‌های ${appliedIdentifier}`
                  : 'پاک کردن همهٔ تلاش‌ها'}
            </button>
          ) : null}
        </div>

        <div className="ds-filter-bar">
          <form className="ds-search-form" onSubmit={handleFilterSubmit}>
            <input
              className="ds-input"
              dir="ltr"
              value={identifierInput}
              placeholder="شماره یا IP (مثلاً 09120000000)"
              onChange={(event) => setIdentifierInput(event.target.value)}
            />
            <button type="submit" className="ds-btn ds-btn-primary">
              جستجو
            </button>
            {appliedIdentifier || identifierInput ? (
              <button type="button" className="ds-btn" onClick={handleResetFilter}>
                حذف فیلتر
              </button>
            ) : null}
          </form>

          <div className="ds-segmented" role="tablist" aria-label="فیلتر نتیجه تلاش‌ها">
            <button
              type="button"
              role="tab"
              aria-selected={attemptResultFilter === 'all'}
              className={`ds-seg-btn ${attemptResultFilter === 'all' ? 'is-active' : ''}`}
              onClick={() => setAttemptResultFilter('all')}
            >
              همه ({toPersianNumber(attemptStats.total)})
            </button>
            <button
              type="button"
              role="tab"
              aria-selected={attemptResultFilter === 'failed'}
              className={`ds-seg-btn ${attemptResultFilter === 'failed' ? 'is-active' : ''}`}
              onClick={() => setAttemptResultFilter('failed')}
            >
              ناموفق ({toPersianNumber(attemptStats.failed)})
            </button>
            <button
              type="button"
              role="tab"
              aria-selected={attemptResultFilter === 'succeeded'}
              className={`ds-seg-btn ${attemptResultFilter === 'succeeded' ? 'is-active' : ''}`}
              onClick={() => setAttemptResultFilter('succeeded')}
            >
              موفق ({toPersianNumber(attemptStats.succeeded)})
            </button>
          </div>
        </div>

        {filteredAttempts.length === 0 ? (
          <div className="ds-empty">
            <EmptyShieldIcon />
            <span>{attempts.length === 0 ? 'تلاشی ثبت نشده است.' : 'تلاشی با این فیلتر پیدا نشد.'}</span>
          </div>
        ) : (
          <>
            {/* Desktop / Tablet table */}
            <div className="ds-table-wrap">
              <table className="ds-table">
                <thead>
                  <tr>
                    <th>شناسه</th>
                    <th>کد واردشده</th>
                    <th>نتیجه</th>
                    <th>IP</th>
                    <th>زمان</th>
                    {canUpdate ? <th>عملیات</th> : null}
                  </tr>
                </thead>
                <tbody>
                  {filteredAttempts.map((attempt) => {
                    const blacklisted = isAttemptBlacklisted(attempt)
                    const canBlockTarget = attempt.identifier && attempt.identifier !== 'unknown' && !blacklisted
                    return (
                      <tr key={attempt.id}>
                        <td>
                          <div className="ds-id-cell">
                            <span className="ds-mono">{attempt.identifier}</span>
                            {blacklisted ? (
                              <span className="ds-pill ds-pill--blocked">در لیست سیاه</span>
                            ) : null}
                          </div>
                        </td>
                        <td>
                          {attempt.code ? <span className="ds-code-chip">{attempt.code}</span> : '—'}
                        </td>
                        <td>
                          <span className={`ds-pill ${attempt.succeeded ? 'ds-pill--ok' : 'ds-pill--bad'}`}>
                            <span className="ds-pill-dot" />
                            {attempt.succeeded ? 'موفق' : 'ناموفق'}
                          </span>
                        </td>
                        <td>
                          {attempt.ipAddress ? <span className="ds-mono">{attempt.ipAddress}</span> : '—'}
                        </td>
                        <td>{formatDateTime(attempt.attemptedAt)}</td>
                        {canUpdate ? (
                          <td>
                            <div className="ds-row-actions">
                              {canBlockTarget ? (
                                <button
                                  type="button"
                                  className="ds-btn ds-btn-sm ds-btn-danger"
                                  disabled={Boolean(busyKey)}
                                  onClick={() => quickBlockFromAttempt(attempt)}
                                >
                                  مسدود کردن
                                </button>
                              ) : null}
                              <button
                                type="button"
                                className="ds-btn ds-btn-sm"
                                disabled={Boolean(busyKey)}
                                onClick={() => clearAttemptsFor(attempt.identifier, `unlock-${attempt.id}`)}
                              >
                                رفع قفل
                              </button>
                            </div>
                          </td>
                        ) : null}
                      </tr>
                    )
                  })}
                </tbody>
              </table>
            </div>

            {/* Mobile stacked cards */}
            <div className="ds-mobile-list">
              {filteredAttempts.map((attempt) => {
                const blacklisted = isAttemptBlacklisted(attempt)
                const canBlockTarget = attempt.identifier && attempt.identifier !== 'unknown' && !blacklisted
                return (
                  <div className="ds-mobile-card" key={attempt.id}>
                    <div className="ds-mobile-card-head">
                      <div className="ds-id-cell">
                        <span className="ds-mono">{attempt.identifier}</span>
                        {blacklisted ? <span className="ds-pill ds-pill--blocked">مسدود</span> : null}
                      </div>
                      <span className={`ds-pill ${attempt.succeeded ? 'ds-pill--ok' : 'ds-pill--bad'}`}>
                        <span className="ds-pill-dot" />
                        {attempt.succeeded ? 'موفق' : 'ناموفق'}
                      </span>
                    </div>
                    <div className="ds-mobile-card-meta">
                      <div className="ds-mobile-meta-row">
                        <span>کد</span>
                        {attempt.code ? <span className="ds-code-chip">{attempt.code}</span> : <span>—</span>}
                      </div>
                      <div className="ds-mobile-meta-row">
                        <span>IP</span>
                        <span className="ds-mono">{attempt.ipAddress || '—'}</span>
                      </div>
                      <div className="ds-mobile-meta-row">
                        <span>زمان</span>
                        <span>{formatDateTime(attempt.attemptedAt)}</span>
                      </div>
                    </div>
                    {canUpdate ? (
                      <div className="ds-mobile-card-actions">
                        {canBlockTarget ? (
                          <button
                            type="button"
                            className="ds-btn ds-btn-sm ds-btn-danger"
                            disabled={Boolean(busyKey)}
                            onClick={() => quickBlockFromAttempt(attempt)}
                          >
                            مسدود کردن
                          </button>
                        ) : null}
                        <button
                          type="button"
                          className="ds-btn ds-btn-sm"
                          disabled={Boolean(busyKey)}
                          onClick={() => clearAttemptsFor(attempt.identifier, `unlock-${attempt.id}`)}
                        >
                          رفع قفل
                        </button>
                      </div>
                    ) : null}
                  </div>
                )
              })}
            </div>
          </>
        )}
      </section>

      {/* Progressive Rate-Limit Blocks Section */}
      <section className="ds-card">
        <div className="ds-card-head">
          <div>
            <div className="ds-card-title-row">
              <h3>مسدودیت پلکانی Rate Limit (ضد اسپم و حملات خودکار)</h3>
              <span className="ds-count-badge">
                {toPersianNumber(rateBlocks.filter((b) => b.isCurrentlyBlocked).length)} مسدود فعال
              </span>
            </div>
            <p>
              درخواست‌های بیش از حد مجاز به‌صورت خودکار و پلکانی مسدود می‌شوند؛ برای دسترسی‌های ادمین تفکیک بر اساس کاربر است تا کارکنان روی وای‌فای مشترک دچار اختلال نشوند.
            </p>
          </div>
        </div>

        <div className="ds-ladder-bar" aria-label="مراحل مسدودیت پلکانی">
          <span>مراحل تشدید خودکار:</span>
          <span className="ds-ladder-step">۱. ۲ دقیقه</span>
          <span>←</span>
          <span className="ds-ladder-step">۲. ۵ دقیقه</span>
          <span>←</span>
          <span className="ds-ladder-step">۳. ۱۵ دقیقه</span>
          <span>←</span>
          <span className="ds-ladder-step">۴. ۳۰ دقیقه</span>
          <span>←</span>
          <span className="ds-ladder-step">۵. ۴۸ ساعت</span>
          <span>←</span>
          <span className="ds-ladder-step ds-ladder-step--perm">۶. مسدودیت دائم</span>
        </div>

        {rateBlocks.length === 0 ? (
          <div className="ds-empty">
            <EmptyShieldIcon />
            <span>هیچ IP یا کاربری به دلیل تخطی از Rate Limit مسدود نشده است.</span>
          </div>
        ) : (
          <>
            <div className="ds-table-wrap">
              <table className="ds-table">
                <thead>
                  <tr>
                    <th>کاربر / IP</th>
                    <th>سیاست</th>
                    <th>تعداد تخطی</th>
                    <th>وضعیت</th>
                    <th>پایان مسدودیت</th>
                    <th>آخرین مسیر</th>
                    {canManageRateBlocks ? <th>عملیات</th> : null}
                  </tr>
                </thead>
                <tbody>
                  {rateBlocks.map((block) => (
                    <tr key={block.id}>
                      <td>
                        <span className="ds-mono">{block.subjectLabel}</span>
                      </td>
                      <td>
                        <span className="ds-code-chip">{block.policyName}</span>
                      </td>
                      <td>{toPersianNumber(block.strikeCount)} بار</td>
                      <td>
                        <span
                          className={`ds-pill ${
                            block.isPermanent
                              ? 'ds-pill--blocked'
                              : block.isCurrentlyBlocked
                                ? 'ds-pill--warn'
                                : 'ds-pill--muted'
                          }`}
                        >
                          <span className="ds-pill-dot" />
                          {block.isPermanent
                            ? 'مسدود دائم'
                            : block.isCurrentlyBlocked
                              ? 'مسدود موقت'
                              : 'منقضی / رفع‌شده'}
                        </span>
                      </td>
                      <td>
                        {block.isPermanent
                          ? 'دائمی'
                          : block.blockedUntilUtc
                            ? formatDateTime(block.blockedUntilUtc)
                            : '—'}
                      </td>
                      <td>
                        <span className="ds-mono">{block.lastPath || '—'}</span>
                      </td>
                      {canManageRateBlocks ? (
                        <td>
                          <div className="ds-row-actions">
                            {block.isCurrentlyBlocked || block.strikeCount > 0 ? (
                              <button
                                type="button"
                                className="ds-btn ds-btn-sm ds-btn-ok"
                                disabled={Boolean(busyKey)}
                                onClick={() => unblockRateLimit(block)}
                              >
                                رفع مسدودیت
                              </button>
                            ) : null}
                            <button
                              type="button"
                              className="ds-btn ds-btn-sm ds-btn-danger"
                              disabled={Boolean(busyKey)}
                              onClick={() => deleteRateLimit(block)}
                            >
                              حذف
                            </button>
                          </div>
                        </td>
                      ) : null}
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>

            <div className="ds-mobile-list">
              {rateBlocks.map((block) => (
                <div className="ds-mobile-card" key={block.id}>
                  <div className="ds-mobile-card-head">
                    <span className="ds-mono">{block.subjectLabel}</span>
                    <span
                      className={`ds-pill ${
                        block.isPermanent
                          ? 'ds-pill--blocked'
                          : block.isCurrentlyBlocked
                            ? 'ds-pill--warn'
                            : 'ds-pill--muted'
                      }`}
                    >
                      <span className="ds-pill-dot" />
                      {block.isPermanent
                        ? 'مسدود دائم'
                        : block.isCurrentlyBlocked
                          ? 'مسدود موقت'
                          : 'رفع‌شده'}
                    </span>
                  </div>
                  <div className="ds-mobile-card-meta">
                    <div className="ds-mobile-meta-row">
                      <span>تخطی / سیاست</span>
                      <span>
                        {toPersianNumber(block.strikeCount)} بار • <span className="ds-code-chip">{block.policyName}</span>
                      </span>
                    </div>
                    <div className="ds-mobile-meta-row">
                      <span>پایان مسدودیت</span>
                      <span>
                        {block.isPermanent
                          ? 'دائمی'
                          : block.blockedUntilUtc
                            ? formatDateTime(block.blockedUntilUtc)
                            : '—'}
                      </span>
                    </div>
                  </div>
                  {canManageRateBlocks ? (
                    <div className="ds-mobile-card-actions">
                      {block.isCurrentlyBlocked || block.strikeCount > 0 ? (
                        <button
                          type="button"
                          className="ds-btn ds-btn-sm ds-btn-ok"
                          disabled={Boolean(busyKey)}
                          onClick={() => unblockRateLimit(block)}
                        >
                          رفع مسدودیت
                        </button>
                      ) : null}
                      <button
                        type="button"
                        className="ds-btn ds-btn-sm ds-btn-danger"
                        disabled={Boolean(busyKey)}
                        onClick={() => deleteRateLimit(block)}
                      >
                        حذف
                      </button>
                    </div>
                  ) : null}
                </div>
              ))}
            </div>
          </>
        )}
      </section>
    </section>
  )
}
