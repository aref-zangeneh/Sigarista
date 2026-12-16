import { useCallback, useEffect, useState } from 'react'
import { ShamsiDatePicker } from './ShamsiDatePicker'
import { hasPermission, PERMISSIONS } from '../utils/adminPermissions'
import './SeasonalThemePanel.css'

function ThemeBadgeEmblem({ themeKey }) {
  if (themeKey === 'yalda') {
    return (
      <span style={{ display: 'inline-flex', alignItems: 'center', gap: '6px' }} aria-hidden="true">
        <svg viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" strokeWidth="1.5" strokeLinecap="round" strokeLinejoin="round">
          <path d="M9 5.5L10.2 3L12 4.6L13.8 3L15 5.5" />
          <path d="M12 6C7.6 6 5 9.2 5 13.1C5 17.5 8.1 20.5 12 20.5C15.9 20.5 19 17.5 19 13.1C19 9.2 16.4 6 12 6Z" fill="rgba(255,255,255,0.14)" />
          <circle cx="10.2" cy="12.2" r="1" fill="currentColor" stroke="none" />
          <circle cx="13.8" cy="12.2" r="1" fill="currentColor" stroke="none" />
          <circle cx="12" cy="15.2" r="1.1" fill="currentColor" stroke="none" />
        </svg>
        <svg viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" strokeWidth="1.5" strokeLinecap="round" strokeLinejoin="round">
          <path d="M3.5 14.5C5.2 18.4 8.4 20.5 12 20.5C15.6 20.5 18.8 18.4 20.5 14.5" strokeWidth="1.8" />
          <path d="M5.2 13.6L12 5.2L18.8 13.6C17.2 16.5 14.8 18 12 18C9.2 18 6.8 16.5 5.2 13.6Z" fill="rgba(255,255,255,0.16)" />
          <circle cx="12" cy="10.8" r="0.85" fill="currentColor" stroke="none" />
          <circle cx="9.8" cy="13.6" r="0.85" fill="currentColor" stroke="none" />
          <circle cx="14.2" cy="13.6" r="0.85" fill="currentColor" stroke="none" />
        </svg>
      </span>
    )
  }
  if (themeKey === 'nowruz') {
    return (
      <span style={{ display: 'inline-flex', alignItems: 'center', gap: '6px' }} aria-hidden="true">
        <svg viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" strokeWidth="1.5" strokeLinecap="round" strokeLinejoin="round">
          <path d="M7.5 20.5H16.5L17.4 16.2H6.6L7.5 20.5Z" fill="rgba(255,255,255,0.14)" />
          <path d="M9 16.2C8.6 11.8 7.5 8.8 6 6.8" />
          <path d="M11 16.2C10.9 11.2 10.6 7.5 10.2 4.5" />
          <path d="M13 16.2C13.2 11.2 13.8 7.4 14.8 4.8" />
          <path d="M15 16.2C15.8 12.2 16.9 9.2 18.3 7.2" />
          <path d="M7.6 12.5C10.4 13.4 13.6 13.4 16.4 12.5" strokeWidth="1.8" />
        </svg>
        <svg viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" strokeWidth="1.4" strokeLinecap="round" strokeLinejoin="round">
          <path d="M12 4.2C13.5 5.4 14.1 7.6 12 9.8C9.9 7.6 10.5 5.4 12 4.2Z" fill="rgba(255,255,255,0.18)" />
          <path d="M19.4 9.6C18.8 11.4 16.9 12.7 14.1 11.4C15.5 8.8 17.8 8.6 19.4 9.6Z" fill="rgba(255,255,255,0.18)" />
          <path d="M16.6 18.4C14.7 18.5 12.8 17.1 13.1 14C16.1 14.5 17 16.6 16.6 18.4Z" fill="rgba(255,255,255,0.18)" />
          <path d="M7.4 18.4C7 16.6 7.9 14.5 10.9 14C11.2 17.1 9.3 18.5 7.4 18.4Z" fill="rgba(255,255,255,0.18)" />
          <path d="M4.6 9.6C6.2 8.6 8.5 8.8 9.9 11.4C7.1 12.7 5.2 11.4 4.6 9.6Z" fill="rgba(255,255,255,0.18)" />
          <circle cx="12" cy="12" r="1.4" fill="currentColor" stroke="none" />
        </svg>
      </span>
    )
  }
  if (themeKey === 'christmas') {
    return (
      <span style={{ display: 'inline-flex', alignItems: 'center', gap: '6px' }} aria-hidden="true">
        <svg viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" strokeWidth="1.5" strokeLinecap="round" strokeLinejoin="round">
          <path d="M12 4L7.8 10.5H10.1L6.6 15.8H9.2L5.8 20H18.2L14.8 15.8H17.4L13.9 10.5H16.2L12 4Z" fill="rgba(255,255,255,0.15)" />
          <path d="M12 20V22" />
        </svg>
        <svg viewBox="0 0 24 24" width="18" height="18" fill="none" stroke="currentColor" strokeWidth="1.5" strokeLinecap="round">
          <path d="M12 3V21M4.2 7.5L19.8 16.5M19.8 7.5L4.2 16.5" />
          <circle cx="12" cy="12" r="2" fill="rgba(255,255,255,0.22)" />
        </svg>
      </span>
    )
  }
  if (themeKey === 'valentine') {
    return (
      <span style={{ display: 'inline-flex', alignItems: 'center', gap: '6px' }} aria-hidden="true">
        <svg viewBox="0 0 24 24" width="19" height="19" fill="none" stroke="currentColor" strokeWidth="1.5" strokeLinecap="round" strokeLinejoin="round">
          <path d="M12 20.2C12 20.2 4.5 15.4 4.5 9.8C4.5 7 6.7 5 9.2 5C10.8 5 11.6 5.9 12 6.8C12.4 5.9 13.2 5 14.8 5C17.3 5 19.5 7 19.5 9.8C19.5 15.4 12 20.2 12 20.2Z" fill="rgba(255,255,255,0.16)" />
        </svg>
        <svg viewBox="0 0 24 24" width="19" height="19" fill="none" stroke="currentColor" strokeWidth="1.5" strokeLinecap="round" strokeLinejoin="round">
          <path d="M12 21V11.5" />
          <path d="M12 15.5C9.5 15.2 8.2 13.8 8.2 13.8C9.8 13.2 11.2 13.8 12 15.5Z" fill="rgba(255,255,255,0.16)" />
          <path d="M12 11.5C9.4 11.5 8 9.7 8.4 7.5C8.8 5.5 10.6 4.5 12 5.4C13.4 4.5 15.2 5.5 15.6 7.5C16 9.7 14.6 11.5 12 11.5Z" fill="rgba(255,255,255,0.18)" />
        </svg>
      </span>
    )
  }
  return (
    <svg viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" strokeWidth="1.5" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
      <path d="M5 10H16V14.5C16 17.5 13.6 19.8 10.5 19.8C7.4 19.8 5 17.5 5 14.5V10Z" fill="rgba(255,255,255,0.14)" />
      <path d="M16 11.5H18C19.4 11.5 20.2 12.5 20.2 13.8C20.2 15.1 19.4 16 18 16H16" />
      <path d="M8.5 7C8.5 5.8 9.2 5.2 9.2 4.2M12.5 7C12.5 5.8 13.2 5.2 13.2 4.2" />
    </svg>
  )
}

