import { useCallback, useEffect, useMemo, useState } from 'react'
import { useAdmin } from '../context/AdminContext'
import { apiRequest, getReadableError } from '../utils/adminApi.js'
import { formatDuration, toPersianNumber } from '../utils/adminFormatters.js'
import { hasPermission, PERMISSIONS } from '../utils/adminPermissions.js'
import { toPersianDigits } from '../utils/persianDigits.js'
import { formatShamsiDateOnly, formatShamsiDateTime } from '../utils/staffTasksHelpers.js'
import './MyHrPage.css'

const PAY_KIND_LABELS = {
  Monthly: 'حقوق ثابت ماهانه',
  Hourly: 'ساعتی',
  ShiftBased: 'شیفتی',
  CommissionOnly: 'فقط پورسانت',
  MonthlyPlusCommission: 'ثابت + پورسانت',
  HourlyPlusCommission: 'ساعتی + پورسانت',
}

const WEEKDAYS = ['یکشنبه', 'دوشنبه', 'سه‌شنبه', 'چهارشنبه', 'پنجشنبه', 'جمعه', 'شنبه']

const TASK_PRIORITY_LABELS = {
  Normal: 'عادی',
  High: 'مهم',
  Critical: 'حیاتی',
}

const PAYROLL_STATUS_LABELS = {
  Draft: 'پیش‌نویس',
  Paid: 'پرداخت‌شده',
}

function formatAmount(amount, unit) {
  const value = toPersianNumber(amount)
  if (unit) return `${value} ${unit}`
  return value
}

function formatClock(iso) {
  if (!iso) return '—'
  const date = new Date(iso)
  if (Number.isNaN(date.getTime())) return '—'
  return new Intl.DateTimeFormat('fa-IR', {
    hour: '2-digit',
    minute: '2-digit',
    hour12: false,
    timeZone: 'Asia/Tehran',
  }).format(date)
}

function KpiList({ title, subtitle, entries, tone }) {
  return (
    <section className={`myhr-card myhr-kpi-card myhr-tone-${tone}`}>
      <div className="myhr-card-head">
        <div>
          <h3>{title}</h3>
          {subtitle ? <p>{subtitle}</p> : null}
        </div>
        <span className="myhr-count-pill">{toPersianDigits(entries.length)} مورد</span>
      </div>

      {entries.length === 0 ? (
        <p className="myhr-empty">موردی برای نمایش ثبت نشده است.</p>
      ) : (
        <div className="myhr-kpi-list">
          {entries.map((entry) => (
            <article key={entry.id} className="myhr-kpi-item">
              <div className="myhr-kpi-main">
                <strong>{entry.definitionTitle}</strong>
                {entry.definitionDescription ? (
                  <span className="myhr-kpi-desc">{entry.definitionDescription}</span>
                ) : null}
              </div>
              <div className="myhr-kpi-meta">
                <span className="myhr-kpi-amount">
                  {formatAmount(entry.amount, entry.definitionUnit || (tone === 'kpi' ? null : 'تومان'))}
                </span>
                <span className="myhr-kpi-period">
                  دوره: {toPersianDigits(String(entry.periodMonth).padStart(2, '0'))}/
                  {toPersianDigits(entry.periodYear)}
                </span>
                {entry.targetValue != null ? (
                  <span className="myhr-kpi-target">
                    هدف: {formatAmount(entry.targetValue, entry.definitionUnit)}
                  </span>
                ) : null}
              </div>
              {entry.note ? <p className="myhr-kpi-note">{entry.note}</p> : null}
            </article>
          ))}
        </div>
      )}
    </section>
  )
}

