import { useCallback, useEffect, useState } from 'react'
import { useAdmin } from '../context/AdminContext'
import { hasPermission, PERMISSIONS } from '../utils/adminPermissions'
import { formatDateTime } from '../utils/adminFormatters'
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
 * Panel-mounted punch in/out quick bar — actual presence (حضور واقعی).
 * - Managers with `admin.hr.update` see all staff chips.
 * - Baristas/staff with `admin.hr.self-attendance` see their own read-only
 *   status + Check-In / Check-Out button right on the Admin Home/Dashboard
 *   (no edit/delete capability — editing is SuperAdmin-only).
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

  // Self-attendance mode (Barista / staff on Admin Home — check-in/out only, zero edit)
  if (!canManageAll && canSelfAttend) {
    if (!selfStatus) return null
    const isIn = selfStatus.state === 'In'
    return (
      <section className="panel punch-widget">
        <div className="punch-widget-head">
          <h3>اعلام حضور من</h3>
          {message ? <span className="punch-widget-message">{message}</span> : null}
          {error ? <span className="punch-widget-message punch-widget-error">{error}</span> : null}
        </div>
        <div className="punch-widget-body">
          {!selfStatus.linked ? (
            <div className="punch-chip punch-chip-none">
              <span className="punch-chip-name">{session?.displayName || 'کاربر'}</span>
              <span className="punch-chip-sub">
                حساب کاربری شما هنوز به پرونده پرسنل متصل نشده است (با مدیر کل هماهنگ کنید).
              </span>
            </div>
          ) : (
            <div className={`punch-chip punch-chip-${(selfStatus.state || 'NotPunched').toLowerCase().replace('notpunched', 'none')}`}>
              <span className="punch-chip-name">{selfStatus.employeeName}</span>
              <span className="punch-chip-sub">
                {isIn && selfStatus.punchInAt
                  ? `در حال شیفت — ورود: ${formatDateTime(selfStatus.punchInAt)}`
                  : selfStatus.todayWorkedMinutes > 0
                    ? `کارکرد امروز: ${formatMinutesFa(selfStatus.todayWorkedMinutes)}`
                    : 'امروز هنوز ورودی ثبت نشده است'}
              </span>
              <button
                type="button"
                disabled={busy}
                className={`punch-button${isIn ? ' punch-button-out' : ''}`}
                onClick={punchSelf}
              >
                {busy ? 'در حال ثبت...' : isIn ? 'ثبت خروج' : 'ثبت ورود'}
              </button>
            </div>
          )}
        </div>
      </section>
    )
  }

  if (status.length === 0) return null

  return (
    <section className="panel punch-widget">
      <div className="punch-widget-head">
        <h3>حضور و غیاب (Punch)</h3>
        {message ? <span className="punch-widget-message">{message}</span> : null}
        {error ? <span className="punch-widget-message punch-widget-error">{error}</span> : null}
      </div>
      <div className="punch-widget-body">
        {status.map((item) => (
          <div key={item.employeeId} className={`punch-chip punch-chip-${item.state.toLowerCase().replace('notpunched', 'none')}`}>
            <span className="punch-chip-name">{item.employeeName}</span>
            <span className="punch-chip-sub">
              {item.punchInAt ? `ورود ${formatDateTime(item.punchInAt)}` : 'امروز پانچی ندارد'}
            </span>
            <button
              type="button"
              disabled={busy}
              className={`punch-button${item.state === 'In' ? ' punch-button-out' : ''}`}
              onClick={() => punchStaff(item.employeeId, item.state === 'In' ? 'out' : 'in')}
            >
              {item.state === 'In' ? 'ثبت خروج' : 'ثبت ورود'}
            </button>
          </div>
        ))}
      </div>
    </section>
  )
}