const SEASONAL_THEMES = [
  {
    key: 'default',
    name: 'دیفالت شوگاریستا',
    desc: 'تم اصلی و کلاسیک کافه (حالت پیش‌فرض)',
    gradient: 'linear-gradient(135deg, #241b15 0%, #a66c2e 100%)',
  },
  {
    key: 'yalda',
    name: 'شب یلدا',
    desc: 'اناری یاقوتی مخملی، بج اختصاصی انار و هندوانه و طلایی گرم',
    gradient: 'linear-gradient(135deg, #6b1226 0%, #be123c 55%, #14532d 100%)',
  },
  {
    key: 'christmas',
    name: 'کریسمس و سال نو',
    desc: 'سبز کاج زمستانی، بج کاج و دانه برف و بارش نرم برف',
    gradient: 'linear-gradient(135deg, #14532d 0%, #166534 52%, #b91c1c 100%)',
  },
  {
    key: 'valentine',
    name: 'ولنتاین',
    desc: 'رزگلد مخملی، بج ظریف قلب و شاخه رز و صورتی ابریشمی',
    gradient: 'linear-gradient(135deg, #831843 0%, #be185d 52%, #e11d48 100%)',
  },
  {
    key: 'nowruz',
    name: 'عید نوروز و بهار',
    desc: 'فیروزه‌ای ایرانی، بج اختصاصی سبزه و شکوفه بهاری',
    gradient: 'linear-gradient(135deg, #0f766e 0%, #0d9488 52%, #16a34a 100%)',
  },
]

