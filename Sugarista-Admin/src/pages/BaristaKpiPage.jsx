import { useCallback, useEffect, useState } from 'react'
import { useAdmin } from '../context/AdminContext'
import { apiRequest, getReadableError } from '../utils/adminApi'
import { toPersianNumber } from '../utils/adminFormatters'
import { gregorianIsoToShamsiLabel } from '../utils/shamsiDate'
import { ShamsiDatePicker } from '../components/ShamsiDatePicker'
import { ImageUploader } from '../components/ImageUploader'
import { NumericInput } from '../components/NumericInput.jsx'
import { normalizeImageUrl } from '../utils/imageUrl'
import './BaristaKpiPage.css'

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

const CATEGORIES = [
  { value: 0, key: 'Discipline', label: 'انضباطی' },
  { value: 1, key: 'Quality', label: 'کیفیت' },
  { value: 2, key: 'Waste', label: 'ضایعات' },
  { value: 3, key: 'Sales', label: 'فروش' },
  { value: 4, key: 'Behavior', label: 'رفتار و مشتری‌مداری' },
]

function categoryLabel(cat) {
  return CATEGORIES.find((c) => c.key === cat || c.value === cat)?.label || cat
}

function todayTehranIso() {
  try {
    return new Intl.DateTimeFormat('en-CA', { timeZone: 'Asia/Tehran' }).format(new Date())
  } catch {
    return new Date().toISOString().slice(0, 10)
  }
}

function formatToman(v) {
  return `${toPersianNumber(Math.round(Number(v) || 0))} تومان`
}

function downloadCsv(filename, headers, rows) {
  const escape = (val) => `"${String(val ?? '').replace(/"/g, '""')}"`
  const csv = '\uFEFF' + [headers.map(escape).join(','), ...rows.map((r) => r.map(escape).join(','))].join('\n')
  const blob = new Blob([csv], { type: 'text/csv;charset=utf-8;' })
  const url = URL.createObjectURL(blob)
  const a = document.createElement('a')
  a.href = url
  a.download = filename
  a.click()
  URL.revokeObjectURL(url)
}

