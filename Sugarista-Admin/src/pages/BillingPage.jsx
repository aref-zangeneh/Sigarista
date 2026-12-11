import { useCallback, useEffect, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { useAdmin } from '../context/AdminContext'
import './BillingPage.css'

const CYCLE_LABELS = { 0: 'هفتگی', 1: 'ماهانه', 2: 'سالانه' }
const PERIOD_LABELS = { Weekly: 'هفته جاری', Monthly: 'ماه جاری' }

function formatToman(value) {
  if (!value || Number(value) === 0) return 'رایگان'
  return `${Number(value).toLocaleString('fa-IR')} تومان`
}

export function BillingPage() {
  const { session } = useAdmin()
  const [searchParams, setSearchParams] = useSearchParams()
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [data, setData] = useState(null)
  const [busyPlanId, setBusyPlanId] = useState(null)
  const [banner, setBanner] = useState(null)

  const loadSummary = useCallback(async () => {
    if (!session?.token) return
    setLoading(true)
    setError('')
    try {
      const res = await fetch('/api/admin/billing/summary', {
        headers: { Authorization: `Bearer ${session.token}` },
      })
      const json = await res.json().catch(() => ({}))
      if (!res.ok) throw new Error(json.message || 'خطا در دریافت اطلاعات اشتراک')
      setData(json)
    } catch (err) {
      setError(err.message)
    } finally {
      setLoading(false)
    }
  }, [session?.token])

  useEffect(() => {
    const payment = searchParams.get('payment')
    if (payment === 'success') {
      const ref = searchParams.get('ref')
      setBanner({
        type: 'success',
        text: `پرداخت با موفقیت انجام شد و پلن جدید شما به‌صورت خودکار فعال گردید.${ref ? ` (کد پیگیری: ${ref})` : ''}`,
      })
      setSearchParams({}, { replace: true })
    } else if (payment === 'failed') {
      const reason = searchParams.get('reason')
      setBanner({
        type: 'error',
        text: reason || 'پرداخت ناموفق بود یا لغو شد.',
      })
      setSearchParams({}, { replace: true })
    }
  }, [searchParams, setSearchParams])

  useEffect(() => {
    loadSummary()
  }, [loadSummary])

  async function handleSelectPlan(plan) {
    if (!session?.token) return
    setBusyPlanId(plan.id)
    setError('')
    try {
      const res = await fetch('/api/admin/billing/checkout', {
        method: 'POST',
        headers: {
          'Content-Type': 'application/json',
          Authorization: `Bearer ${session.token}`,
        },
        body: JSON.stringify({ planId: plan.id }),
      })
      const json = await res.json().catch(() => ({}))
      if (!res.ok) throw new Error(json.message || 'خطا در شروع فرآیند پرداخت')

      if (json.activatedImmediately) {
        setBanner({ type: 'success', text: `پلن «${plan.name}» با موفقیت فعال شد.` })
        await loadSummary()
      } else if (json.paymentUrl) {
        window.location.assign(json.paymentUrl)
      }
    } catch (err) {
      setError(err.message)
    } finally {
      setBusyPlanId(null)
    }
  }

  if (loading) {
    return <div className="bl-page"><p className="bl-muted">در حال بارگذاری اطلاعات اشتراک...</p></div>
  }

  const summary = data?.summary
  const plans = data?.availablePlans || []
  const invoices = data?.invoices || []
  const featureCatalog = data?.featureCatalog || []

  if (summary?.isPlatformOwner || summary?.isBillingExempt) {
    return (
      <div className="bl-page">
        <div className="bl-owner-box">
          <span className="bl-badge bl-badge--ok">مالک پلتفرم • بدون محدودیت</span>
          <h2>سیستم اختصاصی و معاف از اشتراک</h2>
          <p className="bl-muted">
            این مجموعه به‌عنوان مالک پلتفرم ثبت شده است و تمام ماژول‌ها و ثبت سفارش‌ها بدون هیچ سقف سهمیه یا صورتحساب اشتراکی به‌صورت نامحدود فعال هستند.
          </p>
        </div>
      </div>
    )
  }

  const maxOrders = summary?.maxOrdersPerPeriod
  const usedOrders = summary?.usedOrdersInPeriod || 0
  const percent = maxOrders ? Math.min(100, Math.round((usedOrders / maxOrders) * 100)) : 0

  return (
    <div className="bl-page">
      <header className="bl-header">
        <div>
          <h1>اشتراک و ارتقای پلن</h1>
          <p className="bl-muted">وضعیت سهمیه سفارش دوره جاری و فعال‌سازی آنی پلن‌های جدید</p>
        </div>
      </header>

      {banner && <div className={`bl-banner bl-banner--${banner.type}`}>{banner.text}</div>}
      {error && <div className="bl-banner bl-banner--error">{error}</div>}

      {summary?.isSoftBlocked && (
        <div className="bl-banner bl-banner--warn">
          <strong>حالت بلاک نرم فعال است:</strong> سهمیه سفارش دوره تکمیل شده است. سفارش آنلاین موقتاً متوقف است اما POS کافه تا پایان مهلت اضطراری (
          {Math.max(0, (summary.softBlockGraceOrders || 0) - (summary.graceOrdersUsed || 0))} سفارش باقی‌مانده) همچنان فعال می‌ماند. لطفاً پلن خود را ارتقا دهید.
        </div>
      )}

      {summary?.isHardBlocked && (
        <div className="bl-banner bl-banner--error">
          <strong>سهمیه و مهلت اضطراری به پایان رسیده است.</strong> برای ادامه ثبت سفارش، یکی از پلن‌های زیر را انتخاب و پرداخت کنید تا سیستم بلافاصله فعال شود.
        </div>
      )}

      <section className="bl-current-card">
        <div className="bl-current-head">
          <div>
            <span className="bl-muted">پلن فعلی شما</span>
            <h2>{summary?.planName || 'بدون پلن فعال'}</h2>
          </div>
          <strong className="bl-price">{formatToman(summary?.priceToman)}</strong>
        </div>

        <div className="bl-usage">
          <div className="bl-usage-row">
            <span>مصرف {PERIOD_LABELS[summary?.quotaPeriod] || 'دوره جاری'}</span>
            <strong>
              {maxOrders == null
                ? `${usedOrders.toLocaleString('fa-IR')} سفارش (نامحدود)`
                : `${usedOrders.toLocaleString('fa-IR')} از ${maxOrders.toLocaleString('fa-IR')} سفارش (${percent}٪)`}
            </strong>
          </div>
          {maxOrders != null && (
            <div className="bl-progress">
              <div
                className={`bl-progress-fill ${percent >= 100 ? 'is-full' : percent >= 85 ? 'is-warn' : ''}`}
                style={{ width: `${percent}%` }}
              />
            </div>
          )}
        </div>
      </section>

      <section className="bl-section">
        <h3>پلن‌های قابل انتخاب</h3>
        <div className="bl-plans-grid">
          {plans.map((p) => {
            const isCurrent = p.code === summary?.planCode
            const activeFeatures = featureCatalog.filter((f) => p.enabledFeatures?.[f.key])
            return (
              <article key={p.id} className={`bl-plan-card ${isCurrent ? 'is-current' : ''}`}>
                <div className="bl-plan-top">
                  <h4>{p.name}</h4>
                  {isCurrent && <span className="bl-badge bl-badge--ok">پلن فعلی</span>}
                </div>
                <div className="bl-plan-price">
                  <strong>{formatToman(p.priceToman)}</strong>
                  <span>/ {CYCLE_LABELS[p.billingCycle] || 'ماهانه'}</span>
                </div>
                {p.description && <p className="bl-muted">{p.description}</p>}
                <ul className="bl-plan-list">
                  <li>
                    سقف سفارش:{' '}
                    <strong>
                      {p.maxOrdersPerPeriod == null
                        ? 'نامحدود'
                        : `${Number(p.maxOrdersPerPeriod).toLocaleString('fa-IR')} سفارش`}
                    </strong>
                  </li>
                  <li>
                    مهلت بلاک نرم POS: <strong>{p.softBlockGraceHours} ساعت / {p.softBlockGraceOrders} سفارش</strong>
                  </li>
                </ul>
                <div className="bl-feature-chips">
                  {activeFeatures.map((f) => (
                    <span key={f.key} className="bl-chip">{f.label}</span>
                  ))}
                </div>
                <button
                  type="button"
                  className={`bl-btn ${isCurrent ? 'bl-btn--ghost' : 'bl-btn--primary'}`}
                  disabled={busyPlanId === p.id}
                  onClick={() => handleSelectPlan(p)}
                >
                  {busyPlanId === p.id
                    ? 'در حال انتقال به درگاه...'
                    : isCurrent
                      ? 'تمدید همین پلن'
                      : p.priceToman === 0
                        ? 'انتخاب پلن رایگان'
                        : 'پرداخت آنلاین و فعال‌سازی آنی'}
                </button>
              </article>
            )
          })}
        </div>
      </section>

      {invoices.length > 0 && (
        <section className="bl-section">
          <h3>تاریخچه فاکتورهای اشتراک</h3>
          <div className="bl-table-wrap">
            <table className="bl-table">
              <thead>
                <tr>
                  <th>پلن</th>
                  <th>مبلغ</th>
                  <th>درگاه</th>
                  <th>کد پیگیری</th>
                  <th>وضعیت</th>
                </tr>
              </thead>
              <tbody>
                {invoices.map((inv) => (
                  <tr key={inv.id}>
                    <td>{inv.planName || '—'}</td>
                    <td>{formatToman(inv.amountToman)}</td>
                    <td>{inv.gatewayName}</td>
                    <td dir="ltr">{inv.refId || '—'}</td>
                    <td>
                      <span className={`bl-badge ${inv.status === 'Paid' ? 'bl-badge--ok' : 'bl-badge--warn'}`}>
                        {inv.status === 'Paid' ? 'پرداخت‌شده' : inv.status === 'Failed' ? 'ناموفق' : 'در انتظار'}
                      </span>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </section>
      )}
    </div>
  )
}