export function MyHrPage() {
  const { session, apiRequest: scopedRequest, getReadableError: scopedError } = useAdmin()
  const token = session?.token
  const request = scopedRequest || apiRequest
  const readableError = scopedError || getReadableError
  const canAdminView = hasPermission(session, PERMISSIONS.hr.view)

  const [overview, setOverview] = useState(null)
  const [loading, setLoading] = useState(false)
  const [error, setError] = useState('')
  const [employees, setEmployees] = useState([])
  const [employeesLoaded, setEmployeesLoaded] = useState(!canAdminView)
  const [selectedEmployeeId, setSelectedEmployeeId] = useState('')

  const loadOverview = useCallback(async (employeeId) => {
    if (!token) return
    setLoading(true)
    setError('')
    try {
      const query = employeeId ? `?employeeId=${encodeURIComponent(employeeId)}` : ''
      const data = await request(`/admin/hr/me/overview${query}`, { token })
      setOverview(data)
    } catch (requestError) {
      setOverview(null)
      setError(readableError(requestError))
    } finally {
      setLoading(false)
    }
  }, [request, readableError, token])

  useEffect(() => {
    if (!token || !canAdminView) {
      setEmployeesLoaded(true)
      return undefined
    }

    let cancelled = false
    setEmployeesLoaded(false)
    request('/admin/hr/employees?page=1&pageSize=200', { token })
      .then((data) => {
        if (cancelled) return
        const list = Array.isArray(data?.items) ? data.items : []
        setEmployees(list)
        const preferred = list.find((item) => item.isActive) || list[0]
        setSelectedEmployeeId(preferred?.id ?? '')
      })
      .catch((requestError) => {
        if (cancelled) return
        setError(readableError(requestError))
      })
      .finally(() => {
        if (!cancelled) setEmployeesLoaded(true)
      })

    return () => {
      cancelled = true
    }
  }, [canAdminView, readableError, request, token])

  useEffect(() => {
    if (!token || !employeesLoaded) return
    if (canAdminView && !selectedEmployeeId && employees.length > 0) return
    loadOverview(selectedEmployeeId)
  }, [canAdminView, employees.length, employeesLoaded, loadOverview, selectedEmployeeId, token])

  const selectedEmployee = useMemo(
    () => employees.find((item) => item.id === selectedEmployeeId) || null,
    [employees, selectedEmployeeId],
  )

  const summaryCards = useMemo(() => {
    if (!overview?.linked) return []
    const cards = []
    if (Array.isArray(overview.kpiEntries)) {
      cards.push({ key: 'kpi', label: 'شاخص‌های KPI', value: overview.kpiEntries.length, tone: 'kpi' })
    }
    if (Array.isArray(overview.fineEntries)) {
      cards.push({ key: 'fines', label: 'جریمه‌ها', value: overview.fineEntries.length, tone: 'fine' })
    }
    if (Array.isArray(overview.rewardEntries)) {
      cards.push({ key: 'rewards', label: 'پاداش‌ها', value: overview.rewardEntries.length, tone: 'reward' })
    }
    if (Array.isArray(overview.workLogs)) {
      const totalHours = overview.workLogs.reduce((sum, log) => sum + Number(log.workedHours || 0), 0)
      cards.push({ key: 'hours', label: 'جمع کارکرد ثبت‌شده', value: `${toPersianNumber(Math.round(totalHours * 10) / 10)} ساعت`, tone: 'muted' })
    }
    return cards
  }, [overview])

  const profile = overview?.profile
  const profileRows = []
  if (profile) {
    if (profile.position) profileRows.push(['سمت شغلی', profile.position])
    if (profile.phoneNumber) profileRows.push(['شماره تماس', toPersianDigits(profile.phoneNumber)])
    if (profile.nationalId) profileRows.push(['کد ملی', toPersianDigits(profile.nationalId)])
    if (profile.hireDate) profileRows.push(['تاریخ شروع به کار', formatShamsiDateOnly(profile.hireDate)])
    if (profile.notes) profileRows.push(['یادداشت', profile.notes])
  }

  return (
    <section className="panel-stack myhr-page">
      <section className="panel myhr-head">
        <div className="myhr-head-copy">
          <p className="myhr-eyebrow">منابع انسانی</p>
          <h2>پروندهٔ من</h2>
          <p className="myhr-subtitle">
            این صفحه فقط اطلاعاتی را نشان می‌دهد که مدیر برای شما فعال کرده است.
            {canAdminView ? ' شما به عنوان مدیر می‌توانید پروندهٔ هر پرسنل را همان‌طور که خودش می‌بیند preview کنید.' : ''}
          </p>
        </div>

        {canAdminView ? (
          <div className="myhr-admin-bar">
            <label>
              <span>مشاهدهٔ پروندهٔ پرسنل</span>
              <select
                value={selectedEmployeeId}
                onChange={(event) => setSelectedEmployeeId(event.target.value)}
                aria-label="انتخاب پرسنل برای مشاهده"
              >
                {employees.length === 0 ? <option value="">پرونده‌ای ثبت نشده</option> : null}
                {employees.map((employee) => (
                  <option key={employee.id} value={employee.id}>
                    {employee.persianName}{employee.position ? ` — ${employee.position}` : ''}
                  </option>
                ))}
              </select>
            </label>
            <button
              type="button"
              className="ghost-button"
              disabled={loading || (employees.length > 0 && !selectedEmployee)}
              onClick={() => loadOverview(selectedEmployeeId)}
            >
              بروزرسانی
            </button>
          </div>
        ) : (
          <button
            type="button"
            className="ghost-button myhr-refresh"
            disabled={loading}
            onClick={() => loadOverview(selectedEmployeeId)}
          >
            بروزرسانی
          </button>
        )}
      </section>

      {error ? <p className="feedback feedback-error">{error}</p> : null}
      {loading && !overview ? <p className="myhr-loading">در حال بارگذاری پرونده…</p> : null}

      {!loading && overview && !overview.linked ? (
        <section className="panel myhr-unlinked">
          <div className="myhr-unlinked-icon" aria-hidden="true">!</div>
          <h3>پروندهٔ پرسنلی متصل نشده است</h3>
          <p>{overview.message || 'حساب کاربری شما هنوز به پرونده پرسنلی متصل نشده است.'}</p>
        </section>
      ) : null}

      {overview?.linked && profile ? (
        <>
          <section className="panel myhr-hero">
            <div className="myhr-hero-main">
              <div className="myhr-avatar" aria-hidden="true">
                {profile.persianName?.trim()?.charAt(0) || 'پ'}
              </div>
              <div>
                <h3>{profile.persianName}</h3>
                <p>
                  {profile.position ? `${profile.position} · ` : ''}
                  {profile.isActive ? 'پرسنل فعال' : 'پرسنل غیرفعال'}
                </p>
              </div>
            </div>
            {summaryCards.length > 0 ? (
              <div className="myhr-summary-grid">
                {summaryCards.map((card) => (
                  <div key={card.key} className={`myhr-summary-card myhr-summary-${card.tone}`}>
                    <span>{card.label}</span>
                    <strong>{typeof card.value === 'number' ? toPersianDigits(card.value) : card.value}</strong>
                  </div>
                ))}
              </div>
            ) : null}
          </section>

          {profileRows.length > 0 ? (
            <section className="panel myhr-card">
              <div className="myhr-card-head">
                <div>
                  <h3>اطلاعات پرسنلی</h3>
                  <p>فیلدهای نمایش‌داده‌شده توسط مدیر تعیین می‌شوند.</p>
                </div>
              </div>
              <dl className="myhr-profile-grid">
                {profileRows.map(([label, value]) => (
                  <div key={label}>
                    <dt>{label}</dt>
                    <dd>{value}</dd>
                  </div>
                ))}
              </dl>
            </section>
          ) : null}

          {overview.payPlan ? (
            <section className="panel myhr-card">
              <div className="myhr-card-head">
                <div>
                  <h3>ساختار پرداخت</h3>
                  <p>{PAY_KIND_LABELS[overview.payPlan.kind] || overview.payPlan.kind}</p>
                </div>
              </div>
              <div className="myhr-plan-grid">
                {overview.payPlan.salaryAmount > 0 ? (
                  <div><span>حقوق ثابت ماهانه</span><strong>{toPersianNumber(overview.payPlan.salaryAmount)} تومان</strong></div>
                ) : null}
                {overview.payPlan.hourlyRate > 0 ? (
                  <div><span>نرخ هر ساعت</span><strong>{toPersianNumber(overview.payPlan.hourlyRate)} تومان</strong></div>
                ) : null}
                {overview.payPlan.shiftRate > 0 ? (
                  <div><span>نرخ هر شیفت</span><strong>{toPersianNumber(overview.payPlan.shiftRate)} تومان</strong></div>
                ) : null}
                {overview.payPlan.commissionPercent > 0 ? (
                  <div><span>درصد پورسانت</span><strong>{toPersianNumber(overview.payPlan.commissionPercent)}٪</strong></div>
                ) : null}
                <div><span>ضریب اضافه‌کار</span><strong>{toPersianNumber(overview.payPlan.overtimeMultiplier)}</strong></div>
              </div>
              {overview.payPlan.notes ? <p className="myhr-card-note">{overview.payPlan.notes}</p> : null}
            </section>
          ) : null}

          {Array.isArray(overview.kpiEntries) ? (
            <KpiList
              title="شاخص‌های KPI"
              subtitle="ارزیابی‌های عملکردی ثبت‌شده برای شما"
              entries={overview.kpiEntries}
              tone="kpi"
            />
          ) : null}

          {Array.isArray(overview.rewardEntries) ? (
            <KpiList
              title="پاداش‌ها"
              subtitle="پاداش‌های ثبت‌شده توسط مدیر"
              entries={overview.rewardEntries}
              tone="reward"
            />
          ) : null}

          {Array.isArray(overview.fineEntries) ? (
            <KpiList
              title="جریمه‌ها"
              subtitle="جریمه‌های ثبت‌شده توسط مدیر"
              entries={overview.fineEntries}
              tone="fine"
            />
          ) : null}

          {Array.isArray(overview.workLogs) ? (
            <section className="panel myhr-card">
              <div className="myhr-card-head">
                <div>
                  <h3>کارکرد و حضور دستی</h3>
                  <p>آخرین کارکردهای ثبت‌شده برای شما</p>
                </div>
                <span className="myhr-count-pill">{toPersianDigits(overview.workLogs.length)} روز</span>
              </div>
              {overview.workLogs.length === 0 ? (
                <p className="myhr-empty">کارکردی ثبت نشده است.</p>
              ) : (
                <div className="myhr-table-wrap">
                  <table className="admin-table">
                    <thead>
                      <tr>
                        <th>تاریخ</th>
                        <th>کارکرد (ساعت)</th>
                        <th>اضافه‌کار</th>
                        <th>تعداد شیفت</th>
                        <th>توضیح</th>
                      </tr>
                    </thead>
                    <tbody>
                      {overview.workLogs.map((log, index) => (
                        <tr key={`${log.workDate}-${index}`}>
                          <td>{formatShamsiDateOnly(log.workDate)}</td>
                          <td>{toPersianNumber(log.workedHours)}</td>
                          <td>{toPersianNumber(log.overtimeHours)}</td>
                          <td>{toPersianDigits(log.shiftCount)}</td>
                          <td>{log.note || '—'}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}
            </section>
          ) : null}

          {Array.isArray(overview.punches) ? (
            <section className="panel myhr-card">
              <div className="myhr-card-head">
                <div>
                  <h3>حضور و غیاب</h3>
                  <p>ثبت‌های ورود و خروج شما</p>
                </div>
                <span className="myhr-count-pill">{toPersianDigits(overview.punches.length)} رکورد</span>
              </div>
              {overview.punches.length === 0 ? (
                <p className="myhr-empty">رکورد حضوری ثبت نشده است.</p>
              ) : (
                <div className="myhr-table-wrap">
                  <table className="admin-table">
                    <thead>
                      <tr>
                        <th>تاریخ</th>
                        <th>ورود</th>
                        <th>خروج</th>
                        <th>کارکرد</th>
                        <th>وضعیت</th>
                      </tr>
                    </thead>
                    <tbody>
                      {overview.punches.map((punch, index) => (
                        <tr key={`${punch.workDate}-${index}`}>
                          <td>{formatShamsiDateOnly(punch.workDate)}</td>
                          <td>{formatClock(punch.punchInAt)}</td>
                          <td>{formatClock(punch.punchOutAt)}</td>
                          <td>{punch.isOpen ? 'در حال شیفت' : formatDuration(Math.round(Number(punch.workedMinutes || 0)))}</td>
                          <td>
                            <span className={`myhr-status-pill${punch.isOpen ? ' is-open' : ''}`}>
                              {punch.isOpen ? 'شیفت باز' : 'بستهٔ‌شده'}
                            </span>
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}
            </section>
          ) : null}

          {Array.isArray(overview.shifts) ? (
            <section className="panel myhr-card">
              <div className="myhr-card-head">
                <div>
                  <h3>شیفت‌های مصوب هفتگی</h3>
                  <p>برنامهٔ شیفت تأییدشدهٔ شما</p>
                </div>
              </div>
              {overview.shifts.length === 0 ? (
                <p className="myhr-empty">شیفتی برای شما ثبت نشده است.</p>
              ) : (
                <div className="myhr-table-wrap">
                  <table className="admin-table">
                    <thead>
                      <tr>
                        <th>روز هفته</th>
                        <th>ساعت شروع</th>
                        <th>ساعت پایان</th>
                      </tr>
                    </thead>
                    <tbody>
                      {overview.shifts.map((shift, index) => (
                        <tr key={`${shift.weekday}-${shift.startTime}-${index}`}>
                          <td>{WEEKDAYS[shift.weekday] || `روز ${shift.weekday}`}</td>
                          <td>{toPersianDigits(shift.startTime)}</td>
                          <td>{toPersianDigits(shift.endTime)}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}
            </section>
          ) : null}

          {Array.isArray(overview.payroll) ? (
            <section className="panel myhr-card">
              <div className="myhr-card-head">
                <div>
                  <h3>فیش‌های حقوقی</h3>
                  <p>خلاصهٔ دوره‌های حقوق شما</p>
                </div>
                <span className="myhr-count-pill">{toPersianDigits(overview.payroll.length)} فیش</span>
              </div>
              {overview.payroll.length === 0 ? (
                <p className="myhr-empty">فیش حقوقی ثبت نشده است.</p>
              ) : (
                <div className="myhr-table-wrap">
                  <table className="admin-table">
                    <thead>
                      <tr>
                        <th>دوره</th>
                        <th>وضعیت</th>
                        <th>پایه</th>
                        <th>اضافه‌کار</th>
                        <th>پورسانت</th>
                        <th>پاداش</th>
                        <th>کسورات</th>
                        <th>مساعده</th>
                        <th>کسرکار</th>
                        <th>خالص پرداختی</th>
                        <th>تاریخ پرداخت</th>
                      </tr>
                    </thead>
                    <tbody>
                      {overview.payroll.map((entry) => (
                        <tr key={entry.id}>
                          <td>{toPersianDigits(entry.periodLabel || '—')}</td>
                          <td>
                            <span className={`myhr-status-pill${entry.status === 'Paid' ? ' is-paid' : ''}`}>
                              {PAYROLL_STATUS_LABELS[entry.status] || entry.status}
                            </span>
                          </td>
                          <td>{toPersianNumber(entry.basePay)}</td>
                          <td>{toPersianNumber(entry.overtimePay)}</td>
                          <td>{toPersianNumber(entry.commissionPay)}</td>
                          <td>{toPersianNumber(entry.bonus)}</td>
                          <td>{toPersianNumber(entry.deductions)}</td>
                          <td>{toPersianNumber(entry.advance)}</td>
                          <td>{toPersianNumber(entry.underworkDeduction)}</td>
                          <td className="myhr-strong-cell">{toPersianNumber(entry.totalPay)}</td>
                          <td>{entry.paidAt ? formatShamsiDateTime(entry.paidAt) : '—'}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}
            </section>
          ) : null}

          {Array.isArray(overview.tasks) ? (
            <section className="panel myhr-card">
              <div className="myhr-card-head">
                <div>
                  <h3>تسک‌های من</h3>
                  <p>تسک‌های فعال محول‌شده به شما</p>
                </div>
                <span className="myhr-count-pill">{toPersianDigits(overview.tasks.length)} تسک</span>
              </div>
              {overview.tasks.length === 0 ? (
                <p className="myhr-empty">تسک فعالی ندارید.</p>
              ) : (
                <div className="myhr-task-list">
                  {overview.tasks.map((task) => (
                    <article key={task.id} className="myhr-task-item">
                      <div>
                        <strong>{task.title}</strong>
                        {task.description ? <p>{task.description}</p> : null}
                      </div>
                      <div className="myhr-task-meta">
                        <span className={`myhr-priority myhr-priority-${String(task.priority || 'normal').toLowerCase()}`}>
                          {TASK_PRIORITY_LABELS[task.priority] || task.priority}
                        </span>
                        <span>{task.category}</span>
                        <span>ساعت {toPersianDigits(String(task.raiseTimeOfDay || '').slice(0, 5))}</span>
                      </div>
                    </article>
                  ))}
                </div>
              )}
            </section>
          ) : null}
        </>
      ) : null}
    </section>
  )
}
