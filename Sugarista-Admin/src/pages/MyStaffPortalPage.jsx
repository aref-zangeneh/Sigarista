import { useCallback, useEffect, useState } from 'react'
import { useAdmin } from '../context/AdminContext'
import { apiRequest, getReadableError } from '../utils/adminApi'
import { toPersianNumber } from '../utils/adminFormatters'
import { gregorianIsoToShamsiLabel } from '../utils/shamsiDate'
import { ImageUploader } from '../components/ImageUploader'
import { normalizeImageUrl } from '../utils/imageUrl'
import './MyStaffPortalPage.css'

const PERSIAN_MONTHS = [
  { value: 1, label: 'فروردین' },
  { value: 2, label: 'اردیبهشت' },
  { value: 3, label: 'خرداد' },
  { value: 4, label: 'تیر' },
  { value: 5, label: 'مرداد' },
  { value: 6, label: 'شهریور' },
  { value: 7, label: 'مهر' },
  { value: 8, label: 'آبان' },
  { value: 9, label: 'آذر' },
  { value: 10, label: 'دی' },
  { value: 11, label: 'بهمن' },
  { value: 12, label: 'اسفند' },
]

const CATEGORY_LABELS = {
  Discipline: 'انضباطی',
  Quality: 'کیفیت',
  Waste: 'ضایعات',
  Sales: 'فروش',
  Behavior: 'رفتار و مشتری‌مداری',
}

const DEFAULT_OPENING_ITEMS = [
  { key: 'dialin', label: 'کالیبراسیون آسیاب و دیال‌این اسپرسو (دوز و زمان عصاره‌گیری)', done: false },
  { key: 'temp', label: 'کنترل دمای بویلر، فشار پمپ و فشار بخار دستگاه', done: false },
  { key: 'milk', label: 'چک تاریخ انقضا و دمای یخچال شیر و سیروپ‌ها', done: false },
  { key: 'bar', label: 'آماده‌سازی تمیز میز بار، پیچرها و ظروف سرو', done: false },
]

const DEFAULT_CLOSING_ITEMS = [
  { key: 'backflush', label: 'بک‌فلاش کامل گروپ‌ها با پودر شوینده مخصوص', done: false },
  { key: 'steam', label: 'شستشو و ضدعفونی کامل نازل‌های بخار و سینی چکه', done: false },
  { key: 'grinder', label: 'تمیز کردن هاپر و اطراف آسیاب قهوه', done: false },
  { key: 'waste', label: 'ثبت ضایعات روزانه و بستن شیر آب / گاز / برق بار', done: false },
]

function formatToman(value) {
  return `${toPersianNumber(Math.round(Number(value) || 0))} تومان`
}

function parseChecklistItems(json, fallback) {
  try {
    const parsed = JSON.parse(json || '[]')
    if (Array.isArray(parsed) && parsed.length > 0) return parsed
  } catch {
    // ignore
  }
  return fallback.map((x) => ({ ...x }))
}

