import { useEffect, useRef, useState } from 'react'
import { formatMoney } from './DataTable'
import { FulfillmentBadge } from './OrderAlertsBar'
import { toPersianNumber, formatDateTime } from '../utils/adminFormatters'
import { hasPermission, PERMISSIONS } from '../utils/adminPermissions'
import { apiRequest } from '../utils/adminApi'
import { useAdmin } from '../context/AdminContext'
import { useEscapeKey } from '../hooks/useEscapeKey'
import { RecipeQuickBadge, RecipeQuickModal } from './RecipeQuickModal.jsx'
import { ChangePaymentMethodModal } from './ChangePaymentMethodModal.jsx'
import './OrderEditorModal.css'

function orderKindLabel(kind) {
  if (kind === 'InternalUse') return 'مصرف داخلی'
  if (kind === 'Complimentary') return 'مهمان / رایگان'
  return null
}

function orderStatusMeta(status) {
  switch (status) {
    case 'Paid':
      return { label: 'پرداخت‌شده', tone: 'paid' }
    case 'PendingPayment':
      return { label: 'در انتظار پرداخت', tone: 'pending' }
    case 'PartiallyPaid':
      return { label: 'پرداخت جزئی', tone: 'pending' }
    case 'Held':
      return { label: 'نگه‌داشته‌شده', tone: 'neutral' }
    case 'Cancelled':
      return { label: 'لغوشده', tone: 'cancelled' }
    case 'Failed':
      return { label: 'ناموفق', tone: 'cancelled' }
    default:
      return { label: status || '—', tone: 'neutral' }
  }
}

function paymentMethodPersian(method) {
  switch (method) {
    case 'Cash':
      return 'نقدی'
    case 'Card':
      return 'کارت‌خوان'
    case 'CardToCard':
      return 'کارت به کارت'
    case 'Split':
      return 'پرداخت ترکیبی'
    case 'OnlineGateway':
      return 'درگاه آنلاین'
    case 'Complimentary':
      return 'رایگان'
    default:
      return null
  }
}

