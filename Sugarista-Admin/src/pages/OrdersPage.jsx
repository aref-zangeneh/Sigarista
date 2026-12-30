import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { formatDateTime, formatPhoneNumber, toPersianNumber } from '../utils/adminFormatters'
import { useAdmin } from '../context/AdminContext'
import { PaginatedAdminTable } from '../components/PaginatedAdminTable'
import { OrderVolumeChart } from '../components/OrderVolumeChart.jsx'
import { ShamsiDatePicker } from '../components/ShamsiDatePicker.jsx'
import { hasPermission, PERMISSIONS } from '../utils/adminPermissions.js'
import { fulfillmentStatusLabel } from '../components/OrderAlertsBar'
import {
  EMPTY_ORDER_FILTERS,
  buildOrdersApiPath,
  countActiveOrderFilters,
  describeActiveOrderFilters,
  getOrderDatePresetRange,
} from '../utils/orderFiltersHelpers.js'
import './OrdersPage.css'

const QUEUE_TABS = [
  { id: 'pending', label: 'در انتظار پرداخت' },
  { id: 'processing', label: 'در حال پردازش' },
  { id: 'ready', label: 'آماده تحویل' },
]

const DATE_PRESETS = [
  { id: 'all', label: 'همه زمان‌ها' },
  { id: 'today', label: 'امروز' },
  { id: 'yesterday', label: 'دیروز' },
  { id: '7d', label: '۷ روز اخیر' },
  { id: '30d', label: '۳۰ روز اخیر' },
]

const REFRESH_INTERVAL_MS = 20000

function queuePaymentBadgeMeta(status) {
  if (status === 'Paid') return { label: 'پرداخت‌شده', cls: 'ord-meta-pill--ok' }
  if (status === 'PartiallyPaid') return { label: 'پرداخت جزئی', cls: 'ord-meta-pill--warn' }
  if (status === 'PendingPayment') return { label: 'در انتظار پرداخت', cls: 'ord-meta-pill--warn' }
  return { label: status || 'نامشخص', cls: '' }
}