function splitDateAndTime(iso) {
  if (!iso) return { date: '', time: '' }
  const d = new Date(iso)
  if (Number.isNaN(d.getTime())) return { date: '', time: '' }
  const pad = (n) => String(n).padStart(2, '0')
  return {
    date: `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`,
    time: `${pad(d.getHours())}:${pad(d.getMinutes())}`,
  }
}

function combineIso(dateStr, timeStr, fallbackTime) {
  if (!dateStr) return null
  const t = timeStr && /^\d{2}:\d{2}/.test(timeStr) ? timeStr.slice(0, 5) : fallbackTime
  const parsed = new Date(`${dateStr}T${t}`)
  return Number.isNaN(parsed.getTime()) ? null : parsed.toISOString()
}

export function SeasonalThemePanel({ session, apiRequest, getReadableError }) {
  const [loading, setLoading] = useState(true)
  const [saving, setSaving] = useState(false)
  const [status, setStatus] = useState(null)
  const [themeKey, setThemeKey] = useState('default')
  const [enabled, setEnabled] = useState(false)
  const [startDate, setStartDate] = useState('')
  const [startTime, setStartTime] = useState('00:00')
  const [endDate, setEndDate] = useState('')
  const [endTime, setEndTime] = useState('23:59')
  const [bannerText, setBannerText] = useState('')
  const [particlesEnabled, setParticlesEnabled] = useState(true)
  const [feedback, setFeedback] = useState('')
  const [error, setError] = useState('')
  const canUpdate = hasPermission(session, PERMISSIONS['site-settings'].update)

  const loadSettings = useCallback(async () => {
    if (!session?.token) return
    setLoading(true)
    try {
      const data = await apiRequest('/admin/site-settings/seasonal-theme', { token: session.token })
      setStatus(data)
      setThemeKey(data?.seasonalThemeKey || 'default')
      setEnabled(Boolean(data?.seasonalThemeEnabled))
      const s = splitDateAndTime(data?.seasonalThemeStartsAt)
      const e = splitDateAndTime(data?.seasonalThemeEndsAt)
      setStartDate(s.date)
      setStartTime(s.time || '00:00')
      setEndDate(e.date)
      setEndTime(e.time || '23:59')
      setBannerText(data?.seasonalThemeBannerText || '')
      setParticlesEnabled(data?.seasonalThemeParticlesEnabled !== false)
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setLoading(false)
    }
  }, [session?.token, apiRequest, getReadableError])

  useEffect(() => {
    loadSettings()
  }, [loadSettings])

  const applyQuickDuration = (days) => {
    if (days === null) {
      setStartDate('')
      setEndDate('')
      return
    }
    const now = new Date()
    const end = new Date(now)
    end.setDate(end.getDate() + days)
    const s = splitDateAndTime(now)
    const e = splitDateAndTime(end)
    setStartDate(s.date)
    setStartTime(s.time)
    setEndDate(e.date)
    setEndTime('23:59')
    if (themeKey !== 'default') setEnabled(true)
  }

  const handleSave = async (event) => {
    event.preventDefault()
    if (!canUpdate) {
      setError('برای ذخیرهٔ تنظیمات تم مناسبتی به دسترسی ویرایش تنظیمات سایت نیاز دارید.')
      return
    }
    setSaving(true)
    setError('')
    setFeedback('')
    try {
      const payload = {
        seasonalThemeKey: themeKey,
        seasonalThemeEnabled: themeKey !== 'default' && enabled,
        seasonalThemeStartsAt: startDate ? combineIso(startDate, startTime, '00:00') : null,
        seasonalThemeEndsAt: endDate ? combineIso(endDate, endTime, '23:59') : null,
        seasonalThemeBannerText: bannerText.trim(),
        seasonalThemeParticlesEnabled: particlesEnabled,
      }
      const updated = await apiRequest('/admin/site-settings/seasonal-theme', {
        method: 'PUT',
        token: session.token,
        body: payload,
      })
      setStatus(updated)
      setFeedback('تنظیمات تم مناسبتی منوی مشتری با موفقیت ذخیره شد.')
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setSaving(false)
    }
  }

  const stateLabel =
    status?.scheduleState === 'Active'
      ? `فعال و در حال نمایش به مشتریان (${SEASONAL_THEMES.find((t) => t.key === status.activeSeasonalThemeKey)?.name || status.activeSeasonalThemeKey})`
      : status?.scheduleState === 'Scheduled'
        ? 'زمان‌بندی‌شده (در انتظار زمان شروع)'
        : status?.scheduleState === 'Expired'
          ? 'موعد به پایان رسیده — منو خودکار به حالت دیفالت برگشته است'
          : 'غیرفعال — منو روی حالت دیفالت شوگاریستا است'

  return (
    <section id="settings-seasonal-theme" className="panel settings-section" style={{ marginTop: '1rem' }}>
      <div className="panel-head">
        <div className="settings-section-head">
          <span className="settings-section-badge" aria-hidden="true">
            <svg viewBox="0 0 24 24" width="18" height="18" fill="none" stroke="currentColor" strokeWidth="1.7" strokeLinecap="round" strokeLinejoin="round">
              <path d="M12 3L13.8 8.2L19 10L13.8 11.8L12 17L10.2 11.8L5 10L10.2 8.2L12 3Z" />
              <path d="M18.5 16L19.3 18.2L21.5 19L19.3 19.8L18.5 22L17.7 19.8L15.5 19L17.7 18.2L18.5 16Z" />
            </svg>
          </span>
          <div>
            <h2>تم‌های مناسبتی منوی مشتری (یلدا، کریسمس، ولنتاین، نوروز)</h2>
            <p>
              تم مناسبتی را انتخاب کنید و بازه زمانی آن را مشخص نمایید؛ پس از پایان موعد مقرر، منوی مشتری به‌صورت خودکار به حالت دیفالت برمی‌گردد.
            </p>
          </div>
        </div>
      </div>

      {loading ? (
        <p className="feedback">در حال بارگذاری تنظیمات تم‌های مناسبتی...</p>
      ) : (
        <form onSubmit={handleSave} style={{ display: 'flex', flexDirection: 'column', gap: '0.9rem' }}>
          <div className="stp-status-bar">
            <span>
              وضعیت فعلی منوی مشتری:{' '}
              <strong style={{ color: status?.scheduleState === 'Active' ? '#16a34a' : 'var(--heading)' }}>
                {stateLabel}
              </strong>
            </span>
            <label className="checkbox-row" style={{ flexDirection: 'row', alignItems: 'center', gap: '0.45rem' }}>
              <input
                type="checkbox"
                disabled={themeKey === 'default'}
                checked={themeKey !== 'default' && enabled}
                onChange={(e) => setEnabled(e.target.checked)}
              />
              <span>فعال‌سازی تم انتخاب‌شده</span>
            </label>
          </div>

          <div className="stp-cards-grid">
            {SEASONAL_THEMES.map((t) => (
              <button
                key={t.key}
                type="button"
                className={`stp-theme-card ${themeKey === t.key ? 'is-selected' : ''}`}
                onClick={() => {
                  setThemeKey(t.key)
                  if (t.key === 'default') setEnabled(false)
                  else setEnabled(true)
                }}
              >
                <div className="stp-swatch" style={{ background: t.gradient }}>
                  <ThemeBadgeEmblem themeKey={t.key} />
                  {themeKey === t.key ? <span style={{ fontSize: '0.72rem', fontWeight: 700 }}>انتخاب‌شده ✓</span> : null}
                </div>
                <span className="stp-theme-name">{t.name}</span>
                <span className="stp-theme-desc">{t.desc}</span>
              </button>
            ))}
          </div>

          {themeKey !== 'default' ? (
            <>
              <div className="stp-quick-durations">
                <span style={{ fontSize: '0.76rem', fontWeight: 700, color: 'var(--muted)' }}>
                  تنظیم سریع بازه:
                </span>
                <button type="button" className="stp-duration-chip" onClick={() => applyQuickDuration(3)}>
                  از امروز تا ۳ روز
                </button>
                <button type="button" className="stp-duration-chip" onClick={() => applyQuickDuration(5)}>
                  از امروز تا ۵ روز
                </button>
                <button type="button" className="stp-duration-chip" onClick={() => applyQuickDuration(7)}>
                  از امروز تا ۷ روز
                </button>
                <button type="button" className="stp-duration-chip" onClick={() => applyQuickDuration(null)}>
                  بدون محدودیت زمانی
                </button>
              </div>

              <div className="stp-grid-2">
                <div style={{ display: 'flex', flexDirection: 'column', gap: '0.35rem' }}>
                  <span style={{ fontSize: '0.76rem', fontWeight: 600, color: 'var(--muted)' }}>
                    تاریخ و ساعت شروع (شمسی — خالی = از همین الان)
                  </span>
                  <div style={{ display: 'grid', gridTemplateColumns: '1fr 105px', gap: '0.45rem' }}>
                    <ShamsiDatePicker
                      value={startDate}
                      showHint={false}
                      placeholder="تاریخ شروع"
                      onChange={(iso) => setStartDate(iso || '')}
                    />
                    <input
                      type="time"
                      className="ltr-input"
                      dir="ltr"
                      data-latin-digits="true"
                      value={startTime}
                      onChange={(e) => setStartTime(e.target.value)}
                    />
                  </div>
                </div>

                <div style={{ display: 'flex', flexDirection: 'column', gap: '0.35rem' }}>
                  <span style={{ fontSize: '0.76rem', fontWeight: 600, color: 'var(--muted)' }}>
                    تاریخ و ساعت پایان (شمسی — پس از آن برگشت خودکار به دیفالت)
                  </span>
                  <div style={{ display: 'grid', gridTemplateColumns: '1fr 105px', gap: '0.45rem' }}>
                    <ShamsiDatePicker
                      value={endDate}
                      showHint={false}
                      placeholder="تاریخ پایان"
                      onChange={(iso) => setEndDate(iso || '')}
                    />
                    <input
                      type="time"
                      className="ltr-input"
                      dir="ltr"
                      data-latin-digits="true"
                      value={endTime}
                      onChange={(e) => setEndTime(e.target.value)}
                    />
                  </div>
                </div>
              </div>

              <label style={{ display: 'flex', flexDirection: 'column', gap: '0.3rem' }}>
                <span style={{ fontSize: '0.76rem', fontWeight: 600, color: 'var(--muted)' }}>
                  متن نوار مناسبتی بالای منو (اختیاری — خالی = متن شاعرانه پیش‌فرض همین تم)
                </span>
                <input
                  maxLength={240}
                  placeholder="مثلاً یلداتون مبارک؛ بلندترین شب سال در کافه شوگاریستا..."
                  value={bannerText}
                  onChange={(e) => setBannerText(e.target.value)}
                />
              </label>

              <label className="checkbox-row" style={{ flexDirection: 'row', alignItems: 'center', gap: '0.45rem' }}>
                <input
                  type="checkbox"
                  checked={particlesEnabled}
                  onChange={(e) => setParticlesEnabled(e.target.checked)}
                />
                <span>نمایش افکت‌های ظریف محیطی (بارش نرم برف، شکوفه یا درخشش یلدا)</span>
              </label>
            </>
          ) : null}

          {feedback ? <p className="feedback success">{feedback}</p> : null}
          {error ? <p className="feedback error">{error}</p> : null}

          <div style={{ display: 'flex', justifyContent: 'flex-end' }}>
            {canUpdate ? (
              <button type="submit" className="primary-button" disabled={saving}>
                {saving ? 'در حال ذخیره...' : 'ذخیره تنظیمات تم مناسبتی'}
              </button>
            ) : (
              <span className="table-subtext">فقط مشاهده — تغییر تم مناسبتی نیازمند دسترسی ویرایش تنظیمات سایت است.</span>
            )}
          </div>
        </form>
      )}
    </section>
  )
}