export function OrderEditorModal() {
  const admin = useAdmin()
  const {
    selectedOrder,
    orderEditForm,
    saving,
    closeOrderEditor,
    handleSaveOrder,
    handleRegisterPayment,
    registerPaymentMethod,
    setRegisterPaymentMethod,
    updateOrderFulfillment,
    setOrderEditForm,
    updateOrderLineQuantity,
    toggleOrderLineRemoval,
    handleCancelOrder,
    handleDeleteOrder,
    handleToggleOrderAccountingExclusion,
  } = admin

  const [exclusionReason, setExclusionReason] = useState('')
  const [restoreOnDelete, setRestoreOnDelete] = useState(true)
  const [settleReason, setSettleReason] = useState('')
  const [prepEtaMinutes, setPrepEtaMinutes] = useState('15')
  const [advancedOpen, setAdvancedOpen] = useState(false)
  const [recipePreviewLine, setRecipePreviewLine] = useState(null)
  const [changePaymentOpen, setChangePaymentOpen] = useState(false)
  const [customerSuggestions, setCustomerSuggestions] = useState([])
  const [customerLookupField, setCustomerLookupField] = useState(null) // 'name' | 'phone' | null
  const [customerLookupQuery, setCustomerLookupQuery] = useState('')
  const [customerSearching, setCustomerSearching] = useState(false)
  const customerLookupRef = useRef(null)

  useEffect(() => {
    setExclusionReason(selectedOrder?.excludedFromAccountingReason ?? '')
    setRestoreOnDelete(true)
    setSettleReason(selectedOrder?.complimentaryReason ?? '')
    setAdvancedOpen(false)
    setRecipePreviewLine(null)
    setChangePaymentOpen(false)
    setCustomerSuggestions([])
    setCustomerLookupField(null)
    setCustomerLookupQuery('')
  }, [selectedOrder?.id, selectedOrder?.excludedFromAccountingReason, selectedOrder?.complimentaryReason])

  // Debounced live customer lookup by name or phone from DB
  useEffect(() => {
    const token = admin.session?.token
    const q = (customerLookupQuery || '').trim()
    if (!token || !customerLookupField || q.length < 2) {
      setCustomerSuggestions([])
      setCustomerSearching(false)
      return undefined
    }

    const digitsOnly = q.replace(/[^\d۰-۹٠-٩]/g, '')
    if (customerLookupField === 'phone' && digitsOnly.length < 4) {
      setCustomerSuggestions([])
      setCustomerSearching(false)
      return undefined
    }

    let cancelled = false
    setCustomerSearching(true)
    const timer = window.setTimeout(async () => {
      try {
        const mode = customerLookupField === 'phone' ? 'phone' : 'name'
        const list = await apiRequest(
          `/admin/pos/customers/search?q=${encodeURIComponent(q)}&mode=${mode}&limit=6`,
          { token },
        )
        if (!cancelled) {
          setCustomerSuggestions(Array.isArray(list) ? list : [])
        }
      } catch {
        if (!cancelled) setCustomerSuggestions([])
      } finally {
        if (!cancelled) setCustomerSearching(false)
      }
    }, 220)

    return () => {
      cancelled = true
      window.clearTimeout(timer)
    }
  }, [admin.session?.token, customerLookupField, customerLookupQuery])

  useEffect(() => {
    if (!customerLookupField) return undefined
    const handleOutside = (e) => {
      if (customerLookupRef.current && !customerLookupRef.current.contains(e.target)) {
        setCustomerLookupField(null)
      }
    }
    document.addEventListener('mousedown', handleOutside)
    return () => document.removeEventListener('mousedown', handleOutside)
  }, [customerLookupField])

  const selectSuggestedCustomer = (cust) => {
    setOrderEditForm((current) => ({
      ...current,
      customerName: cust.persianName || current.customerName,
      customerPhone: cust.phoneNumber || current.customerPhone,
    }))
    setCustomerSuggestions([])
    setCustomerLookupField(null)
    setCustomerLookupQuery('')
  }

  useEscapeKey(Boolean(selectedOrder && orderEditForm && !recipePreviewLine && !changePaymentOpen), closeOrderEditor)

  if (!selectedOrder || !orderEditForm) {
    return null
  }

  const isNonRevenue =
    selectedOrder.orderKind === 'InternalUse' || selectedOrder.orderKind === 'Complimentary'
  const settleAsNonRevenue =
    registerPaymentMethod === 'InternalUse' || registerPaymentMethod === 'Complimentary'
  const canManageManagerNote = hasPermission(admin.session, PERMISSIONS.pos.managerNote)
  const canUpdate = hasPermission(admin.session, PERMISSIONS.orders.update)
  const canDelete = hasPermission(admin.session, PERMISSIONS.orders.delete)
  const canChangePaymentMethod =
    hasPermission(admin.session, PERMISSIONS.orders.changePaymentMethod) &&
    selectedOrder.status === 'Paid' &&
    !isNonRevenue &&
    selectedOrder.paymentMethod !== 'Wallet' &&
    Number(selectedOrder.totalAmount || 0) > 0
  const statusInfo = orderStatusMeta(selectedOrder.status)
  const kindBadge = orderKindLabel(selectedOrder.orderKind)
  const methodLabel = paymentMethodPersian(selectedOrder.paymentMethod)
  const isCancelled = selectedOrder.status === 'Cancelled'
  const canSettleInvoice = ['PendingPayment', 'PartiallyPaid', 'Held'].includes(selectedOrder.status)

  const fulfillmentStatus =
    !selectedOrder.fulfillmentStatus || selectedOrder.fulfillmentStatus === 'None'
      ? 'Registered'
      : selectedOrder.fulfillmentStatus

  return (
    <div className="modal-backdrop oem-backdrop" onClick={closeOrderEditor}>
      <div
        className="modal-card oem-modal"
        role="dialog"
        aria-modal="true"
        aria-labelledby="order-editor-title"
        onClick={(event) => event.stopPropagation()}
      >
        <form className="oem-form" onSubmit={handleSaveOrder}>
          {/* ── Zone 1: Sticky Minimal Header ── */}
          <header className="oem-header">
            <div className="oem-header-main">
              <div className="oem-title-row">
                <h3 id="order-editor-title" className="oem-title">
                  <span>سفارش</span>
                  <span className="oem-code" dir="ltr" data-latin-digits="true">
                    #{selectedOrder.trackingCode}
                  </span>
                </h3>
                <span className={`oem-status-pill oem-status-pill--${statusInfo.tone}`}>
                  {statusInfo.label}
                </span>
                {selectedOrder.status === 'Paid' ? (
                  <FulfillmentBadge status={fulfillmentStatus} />
                ) : null}
                {kindBadge ? (
                  <span className="oem-status-pill oem-status-pill--neutral">{kindBadge}</span>
                ) : null}
                {selectedOrder.isExcludedFromAccounting ? (
                  <span className="oem-status-pill oem-status-pill--amber">خارج از حسابداری</span>
                ) : null}
              </div>

              <div className="oem-submeta">
                <span>ثبت: {formatDateTime(selectedOrder.createdAt)}</span>
                {methodLabel ? <span>· پرداخت: {methodLabel}</span> : null}
                {canChangePaymentMethod ? (
                  <button
                    type="button"
                    className="oem-btn-sm"
                    style={{ marginRight: '0.35rem', padding: '0.16rem 0.55rem', fontSize: '0.73rem' }}
                    onClick={() => setChangePaymentOpen(true)}
                  >
                    تغییر نحوه پرداخت
                  </button>
                ) : null}
                {selectedOrder.deliveryAt ? (
                  <span>· زمان تحویل: {formatDateTime(selectedOrder.deliveryAt)}</span>
                ) : null}
                {selectedOrder.isSplitBill ? <span>· تسویه جداگانه</span> : null}
                {isNonRevenue && selectedOrder.complimentaryReason ? (
                  <span>· بابت: {selectedOrder.complimentaryReason}</span>
                ) : null}
              </div>
            </div>

            <button
              type="button"
              className="oem-close-btn"
              onClick={closeOrderEditor}
              aria-label="بستن"
              title="بستن (Esc)"
            >
              ✕
            </button>
          </header>

          {/* ── Zone 2: Scrollable Compact Body ── */}
          <div className="oem-body">
            {/* نوار سریع تغییر وضعیت آماده‌سازی */}
            {canUpdate && selectedOrder.status === 'Paid' && fulfillmentStatus !== 'Completed' ? (
              <div className="oem-fulfillment-bar">
                <div className="oem-fulfillment-info">
                  <strong>مرحله آماده‌سازی:</strong>
                  <span className="oem-fulfillment-sms-hint">
                    {selectedOrder.readySmsSentAt
                      ? 'پیامک آماده شدن ارسال شد ✓'
                      : fulfillmentStatus === 'Ready'
                        ? 'منتظر تحویل به مشتری'
                        : 'با زدن «آماده شد» پیامک اطلاع‌رسانی ارسال می‌شود'}
                  </span>
                </div>

                <div className="oem-fulfillment-btns">
                  {fulfillmentStatus === 'Registered' ? (
                    String(selectedOrder.channel || '').toLowerCase() === 'pos' ? (
                      <button
                        type="button"
                        className="oem-step-btn"
                        disabled={saving}
                        onClick={() => updateOrderFulfillment(selectedOrder.id, 'Preparing', { sendSms: false, isPosOrder: true })}
                      >
                        شروع آماده‌سازی
                      </button>
                    ) : (
                      <div style={{ display: 'inline-flex', alignItems: 'center', gap: '0.4rem', flexWrap: 'wrap' }}>
                        <select
                          aria-label="زمان تقریبی آماده‌سازی"
                          value={prepEtaMinutes}
                          onChange={(e) => setPrepEtaMinutes(e.target.value)}
                          style={{ minHeight: '32px', padding: '0 0.45rem', fontSize: '0.8rem', width: 'auto' }}
                        >
                          <option value="">بدون زمان تقریبی</option>
                          <option value="10">۱۰ دقیقه</option>
                          <option value="15">۱۵ دقیقه</option>
                          <option value="20">۲۰ دقیقه</option>
                          <option value="30">۳۰ دقیقه</option>
                          <option value="45">۴۵ دقیقه</option>
                        </select>
                        <button
                          type="button"
                          className="oem-step-btn"
                          disabled={saving}
                          onClick={() =>
                            updateOrderFulfillment(selectedOrder.id, 'Preparing', {
                              estimatedMinutes: Number(prepEtaMinutes) || null,
                              sendSms: Boolean(Number(prepEtaMinutes)),
                            })
                          }
                        >
                          شروع آماده‌سازی
                        </button>
                      </div>
                    )
                  ) : null}
                  {fulfillmentStatus === 'Registered' || fulfillmentStatus === 'Preparing' ? (
                    <>
                      <button
                        type="button"
                        className="oem-step-btn"
                        disabled={saving}
                        onClick={() =>
                          updateOrderFulfillment(selectedOrder.id, 'Ready', {
                            sendSms: false,
                            isPosOrder: String(selectedOrder.channel || '').toLowerCase() === 'pos',
                          })
                        }
                      >
                        آماده شد (بدون پیامک)
                      </button>
                      {selectedOrder.customerPhone && String(selectedOrder.customerPhone).trim().toUpperCase() !== 'POS' ? (
                        <button
                          type="button"
                          className="oem-step-btn oem-step-btn--primary"
                          disabled={saving}
                          onClick={() =>
                            updateOrderFulfillment(selectedOrder.id, 'Ready', {
                              sendSms: true,
                              isPosOrder: String(selectedOrder.channel || '').toLowerCase() === 'pos',
                            })
                          }
                        >
                          آماده شد + پیامک
                        </button>
                      ) : null}
                    </>
                  ) : null}
                  {fulfillmentStatus === 'Ready' && String(selectedOrder.channel || '').toLowerCase() !== 'pos' ? (
                    <button
                      type="button"
                      className="oem-step-btn oem-step-btn--success"
                      disabled={saving}
                      onClick={() => updateOrderFulfillment(selectedOrder.id, 'Completed')}
                    >
                      ✓ تحویل داده شد
                    </button>
                  ) : null}
                </div>
              </div>
            ) : null}

            {/* اطلاعات روش ارسال، آدرس مشتری و مسیریابی نشان / گوگل‌مپ */}
            {selectedOrder.shippingAddress || selectedOrder.deliveryMethodName ? (
              <div
                style={{
                  border: '1px solid var(--border-subtle, rgba(148,163,184,0.28))',
                  borderRadius: 12,
                  padding: '10px 12px',
                  marginBottom: 10,
                  background: 'var(--surface-subtle, rgba(14,165,233,0.05))',
                  display: 'flex',
                  flexDirection: 'column',
                  gap: 6,
                  fontSize: '0.82rem',
                }}
              >
                <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 8, flexWrap: 'wrap' }}>
                  <strong>
                    🚚 {selectedOrder.deliveryMethodName || 'ارسال با پیک'}
                    {selectedOrder.deliveryZoneLabel ? ` · ${selectedOrder.deliveryZoneLabel}` : ''}
                    {selectedOrder.deliveryDistanceKm != null ? ` (${selectedOrder.deliveryDistanceKm} کیلومتر)` : ''}
                  </strong>
                  <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap' }}>
                    {selectedOrder.shippingNeshanNavUrl ? (
                      <a
                        href={selectedOrder.shippingNeshanNavUrl}
                        target="_blank"
                        rel="noreferrer"
                        className="oem-btn-sm"
                        style={{ textDecoration: 'none', background: 'rgba(14,165,233,0.14)', color: '#0284c7' }}
                      >
                        🧭 مسیریابی نشان
                      </a>
                    ) : null}
                    {selectedOrder.shippingGoogleMapsNavUrl ? (
                      <a
                        href={selectedOrder.shippingGoogleMapsNavUrl}
                        target="_blank"
                        rel="noreferrer"
                        className="oem-btn-sm"
                        style={{ textDecoration: 'none', background: 'rgba(16,185,129,0.14)', color: '#059669' }}
                      >
                        🗺 گوگل‌مپ
                      </a>
                    ) : null}
                  </div>
                </div>
                {selectedOrder.shippingAddress ? (
                  <div style={{ lineHeight: 1.65 }}>
                    <div>
                      <strong>گیرنده:</strong> {selectedOrder.shippingAddress.recipientName} ({selectedOrder.shippingAddress.recipientPhone})
                      {selectedOrder.shippingAddress.tehranZone ? ` · منطقه ${selectedOrder.shippingAddress.tehranZone} تهران` : ''}
                    </div>
                    <div>
                      <strong>آدرس ارسال:</strong> {selectedOrder.shippingAddress.formattedAddress}
                      {selectedOrder.shippingAddress.plaque ? `، پلاک ${selectedOrder.shippingAddress.plaque}` : ''}
                      {selectedOrder.shippingAddress.unit ? `، واحد ${selectedOrder.shippingAddress.unit}` : ''}
                      {selectedOrder.shippingAddress.postalCode ? ` · کدپستی: ${selectedOrder.shippingAddress.postalCode}` : ''}
                    </div>
                    {selectedOrder.shippingAddress.notes ? (
                      <div style={{ color: 'var(--muted)' }}>
                        <strong>توضیحات پیک:</strong> {selectedOrder.shippingAddress.notes}
                      </div>
                    ) : null}
                  </div>
                ) : null}
                {selectedOrder.billingAddress && !selectedOrder.billingSameAsShipping ? (
                  <div style={{ borderTop: '1px dashed rgba(148,163,184,0.35)', paddingTop: 6, lineHeight: 1.6 }}>
                    <strong>آدرس صورتحساب (Billing):</strong> {selectedOrder.billingAddress.recipientName} —{' '}
                    {selectedOrder.billingAddress.formattedAddress}
                    {selectedOrder.billingAddress.postalCode ? ` (کدپستی: ${selectedOrder.billingAddress.postalCode})` : ''}
                  </div>
                ) : null}
              </div>
            ) : null}

            {/* خلاصه اعداد مالی در یک نوار تمیز */}
            <div className="oem-metrics">
              <div className="oem-metric">
                <span>جمع اقلام</span>
                <strong>{formatMoney(selectedOrder.itemsTotal ?? 0)} ت</strong>
              </div>
              {selectedOrder.discountTotal > 0 ? (
                <div className="oem-metric oem-metric--discount">
                  <span>تخفیف کل</span>
                  <strong>−{formatMoney(selectedOrder.discountTotal)} ت</strong>
                </div>
              ) : null}
              {selectedOrder.taxTotal > 0 || selectedOrder.deliveryFee > 0 ? (
                <div className="oem-metric">
                  <span>
                    {selectedOrder.taxTotal > 0 && selectedOrder.deliveryFee > 0
                      ? 'مالیات + ارسال'
                      : selectedOrder.taxTotal > 0
                        ? 'مالیات'
                        : 'هزینه ارسال'}
                  </span>
                  <strong>
                    {formatMoney((selectedOrder.taxTotal ?? 0) + (selectedOrder.deliveryFee ?? 0))} ت
                  </strong>
                </div>
              ) : null}
              <div className="oem-metric oem-metric--total">
                <span>مبلغ قابل پرداخت</span>
                <strong>{formatMoney(selectedOrder.totalAmount)} ت</strong>
              </div>
              {selectedOrder.status !== 'Paid' || (selectedOrder.amountPaid ?? 0) < selectedOrder.totalAmount ? (
                <div className="oem-metric">
                  <span>پرداخت‌شده</span>
                  <strong>{formatMoney(selectedOrder.amountPaid ?? 0)} ت</strong>
                </div>
              ) : null}
            </div>

            {/* تگ‌های تخفیف در صورت وجود */}
            {selectedOrder.manualDiscountAmount > 0 || (selectedOrder.discounts?.length ?? 0) > 0 ? (
              <div className="oem-discount-pills">
                {selectedOrder.manualDiscountAmount > 0 ? (
                  <span className="oem-discount-pill">
                    🏷 تخفیف صندوق: −{formatMoney(selectedOrder.manualDiscountAmount)} ت
                    {selectedOrder.manualDiscountType === 'Percent' && selectedOrder.manualDiscountValue
                      ? ` (${toPersianNumber(selectedOrder.manualDiscountValue)}٪)`
                      : ''}
                    {selectedOrder.manualDiscountReason ? ` · ${selectedOrder.manualDiscountReason}` : ''}
                  </span>
                ) : null}
                {selectedOrder.discounts
                  ?.filter((d) => d.kind !== 'ManualPos')
                  .map((d) => (
                    <span key={d.id} className="oem-discount-pill">
                      ✦ {d.name}: −{formatMoney(d.amount)} ت
                    </span>
                  ))}
              </div>
            ) : null}

            {/* اقلام سفارش */}
            <div className="oem-section">
              <div className="oem-section-head">
                <h4 className="oem-section-title">
                  اقلام سفارش ({toPersianNumber(orderEditForm.lines.length)})
                </h4>
                <span className="oem-section-hint">تغییر تعداد، موجودی انبار را خودکار همگام می‌کند</span>
              </div>

              <div className="oem-lines-box">
                {orderEditForm.lines.map((line) => {
                  const subParts = [
                    ...(line.optionLabels ?? []),
                    ...(line.modifierLabels ?? []),
                    ...(line.customDrinkSummary ?? []),
                  ].filter(Boolean)

                  const compQty = line.isComplimentary
                    ? Math.min(line.quantity, Number(line.complimentaryQuantity) || line.quantity)
                    : 0
                  const isPartialComp = compQty > 0 && compQty < line.quantity
                  const billableQty = Math.max(0, line.quantity - compQty)
                  const baseUnitPrice =
                    Number(line.originalUnitPrice) > 0
                      ? Number(line.originalUnitPrice)
                      : Number(line.unitPrice) || 0
                  const origLineTotal = compQty > 0 && baseUnitPrice > 0 ? baseUnitPrice * line.quantity : 0
                  const compSavings = compQty > 0 && baseUnitPrice > 0 ? baseUnitPrice * compQty : 0

                  return (
                    <div
                      key={line.id}
                      className={`oem-line-row ${line.remove ? 'is-removed' : ''} ${line.isComplimentary ? 'oem-line-row--complimentary' : ''}`}
                    >
                      <div className="oem-line-info">
                        <div className="oem-line-name-row">
                          <span className="oem-line-name">{line.persianName}</span>
                          {line.isComplimentary ? (
                            <span className="oem-line-tag oem-line-tag--complimentary">
                              {isPartialComp
                                ? `${toPersianNumber(compQty)} از ${toPersianNumber(line.quantity)} رایگان`
                                : 'رایگان'}
                            </span>
                          ) : null}
                          {line.menuItemId ? (
                            <RecipeQuickBadge
                              title={`مشاهده رسپی ${line.persianName}`}
                              onClick={() =>
                                setRecipePreviewLine({
                                  menuItemId: line.menuItemId,
                                  itemName: line.persianName,
                                  sizeLabel: line.sizeLabel || '',
                                  quantity: line.quantity || 1,
                                })
                              }
                            />
                          ) : null}
                          {line.sizeLabel ? <span className="oem-line-tag">{line.sizeLabel}</span> : null}
                          {line.payerLabel ? <span className="oem-line-tag">{line.payerLabel}</span> : null}
                        </div>
                        {subParts.length > 0 ? (
                          <div className="oem-line-sub">{subParts.join(' · ')}</div>
                        ) : null}
                        {isPartialComp ? (
                          <div className="oem-line-comp-reason">
                            محاسبه شده: {toPersianNumber(billableQty)} عدد · رایگان: {toPersianNumber(compQty)} عدد
                            {compSavings > 0 ? ` (−${formatMoney(compSavings)} ت)` : ''}
                          </div>
                        ) : null}
                        {line.isComplimentary && line.complimentaryReason ? (
                          <div className="oem-line-comp-reason">
                            دلیل رایگان شدن: {line.complimentaryReason}
                          </div>
                        ) : null}
                      </div>

                      <div className="oem-line-controls">
                        <div className="oem-qty-stepper">
                          <button
                            type="button"
                            disabled={isCancelled || line.remove || line.quantity <= 1}
                            onClick={() => updateOrderLineQuantity(line.id, Math.max(1, line.quantity - 1))}
                            aria-label="کاهش تعداد"
                          >
                            −
                          </button>
                          <span>{toPersianNumber(line.quantity)}</span>
                          <button
                            type="button"
                            disabled={isCancelled || line.remove}
                            onClick={() => updateOrderLineQuantity(line.id, line.quantity + 1)}
                            aria-label="افزایش تعداد"
                          >
                            +
                          </button>
                        </div>

                        <span className={`oem-line-price ${line.isComplimentary ? 'oem-line-price--free' : ''}`}>
                          {isPartialComp ? (
                            <>
                              {origLineTotal > 0 ? (
                                <s className="oem-line-orig-price">{formatMoney(origLineTotal)}</s>
                              ) : null}
                              <span>{formatMoney(line.lineTotal)} ت</span>
                            </>
                          ) : line.isComplimentary ? (
                            <>
                              {origLineTotal > 0 ? (
                                <s className="oem-line-orig-price">{formatMoney(origLineTotal)}</s>
                              ) : null}
                              <span>۰ ت (رایگان)</span>
                            </>
                          ) : (
                            `${formatMoney(line.lineTotal)} ت`
                          )}
                        </span>

                        {orderEditForm.lines.length > 1 || line.remove ? (
                          <button
                            type="button"
                            className={`oem-remove-btn ${line.remove ? 'is-active' : ''}`}
                            disabled={isCancelled}
                            onClick={() => toggleOrderLineRemoval(line.id)}
                          >
                            {line.remove ? 'بازگردانی' : 'حذف'}
                          </button>
                        ) : null}
                      </div>
                    </div>
                  )
                })}
              </div>
            </div>

            {/* پرداخت‌های ثبت‌شده (در پرداخت ترکیبی یا تسویه جداگانه) */}
            {selectedOrder.payments?.length > 0 ? (
              <div className="oem-section">
                <h4 className="oem-section-title">ریز تراکنش‌های پرداخت</h4>
                <div className="oem-payments-list">
                  {selectedOrder.payments.map((p) => (
                    <div key={p.id} className="oem-payment-chip">
                      <strong>{p.payerLabel}</strong>
                      <span>{formatMoney(p.amount)} ت</span>
                      {p.referenceId && !String(p.referenceId).startsWith('pos-') && !String(p.referenceId).startsWith('manual-') ? (
                        <small dir="ltr">({p.referenceId})</small>
                      ) : null}
                      <small>· {p.status === 'Paid' ? 'پرداخت‌شده' : p.status}</small>
                    </div>
                  ))}
                </div>
              </div>
            ) : null}

            {/* مشخصات مشتری و یادداشت‌ها */}
            <div className="oem-fields-grid" ref={customerLookupRef}>
              <label className="oem-field oem-field--lookup">
                <span>نام مشتری (جستجو از دیتابیس)</span>
                <input
                  value={orderEditForm.customerName}
                  placeholder="نام مشتری را تایپ کنید..."
                  autoComplete="off"
                  onFocus={() => {
                    if ((orderEditForm.customerName || '').trim().length >= 2) {
                      setCustomerLookupField('name')
                      setCustomerLookupQuery(orderEditForm.customerName)
                    }
                  }}
                  onChange={(event) => {
                    const val = event.target.value
                    setOrderEditForm((current) => ({ ...current, customerName: val }))
                    setCustomerLookupField('name')
                    setCustomerLookupQuery(val)
                  }}
                  disabled={isCancelled}
                />
                {!isCancelled && customerLookupField === 'name' && (customerSearching || customerSuggestions.length > 0) && (
                  <div className="oem-lookup-menu">
                    {customerSearching && customerSuggestions.length === 0 ? (
                      <div className="oem-lookup-hint">در حال جستجو...</div>
                    ) : (
                      customerSuggestions.map((c) => (
                        <button
                          key={c.id || c.phoneNumber}
                          type="button"
                          className="oem-lookup-item"
                          onMouseDown={(e) => {
                            e.preventDefault()
                            selectSuggestedCustomer(c)
                          }}
                        >
                          <strong>{c.persianName || 'بدون نام'}</strong>
                          <span dir="ltr">{c.phoneNumber}</span>
                        </button>
                      ))
                    )}
                  </div>
                )}
              </label>

              <label className="oem-field oem-field--lookup">
                <span>شماره تماس (جستجو با شماره)</span>
                <input
                  dir="ltr"
                  className="ltr-input"
                  autoComplete="off"
                  value={orderEditForm.customerPhone === 'POS' ? '' : orderEditForm.customerPhone}
                  placeholder="۰۹۱۲... (جستجو از دیتابیس)"
                  onFocus={() => {
                    const cur = orderEditForm.customerPhone === 'POS' ? '' : (orderEditForm.customerPhone || '')
                    if (cur.trim().length >= 4) {
                      setCustomerLookupField('phone')
                      setCustomerLookupQuery(cur)
                    }
                  }}
                  onChange={(event) => {
                    const val = event.target.value
                    setOrderEditForm((current) => ({
                      ...current,
                      customerPhone: val || 'POS',
                    }))
                    setCustomerLookupField('phone')
                    setCustomerLookupQuery(val)
                  }}
                  disabled={isCancelled}
                />
                {!isCancelled && customerLookupField === 'phone' && (customerSearching || customerSuggestions.length > 0) && (
                  <div className="oem-lookup-menu">
                    {customerSearching && customerSuggestions.length === 0 ? (
                      <div className="oem-lookup-hint">در حال جستجو...</div>
                    ) : (
                      customerSuggestions.map((c) => (
                        <button
                          key={c.id || c.phoneNumber}
                          type="button"
                          className="oem-lookup-item"
                          onMouseDown={(e) => {
                            e.preventDefault()
                            selectSuggestedCustomer(c)
                          }}
                        >
                          <strong>{c.persianName || 'بدون نام'}</strong>
                          <span dir="ltr">{c.phoneNumber}</span>
                        </button>
                      ))
                    )}
                  </div>
                )}
              </label>

              <label className="oem-field oem-field--full">
                <span>یادداشت سفارش (چاپ روی فیش)</span>
                <textarea
                  rows={1}
                  placeholder="توضیحات مشتری یا آشپزخانه..."
                  value={orderEditForm.note}
                  onChange={(event) =>
                    setOrderEditForm((current) => ({ ...current, note: event.target.value }))
                  }
                  disabled={isCancelled}
                />
              </label>

              {canManageManagerNote ? (
                <label className="oem-field oem-field--full oem-field--manager">
                  <span>🔒 یادداشت محرمانه مدیریت (فقط قابل مشاهده برای مدیریت · چاپ نمی‌شود)</span>
                  <textarea
                    rows={1}
                    placeholder="یادداشت داخلی ویژه مدیریت..."
                    value={orderEditForm.managerNote ?? ''}
                    onChange={(event) =>
                      setOrderEditForm((current) => ({
                        ...current,
                        managerNote: event.target.value,
                      }))
                    }
                    disabled={isCancelled}
                  />
                </label>
              ) : null}
            </div>

            {/* کشوی جمع‌وجور تنظیمات حسابداری و عملیات حساس */}
            {canUpdate || canDelete ? (
            <div className="oem-advanced">
              <button
                type="button"
                className="oem-advanced-toggle"
                aria-expanded={advancedOpen}
                onClick={() => setAdvancedOpen((prev) => !prev)}
              >
                <span>
                  ⚙️ تنظیمات حسابداری و عملیات حساس
                  {selectedOrder.isExcludedFromAccounting ? ' (خارج از حسابداری)' : ''}
                </span>
                <span>{advancedOpen ? 'بستن ▴' : 'باز کردن ▾'}</span>
              </button>

              {advancedOpen ? (
                <div className="oem-advanced-body">
                  <div className="oem-accounting-row">
                    <div className="oem-accounting-text">
                      <strong>وضعیت در اسناد حسابداری</strong>
                      <span>
                        {selectedOrder.isExcludedFromAccounting
                          ? `خارج شده از گزارش مالی${selectedOrder.excludedFromAccountingReason ? ` (${selectedOrder.excludedFromAccountingReason})` : ''}`
                          : 'در اسناد حسابداری و فروش لحاظ شده است.'}
                      </span>
                    </div>

                    {!canUpdate ? null : selectedOrder.isExcludedFromAccounting ? (
                      <button
                        type="button"
                        className="oem-btn-sm"
                        disabled={saving}
                        onClick={() => handleToggleOrderAccountingExclusion(selectedOrder, false)}
                      >
                        بازگرداندن به حسابداری
                      </button>
                    ) : (
                      <div className="oem-accounting-controls">
                        <input
                          type="text"
                          placeholder="علت خروج از حسابداری (اختیاری)..."
                          value={exclusionReason}
                          onChange={(event) => setExclusionReason(event.target.value)}
                          disabled={saving}
                        />
                        <button
                          type="button"
                          className="oem-btn-sm"
                          disabled={saving}
                          onClick={() =>
                            handleToggleOrderAccountingExclusion(selectedOrder, true, exclusionReason)
                          }
                        >
                          خروج از حسابداری
                        </button>
                      </div>
                    )}
                  </div>

                  <div className="oem-danger-row">
                    {canDelete ? (
                      <>
                        {!isCancelled ? (
                          <button
                            type="button"
                            className="oem-btn-sm oem-btn-sm--danger"
                            disabled={saving}
                            onClick={handleCancelOrder}
                          >
                            لغو سفارش و بازگردانی موجودی
                          </button>
                        ) : (
                          <span className="oem-section-hint">این سفارش لغو شده است.</span>
                        )}

                        <div className="oem-danger-group">
                          {!isCancelled ? (
                            <label className="oem-checkbox-inline">
                              <input
                                type="checkbox"
                                checked={restoreOnDelete}
                                onChange={(event) => setRestoreOnDelete(event.target.checked)}
                                disabled={saving}
                              />
                              <span>بازگردانی موجودی هنگام حذف</span>
                            </label>
                          ) : null}
                          <button
                            type="button"
                            className="oem-btn-sm oem-btn-sm--danger"
                            disabled={saving}
                            onClick={() =>
                              handleDeleteOrder(selectedOrder, { restoreInventory: restoreOnDelete })
                            }
                          >
                            حذف کامل سفارش
                          </button>
                        </div>
                      </>
                    ) : (
                      <span className="oem-section-hint">برای لغو یا حذف سفارش دسترسی کافی ندارید.</span>
                    )}
                  </div>
                </div>
              ) : null}
            </div>
            ) : null}
          </div>

          {/* ── Zone 3: Sticky Footer ── */}
          <footer className="oem-footer">
            {canUpdate && canSettleInvoice ? (
              <div className="oem-settle-bar">
                <select
                  aria-label="روش تسویه فاکتور"
                  value={registerPaymentMethod}
                  onChange={(event) => setRegisterPaymentMethod(event.target.value)}
                >
                  <option value="Cash">تسویه نقدی</option>
                  <option value="Card">تسویه کارت‌خوان</option>
                  <option value="CardToCard">تسویه کارت به کارت</option>
                  <option value="InternalUse">مصرف داخلی (رایگان)</option>
                  <option value="Complimentary">مهمان / آشنا (رایگان)</option>
                </select>

                {settleAsNonRevenue ? (
                  <input
                    type="text"
                    placeholder="بابت / علت (اختیاری)..."
                    value={settleReason}
                    onChange={(event) => setSettleReason(event.target.value)}
                  />
                ) : null}

                <button
                  type="button"
                  className="oem-settle-btn"
                  disabled={saving}
                  onClick={() =>
                    handleRegisterPayment(
                      settleAsNonRevenue
                        ? { orderKind: registerPaymentMethod, complimentaryReason: settleReason }
                        : { orderKind: 'Standard' },
                    )
                  }
                >
                  {settleAsNonRevenue ? 'ثبت رایگان' : 'ثبت پرداخت و نهایی‌سازی'}
                </button>
              </div>
            ) : null}

            <div className="oem-footer-actions">
              <button
                type="button"
                className="oem-footer-btn oem-footer-btn--ghost"
                onClick={closeOrderEditor}
              >
                بستن
              </button>
              {!isCancelled && canUpdate ? (
                <button
                  type="submit"
                  className="oem-footer-btn oem-footer-btn--primary"
                  disabled={saving}
                >
                  {saving ? 'در حال ذخیره...' : 'ذخیره تغییرات'}
                </button>
              ) : null}
              {!canUpdate ? (
                <span className="oem-section-hint">فقط مشاهده — ویرایش سفارش نیازمند دسترسی ویرایش سفارش‌ها است.</span>
              ) : null}
            </div>
          </footer>
        </form>
      </div>
      {recipePreviewLine ? (
        <RecipeQuickModal
          menuItemId={recipePreviewLine.menuItemId}
          itemName={recipePreviewLine.itemName}
          sizeLabel={recipePreviewLine.sizeLabel}
          orderQuantity={recipePreviewLine.quantity}
          token={admin.session?.token}
          onClose={() => setRecipePreviewLine(null)}
        />
      ) : null}
      {changePaymentOpen && canChangePaymentMethod ? (
        <ChangePaymentMethodModal
          order={selectedOrder}
          token={admin.session?.token}
          onClose={() => setChangePaymentOpen(false)}
          onSaved={async (updatedOrder) => {
            setChangePaymentOpen(false)
            admin.bumpTableReload?.()
            if (updatedOrder) {
              await admin.openOrderEditor?.(updatedOrder)
            }
          }}
        />
      ) : null}
    </div>
  )
}