export function OrdersPage() {
  const {
    session,
    tableReloadToken,
    bumpTableReload,
    orderColumns,
    apiRequest,
    getReadableError,
    openOrderEditor,
    markOrderAlertBusy,
    clearOrderAlertBusy,
    refreshOrderAlerts,
  } = useAdmin()

  const [queue, setQueue] = useState({ pending: [], processing: [], ready: [] })
  const [debtCount, setDebtCount] = useState(0)
  const [queueTab, setQueueTab] = useState('pending')
  const [queueLoading, setQueueLoading] = useState(true)
  const [queueError, setQueueError] = useState('')
  const [message, setMessage] = useState('')
  const [actingOrderId, setActingOrderId] = useState(null)
  const [prepEtaByOrder, setPrepEtaByOrder] = useState({})
  const [filters, setFilters] = useState(EMPTY_ORDER_FILTERS)
  const [datePreset, setDatePreset] = useState('all')
  const [showAdvancedFilters, setShowAdvancedFilters] = useState(false)
  const [chartCollapsed, setChartCollapsed] = useState(false)
  const [deliveryMethods, setDeliveryMethods] = useState([])
  const refreshTimerRef = useRef(null)
  const queueSectionRef = useRef(null)
  const ordersSectionRef = useRef(null)
  const userSelectedTabRef = useRef(false)

  const canViewManagerNote = hasPermission(session, PERMISSIONS.pos?.managerNote)
  const activeFilterCount = useMemo(() => countActiveOrderFilters(filters), [filters])
  const ordersApiPath = useMemo(() => buildOrdersApiPath(filters), [filters])
  const activeFilterChips = useMemo(
    () => describeActiveOrderFilters(filters, deliveryMethods),
    [filters, deliveryMethods],
  )

  const updateFilter = (key, value) => {
    setFilters((prev) => ({ ...prev, [key]: value }))
    if (key === 'fromDate' || key === 'toDate') {
      setDatePreset('custom')
    }
  }

  const clearFilterChip = (chip) => {
    setFilters((prev) => ({ ...prev, ...chip.clearPatch }))
    if (chip.key === 'dateRange') {
      setDatePreset('all')
    }
  }

  const applyDatePreset = (preset) => {
    setDatePreset(preset)
    const range = getOrderDatePresetRange(preset)
    setFilters((prev) => ({ ...prev, ...range }))
  }

  const resetAllFilters = () => {
    setDatePreset('all')
    setFilters(EMPTY_ORDER_FILTERS)
  }

  useEffect(() => {
    if (!session?.token) return
    apiRequest('/admin/delivery-methods/options', { token: session.token })
      .then((list) => setDeliveryMethods(Array.isArray(list) ? list : []))
      .catch(() => {})
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [session?.token])

  const loadQueue = useCallback(async () => {
    if (!session?.token) return
    try {
      const [data, debtData] = await Promise.all([
        apiRequest('/admin/orders?page=1&pageSize=50', { token: session.token }),
        apiRequest('/admin/orders?hasDebt=true&page=1&pageSize=1', { token: session.token }).catch(() => null),
      ])
      const rows = Array.isArray(data?.items) ? data.items : []
      const next = { pending: [], processing: [], ready: [] }
      rows.forEach((order) => {
        if (order.status === 'PendingPayment' || order.status === 'PartiallyPaid') {
          next.pending.push(order)
        } else if (order.status === 'Paid') {
          if (order.fulfillmentStatus === 'Registered' || order.fulfillmentStatus === 'Preparing') {
            next.processing.push(order)
          } else if (order.fulfillmentStatus === 'Ready' || order.fulfillmentStatus === 'OutForDelivery') {
            next.ready.push(order)
          }
        }
      })
      setQueue(next)
      if (debtData && typeof debtData.totalCount === 'number') {
        setDebtCount(debtData.totalCount)
      } else {
        setDebtCount(next.pending.length)
      }
      setQueueError('')

      if (!userSelectedTabRef.current) {
        const counts = {
          pending: next.pending.length,
          processing: next.processing.length,
          ready: next.ready.length,
        }
        setQueueTab((current) =>
          counts[current] > 0 ? current : Object.keys(counts).find((id) => counts[id] > 0) ?? current,
        )
      }
    } catch (requestError) {
      setQueueError(getReadableError(requestError))
    } finally {
      setQueueLoading(false)
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [session?.token])

  useEffect(() => {
    loadQueue()
    refreshTimerRef.current = setInterval(loadQueue, REFRESH_INTERVAL_MS)
    return () => clearInterval(refreshTimerRef.current)
  }, [loadQueue])

  useEffect(() => {
    loadQueue()
  }, [tableReloadToken, loadQueue])

  async function runOrderAction(order, action, options = {}) {
    setActingOrderId(order.id)
    setQueueError('')
    setMessage('')
    const isPos = String(order.channel || '').toLowerCase() === 'pos'
    const removesFromAlerts = action === 'complete' || (isPos && (action === 'ready' || action === 'ready-no-sms'))
    if (action !== 'edit') {
      markOrderAlertBusy(
        order.id,
        removesFromAlerts ? 'در حال ثبت...' : 'در حال بروزرسانی...',
        { untilRemoved: removesFromAlerts },
      )
    }
    try {
      if (action === 'pay') {
        await apiRequest(`/admin/orders/${order.id}/pay`, {
          method: 'POST',
          token: session.token,
          body: { paymentMethod: 'Cash' },
        })
        setMessage(`پرداخت سفارش ${order.trackingCode} ثبت شد؛ مالی و انبار همزمان به‌روزرسانی شدند.`)
      } else if (action === 'edit') {
        openOrderEditor(order)
      } else {
        const statusByAction = {
          preparing: 'Preparing',
          ready: 'Ready',
          'ready-no-sms': 'Ready',
          'out-for-delivery': 'OutForDelivery',
          complete: 'Completed',
        }
        const sendSms = action === 'ready-no-sms' ? false : (options.sendSms ?? true)
        const estimatedMinutes = options.estimatedMinutes ? Number(options.estimatedMinutes) : null
        await apiRequest(`/admin/orders/${order.id}/fulfillment`, {
          method: 'PATCH',
          token: session.token,
          body: {
            fulfillmentStatus: statusByAction[action],
            sendSms,
            estimatedMinutes: estimatedMinutes && estimatedMinutes > 0 ? estimatedMinutes : null,
          },
        })
        if (removesFromAlerts) {
          markOrderAlertBusy(order.id, 'تکمیل شد — در حال حذف...', { untilRemoved: true })
        }
        setMessage(
          action === 'ready-no-sms'
            ? `سفارش ${order.trackingCode} به عنوان «آماده شد» (بدون پیامک) ثبت شد.`
            : action === 'ready'
              ? `سفارش ${order.trackingCode} آماده شد و پیامک اطلاع‌رسانی ارسال گردید.`
              : action === 'preparing' && estimatedMinutes
                ? `آماده‌سازی سفارش ${order.trackingCode} شروع شد (زمان تقریبی ${toPersianNumber(estimatedMinutes)} دقیقه).`
                : `وضعیت سفارش ${order.trackingCode} به «${fulfillmentStatusLabel(statusByAction[action])}» تغییر کرد.`,
        )
      }
      await Promise.allSettled([loadQueue(), refreshOrderAlerts()])
      if (!removesFromAlerts) {
        clearOrderAlertBusy(order.id)
      }
      bumpTableReload()
    } catch (requestError) {
      clearOrderAlertBusy(order.id, { force: true })
      setQueueError(getReadableError(requestError))
    } finally {
      setActingOrderId(null)
    }
  }

  const jumpToQueueTab = (tabId) => {
    userSelectedTabRef.current = true
    setQueueTab(tabId)
    queueSectionRef.current?.scrollIntoView({ behavior: 'smooth', block: 'nearest' })
  }

  const toggleDebtFilterAndJump = () => {
    const next = filters.hasDebt === 'true' ? '' : 'true'
    updateFilter('hasDebt', next)
    if (next === 'true') {
      ordersSectionRef.current?.scrollIntoView({ behavior: 'smooth', block: 'start' })
    }
  }

  const handleRefreshAll = () => {
    loadQueue()
    bumpTableReload()
  }

  const activeOrderList = queue[queueTab] ?? []

  return (
    <div className="ord-page">
      {/* ── هدر مینیمال صفحه ─────────────────────────────────── */}
      <header className="ord-top-bar">
        <div className="ord-page-title">
          <span className="ord-page-icon" aria-hidden="true">
            <svg viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round">
              <path d="M8 4h8a1 1 0 0 1 1 1v1H7V5a1 1 0 0 1 1-1z" />
              <path d="M7 6H5.5A1.5 1.5 0 0 0 4 7.5v11A1.5 1.5 0 0 0 5.5 20h13a1.5 1.5 0 0 0 1.5-1.5v-11A1.5 1.5 0 0 0 18.5 6H17" />
              <path d="M9 11h6M9 15h4" />
            </svg>
          </span>
          <div>
            <h2>مدیریت سفارش‌ها</h2>
            <p className="ord-page-subtitle">
              <span className="ord-live-dot" aria-hidden="true" />
              <span>صف پردازش زنده (بروزرسانی خودکار هر ۲۰ ثانیه) و تاریخچه کامل فاکتورها</span>
            </p>
          </div>
        </div>

        <div className="ord-top-actions">
          <button
            type="button"
            className={`ord-top-btn ${!chartCollapsed ? 'is-active' : ''}`}
            onClick={() => setChartCollapsed((c) => !c)}
          >
            <svg viewBox="0 0 24 24" width="15" height="15" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
              <path d="M4 20V10M10 20V4M16 20v-7M22 20H2" />
            </svg>
            <span>{chartCollapsed ? 'نمایش نمودار' : 'مخفی‌کردن نمودار'}</span>
          </button>
          <button type="button" className="ord-top-btn" onClick={handleRefreshAll}>
            <svg viewBox="0 0 24 24" width="15" height="15" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
              <path d="M21 12a9 9 0 1 1-2.64-6.36" />
              <path d="M21 3v6h-6" />
            </svg>
            <span>تازه‌سازی</span>
          </button>
        </div>
      </header>

      {/* ── نوار ۴ کارته خلاصه وضعیت (کلیک‌خور) ────────────────── */}
      <section className="ord-stat-grid" aria-label="خلاصه وضعیت سفارش‌ها">
        <button
          type="button"
          className={`ord-stat-card ord-stat-card--pending ${queueTab === 'pending' ? 'is-selected' : ''}`}
          onClick={() => jumpToQueueTab('pending')}
        >
          <div className="ord-stat-copy">
            <span className="ord-stat-label">در انتظار پرداخت</span>
            <strong className="ord-stat-value">
              {toPersianNumber(queue.pending.length)}
              <small>سفارش</small>
            </strong>
          </div>
          <span className="ord-stat-icon" aria-hidden="true">
            <svg viewBox="0 0 24 24" width="18" height="18" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
              <circle cx="12" cy="12" r="9" />
              <path d="M12 7v5l3 2" />
            </svg>
          </span>
        </button>

        <button
          type="button"
          className={`ord-stat-card ord-stat-card--processing ${queueTab === 'processing' ? 'is-selected' : ''}`}
          onClick={() => jumpToQueueTab('processing')}
        >
          <div className="ord-stat-copy">
            <span className="ord-stat-label">در حال پردازش</span>
            <strong className="ord-stat-value">
              {toPersianNumber(queue.processing.length)}
              <small>سفارش</small>
            </strong>
          </div>
          <span className="ord-stat-icon" aria-hidden="true">
            <svg viewBox="0 0 24 24" width="18" height="18" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
              <path d="M12 2v4M12 18v4M4.93 4.93l2.83 2.83M16.24 16.24l2.83 2.83M2 12h4M18 12h4M4.93 19.07l2.83-2.83M16.24 7.76l2.83-2.83" />
            </svg>
          </span>
        </button>

        <button
          type="button"
          className={`ord-stat-card ord-stat-card--ready ${queueTab === 'ready' ? 'is-selected' : ''}`}
          onClick={() => jumpToQueueTab('ready')}
        >
          <div className="ord-stat-copy">
            <span className="ord-stat-label">آماده تحویل</span>
            <strong className="ord-stat-value">
              {toPersianNumber(queue.ready.length)}
              <small>سفارش</small>
            </strong>
          </div>
          <span className="ord-stat-icon" aria-hidden="true">
            <svg viewBox="0 0 24 24" width="18" height="18" fill="none" stroke="currentColor" strokeWidth="2.1" strokeLinecap="round" strokeLinejoin="round">
              <path d="M20 6 9 17l-5-5" />
            </svg>
          </span>
        </button>

        <button
          type="button"
          className={`ord-stat-card ord-stat-card--debt ${filters.hasDebt === 'true' ? 'is-selected' : ''}`}
          onClick={toggleDebtFilterAndJump}
        >
          <div className="ord-stat-copy">
            <span className="ord-stat-label">بدهکار / تسویه‌نشده</span>
            <strong className="ord-stat-value">
              {toPersianNumber(debtCount)}
              <small>سفارش</small>
            </strong>
          </div>
          <span className="ord-stat-icon" aria-hidden="true">
            <svg viewBox="0 0 24 24" width="18" height="18" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
              <path d="M10.29 3.86 1.82 18a2 2 0 0 0 1.71 3h16.94a2 2 0 0 0 1.71-3L13.71 3.86a2 2 0 0 0-3.42 0Z" />
              <path d="M12 9v4M12 17h.01" />
            </svg>
          </span>
        </button>
      </section>

      {/* ── نمودار مقایسه تعداد سفارشات (باز به‌صورت پیش‌فرض + قابل بستن) ── */}
      <OrderVolumeChart
        token={session.token}
        reloadToken={tableReloadToken}
        collapsed={chartCollapsed}
        onToggleCollapse={() => setChartCollapsed((c) => !c)}
      />

      {/* ── صف پردازش زنده با کارت‌های لمسی و واضح ────────────────── */}
      <section className="panel ord-queue-panel" ref={queueSectionRef}>
        <div className="ord-queue-head">
          <div className="ord-queue-title-wrap">
            <div className="ord-queue-title-row">
              <span className="ord-live-dot" aria-hidden="true" />
              <h3>صف پردازش زنده (حضوری و آنلاین)</h3>
            </div>
            <p>بررسی، آماده‌سازی و تحویل سریع سفارش‌های فعال بار و آنلاین</p>
          </div>

          <div className="ord-queue-tabs" role="tablist" aria-label="تب‌های صف پردازش زنده">
            {QUEUE_TABS.map((tab) => (
              <button
                key={tab.id}
                type="button"
                role="tab"
                aria-selected={queueTab === tab.id}
                className={`ord-queue-tab ${queueTab === tab.id ? 'is-active' : ''}`}
                onClick={() => {
                  userSelectedTabRef.current = true
                  setQueueTab(tab.id)
                }}
              >
                <span>{tab.label}</span>
                <span className="ord-queue-count">{toPersianNumber((queue[tab.id] ?? []).length)}</span>
              </button>
            ))}
          </div>
        </div>

        {queueError ? <p className="feedback feedback-error">{queueError}</p> : null}
        {message ? <p className="feedback feedback-success">{message}</p> : null}
        {queueLoading ? <div className="ord-queue-empty">در حال دریافت صف سفارش‌ها...</div> : null}

        {!queueLoading && activeOrderList.length === 0 ? (
          <div className="ord-queue-empty">
            <svg viewBox="0 0 24 24" width="17" height="17" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
              <circle cx="12" cy="12" r="9" />
              <path d="m9 12 2 2 4-4" />
            </svg>
            <span>
              {queueTab === 'pending'
                ? 'سفارشی در انتظار پرداخت نیست.'
                : queueTab === 'processing'
                  ? 'سفارشی در حال پردازش نیست.'
                  : 'سفارش آماده‌ای در انتظار تحویل نیست.'}
            </span>
          </div>
        ) : null}

        {activeOrderList.length > 0 ? (
          <div className="ord-queue-cards">
            {activeOrderList.map((order) => {
              const isPos = String(order.channel || '').toLowerCase() === 'pos'
              const hasPhone =
                Boolean(order.customerPhone) &&
                String(order.customerPhone).trim().toUpperCase() !== 'POS'
              const payMeta = queuePaymentBadgeMeta(order.status)
              const busy = actingOrderId === order.id

              return (
                <article key={order.id} className={`ord-qcard ord-qcard--${queueTab}`}>
                  <div className="ord-qcard-top">
                    <div className="ord-qcard-code-group">
                      <span className="ord-code-chip" dir="ltr" data-latin-digits="true">
                        #{order.trackingCode}
                      </span>
                      <span className={`ord-channel-chip ${isPos ? 'ord-channel-chip--pos' : 'ord-channel-chip--online'}`}>
                        {isPos ? 'صندوق POS' : 'آنلاین'}
                      </span>
                      {order.orderKind === 'InternalUse' ? (
                        <span className="order-kind-badge order-kind-badge--internal">مصرف داخلی</span>
                      ) : null}
                      {order.orderKind === 'Complimentary' ? (
                        <span className="order-kind-badge order-kind-badge--complimentary">مهمان / رایگان</span>
                      ) : null}
                      {order.complimentaryLineCount > 0 && order.orderKind !== 'Complimentary' ? (
                        <span className="order-kind-badge order-kind-badge--complimentary">
                          {toPersianNumber(order.complimentaryLineCount)} آیتم رایگان
                        </span>
                      ) : null}
                      {order.isExcludedFromAccounting ? (
                        <span className="order-kind-badge order-kind-badge--excluded">خارج از حسابداری</span>
                      ) : null}
                    </div>
                    <span className="ord-qcard-time">{formatDateTime(order.createdAt)}</span>
                  </div>

                  <div className="ord-qcard-body">
                    <div className="ord-qcard-customer">
                      <strong>{order.customerName || 'مهمان'}</strong>
                      {hasPhone ? (
                        <span className="ltr-text" dir="ltr" style={{ unicodeBidi: 'isolate' }}>
                          {formatPhoneNumber(order.customerPhone)}
                        </span>
                      ) : (
                        <span>مشتری حضوری</span>
                      )}
                    </div>

                    <div className="ord-qcard-amount">
                      <strong>{toPersianNumber(order.totalAmount)} تومان</strong>
                      {order.status === 'PartiallyPaid' ? (
                        <small>
                          مانده: {toPersianNumber(order.totalAmount - order.amountPaid)} تومان
                        </small>
                      ) : null}
                    </div>
                  </div>

                  <div className="ord-qcard-meta">
                    <span className={`ord-meta-pill ${payMeta.cls}`}>{payMeta.label}</span>
                    <span className="ord-meta-pill ord-meta-pill--info">
                      {fulfillmentStatusLabel(order.fulfillmentStatus)}
                    </span>
                    <span className="ord-meta-pill">{toPersianNumber(order.lineCount)} قلم</span>
                  </div>

                  <div className="ord-qcard-actions">
                    {order.status === 'PendingPayment' || order.status === 'PartiallyPaid' ? (
                      <>
                        <button
                          type="button"
                          className="ord-act-btn ord-act-btn--success"
                          disabled={busy}
                          onClick={() => runOrderAction(order, 'pay')}
                        >
                          ثبت پرداخت
                        </button>
                        <button
                          type="button"
                          className="ord-act-btn"
                          disabled={busy}
                          onClick={() => openOrderEditor(order)}
                        >
                          بررسی فاکتور
                        </button>
                      </>
                    ) : null}

                    {order.status === 'Paid' &&
                    (order.fulfillmentStatus === 'Registered' ||
                      order.fulfillmentStatus === 'None' ||
                      !order.fulfillmentStatus) ? (
                      isPos ? (
                        <>
                          <button
                            type="button"
                            className="ord-act-btn ord-act-btn--primary"
                            disabled={busy}
                            onClick={() => runOrderAction(order, 'preparing', { sendSms: false })}
                          >
                            شروع آماده‌سازی
                          </button>
                          <button
                            type="button"
                            className="ord-act-btn ord-act-btn--success"
                            disabled={busy}
                            onClick={() => runOrderAction(order, 'ready-no-sms')}
                          >
                            آماده شد
                          </button>
                          {hasPhone ? (
                            <button
                              type="button"
                              className="ord-act-btn ord-act-btn--sms"
                              disabled={busy}
                              onClick={() => runOrderAction(order, 'ready', { sendSms: true })}
                            >
                              آماده + پیامک
                            </button>
                          ) : null}
                        </>
                      ) : (
                        <>
                          <select
                            className="ord-eta-select"
                            aria-label="زمان تقریبی آماده‌سازی"
                            value={prepEtaByOrder[order.id] ?? '15'}
                            onChange={(e) =>
                              setPrepEtaByOrder((prev) => ({ ...prev, [order.id]: e.target.value }))
                            }
                          >
                            <option value="">بدون زمان</option>
                            <option value="10">۱۰ دقیقه</option>
                            <option value="15">۱۵ دقیقه</option>
                            <option value="20">۲۰ دقیقه</option>
                            <option value="30">۳۰ دقیقه</option>
                            <option value="45">۴۵ دقیقه</option>
                          </select>
                          <button
                            type="button"
                            className="ord-act-btn ord-act-btn--primary"
                            disabled={busy}
                            onClick={() => {
                              const eta = Number(prepEtaByOrder[order.id] ?? 15) || null
                              runOrderAction(order, 'preparing', {
                                estimatedMinutes: eta,
                                sendSms: Boolean(eta),
                              })
                            }}
                          >
                            شروع آماده‌سازی
                          </button>
                        </>
                      )
                    ) : null}

                    {order.status === 'Paid' && order.fulfillmentStatus === 'Preparing' ? (
                      <>
                        <button
                          type="button"
                          className="ord-act-btn ord-act-btn--success"
                          disabled={busy}
                          onClick={() => runOrderAction(order, 'ready-no-sms')}
                        >
                          آماده شد (بدون پیامک)
                        </button>
                        {hasPhone ? (
                          <button
                            type="button"
                            className="ord-act-btn ord-act-btn--sms"
                            disabled={busy}
                            onClick={() => runOrderAction(order, 'ready', { sendSms: true })}
                          >
                            آماده + پیامک
                          </button>
                        ) : null}
                      </>
                    ) : null}

                    {order.status === 'Paid' && order.fulfillmentStatus === 'Ready' && !isPos ? (
                      <>
                        <button
                          type="button"
                          className="ord-act-btn ord-act-btn--primary"
                          disabled={busy}
                          onClick={() => runOrderAction(order, 'out-for-delivery', { sendSms: false })}
                        >
                          تحویل به پیک
                        </button>
                        <button
                          type="button"
                          className="ord-act-btn ord-act-btn--success"
                          disabled={busy}
                          onClick={() => runOrderAction(order, 'complete')}
                        >
                          تحویل داده شد
                        </button>
                      </>
                    ) : null}

                    {order.status === 'Paid' && order.fulfillmentStatus === 'OutForDelivery' ? (
                      <button
                        type="button"
                        className="ord-act-btn ord-act-btn--success"
                        disabled={busy}
                        onClick={() => runOrderAction(order, 'complete')}
                      >
                        تحویل داده شد
                      </button>
                    ) : null}

                    {order.status === 'Paid' ? (
                      <button
                        type="button"
                        className="ord-act-btn ord-act-btn--ghost"
                        disabled={busy}
                        onClick={() => openOrderEditor(order)}
                      >
                        جزئیات
                      </button>
                    ) : null}
                  </div>
                </article>
              )
            })}
          </div>
        ) : null}
      </section>

      {/* ── جدول جامع «همه سفارش‌ها» با نوار فیلتر یکپارچه ─────────── */}
      <section className="panel ord-list-panel" ref={ordersSectionRef}>
        <div className="ord-list-head">
          <div>
            <h3>همه سفارش‌ها</h3>
            <p>جستجو و فیلتر جامع بر اساس مشتری، آیتم، روش پرداخت، تاریخ شمسی، مبلغ، میز، تخفیف و یادداشت</p>
          </div>
          <div className="ord-head-actions">
            <button
              type="button"
              className={`ord-filter-toggle-btn ${showAdvancedFilters ? 'is-open' : ''}`}
              onClick={() => setShowAdvancedFilters((v) => !v)}
              aria-expanded={showAdvancedFilters}
            >
              <svg viewBox="0 0 24 24" width="14" height="14" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
                <path d="M3 5h18l-7 8v5l-4 2v-7z" />
              </svg>
              <span>فیلترهای پیشرفته</span>
              {activeFilterCount > 0 ? (
                <span className="ord-filter-badge">{toPersianNumber(activeFilterCount)}</span>
              ) : null}
            </button>
            {activeFilterCount > 0 ? (
              <button type="button" className="ord-reset-btn" onClick={resetAllFilters}>
                پاک کردن همه
              </button>
            ) : null}
          </div>
        </div>

        {/* نوار فیلتر سریع چسبیده بالای جدول */}
        <div className="ord-quick-bar">
          <div className="ord-date-presets" role="group" aria-label="بازه زمانی سریع">
            {DATE_PRESETS.map((p) => (
              <button
                key={p.id}
                type="button"
                className={`ord-preset-pill ${datePreset === p.id ? 'is-active' : ''}`}
                onClick={() => applyDatePreset(p.id)}
              >
                {p.label}
              </button>
            ))}
            <button
              type="button"
              className={`ord-preset-pill ord-preset-pill--debt ${filters.hasDebt === 'true' ? 'is-active' : ''}`}
              onClick={() => updateFilter('hasDebt', filters.hasDebt === 'true' ? '' : 'true')}
            >
              <svg viewBox="0 0 24 24" width="13" height="13" fill="none" stroke="currentColor" strokeWidth="2.2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
                <path d="M10.29 3.86 1.82 18a2 2 0 0 0 1.71 3h16.94a2 2 0 0 0 1.71-3L13.71 3.86a2 2 0 0 0-3.42 0Z" />
                <path d="M12 9v4M12 17h.01" />
              </svg>
              <span>بدهکار / تسویه‌نشده</span>
            </button>
          </div>

          <div className="ord-quick-selects">
            <select
              aria-label="وضعیت پرداخت"
              value={filters.status}
              onChange={(e) => updateFilter('status', e.target.value)}
            >
              <option value="">همه وضعیت‌های پرداخت</option>
              <option value="Paid">پرداخت‌شده</option>
              <option value="PendingPayment">در انتظار پرداخت</option>
              <option value="PartiallyPaid">پرداخت جزئی</option>
              <option value="Held">نگه‌داشت‌شده (Held)</option>
              <option value="Failed">ناموفق</option>
              <option value="Cancelled">لغوشده</option>
            </select>

            <select
              aria-label="وضعیت آماده‌سازی"
              value={filters.fulfillment}
              onChange={(e) => updateFilter('fulfillment', e.target.value)}
            >
              <option value="">همه وضعیت‌های آماده‌سازی</option>
              <option value="Registered">ثبت‌شده</option>
              <option value="Preparing">در حال آماده‌سازی</option>
              <option value="Ready">آماده تحویل</option>
              <option value="Completed">تحویل‌شده</option>
              <option value="None">تعیین‌نشده</option>
            </select>

            <select
              aria-label="کانال ثبت سفارش"
              value={filters.channel}
              onChange={(e) => updateFilter('channel', e.target.value)}
            >
              <option value="">همه کانال‌ها (آنلاین / POS)</option>
              <option value="Pos">صندوق فروش (POS)</option>
              <option value="Online">منوی آنلاین</option>
            </select>

            <select
              aria-label="روش پرداخت"
              value={filters.paymentMethod}
              onChange={(e) => updateFilter('paymentMethod', e.target.value)}
            >
              <option value="">همه روش‌های پرداخت</option>
              <option value="Card">کارتخوان (POS)</option>
              <option value="Cash">نقد</option>
              <option value="CardToCard">کارت به کارت</option>
              <option value="OnlineGateway">درگاه آنلاین</option>
              <option value="Split">ترکیبی (Split)</option>
              <option value="Complimentary">مهمان / رایگان</option>
            </select>
          </div>
        </div>

        {/* پنل فیلترهای پیشرفته دسته‌بندی‌شده (همه ۱۵ فیلتر کامل) */}
        {showAdvancedFilters ? (
          <div className="ord-adv-panel">
            <div className="ord-adv-group">
              <span className="ord-adv-group-title">تاریخ، مبلغ و جستجوی جزئی</span>
              <div className="ord-adv-grid">
                <div className="ord-adv-field">
                  <span>از تاریخ (شمسی)</span>
                  <ShamsiDatePicker
                    value={filters.fromDate}
                    onChange={(iso) => updateFilter('fromDate', iso)}
                    placeholder="از تاریخ..."
                  />
                </div>

                <div className="ord-adv-field">
                  <span>تا تاریخ (شمسی)</span>
                  <ShamsiDatePicker
                    value={filters.toDate}
                    onChange={(iso) => updateFilter('toDate', iso)}
                    placeholder="تا تاریخ..."
                  />
                </div>

                <label className="ord-adv-field">
                  <span>نام آیتم داخل سفارش</span>
                  <input
                    type="text"
                    placeholder="مثلاً: لاته، تیرامیسو..."
                    value={filters.menuItemQuery}
                    onChange={(e) => updateFilter('menuItemQuery', e.target.value)}
                  />
                </label>

                <label className="ord-adv-field">
                  <span>نام یا کد میز</span>
                  <input
                    type="text"
                    placeholder="مثلاً: میز ۴..."
                    value={filters.tableQuery}
                    onChange={(e) => updateFilter('tableQuery', e.target.value)}
                  />
                </label>

                <label className="ord-adv-field">
                  <span>حداقل مبلغ (تومان)</span>
                  <input
                    type="text"
                    inputMode="numeric"
                    dir="ltr"
                    placeholder="مثلاً 100000"
                    value={filters.minAmount}
                    onChange={(e) => updateFilter('minAmount', e.target.value)}
                  />
                </label>

                <label className="ord-adv-field">
                  <span>حداکثر مبلغ (تومان)</span>
                  <input
                    type="text"
                    inputMode="numeric"
                    dir="ltr"
                    placeholder="مثلاً 500000"
                    value={filters.maxAmount}
                    onChange={(e) => updateFilter('maxAmount', e.target.value)}
                  />
                </label>
              </div>
            </div>

            <div className="ord-adv-group">
              <span className="ord-adv-group-title">ویژگی‌های سفارش، حسابداری و مرتب‌سازی</span>
              <div className="ord-adv-grid">
                <label className="ord-adv-field">
                  <span>نوع سفارش</span>
                  <select
                    value={filters.orderKind}
                    onChange={(e) => updateFilter('orderKind', e.target.value)}
                  >
                    <option value="">همه انواع</option>
                    <option value="Standard">فروش عادی</option>
                    <option value="InternalUse">مصرف داخلی</option>
                    <option value="Complimentary">مهمان / رایگان</option>
                  </select>
                </label>

                <label className="ord-adv-field">
                  <span>نوع سرویس</span>
                  <select
                    value={filters.serviceType}
                    onChange={(e) => updateFilter('serviceType', e.target.value)}
                  >
                    <option value="">همه</option>
                    <option value="DineIn">سالن (Dine-In)</option>
                    <option value="TakeAway">بیرون‌بر (TakeAway)</option>
                  </select>
                </label>

                {deliveryMethods.length > 0 ? (
                  <label className="ord-adv-field">
                    <span>روش تحویل</span>
                    <select
                      value={filters.deliveryMethodId}
                      onChange={(e) => updateFilter('deliveryMethodId', e.target.value)}
                    >
                      <option value="">همه روش‌های تحویل</option>
                      {deliveryMethods.map((dm) => (
                        <option key={dm.id} value={dm.id}>
                          {dm.persianName || dm.name}
                        </option>
                      ))}
                    </select>
                  </label>
                ) : null}

                <label className="ord-adv-field">
                  <span>وضعیت حسابداری</span>
                  <select
                    value={filters.excludedFromAccounting}
                    onChange={(e) => updateFilter('excludedFromAccounting', e.target.value)}
                  >
                    <option value="">همه</option>
                    <option value="false">لحاظ در حسابداری</option>
                    <option value="true">خارج از حسابداری</option>
                  </select>
                </label>

                <label className="ord-adv-field">
                  <span>تخفیف</span>
                  <select
                    value={filters.hasDiscount}
                    onChange={(e) => updateFilter('hasDiscount', e.target.value)}
                  >
                    <option value="">همه</option>
                    <option value="true">دارای تخفیف</option>
                    <option value="false">بدون تخفیف</option>
                  </select>
                </label>

                <label className="ord-adv-field">
                  <span>تقسیم دنگ (Split Bill)</span>
                  <select
                    value={filters.isSplitBill}
                    onChange={(e) => updateFilter('isSplitBill', e.target.value)}
                  >
                    <option value="">همه</option>
                    <option value="true">فقط سفارش‌های دنگ</option>
                    <option value="false">فقط تک‌فاکتور</option>
                  </select>
                </label>

                <label className="ord-adv-field">
                  <span>یادداشت مشتری / سفارش</span>
                  <select
                    value={filters.hasNote}
                    onChange={(e) => updateFilter('hasNote', e.target.value)}
                  >
                    <option value="">همه</option>
                    <option value="true">دارای یادداشت</option>
                    <option value="false">بدون یادداشت</option>
                  </select>
                </label>

                {canViewManagerNote ? (
                  <label className="ord-adv-field">
                    <span>یادداشت محرمانه مدیریت</span>
                    <select
                      value={filters.hasManagerNote}
                      onChange={(e) => updateFilter('hasManagerNote', e.target.value)}
                    >
                      <option value="">همه</option>
                      <option value="true">دارای یادداشت مدیریت</option>
                      <option value="false">بدون یادداشت مدیریت</option>
                    </select>
                  </label>
                ) : null}

                <label className="ord-adv-field">
                  <span>مرتب‌سازی</span>
                  <select
                    value={filters.sortBy}
                    onChange={(e) => updateFilter('sortBy', e.target.value)}
                  >
                    <option value="newest">جدیدترین اول</option>
                    <option value="oldest">قدیمی‌ترین اول</option>
                    <option value="amount_desc">بیشترین مبلغ</option>
                    <option value="amount_asc">کمترین مبلغ</option>
                  </select>
                </label>
              </div>
            </div>
          </div>
        ) : null}

        {/* چیپ‌های قابل‌حذف فیلترهای فعال */}
        {activeFilterChips.length > 0 ? (
          <div className="ord-active-chips" aria-label="فیلترهای فعال">
            {activeFilterChips.map((chip) => (
              <span
                key={chip.key}
                className={`ord-active-chip ${chip.tone === 'danger' ? 'ord-active-chip--danger' : ''}`}
              >
                <span>{chip.label}</span>
                <button
                  type="button"
                  onClick={() => clearFilterChip(chip)}
                  aria-label={`حذف فیلتر ${chip.label}`}
                >
                  ×
                </button>
              </span>
            ))}
          </div>
        ) : null}

        <PaginatedAdminTable
          apiPath={ordersApiPath}
          token={session.token}
          columns={orderColumns}
          enabled
          reloadToken={tableReloadToken}
          searchPlaceholder="جستجو با کد پیگیری، نام، موبایل، نام آیتم، کد پیگیری پرداخت، میز یا یادداشت..."
        />
      </section>
    </div>
  )
}
