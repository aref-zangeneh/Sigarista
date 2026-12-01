import { useCallback, useEffect, useState } from 'react'
import { useAdmin } from '../context/AdminContext'
import { formatMoney } from '../components/DataTable'
import { formatPhoneNumber } from '../utils/adminFormatters'

function formatDurationShort(seconds, toPersianNumber) {
  const s = Math.max(0, Number(seconds) || 0)
  if (s < 60) return `${toPersianNumber(s)} ثانیه`
  const mins = Math.floor(s / 60)
  const rem = s % 60
  if (mins < 60) return `${toPersianNumber(mins)} دقیقه${rem > 0 ? ` و ${toPersianNumber(rem)} ثانیه` : ''}`
  const hrs = Math.floor(mins / 60)
  return `${toPersianNumber(hrs)} ساعت و ${toPersianNumber(mins % 60)} دقیقه`
}

export function LiveVisitorsPage() {
  const { session, apiRequest, getReadableError, toPersianNumber, formatDateTime } = useAdmin()
  const [snapshot, setSnapshot] = useState(null)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [autoRefresh, setAutoRefresh] = useState(true)

  const loadSnapshot = useCallback(async () => {
    if (!session?.token) return
    try {
      const data = await apiRequest('/admin/live-visitors', { token: session.token })
      setSnapshot(data)
      setError('')
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setLoading(false)
    }
  }, [session?.token, apiRequest, getReadableError])

  useEffect(() => {
    loadSnapshot()
  }, [loadSnapshot])

  useEffect(() => {
    if (!autoRefresh) return undefined
    const id = setInterval(() => {
      if (document.visibilityState === 'visible') {
        loadSnapshot()
      }
    }, 5000)
    return () => clearInterval(id)
  }, [autoRefresh, loadSnapshot])

  const visitors = snapshot?.visitors ?? []
  const topItems = snapshot?.topViewingItems ?? []

  return (
    <section className="panel-stack">
      <section className="panel">
        <div className="panel-head" style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: '0.75rem' }}>
          <div>
            <h3 style={{ display: 'flex', alignItems: 'center', gap: '0.5rem' }}>
              <span
                style={{
                  display: 'inline-block',
                  width: '10px',
                  height: '10px',
                  borderRadius: '999px',
                  background: autoRefresh ? '#16a34a' : '#9ca3af',
                  boxShadow: autoRefresh ? '0 0 0 4px rgba(22,163,74,0.18)' : 'none',
                }}
              />
              بازدیدکنندگان آنلاین سایت (لحظه‌ای)
            </h3>
            <p style={{ margin: '0.25rem 0 0', fontSize: '0.84rem', color: 'var(--muted)' }}>
              ردیابی سبک و بدون بار روی دیتابیس — نمایش افراد آنلاین (حتی مهمان‌های بدون اکانت)، محصول در حال مشاهده، سبد خرید و مشخصات دستگاه.
              {snapshot?.timestamp ? ` آخرین بروزرسانی: ${formatDateTime(snapshot.timestamp)}` : ''}
            </p>
          </div>
          <div style={{ display: 'flex', gap: '0.5rem', flexWrap: 'wrap' }}>
            <button
              type="button"
              className="ghost-button"
              onClick={() => setAutoRefresh((v) => !v)}
            >
              {autoRefresh ? '⏸ توقف بروزرسانی خودکار' : '▶ شروع بروزرسانی خودکار (۵ث)'}
            </button>
            <button type="button" className="ghost-button" onClick={loadSnapshot} disabled={loading}>
              بروزرسانی دستی
            </button>
          </div>
        </div>

        {error ? (
          <p className="feedback feedback-error" role="alert">
            {error}
          </p>
        ) : null}

        <div className="stat-grid" style={{ marginTop: '0.75rem' }}>
          <article className="stat-card">
            <span>افراد آنلاین همین لحظه</span>
            <strong>{toPersianNumber(snapshot?.onlineCount ?? 0)} نفر</strong>
            <small style={{ color: 'var(--muted)', fontSize: '0.75rem' }}>
              {toPersianNumber(snapshot?.loggedInCount ?? 0)} عضو · {toPersianNumber(snapshot?.anonymousCount ?? 0)} مهمان ناشناس
            </small>
          </article>
          <article className="stat-card">
            <span>دارای سبد خرید فعال</span>
            <strong>{toPersianNumber(snapshot?.withCartCount ?? 0)} نفر</strong>
            <small style={{ color: 'var(--muted)', fontSize: '0.75rem' }}>در حال انتخاب یا تسویه</small>
          </article>
          <article className="stat-card">
            <span>دستگاه کاربران</span>
            <strong>
              📱 {toPersianNumber(snapshot?.mobileCount ?? 0)} · 💻 {toPersianNumber(snapshot?.desktopCount ?? 0)}
            </strong>
            <small style={{ color: 'var(--muted)', fontSize: '0.75rem' }}>
              تبلت: {toPersianNumber(snapshot?.tabletCount ?? 0)}
            </small>
          </article>
          <article className="stat-card">
            <span>پربازدیدترین محصول الان</span>
            <strong style={{ fontSize: '0.96rem' }}>
              {topItems[0] ? `${topItems[0].itemName} (${toPersianNumber(topItems[0].viewerCount)})` : '—'}
            </strong>
            <small style={{ color: 'var(--muted)', fontSize: '0.75rem' }}>
              {topItems.length > 1
                ? topItems.slice(1, 3).map((t) => `${t.itemName} (${toPersianNumber(t.viewerCount)})`).join(' · ')
                : 'بر اساس محصول بازشده'}
            </small>
          </article>
        </div>
      </section>

      <section className="panel">
        <div className="panel-head">
          <div>
            <h3>فهرست لحظه‌ای افراد آنلاین ({toPersianNumber(visitors.length)})</h3>
          </div>
        </div>

        {loading && !snapshot ? (
          <p className="feedback">در حال دریافت وضعیت بازدیدکنندگان آنلاین...</p>
        ) : visitors.length === 0 ? (
          <p className="feedback">در حال حاضر هیچ بازدیدکننده آنلاینی روی منوی دیجیتال نیست.</p>
        ) : (
          <div style={{ overflowX: 'auto' }}>
            <table className="admin-table">
              <thead>
                <tr>
                  <th>کاربر</th>
                  <th>الان کجاست / چی می‌بینه؟</th>
                  <th>سبد خرید لحظه‌ای</th>
                  <th>دستگاه و مرورگر</th>
                  <th>منبع ورود / IP</th>
                  <th>مدت حضور</th>
                </tr>
              </thead>
              <tbody>
                {visitors.map((v) => (
                  <tr key={v.visitorId}>
                    <td>
                      <strong>{v.customerName || 'مهمان ناشناس'}</strong>
                      <div className="table-subtext" dir="ltr" style={{ unicodeBidi: 'isolate' }}>
                        {v.customerPhone ? formatPhoneNumber(v.customerPhone) : v.visitorId.slice(0, 12)}
                      </div>
                    </td>
                    <td>
                      <strong>{v.viewingItemName ? `🔍 ${v.viewingItemName}` : v.currentSection || 'منوی دیجیتال'}</strong>
                      <div className="table-subtext">
                        {v.activeCategoryName ? `دسته: ${v.activeCategoryName} · ` : ''}
                        <span dir="ltr">{v.currentPath}</span>
                      </div>
                    </td>
                    <td>
                      {v.cartItemCount > 0 ? (
                        <>
                          <strong>{toPersianNumber(v.cartItemCount)} قلم</strong>
                          <div className="table-subtext">{formatMoney(v.cartTotal)} تومان</div>
                        </>
                      ) : (
                        <span style={{ color: 'var(--muted)' }}>خالی</span>
                      )}
                    </td>
                    <td>
                      <strong>{v.deviceType}</strong> ({v.osName})
                      <div className="table-subtext">
                        {v.browserName}
                        {v.screenResolution ? ` · ${v.screenResolution}` : ''}
                      </div>
                    </td>
                    <td>
                      <span>{v.referrer || 'مستقیم'}</span>
                      {v.ipAddress ? (
                        <div className="table-subtext" dir="ltr">
                          {v.ipAddress}
                        </div>
                      ) : null}
                    </td>
                    <td>
                      <strong>{formatDurationShort(v.durationSeconds, toPersianNumber)}</strong>
                      <div className="table-subtext">{toPersianNumber(v.pageViewsCount)} تغییر صفحه</div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>
    </section>
  )
}
