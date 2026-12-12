import { useCallback, useEffect, useState } from 'react'
import { useAdmin } from '../context/AdminContext'
import { apiRequest, getReadableError } from '../utils/adminApi'
import { hasPermission, PERMISSIONS } from '../utils/adminPermissions'
import { toPersianDigits } from '../utils/persianDigits'
import './HeaderAttendancePill.css'

function formatElapsed(punchInAt) {
  if (!punchInAt) return '۰۰:۰۰'
  const diffMs = Math.max(0, Date.now() - new Date(punchInAt).getTime())
  const totalMin = Math.floor(diffMs / 60000)
  const h = Math.floor(totalMin / 60)
  const m = totalMin % 60
  return toPersianDigits(`${String(h).padStart(2, '0')}:${String(m).padStart(2, '0')}`)
}

function formatTehranTime(iso) {
  if (!iso) return ''
  try {
    return toPersianDigits(
      new Date(iso).toLocaleTimeString('fa-IR', {
        hour: '2-digit',
        minute: '2-digit',
        hour12: false,
        timeZone: 'Asia/Tehran',
      }),
    )
  } catch {
    return ''
  }
}

function formatMinutesFa(minutes) {
  const m = Math.round(Number(minutes || 0))
  const h = Math.floor(m / 60)
  const rem = m % 60
  if (h <= 0) return `${toPersianDigits(rem)} دقیقه`
  if (rem === 0) return `${toPersianDigits(h)} ساعت`
  return `${toPersianDigits(h)} ساعت و ${toPersianDigits(rem)} دقیقه`
}

export function HeaderAttendancePill() {
  const { session } = useAdmin()
  const canSelfAttend = Boolean(
    session?.token && hasPermission(session, PERMISSIONS.hr.selfAttendance),
  )

  const [status, setStatus] = useState(null)
  const [busy, setBusy] = useState(false)
  const [tick, setTick] = useState(0)
  const [toast, setToast] = useState(null) // { text, isError }

  const showToast = useCallback((text, isError = false) => {
    setToast({ text, isError })
    window.setTimeout(() => {
      setToast((cur) => (cur?.text === text ? null : cur))
    }, 4500)
  }, [])

  const loadStatus = useCallback(async () => {
    if (!canSelfAttend || !session?.token) return
    try {
      const data = await apiRequest('/admin/hr/punches/me', { token: session.token })
      setStatus(data)
    } catch {
      // Quietly ignore transient network errors in header
    }
  }, [canSelfAttend, session?.token])

  useEffect(() => {
    loadStatus()
    const onUpdated = () => loadStatus()
    window.addEventListener('sugarista:attendance-updated', onUpdated)
    return () => window.removeEventListener('sugarista:attendance-updated', onUpdated)
  }, [loadStatus])

  // Keep elapsed shift timer fresh every 30s while clocked in
  useEffect(() => {
    if (!canSelfAttend || status?.state !== 'In') return undefined
    const timer = window.setInterval(() => setTick((t) => t + 1), 30000)
    return () => window.clearInterval(timer)
  }, [canSelfAttend, status?.state])

  if (!canSelfAttend || !status) return null

  if (!status.linked) {
    return (
      <div className="hap-wrap">
        <span
          className="hap-btn hap-btn--unlinked"
          title="برای فعال‌سازی اعلام حضور، مدیر باید در «منابع انسانی» این حساب کاربری را به پرونده پرسنل متصل کند."
        >
          اعلام حضور (متصل نشده)
        </span>
      </div>
    )
  }

  const isIn = status.state === 'In'

  const handleToggle = async () => {
    if (busy) return
    if (isIn) {
      const ok = window.confirm(
        `آیا شیفت شما (${status.employeeName}) تمام شده و خروج ثبت شود؟\nزمان ورود: ${formatTehranTime(status.punchInAt)}`,
      )
      if (!ok) return
    }

    setBusy(true)
    try {
      const next = await apiRequest(`/admin/hr/punches/me/${isIn ? 'out' : 'in'}`, {
        method: 'POST',
        token: session.token,
        body: isIn ? undefined : { note: null },
      })
      setStatus(next)
      window.dispatchEvent(new CustomEvent('sugarista:attendance-updated'))
      if (isIn) {
        showToast(`خروج ثبت شد — کارکرد امروز: ${formatMinutesFa(next.todayWorkedMinutes)}`)
      } else {
        showToast(`ورود ${next.employeeName} با موفقیت ثبت شد (${formatTehranTime(next.punchInAt)})`)
      }
    } catch (err) {
      showToast(getReadableError(err), true)
    } finally {
      setBusy(false)
    }
  }

  // Reference tick so timer re-renders cleanly
  const elapsedLabel = tick >= 0 && isIn ? formatElapsed(status.punchInAt) : ''

  return (
    <div className="hap-wrap">
      <button
        type="button"
        disabled={busy}
        className={`hap-btn ${isIn ? 'hap-btn--out' : 'hap-btn--in'}`}
        onClick={handleToggle}
        title={
          isIn
            ? `${status.employeeName} — ورود ساعت ${formatTehranTime(status.punchInAt)} (برای ثبت خروج کلیک کنید)`
            : `${status.employeeName} — برای اعلام حضور و شروع شیفت کلیک کنید${status.todayWorkedMinutes > 0 ? ` (کارکرد امروز: ${formatMinutesFa(status.todayWorkedMinutes)})` : ''}`
        }
      >
        <span className={`hap-dot ${isIn ? 'hap-dot--out' : 'hap-dot--in'}`} aria-hidden="true" />
        <span>{busy ? 'در حال ثبت...' : isIn ? 'ثبت خروج' : 'ثبت ورود'}</span>
        {isIn ? <span className="hap-timer">{elapsedLabel}</span> : null}
      </button>

      {toast ? (
        <div className={`hap-toast ${toast.isError ? 'hap-toast--err' : ''}`} role="status">
          {toast.text}
        </div>
      ) : null}
    </div>
  )
}