export function MyStaffPortalPage() {
  const { session } = useAdmin()
  const token = session?.token

  const [selectedYear, setSelectedYear] = useState('')
  const [selectedMonth, setSelectedMonth] = useState('')
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const [data, setData] = useState(null)

  const [activeChecklistType, setActiveChecklistType] = useState('OpeningDialIn')
  const [checklistItems, setChecklistItems] = useState(DEFAULT_OPENING_ITEMS)
  const [checklistPhoto, setChecklistPhoto] = useState('')
  const [checklistNote, setChecklistNote] = useState('')
  const [savingChecklist, setSavingChecklist] = useState(false)

  const loadPortal = useCallback(async () => {
    if (!token) return
    setLoading(true)
    setError('')
    try {
      const qs = new URLSearchParams()
      if (selectedYear) qs.set('year', selectedYear)
      if (selectedMonth) qs.set('month', selectedMonth)
      const res = await apiRequest(`/admin/kpi/me${qs.toString() ? `?${qs}` : ''}`, { token })
      setData(res)
      if (res?.summary && !selectedYear) {
        setSelectedYear(String(res.summary.shamsiYear))
        setSelectedMonth(String(res.summary.shamsiMonth))
      }
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setLoading(false)
    }
  }, [token, selectedYear, selectedMonth])

  useEffect(() => {
    loadPortal()
  }, [loadPortal])

  // Sync checklist draft whenever tab or server data changes
  useEffect(() => {
    const fallback = activeChecklistType === 'OpeningDialIn' ? DEFAULT_OPENING_ITEMS : DEFAULT_CLOSING_ITEMS
    const existing = (data?.todayChecklists || []).find((c) => c.checklistType === activeChecklistType)
    if (existing) {
      setChecklistItems(parseChecklistItems(existing.itemsJson, fallback))
      setChecklistPhoto(existing.photoUrl || '')
      setChecklistNote(existing.note || '')
    } else {
      setChecklistItems(fallback.map((x) => ({ ...x })))
      setChecklistPhoto('')
      setChecklistNote('')
    }
  }, [activeChecklistType, data?.todayChecklists])

  async function handleSubmitChecklist(e) {
    e.preventDefault()
    if (!token || savingChecklist) return
    setSavingChecklist(true)
    setNotice('')
    setError('')
    try {
      const allDone = checklistItems.every((i) => i.done)
      await apiRequest('/admin/kpi/me/checklists', {
        method: 'POST',
        token,
        body: {
          checklistType: activeChecklistType === 'OpeningDialIn' ? 0 : 1,
          itemsJson: JSON.stringify(checklistItems),
          isCompleted: allDone,
          photoUrl: checklistPhoto || null,
          note: checklistNote.trim() || null,
        },
      })
      setNotice(
        allDone
          ? 'چک‌لیست با موفقیت تکمیل و ثبت شد.'
          : 'پیش‌نویس چک‌لیست ذخیره شد (برای تکمیل نهایی همه موارد را تیک بزنید).',
      )
      await loadPortal()
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setSavingChecklist(false)
    }
  }

  async function handleMarkNotificationsRead() {
    if (!token) return
    try {
      await apiRequest('/admin/kpi/me/notifications/read', { method: 'POST', token })
      window.dispatchEvent(new Event('sugarista:kpi-notif-read'))
      await loadPortal()
    } catch {
      // ignore
    }
  }

  if (loading && !data) {
    return (
      <div className="msp-page">
        <div className="msp-empty">در حال بارگذاری پورتال شخصی شما...</div>
      </div>
    )
  }

  if (data && !data.linked) {
    return (
      <div className="msp-page">
        <div className="msp-unlinked-card">
          <span className="msp-badge msp-badge--warn">حساب متصل نشده</span>
          <h2>پورتال شخصی پرسنل</h2>
          <p>{data.message}</p>
        </div>
      </div>
    )
  }

  const s = data?.summary
  if (!s) {
    return (
      <div className="msp-page">
        {error && <div className="msp-alert msp-alert--error">{error}</div>}
        <div className="msp-empty">اطلاعاتی برای نمایش یافت نشد.</div>
      </div>
    )
  }

  const scorePct = Math.min(100, Math.max(0, Math.round((s.finalScore / Math.max(1, s.baseKpiScore)) * 100)))
  const scoreTone = s.finalScore >= 90 ? 'excellent' : s.finalScore >= 75 ? 'good' : s.finalScore >= 60 ? 'fair' : 'low'
  const circumference = 2 * Math.PI * 52
  const dashOffset = circumference - (circumference * scorePct) / 100
  const salesTargetPct =
    s.monthlySalesTarget > 0 ? Math.min(100, Math.round((s.attributedSalesTotal / s.monthlySalesTarget) * 100)) : 0
  const unreadCount = (data?.notifications || []).filter((n) => !n.isRead).length

  return (
    <div className="msp-page">
      <header className="msp-hero-bar">
        <div>
          <div className="msp-hero-title-row">
            <h2>پورتال شخصی {s.employeeName}</h2>
            <span className="msp-badge msp-badge--info">{s.position || 'پرسنل کافه'}</span>
            <span className="msp-badge msp-badge--readonly">فقط خواندنی · ویرایش فقط توسط ادمین کل</span>
          </div>
          <p className="msp-sub">شفافیت کامل امتیاز عملکرد ماهانه، حقوق، اضافه‌کاری، پورسانت و جریمه‌ها</p>
        </div>

        <div className="msp-period-picker">
          <select
            value={selectedMonth || s.shamsiMonth}
            onChange={(e) => setSelectedMonth(e.target.value)}
            aria-label="ماه شمسی"
          >
            {PERSIAN_MONTHS.map((m) => (
              <option key={m.value} value={m.value}>
                {m.label}
              </option>
            ))}
          </select>
          <select
            value={selectedYear || s.shamsiYear}
            onChange={(e) => setSelectedYear(e.target.value)}
            aria-label="سال شمسی"
          >
            {[s.shamsiYear - 1, s.shamsiYear, s.shamsiYear + 1].map((y) => (
              <option key={y} value={y}>
                {toPersianNumber(y)}
              </option>
            ))}
          </select>
        </div>
      </header>

      {error && <div className="msp-alert msp-alert--error">{error}</div>}
      {notice && <div className="msp-alert msp-alert--ok">{notice}</div>}

      {/* ── Top Row: Circular KPI Gauge + Live Payroll Breakdown ── */}
      <div className="msp-top-grid">
        <section className={`msp-card msp-gauge-card is-${scoreTone}`}>
          <div className="msp-gauge-wrap">
            <svg viewBox="0 0 128 128" className="msp-gauge-svg">
              <circle cx="64" cy="64" r="52" className="msp-gauge-track" />
              <circle
                cx="64"
                cy="64"
                r="52"
                className="msp-gauge-fill"
                strokeDasharray={circumference}
                strokeDashoffset={dashOffset}
              />
            </svg>
            <div className="msp-gauge-center">
              <strong>{toPersianNumber(s.finalScore)}</strong>
              <span>از {toPersianNumber(s.baseKpiScore)}</span>
            </div>
          </div>

          <div className="msp-gauge-meta">
            <span className="msp-tier-pill">{s.performanceTier}</span>
            <div className="msp-points-pills">
              <span className="msp-pt is-plus">پاداش: +{toPersianNumber(s.totalRewardPoints)}</span>
              <span className="msp-pt is-minus">جریمه: −{toPersianNumber(s.totalPenaltyPoints)}</span>
            </div>
            <p className="msp-formula-hint">
              پایه ({toPersianNumber(s.baseKpiScore)}) + پاداش ({toPersianNumber(s.totalRewardPoints)}) − جریمه ({toPersianNumber(s.totalPenaltyPoints)})
            </p>
          </div>
        </section>

        <section className="msp-card msp-payroll-card">
          <div className="msp-card-head">
            <h3>برآورد حقوق و مزایای {s.shamsiMonthLabel}</h3>
            <span className="msp-muted">{toPersianNumber(s.shiftsWorked)} شیفت · {toPersianNumber(s.workedHours)} ساعت کارکرد</span>
          </div>

          <div className="msp-payroll-rows">
            <div className="msp-pay-row">
              <span>حقوق پایه</span>
              <strong>{formatToman(s.baseSalary)}</strong>
            </div>
            <div className="msp-pay-row">
              <span>اضافه‌کاری ({toPersianNumber(s.overtimeHours)} ساعت)</span>
              <strong className="is-plus">+ {formatToman(s.overtimePay)}</strong>
            </div>
            <div className="msp-pay-row">
              <span>پاداش عملکرد KPI ({toPersianNumber(s.bonusTierMultiplierPercent)}٪ از صندوق)</span>
              <strong className="is-plus">+ {formatToman(s.earnedKpiBonus)}</strong>
            </div>
            {s.directRewardAmount > 0 && (
              <div className="msp-pay-row">
                <span>پاداش مستقیم نقدی</span>
                <strong className="is-plus">+ {formatToman(s.directRewardAmount)}</strong>
              </div>
            )}
            <div className="msp-pay-row">
              <span>پورسانت فروش و تارگت</span>
              <strong className="is-plus">+ {formatToman(s.totalSalesCommission)}</strong>
            </div>
            <div className="msp-pay-row">
              <span>
                کسورات و جریمه‌ها
                {s.rawPenaltyAmount > s.cappedPenaltyAmount && (
                  <small className="msp-cap-note"> (سقف مجاز اعمال شده)</small>
                )}
              </span>
              <strong className="is-minus">− {formatToman(s.cappedPenaltyAmount)}</strong>
            </div>
            <div className="msp-pay-row is-net">
              <span>خالص قابل پرداخت (تخمینی)</span>
              <strong>{formatToman(s.netPayable)}</strong>
            </div>
          </div>
        </section>
      </div>

      {/* ── Middle Metrics Strip: Sales Target, Waste, Attendance, Checklists ── */}
      <section className="msp-metrics-grid">
        <div className="msp-metric-card">
          <span className="msp-metric-label">فروش ثبت‌شده تا تارگت ماهانه</span>
          <strong className="msp-metric-val">{formatToman(s.attributedSalesTotal)}</strong>
          {s.monthlySalesTarget > 0 ? (
            <>
              <div className="msp-progress">
                <div className="msp-progress-fill" style={{ width: `${salesTargetPct}%` }} />
              </div>
              <small className="msp-muted">
                تارگت: {formatToman(s.monthlySalesTarget)} ({toPersianNumber(salesTargetPct)}٪)
              </small>
            </>
          ) : (
            <small className="msp-muted">فروش دسته‌های آپسل: {formatToman(s.upsellSalesTotal)}</small>
          )}
        </div>

        <div className="msp-metric-card">
          <span className="msp-metric-label">ضایعات ثبت‌شده ماه</span>
          <strong className="msp-metric-val">{formatToman(s.wasteTotalCost)}</strong>
          <small className={s.wastePercentOfSales > s.allowedWastePercent ? 'msp-text-bad' : 'msp-text-ok'}>
            نسبت به فروش: {toPersianNumber(s.wastePercentOfSales)}٪ (سقف مجاز: {toPersianNumber(s.allowedWastePercent)}٪)
          </small>
        </div>

        <div className="msp-metric-card">
          <span className="msp-metric-label">نظم و تأخیر در ورود</span>
          <strong className="msp-metric-val">{toPersianNumber(s.lateCount)} مورد تأخیر</strong>
          <small className="msp-muted">
            مجموع شیفت‌های ثبت‌شده: {toPersianNumber(s.shiftsWorked)} شیفت
          </small>
        </div>

        <div className="msp-metric-card">
          <span className="msp-metric-label">چک‌لیست‌های تکمیل‌شده ماه</span>
          <strong className="msp-metric-val">{toPersianNumber(s.completedChecklistsCount)} چک‌لیست</strong>
          <small className="msp-muted">دیال‌این شروع و بک‌فلاش پایان شیفت</small>
        </div>
      </section>

      {/* ── Daily Shift Checklists + Notifications ── */}
      <div className="msp-mid-grid">
        <section className="msp-card">
          <div className="msp-card-head">
            <h3>چک‌لیست روزانه شیفت (امروز)</h3>
            <div className="msp-seg">
              <button
                type="button"
                className={activeChecklistType === 'OpeningDialIn' ? 'is-active' : ''}
                onClick={() => setActiveChecklistType('OpeningDialIn')}
              >
                شروع شیفت (Dial-in)
              </button>
              <button
                type="button"
                className={activeChecklistType === 'ClosingBackflush' ? 'is-active' : ''}
                onClick={() => setActiveChecklistType('ClosingBackflush')}
              >
                پایان شیفت (Backflush)
              </button>
            </div>
          </div>

          <form className="msp-checklist-form" onSubmit={handleSubmitChecklist}>
            <div className="msp-checklist-items">
              {checklistItems.map((item, idx) => (
                <label key={item.key || idx} className={`msp-check-row${item.done ? ' is-done' : ''}`}>
                  <input
                    type="checkbox"
                    checked={Boolean(item.done)}
                    onChange={(e) =>
                      setChecklistItems((prev) =>
                        prev.map((row, i) => (i === idx ? { ...row, done: e.target.checked } : row)),
                      )
                    }
                  />
                  <span>{item.label}</span>
                </label>
              ))}
            </div>

            <div className="msp-checklist-extras">
              <input
                className="msp-input"
                placeholder="یادداشت اختیاری (مثلاً دوز ۱۸ گرم، عصاره‌گیری ۲۸ ثانیه...)"
                value={checklistNote}
                onChange={(e) => setChecklistNote(e.target.value)}
              />
              <ImageUploader
                label="عکس مستندات (اختیاری)"
                token={token}
                value={checklistPhoto}
                onChange={setChecklistPhoto}
              />
            </div>

            <button type="submit" className="msp-btn msp-btn--primary" disabled={savingChecklist}>
              {savingChecklist ? 'در حال ثبت...' : 'ثبت چک‌لیست امروز'}
            </button>
          </form>
        </section>

        <section className="msp-card">
          <div className="msp-card-head">
            <h3>
              اعلان‌های من
              {unreadCount > 0 && <span className="msp-unread-pill">{toPersianNumber(unreadCount)} جدید</span>}
            </h3>
            {unreadCount > 0 && (
              <button type="button" className="msp-link-btn" onClick={handleMarkNotificationsRead}>
                علامت به‌عنوان خوانده‌شده
              </button>
            )}
          </div>

          {(data?.notifications || []).length === 0 ? (
            <div className="msp-empty-sm">اعلان جدیدی ثبت نشده است.</div>
          ) : (
            <div className="msp-notif-list">
              {data.notifications.map((n) => (
                <div key={n.id} className={`msp-notif-item${n.isRead ? '' : ' is-unread'}`}>
                  <div className="msp-notif-head">
                    <strong>{n.title}</strong>
                    <span className={`msp-badge msp-badge--${n.kind === 'KpiPenalty' ? 'bad' : n.kind === 'KpiReward' ? 'ok' : 'info'}`}>
                      {n.kind === 'KpiPenalty' ? 'جریمه' : n.kind === 'KpiReward' ? 'پاداش' : 'خلاصه'}
                    </span>
                  </div>
                  <p>{n.message}</p>
                </div>
              ))}
            </div>
          )}
        </section>
      </div>

      {/* ── Transparent KPI Events Log (100% Read-Only) ── */}
      <section className="msp-card">
        <div className="msp-card-head">
          <h3>تاریخچه کامل امتیازها، پاداش‌ها و جریمه‌های {s.shamsiMonthLabel}</h3>
          <span className="msp-muted">{toPersianNumber((data?.logs || []).length)} مورد ثبت‌شده</span>
        </div>

        {(data?.logs || []).length === 0 ? (
          <div className="msp-empty-sm">در این ماه هیچ جریمه یا پاداشی برای شما ثبت نشده است.</div>
        ) : (
          <div className="msp-log-list">
            {data.logs.map((log) => {
              const isReward = log.type === 'Reward'
              return (
                <article
                  key={log.id}
                  className={`msp-log-row${isReward ? ' is-reward' : ' is-penalty'}${log.isOverridden ? ' is-overridden' : ''}`}
                >
                  <div className="msp-log-main">
                    <div className="msp-log-title-row">
                      <strong>{log.title}</strong>
                      <span className="msp-badge">{CATEGORY_LABELS[log.category] || log.category}</span>
                      <span className="msp-muted">{gregorianIsoToShamsiLabel(log.occurredDate)}</span>
                      {log.isOverridden && <span className="msp-badge msp-badge--warn">لغو شده توسط مدیر</span>}
                    </div>
                    <p className="msp-log-reason">{log.reason}</p>
                    {log.overrideReason && (
                      <small className="msp-muted">توضیح مدیریت: {log.overrideReason}</small>
                    )}
                    {log.attachmentUrl && (
                      <a
                        href={normalizeImageUrl(log.attachmentUrl)}
                        target="_blank"
                        rel="noreferrer"
                        className="msp-attach-link"
                      >
                        مشاهده تصویر مستندات ↗
                      </a>
                    )}
                  </div>
                  <div className="msp-log-impact">
                    <strong className={isReward ? 'is-plus' : 'is-minus'}>
                      {isReward ? `+${toPersianNumber(Math.abs(log.scoreImpact))}` : `−${toPersianNumber(Math.abs(log.scoreImpact))}`} امتیاز
                    </strong>
                    {Number(log.amountImpact) > 0 && (
                      <small className={isReward ? 'is-plus' : 'is-minus'}>
                        {isReward ? '+' : '−'} {formatToman(log.amountImpact)}
                      </small>
                    )}
                  </div>
                </article>
              )
            })}
          </div>
        )}
      </section>
    </div>
  )
}
