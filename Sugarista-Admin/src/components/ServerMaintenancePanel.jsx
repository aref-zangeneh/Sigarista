import { useCallback, useEffect, useState } from 'react'
import { formatDateTime } from '../utils/adminFormatters'
import { hasPermission, PERMISSIONS } from '../utils/adminPermissions'

function formatBytes(bytes) {
  const num = Number(bytes) || 0
  if (num <= 0) return '۰ B'
  const units = ['B', 'KB', 'MB', 'GB', 'TB']
  const idx = Math.min(units.length - 1, Math.floor(Math.log(num) / Math.log(1024)))
  const value = num / Math.pow(1024, idx)
  return `${value.toLocaleString('fa-IR', { maximumFractionDigits: idx >= 2 ? 1 : 0 })} ${units[idx]}`
}

export function ServerMaintenancePanel({ session, apiRequest, getReadableError }) {
  const [status, setStatus] = useState(null)
  const [loading, setLoading] = useState(false)
  const [running, setRunning] = useState(false)
  const [message, setMessage] = useState('')
  const [error, setError] = useState('')

  const canView = hasPermission(session, PERMISSIONS.siteSettings?.view)
  const canUpdate = hasPermission(session, PERMISSIONS.siteSettings?.update)

  const loadStatus = useCallback(async () => {
    if (!canView || !session?.token) return
    setLoading(true)
    try {
      const data = await apiRequest('/admin/maintenance/status', { token: session.token })
      setStatus(data)
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setLoading(false)
    }
  }, [apiRequest, canView, getReadableError, session?.token])

  useEffect(() => {
    loadStatus()
  }, [loadStatus])

  // Poll gently while a host-side cleanup request is waiting for the cron tick.
  useEffect(() => {
    if (!status?.hostCleanupPending) return
    const timer = window.setInterval(loadStatus, 15000)
    return () => window.clearInterval(timer)
  }, [loadStatus, status?.hostCleanupPending])

  if (!canView) return null

  async function handleCleanup() {
    if (!canUpdate || running) return
    const ok = window.confirm(
      'آیا پاکسازی فضای سرور انجام شود؟\n\nفقط فایل‌های لاگ قدیمی‌تر از ۷ روز، ایمیج‌های بلااستفاده و Docker Build Cache پاک می‌شوند.\nدیتابیس، بکاپ‌ها و عکس‌های سایت کاملاً دست‌نخورده می‌مانند.',
    )
    if (!ok) return

    setRunning(true)
    setError('')
    setMessage('')
    try {
      const res = await apiRequest('/admin/maintenance/cleanup', {
        method: 'POST',
        token: session.token,
      })
      if (res?.status) setStatus(res.status)
      setMessage(
        res.deletedLogFiles > 0
          ? `${res.deletedLogFiles.toLocaleString('fa-IR')} فایل لاگ قدیمی (${formatBytes(res.freedLogBytes)}) فوراً پاک شد و درخواست پاکسازی Docker سرور هم در صف اجرا قرار گرفت.`
          : 'درخواست پاکسازی Docker Build Cache و فایل‌های بلااستفاده سرور ثبت شد و ظرف حداکثر ۱ دقیقه اجرا می‌شود.',
      )
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setRunning(false)
    }
  }

  const disk = status?.disk
  const usedPct = disk?.usedPercent ?? 0
  const barColor = usedPct >= 85 ? '#dc2626' : usedPct >= 70 ? '#ea580c' : '#16a34a'

  return (
    <section id="settings-server-maintenance" className="panel settings-section">
      <div className="panel-head">
        <div className="settings-section-head">
          <div>
            <h2>
              فضای دیسک و پاکسازی سرور
              {status?.hostCleanupPending ? (
                <span className="settings-pill is-on" style={{ marginRight: 8 }}>در صف اجرا</span>
              ) : null}
            </h2>
            <p>
              پاکسازی امن لاگ‌های قدیمی، ایمیج‌های بلااستفاده و Docker Build Cache — بدون هیچ‌گونه
              تأثیر روی دیتابیس، بکاپ‌ها و عکس‌های سایت.
            </p>
          </div>
        </div>
        <button
          type="button"
          className="ghost-button"
          disabled={loading}
          onClick={loadStatus}
        >
          {loading ? 'در حال بررسی...' : 'بروزرسانی وضعیت'}
        </button>
      </div>

      {disk?.available ? (
        <div style={{ display: 'grid', gap: 10, marginBottom: 14 }}>
          <div style={{ display: 'flex', justifyContent: 'space-between', flexWrap: 'wrap', gap: 8, fontSize: '0.88rem' }}>
            <span>
              مصرف دیسک: <strong>{formatBytes(disk.usedBytes)}</strong> از{' '}
              <strong>{formatBytes(disk.totalBytes)}</strong>
            </span>
            <span>
              فضای آزاد: <strong>{formatBytes(disk.freeBytes)}</strong> (
              {usedPct.toLocaleString('fa-IR')}٪ پر)
            </span>
          </div>
          <div
            style={{
              width: '100%',
              height: 10,
              borderRadius: 999,
              background: 'rgba(15, 23, 42, 0.08)',
              overflow: 'hidden',
            }}
          >
            <div
              style={{
                width: `${Math.min(100, Math.max(2, usedPct))}%`,
                height: '100%',
                borderRadius: 999,
                background: barColor,
                transition: 'width 0.3s ease',
              }}
            />
          </div>
          <div style={{ display: 'flex', flexWrap: 'wrap', gap: 16, fontSize: '0.82rem', color: 'var(--muted)' }}>
            <span>
              فایل‌های لاگ برنامه: <strong>{(status?.logFileCount ?? 0).toLocaleString('fa-IR')}</strong> ({formatBytes(status?.logTotalBytes)})
            </span>
            <span>
              لاگ قدیمی‌تر از ۷ روز: <strong>{(status?.oldLogFileCount ?? 0).toLocaleString('fa-IR')}</strong> ({formatBytes(status?.oldLogBytes)})
            </span>
          </div>
        </div>
      ) : null}

      {status?.lastHostCleanup ? (
        <div
          style={{
            padding: '10px 12px',
            borderRadius: 10,
            border: '1px solid var(--border)',
            fontSize: '0.82rem',
            marginBottom: 14,
            display: 'grid',
            gap: 4,
          }}
        >
          <strong>
            آخرین پاکسازی سرور:{' '}
            {status.lastHostCleanup.completedAt ? formatDateTime(status.lastHostCleanup.completedAt) : '—'}
          </strong>
          {status.lastHostCleanup.diskBefore ? <span>قبل: {status.lastHostCleanup.diskBefore}</span> : null}
          {status.lastHostCleanup.diskAfter ? <span>بعد: {status.lastHostCleanup.diskAfter}</span> : null}
          {status.lastHostCleanup.message ? <span style={{ color: 'var(--muted)' }}>{status.lastHostCleanup.message}</span> : null}
        </div>
      ) : null}

      {message ? <p className="feedback feedback-success" style={{ marginBottom: 10 }}>{message}</p> : null}
      {error ? <p className="feedback feedback-error" style={{ marginBottom: 10 }}>{error}</p> : null}

      {canUpdate ? (
        <button type="button" disabled={running} onClick={handleCleanup}>
          {running ? 'در حال ثبت و پاکسازی...' : 'پاکسازی امن فضای سرور'}
        </button>
      ) : (
        <p className="table-subtext">برای اجرای پاکسازی به دسترسی ویرایش تنظیمات سایت نیاز دارید.</p>
      )}
    </section>
  )
}
