import { useCallback, useEffect, useState } from 'react'
import { useAdmin } from '../context/AdminContext'
import { hasPermission, PERMISSIONS } from '../utils/adminPermissions'
import { formatDateTime, toPersianNumber } from '../utils/adminFormatters'
import { toPersianDigits } from '../utils/persianDigits'
import './PunchWidget.css'

function formatMinutesFa(minutes) {
  const m = Math.round(Number(minutes || 0))
  const h = Math.floor(m / 60)
  const rem = m % 60
  if (h <= 0) return `${toPersianDigits(rem)} دقیقه`
  if (rem === 0) return `${toPersianDigits(h)} ساعت`
  return `${toPersianDigits(h)} ساعت و ${toPersianDigits(rem)} دقیقه`
}

/**
 * Minimal, responsive panel-mounted punch in/out quick bar — actual presence (حضور واقعی).
 * - Managers with `admin.hr.update` see compact staff chips (horizontal scroll on mobile).
 * - Baristas/staff with `admin.hr.self-attendance` see their own read-only
 *   status + Check-In / Check-Out button (no edit/delete capability — SuperAdmin-only).
 */
export function PunchWidget() {
  const { session, apiRequest, getReadableError } = useAdmin()
  const token = session?.token
  const canManageAll = hasPermission(session, 'admin.hr.update')
  const canSelfAttend = hasPermission(session, PERMISSIONS.hr.selfAttendance)

  const [status, setStatus] = useState([])
  const [selfStatus, setSelfStatus] = useState(null)
  const [busy, setBusy] = useState(false)
  const [message, setMessage] = useState('')
  const [error, setError] = useState('')

  const load = useCallback(async () => {
    if (!token) return
    if (canManageAll) {
      try {
        const data = await apiRequest('/admin/hr/punches/status', { token })
        setStatus(Array.isArray(data) ? data : [])
      } catch (requestError) {
        setError(getReadableError(requestError))
      }
      return
    }

    if (canSelfAttend) {
      try {
        const data = await apiRequest('/admin/hr/punches/me', { token })
        setSelfStatus(data)
      } catch (requestError) {
        setError(getReadableError(requestError))
      }
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [token, canManageAll, canSelfAttend])

  useEffect(() => {
    load()
    const onUpdated = () => load()
    window.addEventListener('sugarista:attendance-updated', onUpdated)
    return () => window.removeEventListener('sugarista:attendance-updated', onUpdated)
  }, [load])

  if (!token || (!canManageAll && !canSelfAttend)) return null

  const punchStaff = async (employeeId, direction) => {
    if (busy) return
    setBusy(true)
    setError('')
    setMessage('')
    try {
      await apiRequest(`/admin/hr/punches/${direction}`, {
        method: 'POST',
        token,
        body: direction === 'in' ? { employeeId, note: null } : { employeeId },
      })
      setMessage(direction === 'in' ? 'ورود ثبت شد.' : 'خروج ثبت شد.')
      await load()
      window.dispatchEvent(new CustomEvent('sugarista:attendance-updated'))
    } catch (requestError) {
      setError(getReadableError(requestError))
    } finally {
      setBusy(false)
    }
  }

  const punchSelf = async () => {
    if (busy || !selfStatus?.linked) return
    const isIn = selfStatus.state === 'In'
    if (isIn) {
      const ok = window.confirm(`آیا شیفت شما (${selfStatus.employeeName}) تمام شده و خروج ثبت شود؟`)
      if (!ok) return
    }

    setBusy(true)
    setError('')
    setMessage('')
    try {
      const next = await apiRequest(`/admin/hr/punches/me/${isIn ? 'out' : 'in'}`, {
        method: 'POST',
        token,
        body: isIn ? undefined : { note: null },
      })
      setSelfStatus(next)
      setMessage(
        isIn
          ? `خروج ثبت شد — کارکرد امروز: ${formatMinutesFa(next.todayWorkedMinutes)}`
          : `ورود ${next.employeeName} با موفقیت ثبت شد.`,
      )
      window.dispatchEvent(new CustomEvent('sugarista:attendance-updated'))
    } catch (requestError) {
      setError(getReadableError(requestError))
    } finally {
      setBusy(false)
    }
  }

  const clockIcon = (
    <span className="pw-icon" aria-hidden="true">
      <svg viewBox="0 0 24 24" width="15" height="15" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
        <circle cx="12" cy="12" r="9" />
        <path d="M12 7v5l3 2" />
      </svg>
    </span>
  )

  // Self-attendance mode (Barista / staff on Admin Home — check-in/out only, zero edit)
  if (!canManageAll && canSelfAttend) {
    if (!selfStatus) return null
    const isIn = selfStatus.state === 'In'
    return (
      <section className="pw-card" aria-label="اعلام حضور من">
        <div className="pw-self-row">
          <div className="pw-chip-main">
            {clockIcon}
            <div className="pw-chip-copy">
              <strong className="pw-chip-name">
                {selfStatus.linked ? selfStatus.employeeName : session?.displayName || 'کاربر'}
              </strong>
              <span className="pw-chip-sub">
                {!selfStatus.linked
                  ? 'حساب کاربری به پرونده پرسنل متصل نشده است (با مدیر کل هماهنگ کنید).'
                  : isIn && selfStatus.punchInAt
                    ? `در حال شیفت · ورود ${formatDateTime(selfStatus.punchInAt)}`
                    : selfStatus.todayWorkedMinutes > 0
                      ? `کارکرد امروز: ${formatMinutesFa(selfStatus.todayWorkedMinutes)}`
                      : 'امروز هنوز ورودی ثبت نشده است'}
              </span>
            </div>
          </div>

          {selfStatus.linked ? (
            <button
              type="button"
              disabled={busy}
              className={`pw-btn${isIn ? ' pw-btn--out' : ''}`}
              onClick={punchSelf}
            >
              {busy ? 'در حال ثبت...' : isIn ? 'ثبت خروج' : 'ثبت ورود'}
            </button>
          ) : null}
        </div>
        {message ? <span className="pw-feedback">{message}</span> : null}
        {error ? <span className="pw-feedback pw-feedback--err">{error}</span> : null}
      </section>
    )
  }

  if (status.length === 0) return null

  const presentCount = status.filter((item) => item.state === 'In').length

  return (
    <section className="pw-card" aria-label="حضور و غیاب پرسنل">
      <div className="pw-head">
        <div className="pw-title-group">
          {clockIcon}
          <h3>حضور و غیاب سریع</h3>
          <span className="pw-count-badge">
            {toPersianNumber(presentCount)} / {toPersianNumber(status.length)} حاضر
          </span>
        </div>
        {message ? <span className="pw-feedback">{message}</span> : null}
        {error ? <span className="pw-feedback pw-feedback--err">{error}</span> : null}
      </div>

      <div className="pw-list">
        {status.map((item) => {
          const isIn = item.state === 'In'
          const initial = (item.employeeName || '؟').trim().charAt(0)
          return (
            <div key={item.employeeId} className={`pw-chip${isIn ? ' pw-chip--in' : ''}`}>
              <div className="pw-chip-main">
                <span className="pw-avatar" aria-hidden="true">{initial}</span>
                <div className="pw-chip-copy">
                  <span className="pw-chip-name">{item.employeeName}</span>
                  <span className="pw-chip-sub">
                    {item.punchInAt ? `ورود ${formatDateTime(item.punchInAt)}` : 'بدون ورود امروز'}
                  </span>
                </div>
              </div>
              <button
                type="button"
                disabled={busy}
                className={`pw-btn${isIn ? ' pw-btn--out' : ''}`}
                onClick={() => punchStaff(item.employeeId, isIn ? 'out' : 'in')}
              >
                {isIn ? 'خروج' : 'ورود'}
              </button>
            </div>
          )
        })}
      </div>
    </section>
  )
}
