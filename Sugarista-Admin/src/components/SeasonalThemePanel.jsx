import { useCallback, useEffect, useState } from 'react'
import { ShamsiDatePicker } from './ShamsiDatePicker'
import './SeasonalThemePanel.css'

const SEASONAL_THEMES = [
  {
    key: 'default',
    icon: '☕',
    name: 'دیفالت شوگاریستا',
    desc: 'تم اصلی و کلاسیک کافه (حالت پیش‌فرض)',
    gradient: 'linear-gradient(135deg, #241b15 0%, #a66c2e 100%)',
  },
  {
    key: 'yalda',
    icon: '🍉',
    name: 'شب یلدا',
    desc: 'اناری یاقوتی مخملی، طلایی گرم و درخشش بلندترین شب سال',
    gradient: 'linear-gradient(135deg, #6b1226 0%, #be123c 55%, #14532d 100%)',
  },
  {
    key: 'christmas',
    icon: '🎄',
    name: 'کریسمس و سال نو',
    desc: 'سبز کاج زمستانی، قرمز کریسمسی و بارش نرم برف',
    gradient: 'linear-gradient(135deg, #14532d 0%, #166534 52%, #b91c1c 100%)',
  },
  {
    key: 'valentine',
    icon: '💝',
    name: 'ولنتاین',
    desc: 'رزگلد مخملی، صورتی پودری ابریشمی و قلب‌های ظریف',
    gradient: 'linear-gradient(135deg, #831843 0%, #be185d 52%, #e11d48 100%)',
  },
  {
    key: 'nowruz',
    icon: '🌸',
    name: 'عید نوروز و بهار',
    desc: 'فیروزه‌ای ایرانی، سبز بهاری و ریزش لطیف شکوفه‌ها',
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
            🎨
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
                  <span>{t.icon}</span>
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
                  placeholder="مثلاً 🍉 یلداتون مبارک! بلندترین شب سال در کافه شوگاریستا..."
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
            <button type="submit" className="primary-button" disabled={saving}>
              {saving ? 'در حال ذخیره...' : 'ذخیره تنظیمات تم مناسبتی'}
            </button>
          </div>
        </form>
      )}
    </section>
  )
}