export function BaristaKpiPage() {
  const { session, ingredientOptions } = useAdmin()
  const token = session?.token
  const isSuperAdmin = Boolean(session?.isSuperAdmin)

  const [tab, setTab] = useState('leaderboard')
  const [year, setYear] = useState('')
  const [month, setMonth] = useState('')
  const [loading, setLoading] = useState(true)
  const [busy, setBusy] = useState(false)
  const [notice, setNotice] = useState('')
  const [error, setError] = useState('')

  const [leaderboard, setLeaderboard] = useState(null)
  const [logs, setLogs] = useState([])
  const [logEmpFilter, setLogEmpFilter] = useState('')
  const [logCatFilter, setLogCatFilter] = useState('')
  const [rules, setRules] = useState([])
  const [settingsData, setSettingsData] = useState(null)
  const [categories, setCategories] = useState([])
  const [checklists, setChecklists] = useState([])
  const [wasteLogs, setWasteLogs] = useState([])

  // Manual KPI log form
  const [logForm, setLogForm] = useState({
    employeeId: '',
    ruleId: '',
    type: 0,
    category: 0,
    title: '',
    scoreImpact: 5,
    amountImpact: 0,
    occurredDate: todayTehranIso(),
    reason: '',
    attachmentUrl: '',
  })

  // Rule CRUD form
  const [ruleForm, setRuleForm] = useState({
    id: null,
    title: '',
    type: 0,
    category: 0,
    scoreImpact: 5,
    amountImpact: 0,
    isActive: true,
  })

  // Waste form
  const [wasteForm, setWasteForm] = useState({
    employeeId: '',
    ingredientId: '',
    quantity: 1,
    workDate: todayTehranIso(),
    reason: '',
  })

  // Settings form
  const [settingsForm, setSettingsForm] = useState(null)

  const loadAll = useCallback(async () => {
    if (!token) return
    setLoading(true)
    setError('')
    try {
      const qs = new URLSearchParams()
      if (year) qs.set('year', year)
      if (month) qs.set('month', month)
      const qStr = qs.toString() ? `?${qs}` : ''

      const logQs = new URLSearchParams(qs)
      if (logEmpFilter) logQs.set('employeeId', logEmpFilter)
      if (logCatFilter !== '') logQs.set('category', logCatFilter)

      const [lb, logList, ruleList, setRes, chkList, wstList] = await Promise.all([
        apiRequest(`/admin/kpi/leaderboard${qStr}`, { token }),
        apiRequest(`/admin/kpi/logs${logQs.toString() ? `?${logQs}` : ''}`, { token }),
        apiRequest('/admin/kpi/rules', { token }),
        apiRequest('/admin/kpi/settings', { token }),
        apiRequest('/admin/kpi/checklists', { token }),
        apiRequest(`/admin/kpi/waste${qStr}`, { token }),
      ])

      setLeaderboard(lb)
      setLogs(Array.isArray(logList) ? logList : [])
      setRules(Array.isArray(ruleList) ? ruleList : [])
      setSettingsData(setRes?.settings || null)
      setCategories(setRes?.categories || [])
      setChecklists(Array.isArray(chkList) ? chkList : [])
      setWasteLogs(Array.isArray(wstList) ? wstList : [])

      if (lb && !year) {
        setYear(String(lb.shamsiYear))
        setMonth(String(lb.shamsiMonth))
      }
      if (setRes?.settings && !settingsForm) {
        let upsellIds = []
        try {
          upsellIds = JSON.parse(setRes.settings.upsellCategoryIdsJson || '[]')
        } catch {
          upsellIds = []
        }
        setSettingsForm({ ...setRes.settings, upsellCategoryIds: upsellIds })
      }
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setLoading(false)
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [token, year, month, logEmpFilter, logCatFilter])

  useEffect(() => {
    loadAll()
  }, [loadAll])

  const employees = leaderboard?.items || []

  async function handleSubmitManualLog(e) {
    e.preventDefault()
    if (!isSuperAdmin || busy) return
    setBusy(true)
    setError('')
    setNotice('')
    try {
      await apiRequest('/admin/kpi/logs', {
        method: 'POST',
        token,
        body: {
          employeeId: logForm.employeeId,
          ruleId: logForm.ruleId || null,
          type: Number(logForm.type),
          category: Number(logForm.category),
          title: logForm.title,
          scoreImpact: Number(logForm.scoreImpact) || 0,
          amountImpact: Number(logForm.amountImpact) || 0,
          occurredDate: logForm.occurredDate || null,
          reason: logForm.reason,
          attachmentUrl: logForm.attachmentUrl || null,
        },
      })
      setNotice('رکورد عملکرد ثبت شد و اعلان شفافیت برای پرسنل ارسال گردید.')
      setLogForm((f) => ({ ...f, title: '', reason: '', attachmentUrl: '', ruleId: '' }))
      await loadAll()
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setBusy(false)
    }
  }

  async function handleOverrideLog(log) {
    if (!isSuperAdmin) return
    const restore = Boolean(log.isOverridden)
    let reason = ''
    if (!restore) {
      reason = window.prompt('دلیل لغو (Override) این رکورد را وارد کنید:') || ''
      if (!reason.trim()) return
    }
    try {
      await apiRequest(`/admin/kpi/logs/${log.id}/override`, {
        method: 'POST',
        token,
        body: { restore, overrideReason: reason },
      })
      setNotice(restore ? 'رکورد بازگردانی شد.' : 'رکورد لغو (Override) شد و در سابقه ثبت گردید.')
      await loadAll()
    } catch (err) {
      setError(getReadableError(err))
    }
  }

  async function handleSaveRule(e) {
    e.preventDefault()
    if (!isSuperAdmin || busy) return
    setBusy(true)
    setError('')
    try {
      const payload = {
        title: ruleForm.title,
        type: Number(ruleForm.type),
        category: Number(ruleForm.category),
        scoreImpact: Number(ruleForm.scoreImpact) || 0,
        amountImpact: Number(ruleForm.amountImpact) || 0,
        isActive: Boolean(ruleForm.isActive),
      }
      if (ruleForm.id) {
        await apiRequest(`/admin/kpi/rules/${ruleForm.id}`, { method: 'PUT', token, body: payload })
      } else {
        await apiRequest('/admin/kpi/rules', { method: 'POST', token, body: payload })
      }
      setRuleForm({ id: null, title: '', type: 0, category: 0, scoreImpact: 5, amountImpact: 0, isActive: true })
      setNotice('قانون KPI ذخیره شد.')
      await loadAll()
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setBusy(false)
    }
  }

  async function handleDeleteRule(id) {
    if (!isSuperAdmin || !window.confirm('این قانون حذف شود؟')) return
    try {
      await apiRequest(`/admin/kpi/rules/${id}`, { method: 'DELETE', token })
      setNotice('قانون حذف شد.')
      await loadAll()
    } catch (err) {
      setError(getReadableError(err))
    }
  }

  const numOr = (val, fallback) => {
    const n = Number(val)
    return Number.isFinite(n) ? n : fallback
  }

  async function handleSaveSettings(e) {
    e.preventDefault()
    if (!isSuperAdmin || !settingsForm || busy) return
    setBusy(true)
    setError('')
    try {
      const saved = await apiRequest('/admin/kpi/settings', {
        method: 'PUT',
        token,
        body: {
          baseKpiScore: numOr(settingsForm.baseKpiScore, 100),
          kpiBonusPoolPercent: numOr(settingsForm.kpiBonusPoolPercent, 0),
          kpiBonusPoolFixedAmount: numOr(settingsForm.kpiBonusPoolFixedAmount, 0),
          maxPenaltyCapPercent: numOr(settingsForm.maxPenaltyCapPercent, 15),
          gracePeriodMinutes: numOr(settingsForm.gracePeriodMinutes, 10),
          allowedWastePercent: numOr(settingsForm.allowedWastePercent, 4),
          latePenaltyScore: numOr(settingsForm.latePenaltyScore, 5),
          latePenaltyAmount: numOr(settingsForm.latePenaltyAmount, 0),
          missedChecklistPenaltyScore: numOr(settingsForm.missedChecklistPenaltyScore, 5),
          lowWasteRewardScore: numOr(settingsForm.lowWasteRewardScore, 5),
          highWastePenaltyScore: numOr(settingsForm.highWastePenaltyScore, 8),
          monthlySalesTarget: numOr(settingsForm.monthlySalesTarget, 0),
          salesExcessBonusPercent: numOr(settingsForm.salesExcessBonusPercent, 0),
          upsellCommissionPercent: numOr(settingsForm.upsellCommissionPercent, 0),
          upsellCategoryIdsJson: JSON.stringify(settingsForm.upsellCategoryIds || []),
          notifyBaristaBySms: Boolean(settingsForm.notifyBaristaBySms),
        },
      })
      if (saved) {
        let upsellIds = settingsForm.upsellCategoryIds || []
        try {
          upsellIds = JSON.parse(saved.upsellCategoryIdsJson || '[]')
        } catch {
          // keep current
        }
        setSettingsForm({ ...saved, upsellCategoryIds: upsellIds })
      }
      setNotice('تنظیمات سقف و پایه KPI ذخیره شد.')
      await loadAll()
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setBusy(false)
    }
  }

  async function handleCreateWaste(e) {
    e.preventDefault()
    if (!isSuperAdmin || busy) return
    setBusy(true)
    setError('')
    try {
      await apiRequest('/admin/kpi/waste', {
        method: 'POST',
        token,
        body: {
          employeeId: wasteForm.employeeId || null,
          ingredientId: wasteForm.ingredientId,
          workDate: wasteForm.workDate || null,
          quantity: Number(wasteForm.quantity) || 1,
          reason: wasteForm.reason,
        },
      })
      setNotice('ضایعات روزانه ثبت شد.')
      setWasteForm((f) => ({ ...f, quantity: 1, reason: '' }))
      await loadAll()
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setBusy(false)
    }
  }

  async function handleEvaluateWaste() {
    if (!isSuperAdmin || busy) return
    setBusy(true)
    setError('')
    try {
      const res = await apiRequest(`/admin/kpi/waste/evaluate?year=${year}&month=${month}`, { method: 'POST', token })
      setNotice(`ارزیابی ضایعات ماه ${res.monthLabel} انجام شد (${toPersianNumber(res.created)} رکورد خودکار ثبت شد).`)
      await loadAll()
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setBusy(false)
    }
  }

  async function handleSendWeeklySummary() {
    if (!isSuperAdmin || !window.confirm('اعلان خلاصه هفتگی امتیاز عملکرد برای تمام پرسنل فعال ارسال شود؟')) return
    setBusy(true)
    setError('')
    try {
      const res = await apiRequest('/admin/kpi/notifications/weekly-summary', { method: 'POST', token })
      setNotice(`خلاصه هفتگی برای ${toPersianNumber(res.sent)} پرسنل ارسال شد.`)
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setBusy(false)
    }
  }

  function handleExportCsv() {
    const headers = [
      'نام پرسنل', 'سمت', 'امتیاز KPI', 'سطح پاداش', 'فروش ثبت‌شده', 'ضایعات',
      'حقوق پایه', 'اضافه‌کاری', 'پاداش KPI', 'پورسانت فروش', 'کسورات (با سقف)', 'خالص قابل پرداخت',
    ]
    const rows = employees.map((r) => [
      r.employeeName, r.position, r.finalScore, r.performanceTier, Math.round(r.attributedSalesTotal),
      Math.round(r.wasteTotalCost), Math.round(r.baseSalary), Math.round(r.overtimePay),
      Math.round(r.earnedKpiBonus + r.directRewardAmount), Math.round(r.totalSalesCommission),
      Math.round(r.cappedPenaltyAmount), Math.round(r.netPayable),
    ])
    downloadCsv(`barista-kpi-${year}-${month}.csv`, headers, rows)
  }

  return (
    <div className="bkp-page">
      <header className="bkp-header">
        <div>
          <h2>مدیریت عملکرد، جریمه و پاداش باریستاها (KPI & Payroll)</h2>
          <p className="bkp-sub">
            {isSuperAdmin
              ? 'دسترسی کامل ادمین کل — ثبت قوانین، ارزیابی خودکار تأخیر و ضایعات، و تسویه ماهانه'
              : 'حالت مشاهده گزارش (تغییرات فقط توسط ادمین کل مجاز است)'}
          </p>
        </div>
        <div className="bkp-head-actions">
          <select value={month} onChange={(e) => setMonth(e.target.value)}>
            {PERSIAN_MONTHS.map((m) => (
              <option key={m.value} value={m.value}>{m.label}</option>
            ))}
          </select>
          <select value={year} onChange={(e) => setYear(e.target.value)}>
            {[Number(year || 1405) - 1, Number(year || 1405), Number(year || 1405) + 1].map((y) => (
              <option key={y} value={y}>{toPersianNumber(y)}</option>
            ))}
          </select>
          <button type="button" className="bkp-btn" onClick={handleExportCsv}>خروجی Excel (CSV)</button>
          <button type="button" className="bkp-btn" onClick={() => window.print()}>چاپ / PDF</button>
          {isSuperAdmin && (
            <button type="button" className="bkp-btn bkp-btn--primary" disabled={busy} onClick={handleSendWeeklySummary}>
              ارسال خلاصه هفتگی
            </button>
          )}
        </div>
      </header>

      {error && <div className="bkp-alert bkp-alert--error">{error}</div>}
      {notice && <div className="bkp-alert bkp-alert--ok">{notice}</div>}

      <nav className="bkp-tabs">
        <button type="button" className={tab === 'leaderboard' ? 'is-active' : ''} onClick={() => setTab('leaderboard')}>
          مقایسه عملکرد و حقوق ماهانه
        </button>
        <button type="button" className={tab === 'logs' ? 'is-active' : ''} onClick={() => setTab('logs')}>
          ثبت دستی و تاریخچه لاگ ({toPersianNumber(logs.length)})
        </button>
        <button type="button" className={tab === 'operations' ? 'is-active' : ''} onClick={() => setTab('operations')}>
          چک‌لیست شیفت و ضایعات
        </button>
        <button type="button" className={tab === 'config' ? 'is-active' : ''} onClick={() => setTab('config')}>
          قوانین KPI و تنظیمات
        </button>
      </nav>

      {/* ── TAB 1: LEADERBOARD & PAYROLL SUMMARY ── */}
      {tab === 'leaderboard' && (
        <section className="bkp-card">
          <div className="bkp-card-head">
            <h3>خلاصه عملکرد و تسویه {leaderboard?.shamsiMonthLabel}</h3>
            {loading && <span className="bkp-muted">در حال بروزرسانی...</span>}
          </div>
          <div className="bkp-table-wrap">
            <table className="bkp-table">
              <thead>
                <tr>
                  <th>پرسنل</th>
                  <th>امتیاز KPI</th>
                  <th>تأخیر / چک‌لیست</th>
                  <th>فروش ثبت‌شده</th>
                  <th>ضایعات</th>
                  <th>حقوق پایه</th>
                  <th>اضافه‌کاری</th>
                  <th>پاداش KPI + پورسانت</th>
                  <th>کسورات (با سقف)</th>
                  <th>خالص قابل پرداخت</th>
                </tr>
              </thead>
              <tbody>
                {employees.map((r) => (
                  <tr key={r.employeeId}>
                    <td>
                      <strong>{r.employeeName}</strong>
                      <div className="bkp-muted">{r.position}</div>
                    </td>
                    <td>
                      <span className={`bkp-score ${r.finalScore >= 90 ? 'is-ok' : r.finalScore >= 75 ? 'is-mid' : 'is-bad'}`}>
                        {toPersianNumber(r.finalScore)} / {toPersianNumber(r.baseKpiScore)}
                      </span>
                      <div className="bkp-muted">{r.performanceTier}</div>
                    </td>
                    <td>
                      {toPersianNumber(r.lateCount)} تأخیر · {toPersianNumber(r.completedChecklistsCount)} چک‌لیست
                    </td>
                    <td>{formatToman(r.attributedSalesTotal)}</td>
                    <td>
                      {formatToman(r.wasteTotalCost)}
                      <div className="bkp-muted">{toPersianNumber(r.wastePercentOfSales)}٪</div>
                    </td>
                    <td>{formatToman(r.baseSalary)}</td>
                    <td className="is-plus">+ {formatToman(r.overtimePay)}</td>
                    <td className="is-plus">+ {formatToman(r.earnedKpiBonus + r.directRewardAmount + r.totalSalesCommission)}</td>
                    <td className="is-minus">− {formatToman(r.cappedPenaltyAmount)}</td>
                    <td><strong>{formatToman(r.netPayable)}</strong></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </section>
      )}

      {/* ── TAB 2: MANUAL KPI LOG & AUDIT HISTORY ── */}
      {tab === 'logs' && (
        <div className="bkp-stack">
          {isSuperAdmin && (
            <form className="bkp-card" onSubmit={handleSubmitManualLog}>
              <h3>ثبت دستی پاداش، جریمه یا واقعه کیفی (با ارسال اعلان به باریستا)</h3>
              <div className="bkp-form-grid">
                <label className="bkp-field">
                  <span>پرسنل *</span>
                  <select required value={logForm.employeeId} onChange={(e) => setLogForm((f) => ({ ...f, employeeId: e.target.value }))}>
                    <option value="">انتخاب پرسنل...</option>
                    {employees.map((emp) => (
                      <option key={emp.employeeId} value={emp.employeeId}>{emp.employeeName} ({emp.position})</option>
                    ))}
                  </select>
                </label>

                <label className="bkp-field">
                  <span>انتخاب سریع از قوانین (اختیاری)</span>
                  <select
                    value={logForm.ruleId}
                    onChange={(e) => {
                      const rule = rules.find((r) => r.id === e.target.value)
                      if (rule) {
                        setLogForm((f) => ({
                          ...f,
                          ruleId: rule.id,
                          title: rule.title,
                          type: rule.type === 'Reward' || rule.type === 1 ? 1 : 0,
                          category: CATEGORIES.find((c) => c.key === rule.category || c.value === rule.category)?.value ?? 0,
                          scoreImpact: Math.abs(rule.scoreImpact),
                          amountImpact: rule.amountImpact,
                        }))
                      } else {
                        setLogForm((f) => ({ ...f, ruleId: '' }))
                      }
                    }}
                  >
                    <option value="">— ثبت سفارشی —</option>
                    {rules.filter((r) => r.isActive).map((r) => (
                      <option key={r.id} value={r.id}>
                        {r.title} ({r.scoreImpact > 0 ? `+${r.scoreImpact}` : r.scoreImpact} امتیاز)
                      </option>
                    ))}
                  </select>
                </label>

                <label className="bkp-field">
                  <span>نوع واقعه</span>
                  <select value={logForm.type} onChange={(e) => setLogForm((f) => ({ ...f, type: Number(e.target.value) }))}>
                    <option value={0}>جریمه / تذکر (منفی)</option>
                    <option value={1}>پاداش / تشویق (مثبت)</option>
                  </select>
                </label>

                <label className="bkp-field">
                  <span>دسته‌بندی</span>
                  <select value={logForm.category} onChange={(e) => setLogForm((f) => ({ ...f, category: Number(e.target.value) }))}>
                    {CATEGORIES.map((c) => (
                      <option key={c.value} value={c.value}>{c.label}</option>
                    ))}
                  </select>
                </label>

                <label className="bkp-field">
                  <span>عنوان واقعه *</span>
                  <input required value={logForm.title} onChange={(e) => setLogForm((f) => ({ ...f, title: e.target.value }))} placeholder="مثلاً مشتری‌مداری عالی / استفاده از موبایل..." />
                </label>

                <label className="bkp-field">
                  <span>اثر امتیازی</span>
                  <NumericInput min={0} value={logForm.scoreImpact} onValueChange={(val) => setLogForm((f) => ({ ...f, scoreImpact: val }))} />
                </label>

                <label className="bkp-field">
                  <span>مبلغ مستقیم (تومان — اختیاری)</span>
                  <NumericInput min={0} value={logForm.amountImpact} onValueChange={(val) => setLogForm((f) => ({ ...f, amountImpact: val }))} />
                </label>

                <label className="bkp-field">
                  <span>تاریخ وقوع (شمسی) *</span>
                  <ShamsiDatePicker value={logForm.occurredDate} showHint={false} onChange={(val) => setLogForm((f) => ({ ...f, occurredDate: val }))} />
                </label>
              </div>

              <label className="bkp-field">
                <span>دلیل و توضیحات کامل (الزامی برای شفافیت) *</span>
                <input required value={logForm.reason} onChange={(e) => setLogForm((f) => ({ ...f, reason: e.target.value }))} placeholder="توضیح دقیق واقعه برای ثبت در کارنامه باریستا..." />
              </label>

              <ImageUploader label="پیوست تصویر / مستندات (اختیاری)" token={token} value={logForm.attachmentUrl} onChange={(url) => setLogForm((f) => ({ ...f, attachmentUrl: url }))} />

              <div>
                <button type="submit" className="bkp-btn bkp-btn--primary" disabled={busy}>
                  {busy ? 'در حال ثبت...' : 'ثبت رکورد و ارسال اعلان به باریستا'}
                </button>
              </div>
            </form>
          )}

          <section className="bkp-card">
            <div className="bkp-card-head">
              <h3>تاریخچه وقایع KPI</h3>
              <div className="bkp-filters">
                <select value={logEmpFilter} onChange={(e) => setLogEmpFilter(e.target.value)}>
                  <option value="">همه پرسنل</option>
                  {employees.map((e) => (
                    <option key={e.employeeId} value={e.employeeId}>{e.employeeName}</option>
                  ))}
                </select>
                <select value={logCatFilter} onChange={(e) => setLogCatFilter(e.target.value)}>
                  <option value="">همه دسته‌ها</option>
                  {CATEGORIES.map((c) => (
                    <option key={c.value} value={c.value}>{c.label}</option>
                  ))}
                </select>
              </div>
            </div>

            <div className="bkp-table-wrap">
              <table className="bkp-table">
                <thead>
                  <tr>
                    <th>تاریخ</th>
                    <th>پرسنل</th>
                    <th>عنوان و دلیل</th>
                    <th>دسته</th>
                    <th>امتیاز / مبلغ</th>
                    <th>وضعیت</th>
                    {isSuperAdmin && <th>عملیات</th>}
                  </tr>
                </thead>
                <tbody>
                  {logs.map((l) => (
                    <tr key={l.id} className={l.isOverridden ? 'is-overridden' : ''}>
                      <td>{gregorianIsoToShamsiLabel(l.occurredDate)}</td>
                      <td><strong>{l.employeeName}</strong></td>
                      <td>
                        <strong>{l.title}</strong>
                        <div className="bkp-muted">{l.reason}</div>
                        {l.overrideReason && <div className="bkp-muted">لاگ تغییر: {l.overrideReason}</div>}
                        {l.attachmentUrl && (
                          <a href={normalizeImageUrl(l.attachmentUrl)} target="_blank" rel="noreferrer" className="bkp-link">
                            مستندات ↗
                          </a>
                        )}
                      </td>
                      <td>{categoryLabel(l.category)}</td>
                      <td>
                        <strong className={l.type === 'Reward' ? 'is-plus' : 'is-minus'}>
                          {l.type === 'Reward' ? `+${toPersianNumber(Math.abs(l.scoreImpact))}` : `−${toPersianNumber(Math.abs(l.scoreImpact))}`}
                        </strong>
                        {Number(l.amountImpact) > 0 && <div className="bkp-muted">{formatToman(l.amountImpact)}</div>}
                      </td>
                      <td>{l.isOverridden ? 'لغو شده' : 'اعمال‌شده'}</td>
                      {isSuperAdmin && (
                        <td>
                          <button type="button" className="bkp-btn bkp-btn--sm" onClick={() => handleOverrideLog(l)}>
                            {l.isOverridden ? 'بازگردانی' : 'لغو (Override)'}
                          </button>
                        </td>
                      )}
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </section>
        </div>
      )}

      {/* ── TAB 3: CHECKLISTS & DAILY WASTE LOG ── */}
      {tab === 'operations' && (
        <div className="bkp-stack">
          <section className="bkp-card">
            <div className="bkp-card-head">
              <h3>چک‌لیست‌های ثبت‌شده امروز (Dial-in & Backflush)</h3>
            </div>
            {checklists.length === 0 ? (
              <p className="bkp-muted">امروز هنوز چک‌لیستی ثبت نشده است.</p>
            ) : (
              <div className="bkp-table-wrap">
                <table className="bkp-table">
                  <thead>
                    <tr>
                      <th>پرسنل</th>
                      <th>نوع چک‌لیست</th>
                      <th>وضعیت</th>
                      <th>یادداشت / عکس</th>
                    </tr>
                  </thead>
                  <tbody>
                    {checklists.map((c) => (
                      <tr key={c.id}>
                        <td><strong>{c.employeeName}</strong></td>
                        <td>{c.checklistType === 'OpeningDialIn' ? 'شروع شیفت (Dial-in)' : 'پایان شیفت (Backflush)'}</td>
                        <td>{c.isCompleted ? 'تکمیل‌شده' : 'ناقص'}</td>
                        <td>
                          {c.note || '—'}{' '}
                          {c.photoUrl && (
                            <a href={normalizeImageUrl(c.photoUrl)} target="_blank" rel="noreferrer" className="bkp-link">
                              مشاهده عکس ↗
                            </a>
                          )}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </section>

          {isSuperAdmin && (
            <form className="bkp-card" onSubmit={handleCreateWaste}>
              <div className="bkp-card-head">
                <h3>ثبت ضایعات روزانه (شیر، دان قهوه و مواد اولیه)</h3>
                <button type="button" className="bkp-btn" disabled={busy} onClick={handleEvaluateWaste}>
                  ارزیابی خودکار ضایعات ماه
                </button>
              </div>
              <div className="bkp-form-grid">
                <label className="bkp-field">
                  <span>ماده اولیه *</span>
                  <select required value={wasteForm.ingredientId} onChange={(e) => setWasteForm((f) => ({ ...f, ingredientId: e.target.value }))}>
                    <option value="">انتخاب ماده اولیه...</option>
                    {(ingredientOptions || []).map((ing) => (
                      <option key={ing.id} value={ing.id}>{ing.persianName || ing.name} ({ing.unit})</option>
                    ))}
                  </select>
                </label>
                <label className="bkp-field">
                  <span>مقدار ضایعات *</span>
                  <NumericInput min={0.01} allowDecimal value={wasteForm.quantity} onValueChange={(val) => setWasteForm((f) => ({ ...f, quantity: val }))} />
                </label>
                <label className="bkp-field">
                  <span>باریستا / شیفت (اختیاری)</span>
                  <select value={wasteForm.employeeId} onChange={(e) => setWasteForm((f) => ({ ...f, employeeId: e.target.value }))}>
                    <option value="">عمومی شیفت</option>
                    {employees.map((emp) => (
                      <option key={emp.employeeId} value={emp.employeeId}>{emp.employeeName}</option>
                    ))}
                  </select>
                </label>
                <label className="bkp-field">
                  <span>تاریخ (شمسی)</span>
                  <ShamsiDatePicker value={wasteForm.workDate} showHint={false} onChange={(val) => setWasteForm((f) => ({ ...f, workDate: val }))} />
                </label>
              </div>
              <label className="bkp-field">
                <span>دلیل ضایعات *</span>
                <input required value={wasteForm.reason} onChange={(e) => setWasteForm((f) => ({ ...f, reason: e.target.value }))} placeholder="مثلاً سوختن شیر، تنظیم آسیاب، انقضا..." />
              </label>
              <div>
                <button type="submit" className="bkp-btn bkp-btn--primary" disabled={busy}>ثبت ضایعات</button>
              </div>
            </form>
          )}

          <section className="bkp-card">
            <h3>لیست ضایعات ماه</h3>
            <div className="bkp-table-wrap">
              <table className="bkp-table">
                <thead>
                  <tr>
                    <th>تاریخ</th>
                    <th>ماده اولیه</th>
                    <th>مقدار</th>
                    <th>هزینه تخمینی</th>
                    <th>پرسنل</th>
                    <th>دلیل</th>
                  </tr>
                </thead>
                <tbody>
                  {wasteLogs.map((w) => (
                    <tr key={w.id}>
                      <td>{gregorianIsoToShamsiLabel(w.workDate)}</td>
                      <td><strong>{w.ingredientName}</strong></td>
                      <td>{toPersianNumber(w.quantity)} {w.unit}</td>
                      <td>{formatToman(w.estimatedCost)}</td>
                      <td>{w.employeeName}</td>
                      <td>{w.reason}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </section>
        </div>
      )}

      {/* ── TAB 4: RULES & SETTINGS (SUPERADMIN ONLY) ── */}
      {tab === 'config' && (
        <div className="bkp-stack">
          {isSuperAdmin && settingsForm && (
            <form className="bkp-card" onSubmit={handleSaveSettings}>
              <h3>تنظیمات سقف و پایه عملکرد (KPI Settings)</h3>
              <div className="bkp-form-grid">
                <label className="bkp-field">
                  <span>امتیاز شروع ماهانه (Base Score)</span>
                  <NumericInput min={10} value={settingsForm.baseKpiScore} onValueChange={(v) => setSettingsForm((s) => ({ ...s, baseKpiScore: v }))} />
                </label>
                <label className="bkp-field">
                  <span>درصد صندوق پاداش عملکرد از حقوق پایه (٪)</span>
                  <NumericInput min={0} max={100} allowDecimal value={settingsForm.kpiBonusPoolPercent} onValueChange={(v) => setSettingsForm((s) => ({ ...s, kpiBonusPoolPercent: v }))} />
                </label>
                <label className="bkp-field">
                  <span>یا مبلغ ثابت صندوق پاداش (تومان — ۰ = درصدی)</span>
                  <NumericInput min={0} value={settingsForm.kpiBonusPoolFixedAmount} onValueChange={(v) => setSettingsForm((s) => ({ ...s, kpiBonusPoolFixedAmount: v }))} />
                </label>
                <label className="bkp-field">
                  <span>سقف مجاز کسر جریمه از حقوق پایه (٪)</span>
                  <NumericInput min={0} max={100} allowDecimal value={settingsForm.maxPenaltyCapPercent} onValueChange={(v) => setSettingsForm((s) => ({ ...s, maxPenaltyCapPercent: v }))} />
                </label>
                <label className="bkp-field">
                  <span>دقیقه ارفاق تأخیر ورود (Grace Period)</span>
                  <NumericInput min={0} max={120} value={settingsForm.gracePeriodMinutes} onValueChange={(v) => setSettingsForm((s) => ({ ...s, gracePeriodMinutes: v }))} />
                </label>
                <label className="bkp-field">
                  <span>سقف مجاز ضایعات نسبت به فروش (٪)</span>
                  <NumericInput min={0} max={100} allowDecimal value={settingsForm.allowedWastePercent} onValueChange={(v) => setSettingsForm((s) => ({ ...s, allowedWastePercent: v }))} />
                </label>
                <label className="bkp-field">
                  <span>امتیاز منفی خودکار تأخیر ورود</span>
                  <NumericInput min={0} value={Math.abs(settingsForm.latePenaltyScore)} onValueChange={(v) => setSettingsForm((s) => ({ ...s, latePenaltyScore: v }))} />
                </label>
                <label className="bkp-field">
                  <span>تارگت فروش ماهانه باریستا (تومان)</span>
                  <NumericInput min={0} value={settingsForm.monthlySalesTarget} onValueChange={(v) => setSettingsForm((s) => ({ ...s, monthlySalesTarget: v }))} />
                </label>
                <label className="bkp-field">
                  <span>درصد پاداش مازاد فروش از تارگت (٪)</span>
                  <NumericInput min={0} max={50} allowDecimal value={settingsForm.salesExcessBonusPercent} onValueChange={(v) => setSettingsForm((s) => ({ ...s, salesExcessBonusPercent: v }))} />
                </label>
                <label className="bkp-field">
                  <span>درصد پورسانت فروش دسته‌های آپسل (٪)</span>
                  <NumericInput min={0} max={50} allowDecimal value={settingsForm.upsellCommissionPercent} onValueChange={(v) => setSettingsForm((s) => ({ ...s, upsellCommissionPercent: v }))} />
                </label>
              </div>

              <div className="bkp-upsell-box">
                <span className="bkp-muted">دسته‌های مشمول پورسانت فروش (سیگنچر، ماکتل، کیک و...):</span>
                <div className="bkp-upsell-chips">
                  {categories.map((cat) => {
                    const checked = (settingsForm.upsellCategoryIds || []).includes(cat.id)
                    return (
                      <label key={cat.id} className={`bkp-chip-check${checked ? ' is-on' : ''}`}>
                        <input
                          type="checkbox"
                          checked={checked}
                          onChange={(e) => {
                            const next = e.target.checked
                              ? [...(settingsForm.upsellCategoryIds || []), cat.id]
                              : (settingsForm.upsellCategoryIds || []).filter((id) => id !== cat.id)
                            setSettingsForm((s) => ({ ...s, upsellCategoryIds: next }))
                          }}
                        />
                        <span>{cat.name}</span>
                      </label>
                    )
                  })}
                </div>
              </div>

              <label className="bkp-check-inline">
                <input
                  type="checkbox"
                  checked={Boolean(settingsForm.notifyBaristaBySms)}
                  onChange={(e) => setSettingsForm((s) => ({ ...s, notifyBaristaBySms: e.target.checked }))}
                />
                <span>ارسال پیامک (SMS) علاوه بر اعلان داخلی هنگام ثبت جریمه/پاداش و خلاصه هفتگی</span>
              </label>

              <div>
                <button type="submit" className="bkp-btn bkp-btn--primary" disabled={busy}>ذخیره تنظیمات KPI</button>
              </div>
            </form>
          )}

          {isSuperAdmin && (
            <form className="bkp-card" onSubmit={handleSaveRule}>
              <h3>{ruleForm.id ? 'ویرایش قانون KPI' : 'تعریف قانون جدید KPI'}</h3>
              <div className="bkp-form-grid">
                <label className="bkp-field">
                  <span>عنوان قانون *</span>
                  <input required value={ruleForm.title} onChange={(e) => setRuleForm((r) => ({ ...r, title: e.target.value }))} placeholder="مثلاً عدم شستشوی نازل بخار / رضایت ویژه مشتری" />
                </label>
                <label className="bkp-field">
                  <span>نوع</span>
                  <select value={ruleForm.type} onChange={(e) => setRuleForm((r) => ({ ...r, type: Number(e.target.value) }))}>
                    <option value={0}>جریمه (Penalty)</option>
                    <option value={1}>پاداش (Reward)</option>
                  </select>
                </label>
                <label className="bkp-field">
                  <span>دسته‌بندی</span>
                  <select value={ruleForm.category} onChange={(e) => setRuleForm((r) => ({ ...r, category: Number(e.target.value) }))}>
                    {CATEGORIES.map((c) => (
                      <option key={c.value} value={c.value}>{c.label}</option>
                    ))}
                  </select>
                </label>
                <label className="bkp-field">
                  <span>اثر امتیازی</span>
                  <NumericInput min={0} value={ruleForm.scoreImpact} onValueChange={(v) => setRuleForm((r) => ({ ...r, scoreImpact: v }))} />
                </label>
                <label className="bkp-field">
                  <span>مبلغ مستقیم (تومان — اختیاری)</span>
                  <NumericInput min={0} value={ruleForm.amountImpact} onValueChange={(v) => setRuleForm((r) => ({ ...r, amountImpact: v }))} />
                </label>
              </div>
              <div style={{ display: 'flex', gap: 8 }}>
                <button type="submit" className="bkp-btn bkp-btn--primary" disabled={busy}>
                  {ruleForm.id ? 'ذخیره تغییرات قانون' : '+ افزودن قانون'}
                </button>
                {ruleForm.id && (
                  <button type="button" className="bkp-btn" onClick={() => setRuleForm({ id: null, title: '', type: 0, category: 0, scoreImpact: 5, amountImpact: 0, isActive: true })}>
                    انصراف
                  </button>
                )}
              </div>
            </form>
          )}

          <section className="bkp-card">
            <h3>قوانین تعریف‌شده KPI ({toPersianNumber(rules.length)})</h3>
            <div className="bkp-table-wrap">
              <table className="bkp-table">
                <thead>
                  <tr>
                    <th>عنوان</th>
                    <th>نوع</th>
                    <th>دسته</th>
                    <th>امتیاز</th>
                    <th>مبلغ مستقیم</th>
                    {isSuperAdmin && <th>عملیات</th>}
                  </tr>
                </thead>
                <tbody>
                  {rules.map((r) => (
                    <tr key={r.id}>
                      <td><strong>{r.title}</strong></td>
                      <td>{r.type === 1 || r.type === 'Reward' ? 'پاداش' : 'جریمه'}</td>
                      <td>{categoryLabel(r.category)}</td>
                      <td className={r.scoreImpact >= 0 ? 'is-plus' : 'is-minus'}>
                        {r.scoreImpact >= 0 ? `+${toPersianNumber(r.scoreImpact)}` : toPersianNumber(r.scoreImpact)}
                      </td>
                      <td>{formatToman(r.amountImpact)}</td>
                      {isSuperAdmin && (
                        <td>
                          <button type="button" className="bkp-btn bkp-btn--sm" onClick={() => setRuleForm({ id: r.id, title: r.title, type: r.type === 'Reward' || r.type === 1 ? 1 : 0, category: CATEGORIES.find((c) => c.key === r.category || c.value === r.category)?.value ?? 0, scoreImpact: Math.abs(r.scoreImpact), amountImpact: r.amountImpact, isActive: r.isActive })}>ویرایش</button>{' '}
                          <button type="button" className="bkp-btn bkp-btn--sm bkp-btn--danger" onClick={() => handleDeleteRule(r.id)}>حذف</button>
                        </td>
                      )}
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </section>
        </div>
      )}
    </div>
  )
}
