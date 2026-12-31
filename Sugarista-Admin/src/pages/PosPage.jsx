import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { Link } from 'react-router-dom'
import { useAdmin } from '../context/AdminContext'
import { apiRequest, getReadableError } from '../utils/adminApi'
import { formatDateTime, formatDuration, toPersianNumber } from '../utils/adminFormatters'
import { toEnglishDigits } from '../utils/persianDigits'
import { hasPermission, PERMISSIONS, canSubmitPosOrder } from '../utils/adminPermissions'
import {
  buildPosReceiptBundle,
  fetchPrintAgentHealth,
  formatCopiesLabel,
  formatPaymentBreakdown,
  printPosReceiptsDirect,
  toPersianDigits,
} from '../utils/posReceipt'
import { Tip } from '../components/Tip'
import { BankCardVisual, formatCardNumberGroups } from '../components/BankCardVisual.jsx'
import { RecipeQuickBadge, RecipeQuickModal } from '../components/RecipeQuickModal.jsx'
import { PosSmartPackagingPanel } from '../components/PosSmartPackagingPanel.jsx'
import { ChangePaymentMethodModal } from '../components/ChangePaymentMethodModal.jsx'
import { HeaderAttendancePill } from '../components/HeaderAttendancePill.jsx'
import { useEscapeKey } from '../hooks/useEscapeKey'
import { playOrderAlertSound } from '../utils/orderAlertSound'
import {
  buildCartLineKey,
  buildUpsertPayload,
  computeCartTotals,
  computeCustomerClubPreview,
  computeManualDiscount,
  computeSplitPaymentSummary,
  findMissingRequiredOptionGroup,
  formatPrice,
  getLinePricingSummary,
  orderToCart,
  parseNumericInput,
  resolveDefaultSizeKey,
  resolveItemPrice,
} from '../utils/posCart'
import './pos.css'

const EMPTY_SPLIT = { isSplitBill: false, splitBillMode: 'ByItem', guestCount: 2, splitShares: [] }

function ProductModal({ item, initialLine = null, modifiers, onClose, onConfirm }) {
  const [sizeKey, setSizeKey] = useState(initialLine?.sizeKey ?? resolveDefaultSizeKey(item))
  const [selectedModifiers, setSelectedModifiers] = useState(initialLine?.modifierIds ?? [])
  const [baristaNote, setBaristaNote] = useState(initialLine?.baristaNote ?? '')
  const [quantity, setQuantity] = useState(initialLine?.quantity ?? 1)

  const initialOptionIds = useMemo(() => {
    const groups = item.optionGroups || []
    const activeIds = new Set(groups.flatMap((group) => (group.options || []).map((opt) => opt.id)))
    const existing = (initialLine?.optionIds || []).filter((id) => activeIds.has(id))
    const ids = [...existing]

    for (const group of groups) {
      const groupOptionIds = (group.options || []).map((opt) => opt.id)
      const alreadyPicked = ids.some((id) => groupOptionIds.includes(id))
      if (alreadyPicked) {
        continue
      }
      // For new lines (or required groups missing a valid selection), pre-select configured defaults.
      const isRequiredGroup = group.isRequired || group.minSelections > 0
      if (!initialLine || isRequiredGroup) {
        for (const opt of group.options || []) {
          if (opt.isDefault) {
            ids.push(opt.id)
          }
        }
      }
    }
    return ids
  }, [item.optionGroups, initialLine])

  const [selectedOptionIds, setSelectedOptionIds] = useState(initialOptionIds)
  const [optionError, setOptionError] = useState('')

  useEscapeKey(true, onClose)

  const sortedOptionGroups = useMemo(() => {
    const groups = item.optionGroups || []
    return [...groups].sort((a, b) => {
      if (a.isRequired !== b.isRequired) return a.isRequired ? -1 : 1
      return (a.displayOrder ?? 0) - (b.displayOrder ?? 0)
    })
  }, [item.optionGroups])

  function selectSingleOption(group, option) {
    const groupOptionIds = (group.options || []).map((o) => o.id)
    const isRequiredGroup = group.isRequired || group.minSelections > 0
    const isAlreadySelected = selectedOptionIds.includes(option.id)

    // Allow toggling off an optional single-choice option if clicked again.
    if (isAlreadySelected && !isRequiredGroup) {
      setSelectedOptionIds((prev) => prev.filter((id) => id !== option.id))
      setOptionError('')
      return
    }

    setSelectedOptionIds((prev) => [
      ...prev.filter((id) => !groupOptionIds.includes(id)),
      option.id,
    ])
    setOptionError('')
  }

  function toggleMultiOption(group, option) {
    const isSelected = selectedOptionIds.includes(option.id)
    if (isSelected) {
      setSelectedOptionIds((prev) => prev.filter((id) => id !== option.id))
      setOptionError('')
      return
    }
    const groupOptionIds = (group.options || []).map((o) => o.id)
    const count = selectedOptionIds.filter((id) => groupOptionIds.includes(id)).length
    const max = group.maxSelections > 0 ? group.maxSelections : 1
    if (count >= max) {
      setOptionError(`حداکثر ${toPersianNumber(max)} گزینه از «${group.persianName}» قابل انتخاب است.`)
      return
    }
    setSelectedOptionIds((prev) => [...prev, option.id])
    setOptionError('')
  }

  const basePrice = resolveItemPrice(item, sizeKey)
  const optionsTotal = useMemo(() => {
    let total = 0
    for (const group of item.optionGroups || []) {
      for (const opt of group.options || []) {
        if (selectedOptionIds.includes(opt.id)) {
          total += Number(opt.priceDelta) || 0
        }
      }
    }
    return total
  }, [item.optionGroups, selectedOptionIds])

  const unitPrice = basePrice + optionsTotal
  const sizeLabel =
    item.variants?.find((variant) => variant.key === sizeKey)?.label || sizeKey || null

  function validateOptions() {
    const missing = findMissingRequiredOptionGroup(item, selectedOptionIds)
    if (missing) {
      return missing.min <= 1
        ? `انتخاب حداقل یک گزینه از «${missing.group.persianName}» الزامی است.`
        : `حداقل ${toPersianNumber(missing.min)} گزینه از «${missing.group.persianName}» را انتخاب کنید.`
    }
    for (const group of sortedOptionGroups) {
      if (group.maxSelections > 0) {
        const groupOptionIds = (group.options || []).map((o) => o.id)
        const count = selectedOptionIds.filter((id) => groupOptionIds.includes(id)).length
        if (count > group.maxSelections) {
          return `حداکثر ${toPersianNumber(group.maxSelections)} گزینه از «${group.persianName}» قابل انتخاب است.`
        }
      }
    }
    return null
  }

  function toggleModifier(modifierId) {
    setSelectedModifiers((current) =>
      current.includes(modifierId)
        ? current.filter((entry) => entry !== modifierId)
        : [...current, modifierId],
    )
  }

  function handleConfirm() {
    const err = validateOptions()
    if (err) {
      setOptionError(err)
      return
    }

    const selectedOptionObjects = (item.optionGroups || []).flatMap((g) =>
      (g.options || [])
        .filter((o) => selectedOptionIds.includes(o.id))
        .map((o) => ({
          id: o.id,
          groupId: g.id,
          groupName: g.persianName,
          optionName: o.persianName,
          priceDelta: Number(o.priceDelta) || 0,
          priceDeltaLabel: Number(o.priceDelta) > 0 ? formatPrice(o.priceDelta) : null,
        })),
    )

    onConfirm({
      menuItemId: item.id,
      name: item.persianName,
      imageUrl: item.imageUrl,
      sizeKey,
      sizeLabel,
      quantity,
      unitPrice,
      taxPercent: item.taxPercent ?? 0,
      modifierIds: selectedModifiers,
      modifierLabels: modifiers
        .filter((modifier) => selectedModifiers.includes(modifier.id))
        .map((modifier) => modifier.persianName),
      optionIds: selectedOptionIds,
      options: selectedOptionObjects,
      isBundle: Boolean(item.isBundle && item.bundleItems?.length),
      bundleItems: item.bundleItems ?? [],
      bundleRegularTotal: item.bundleRegularTotal ?? null,
      bundleSavingsAmount: item.bundleSavingsAmount ?? null,
      baristaNote,
    })
  }

  return (
    <div className="pos-modal-backdrop" onClick={onClose}>
      <div
        className="pos-modal"
        role="dialog"
        aria-modal="true"
        aria-labelledby="pos-product-modal-title"
        onClick={(event) => event.stopPropagation()}
      >
        <div className="pos-modal-head">
          <div>
            <h3 id="pos-product-modal-title">{item.persianName}</h3>
            {item.description ? <p>{item.description}</p> : null}
          </div>
          <button type="button" className="pos-modal-close" onClick={onClose} aria-label="بستن">
            ✕
          </button>
        </div>

        {item.isBundle && item.bundleItems?.length ? (
          <div className="pos-modal-section" style={{ background: 'rgba(170, 49, 113, 0.08)', padding: '0.75rem', borderRadius: '12px' }}>
            <label>محتویات این باندل (قیمت واقعی جداگانه: {formatPrice(item.bundleRegularTotal)} ت)</label>
            <ul style={{ margin: '0.4rem 0 0', paddingInlineStart: '1.1rem', fontSize: '0.86rem' }}>
              {item.bundleItems.map((comp) => (
                <li key={`${comp.menuItemId}-${comp.sizeKey ?? ''}`}>
                  {toPersianNumber(comp.quantity)} × {comp.persianName}
                  {comp.sizeLabel ? ` (${comp.sizeLabel})` : ''} — {formatPrice(comp.linePrice)} تومان
                </li>
              ))}
            </ul>
          </div>
        ) : null}

        {item.variants?.length ? (
          <div className="pos-modal-section">
            <label>اندازه</label>
            <div className="pos-modifier-list">
              {item.variants.map((variant) => {
                const variantPrice = resolveItemPrice(item, variant.key)
                return (
                  <button
                    key={variant.key}
                    type="button"
                    className={`pos-modifier-chip ${sizeKey === variant.key ? 'selected' : ''}`}
                    onClick={() => setSizeKey(variant.key)}
                  >
                    <span>{variant.label}</span>
                    <small>{formatPrice(variantPrice)} ت</small>
                  </button>
                )
              })}
            </div>
          </div>
        ) : null}

        {sortedOptionGroups.map((group) => {
          const isRequiredGroup = group.isRequired || group.minSelections > 0
          const isSingle = group.selectionMode === 'Single' || group.maxSelections === 1
          return (
            <div key={group.id} className="pos-modal-section">
              <div className="pos-option-group-head">
                <label>{group.persianName}</label>
                <div className="pos-option-group-badges">
                  {!isSingle && group.maxSelections > 1 ? (
                    <span className="pos-group-hint">
                      حداکثر {toPersianNumber(group.maxSelections)} مورد
                    </span>
                  ) : null}
                  {isRequiredGroup ? (
                    <span className="pos-badge-required">الزامی</span>
                  ) : (
                    <span className="pos-badge-optional">دلخواه</span>
                  )}
                </div>
              </div>
              <div className="pos-modifier-list">
                {(group.options || []).map((option) => {
                  const isSelected = selectedOptionIds.includes(option.id)
                  const isLowStock = option.isAvailable === false
                  return (
                    <button
                      key={option.id}
                      type="button"
                      className={`pos-modifier-chip ${isSelected ? 'selected' : ''} ${isLowStock ? 'pos-modifier-chip--low-stock' : ''}`}
                      onClick={() =>
                        isSingle
                          ? selectSingleOption(group, option)
                          : toggleMultiOption(group, option)
                      }
                      title={
                        isLowStock
                          ? 'موجودی ثبت‌شدهٔ انبار برای این گزینه کم است، اما در صندوق قابل انتخاب است'
                          : undefined
                      }
                    >
                      <span>{option.persianName}</span>
                      {Number(option.priceDelta) > 0 ? (
                        <small>+{formatPrice(option.priceDelta)} ت</small>
                      ) : null}
                      {isLowStock ? (
                        <em className="pos-option-stock-warn">کمبود موجودی</em>
                      ) : null}
                    </button>
                  )
                })}
              </div>
            </div>
          )
        })}

        {modifiers.length ? (
          <div className="pos-modal-section">
            <label>تغییرات آماده‌سازی</label>
            <div className="pos-modifier-list">
              {modifiers.map((modifier) => (
                <button
                  key={modifier.id}
                  type="button"
                  className={`pos-modifier-chip ${selectedModifiers.includes(modifier.id) ? 'selected' : ''}`}
                  onClick={() => toggleModifier(modifier.id)}
                >
                  {modifier.persianName}
                </button>
              ))}
            </div>
          </div>
        ) : null}

        <div className="pos-modal-section">
          <label htmlFor="pos-modal-barista-note">توضیح برای باریستا</label>
          <textarea
            id="pos-modal-barista-note"
            rows={2}
            value={baristaNote}
            onChange={(event) => setBaristaNote(event.target.value)}
            placeholder="مثلاً: شکر کم، سس اضافه، داغ سرو شود..."
          />
        </div>

        {optionError ? <p className="pos-modal-error">{optionError}</p> : null}

        <div className="pos-modal-qty-bar">
          <div className="pos-qty-stepper">
            <button
              type="button"
              className="pos-qty-button"
              onClick={() => setQuantity((value) => Math.max(1, value - 1))}
              aria-label="کاهش تعداد"
            >
              −
            </button>
            <span>{toPersianNumber(quantity)}</span>
            <button
              type="button"
              className="pos-qty-button"
              onClick={() => setQuantity((value) => value + 1)}
              aria-label="افزایش تعداد"
            >
              +
            </button>
          </div>
          <strong className="pos-modal-total">{formatPrice(unitPrice * quantity)} تومان</strong>
        </div>

        <div className="pos-modal-actions">
          <button type="button" className="pos-secondary-button" onClick={onClose}>
            انصراف
          </button>
          <button
            type="button"
            className="pos-primary-button"
            onClick={handleConfirm}
          >
            {initialLine ? 'ذخیره تغییرات' : 'افزودن به سفارش'}
          </button>
        </div>
      </div>
    </div>
  )
}

function PosPrintModal({
  orderId,
  bundle,
  alreadyAutoQueued = false,
  thermalPrinterStatus,
  onDirectPrint,
  onClose,
}) {
  const printButtonRef = useRef(null)
  const mountedRef = useRef(true)
  const [printCustomer, setPrintCustomer] = useState(true)
  const [printBarista, setPrintBarista] = useState(true)
  const [printing, setPrinting] = useState(false)
  const [printError, setPrintError] = useState('')

  const handleClose = useCallback(() => {
    mountedRef.current = false
    setPrinting(false)
    onClose()
  }, [onClose])

  useEscapeKey(true, handleClose)

  useEffect(() => {
    mountedRef.current = true
    printButtonRef.current?.focus()
    return () => {
      mountedRef.current = false
    }
  }, [bundle])

  const selectedCopies = useMemo(() => {
    const list = []
    if (printCustomer) list.push('customer')
    if (printBarista) list.push('barista')
    return list
  }, [printCustomer, printBarista])

  const handlePrint = useCallback(async () => {
    if (printing || selectedCopies.length === 0) return
    setPrinting(true)
    setPrintError('')
    try {
      const res = await onDirectPrint(orderId, bundle.trackingCode, selectedCopies, bundle)
      if (mountedRef.current && res?.ok) {
        onClose()
      }
    } catch (err) {
      if (mountedRef.current) {
        setPrintError(getReadableError(err))
        setPrinting(false)
      }
    }
  }, [bundle, onClose, onDirectPrint, orderId, printing, selectedCopies])

  useEffect(() => {
    function onModalKeyDown(event) {
      if (event.key === 'Enter' && !printing && selectedCopies.length > 0) {
        if (event.target.tagName === 'BUTTON' && event.target !== printButtonRef.current) {
          return
        }
        event.preventDefault()
        handlePrint()
      }
    }
    window.addEventListener('keydown', onModalKeyDown)
    return () => window.removeEventListener('keydown', onModalKeyDown)
  }, [handlePrint, printing, selectedCopies.length])

  const { customer, barista } = bundle
  const printerName = thermalPrinterStatus?.printerName || 'GA-E200I'
  const isOnline = Boolean(thermalPrinterStatus?.isOnline)
  const isLocal = Boolean(thermalPrinterStatus?.localConnected)

  return (
    <div className="pos-modal-backdrop" onClick={handleClose}>
      <div
        className="pos-modal pos-print-modal"
        role="dialog"
        aria-modal="true"
        aria-labelledby="pos-print-modal-title"
        onClick={(event) => event.stopPropagation()}
      >
        <div className="pos-print-modal-header">
          <div>
            <h3 id="pos-print-modal-title">چاپ فیش سفارش #{customer.trackingCode}</h3>
            <p>با یک کلیک یا کلید Enter مستقیم روی چاپگر حرارتی چاپ می‌شود (بدون پنجره چاپ مرورگر).</p>
          </div>
          <div style={{ display: 'flex', alignItems: 'center', gap: 10 }}>
            <span className={`pos-print-status-badge ${isOnline ? 'ready' : 'fallback'}`}>
              {isLocal
                ? `چاپگر ${printerName} متصل (مستقیم)`
                : isOnline
                  ? `چاپگر ${printerName} متصل (صف آنلاین)`
                  : `صف چاپ سرور · ایجنت آفلاین`}
            </span>
            <button
              type="button"
              className="pos-modal-close"
              onClick={handleClose}
              aria-label="بستن پنجره چاپ"
              title="بستن (Esc)"
            >
              ×
            </button>
          </div>
        </div>

        {alreadyAutoQueued ? (
          <div
            className={`feedback ${isOnline ? 'feedback-success' : 'feedback-info'}`}
            role="status"
            style={{ margin: '0 0 12px' }}
          >
            {isOnline
              ? '✅ فیش مشتری و آشپزخانه به‌صورت خودکار برای چاپگر حرارتی ارسال شد. برای نسخهٔ مجدد روی چاپ بزنید یا Esc را بزنید.'
              : '⏳ فیش در صف چاپ سرور ثبت شد و به‌محض اتصال چاپگر کافه چاپ می‌شود.'}
          </div>
        ) : null}

        <div className="pos-print-settings-bar">
          <div className="pos-print-setting-item">
            <span className="pos-print-setting-label">چاپگر مقصد</span>
            <strong>{printerName} (حرارتی ۸۰ میلی‌متر)</strong>
          </div>
          <div className="pos-print-setting-item">
            <span className="pos-print-setting-label">روش ارسال</span>
            <strong>{isLocal ? 'ارسال مستقیم ESC/POS' : 'صف مستقیم چاپگر حرارتی (بدون پنجره مرورگر)'}</strong>
          </div>
          <div className="pos-print-setting-item pos-print-copies-toggle">
            <span className="pos-print-setting-label">نسخه‌های چاپ</span>
            <div className="pos-print-checkboxes">
              <label className="pos-print-check">
                <input
                  type="checkbox"
                  checked={printCustomer}
                  onChange={(e) => setPrintCustomer(e.target.checked)}
                  disabled={printing}
                />
                <span>فیش مشتری</span>
              </label>
              <label className="pos-print-check">
                <input
                  type="checkbox"
                  checked={printBarista}
                  onChange={(e) => setPrintBarista(e.target.checked)}
                  disabled={printing}
                />
                <span>فیش آشپزخانه / باریستا</span>
              </label>
            </div>
          </div>
        </div>

        <div className="pos-print-previews-grid">
          {printCustomer ? (
            <div className="pos-receipt-preview-card">
              <div className="pos-receipt-preview-badge">۱. فیش مشتری</div>
              <div className="pos-receipt-paper">
                  <div className="pos-receipt-center pos-receipt-brand">{customer.cafeName}</div>
                  {customer.title ? (
                    <div className="pos-receipt-center pos-receipt-muted" style={{ fontSize: '0.8rem', marginBottom: 6 }}>{customer.title}</div>
                  ) : null}
                  {customer.address ? <div className="pos-receipt-center pos-receipt-muted">{customer.address}</div> : null}
                  {customer.contactPhone ? <div className="pos-receipt-center pos-receipt-muted">تلفن تماس: {customer.contactPhone}</div> : null}
                  {customer.taxId ? <div className="pos-receipt-center pos-receipt-muted">شناسه اقتصادی: {customer.taxId}</div> : null}
                  {customer.showOrnament !== false && customer.ornamentIcon !== 'none' ? (
                    <div className="pos-receipt-ornament" aria-hidden="true">✦ {customer.ornamentIcon || '☕'} ✦</div>
                  ) : (
                    <div className="pos-receipt-divider" />
                  )}
                  <div style={{ border: '1.5px solid #000', borderRadius: 6, padding: '4px 8px', textAlign: 'center', fontWeight: 'bold', margin: '6px 0', fontSize: '0.88rem' }}>
                    شماره سفارش: #{customer.trackingCode}
                  </div>
                  <div className="pos-receipt-row"><span>تاریخ و زمان</span><span>{customer.printedAt}</span></div>
                  <div className="pos-receipt-row"><span>شیوهٔ پذیرایی</span><strong>{customer.service}{customer.table ? ` · میز شماره ${customer.table}` : ''}</strong></div>
                  <div className="pos-receipt-row"><span>مشتری گرامی</span><span>{customer.guestName}</span></div>
                  {customer.note ? <div className="pos-receipt-meta" style={{ marginTop: 4 }}>توضیحات مهمان: {customer.note}</div> : null}
                  <div className="pos-receipt-divider" />
                  {customer.lines.map((line, idx) => (
                    <div key={idx} className="pos-receipt-item" style={{ marginBottom: 6 }}>
                      <div className="pos-receipt-row">
                        <strong>
                          {line.quantityLabel} × {line.name}
                          {line.isComplimentary ? (
                            <span
                              style={{
                                display: 'inline-block',
                                border: '1px solid #111',
                                borderRadius: 4,
                                padding: '0 4px',
                                fontSize: '0.7rem',
                                marginRight: 5,
                              }}
                            >
                              {line.isPartialComplimentary
                                ? `${line.complimentaryQuantityLabel || toPersianDigits(line.complimentaryQuantity)} عدد رایگان`
                                : 'رایگان'}
                            </span>
                          ) : null}
                        </strong>
                        <span>
                          {line.isPartialComplimentary ? (
                            <>
                              {line.originalLineTotal > 0 ? (
                                <s style={{ color: '#777', marginLeft: 4 }}>
                                  {formatPrice(line.originalLineTotal)}
                                </s>
                              ) : null}
                              <strong>{formatPrice(line.lineTotal)} ت</strong>
                            </>
                          ) : line.isComplimentary ? (
                            <>
                              {line.originalLineTotal > 0 ? (
                                <s style={{ color: '#777', marginLeft: 4 }}>
                                  {formatPrice(line.originalLineTotal)}
                                </s>
                              ) : null}
                              <strong>۰ ت</strong>
                            </>
                          ) : (
                            `${formatPrice(line.lineTotal)} ت`
                          )}
                        </span>
                      </div>
                      {line.descriptor ? <div className="pos-receipt-meta" style={{ paddingRight: 6 }}>{line.descriptor}</div> : null}
                      {line.isPartialComplimentary ? (
                        <div className="pos-receipt-meta" style={{ paddingRight: 6, fontSize: '0.74rem', color: '#333' }}>
                          محاسبه شده: {line.billableQuantityLabel || toPersianDigits(line.billableQuantity)} عدد × {formatPrice(line.unitPrice)} ت · رایگان: {line.complimentaryQuantityLabel || toPersianDigits(line.complimentaryQuantity)} عدد (−{formatPrice(line.complimentarySavings)} ت)
                        </div>
                      ) : null}
                      {line.isComplimentary && line.complimentaryReason ? (
                        <div className="pos-receipt-meta" style={{ paddingRight: 6, fontWeight: 600 }}>
                          دلیل: {line.complimentaryReason}
                        </div>
                      ) : null}
                      {!line.isComplimentary && line.quantity > 1 ? <div className="pos-receipt-meta" style={{ paddingRight: 6, fontSize: '0.75rem', color: '#666' }}>(نرخ واحد: {formatPrice(line.unitPrice)} تومان)</div> : null}
                    </div>
                  ))}
                  <div className="pos-receipt-divider" />
                  <div className="pos-receipt-row"><span>جمع کل اقلام</span><span>{formatPrice(customer.subtotalAmount)} تومان</span></div>
                  {Array.isArray(customer.settledDebts) && customer.settledDebts.length > 0 ? (
                    <div className="pos-receipt-meta" style={{ border: '1px dashed #111', borderRadius: 6, padding: '5px 6px', margin: '6px 0' }}>
                      <div style={{ fontWeight: 'bold', marginBottom: 3 }}>تسویه بدهی‌های قبلی (در همین فاکتور)</div>
                      {customer.settledDebts.map((d, i) => (
                        <div key={d.orderId || i} className="pos-receipt-row">
                          <span>سفارش #{d.trackingCode}{d.itemsSummary ? ` (${d.itemsSummary})` : ''}</span>
                          <strong>+{formatPrice(d.amountSettled)} ت</strong>
                        </div>
                      ))}
                      <div className="pos-receipt-row" style={{ marginTop: 3, borderTop: '1px solid #999', paddingTop: 3 }}>
                        <strong>جمع کل پرداخت‌شده (با بدهی)</strong>
                        <strong>{formatPrice(customer.grandTotalWithDebts ?? (customer.totalAmount + (customer.settledDebtsTotal || 0)))} ت</strong>
                      </div>
                    </div>
                  ) : null}
                  {customer.packagingFee > 0 ? (
                    <div className="pos-receipt-row"><span>هزینه بسته‌بندی</span><span>{formatPrice(customer.packagingFee)} تومان</span></div>
                  ) : null}
                  {customer.deliveryFee > 0 ? (
                    <div className="pos-receipt-row"><span>هزینه ارسال / پیک</span><span>{formatPrice(customer.deliveryFee)} تومان</span></div>
                  ) : null}
                  {customer.taxTotal > 0 ? (
                    <div className="pos-receipt-row"><span>مالیات بر ارزش افزوده</span><span>{formatPrice(customer.taxTotal)} تومان</span></div>
                  ) : null}
                  {customer.discountTotal > 0 ? (
                    <>
                      <div className="pos-receipt-row" style={{ fontWeight: 'bold', color: '#047857' }}>
                        <span>{customer.discountTitle || 'تخفیف'}</span>
                        <span>−{formatPrice(customer.discountTotal)} تومان</span>
                      </div>
                      {customer.manualDiscountReason ? (
                        <div className="pos-receipt-meta" style={{ marginBottom: 4 }}>
                          بابت تخفیف: {customer.manualDiscountReason}
                        </div>
                      ) : null}
                    </>
                  ) : null}
                  <div className="pos-receipt-row pos-receipt-total" style={{ borderTop: '2px solid #000', borderBottom: '2px solid #000', padding: '6px 0', margin: '6px 0' }}>
                    <span>مبلغ قابل پرداخت</span>
                    <strong>{formatPrice(customer.totalAmount)} تومان</strong>
                  </div>
                  <div className="pos-receipt-row" style={{ marginTop: 6 }}><span>شیوهٔ پرداخت</span><span>{customer.paymentMethod}</span></div>
                  <div className="pos-receipt-row" style={{ fontWeight: 'bold' }}><span>وضعیت پرداخت</span><span>تسویه شد ✓</span></div>
                  <div className="pos-receipt-divider" style={{ borderTop: '1px dotted #000', margin: '8px 0' }} />
                  {customer.promoBanner ? (
                    <div className="pos-receipt-center" style={{ border: '1.5px double #000', borderRadius: 6, padding: '4px 6px', fontWeight: 'bold', fontSize: '0.78rem', marginBottom: 6 }}>
                      {customer.promoBanner}
                    </div>
                  ) : null}
                  {customer.showWifi && (customer.wifiSsid || customer.wifiPassword) ? (
                    <div className="pos-receipt-center" style={{ border: '1px solid #000', borderRadius: 6, padding: '4px 6px', fontSize: '0.75rem', marginBottom: 6 }}>
                      <strong>وای‌فای مهمان (Wi-Fi)</strong>
                      {customer.wifiSsid ? <div>شبکه: <span dir="ltr" data-latin-digits="true">{customer.wifiSsid}</span></div> : null}
                      {customer.wifiPassword ? <div>رمز: <span dir="ltr" data-latin-digits="true">{customer.wifiPassword}</span></div> : null}
                    </div>
                  ) : null}
                  {customer.instagramHandle ? (
                    <div className="pos-receipt-center pos-receipt-muted" style={{ fontSize: '0.75rem' }}>
                      اینستاگرام: <span dir="ltr" data-latin-digits="true">{customer.instagramHandle.startsWith('@') ? customer.instagramHandle : `@${customer.instagramHandle}`}</span>
                    </div>
                  ) : null}
                  {customer.websiteUrl ? (
                    <div className="pos-receipt-center pos-receipt-muted" style={{ fontSize: '0.75rem' }}>
                      وب‌سایت: <span dir="ltr" data-latin-digits="true">{customer.websiteUrl}</span>
                    </div>
                  ) : null}
                  {customer.showThanks !== false ? (
                    <div className="pos-receipt-center" style={{ fontWeight: 'bold', fontSize: '0.85rem', margin: '4px 0' }}>
                      {customer.thanksText || customer.layout?.customer?.footer?.thanksText || 'نوش جان! از میزبانی شما خرسندیم ✨'}
                    </div>
                  ) : null}
                  {customer.showCafeNameInFooter !== false ? (
                    <div className="pos-receipt-center" style={{ fontWeight: 'bold', fontSize: '0.78rem' }}>
                      « {customer.footerCafeName || customer.cafeName} »
                    </div>
                  ) : null}
                  {customer.showOrnament !== false && customer.ornamentIcon !== 'none' ? (
                    <div className="pos-receipt-ornament" aria-hidden="true">✦ {customer.ornamentIcon || '☕'} ✦</div>
                  ) : null}
                </div>
            </div>
          ) : null}

          {printBarista ? (
            <div className="pos-receipt-preview-card">
              <div className="pos-receipt-preview-badge">۲. فیش آشپزخانه / باریستا</div>
              <div className="pos-receipt-paper">
                  <div className="pos-receipt-center pos-receipt-brand">فیش باریستا</div>
                  <div className="pos-receipt-center pos-receipt-ticket-code">#{barista.trackingCode}</div>
                  <div className="pos-receipt-row"><span>زمان</span><span>{barista.printedAt}</span></div>
                  <div className="pos-receipt-row"><span>نوع</span><strong>{barista.service}{barista.table ? ` · میز ${barista.table}` : ''}</strong></div>
                  <div className="pos-receipt-row"><span>مشتری</span><span>{barista.guestName}</span></div>
                  {barista.note ? <div className="pos-receipt-barista-note">یادداشت سفارش: {barista.note}</div> : null}
                  <div className="pos-receipt-divider" />
                  {barista.lines.map((line, idx) => (
                    <div key={idx} className="pos-receipt-item">
                      <strong>{line.quantityLabel} × {line.name}</strong>
                      {line.sizeLabel ? <div className="pos-receipt-meta">اندازه: {line.sizeLabel}</div> : null}
                      {line.bundleItems?.length ? (
                        <div className="pos-receipt-meta">
                          {line.bundleItems
                            .map((comp) => `↳ ${toPersianNumber((comp.quantity || 1) * (line.quantity || 1))} × ${comp.persianName}${comp.sizeLabel ? ` (${comp.sizeLabel})` : ''}`)
                            .join(' · ')}
                        </div>
                      ) : null}
                      {line.options?.length ? (
                        <div className="pos-receipt-meta">
                          {line.options.map((opt) => `✦ ${typeof opt === 'string' ? opt : opt.optionName}`).join('   ')}
                        </div>
                      ) : null}
                      {line.modifierLabels?.length ? (
                        <div className="pos-receipt-meta">
                          {line.modifierLabels.map((m) => `✦ ${m}`).join('   ')}
                        </div>
                      ) : null}
                      {line.baristaNote ? <div className="pos-receipt-barista-note">! {line.baristaNote}</div> : null}
                    </div>
                  ))}
                </div>
            </div>
          ) : null}
        </div>

        {printError ? <p className="pos-action-feedback pos-feedback-error">{printError}</p> : null}

        <div className="pos-print-modal-actions">
          <button
            type="button"
            className="pos-secondary-button"
            onClick={handleClose}
          >
            بستن (Esc)
          </button>
          <button
            ref={printButtonRef}
            type="button"
            className="pos-primary-button pos-print-confirm-button"
            onClick={handlePrint}
            disabled={printing || selectedCopies.length === 0}
          >
            {printing
              ? 'در حال ارسال به چاپگر…'
              : `🖨 چاپ مستقیم (${printCustomer && printBarista ? 'مشتری + آشپزخانه' : printCustomer ? 'فقط مشتری' : 'فقط آشپزخانه'}) ↵`}
          </button>
        </div>
      </div>
    </div>
  )
}

function PosSplitPaymentModal({
  payableTotal,
  walletEnabled = false,
  walletBalance = 0,
  initialWalletAmount = '',
  adminBankCards = [],
  submitting,
  onClose,
  onConfirm,
}) {
  const [cashInput, setCashInput] = useState('')
  const [cardInput, setCardInput] = useState('')
  const [cardToCardInput, setCardToCardInput] = useState('')
  const [cardToCardRef, setCardToCardRef] = useState('')
  const [splitBankCardId, setSplitBankCardId] = useState(() => {
    const def = adminBankCards.find((c) => c.isDefault) || adminBankCards[0]
    return def?.id || ''
  })
  const [walletInput, setWalletInput] = useState(initialWalletAmount ? String(initialWalletAmount) : '')

  useEscapeKey(!submitting, onClose)

  const availableWallet = walletEnabled ? Math.max(0, Math.floor(Number(walletBalance) || 0)) : 0

  const selectedSplitBankCard = useMemo(
    () => adminBankCards.find((c) => c.id === splitBankCardId) || adminBankCards[0] || null,
    [adminBankCards, splitBankCardId],
  )

  const combinedCardToCardRef = useMemo(() => {
    const parts = []
    if (selectedSplitBankCard) {
      const bankTitle = (selectedSplitBankCard.bankName || selectedSplitBankCard.title || '').trim()
      const last4 = String(selectedSplitBankCard.cardNumber || '').replace(/\D/g, '').slice(-4)
      if (bankTitle && last4) parts.push(`${bankTitle} (••••${last4})`)
      else if (bankTitle) parts.push(bankTitle)
    }
    if (cardToCardRef.trim()) parts.push(cardToCardRef.trim())
    return parts.join(' · ').slice(0, 100)
  }, [selectedSplitBankCard, cardToCardRef])

  const summary = useMemo(
    () =>
      computeSplitPaymentSummary(payableTotal, {
        Cash: cashInput,
        Card: cardInput,
        CardToCard: cardToCardInput,
        Wallet: walletInput,
        cardToCardReference: combinedCardToCardRef,
      }),
    [payableTotal, cashInput, cardInput, cardToCardInput, walletInput, combinedCardToCardRef],
  )

  const walletExceedsBalance = summary.walletAmount > availableWallet

  function fillRemainingFor(method) {
    const cashVal = Math.round(parseNumericInput(cashInput))
    const cardVal = Math.round(parseNumericInput(cardInput))
    const c2cVal = Math.round(parseNumericInput(cardToCardInput))
    const walletVal = Math.round(parseNumericInput(walletInput))
    const target = Math.max(0, Math.round(Number(payableTotal) || 0))

    if (method === 'Cash') {
      const rem = Math.max(0, target - cardVal - c2cVal - walletVal)
      setCashInput(rem > 0 ? String(rem) : '')
    } else if (method === 'Card') {
      const rem = Math.max(0, target - cashVal - c2cVal - walletVal)
      setCardInput(rem > 0 ? String(rem) : '')
    } else if (method === 'CardToCard') {
      const rem = Math.max(0, target - cashVal - cardVal - walletVal)
      setCardToCardInput(rem > 0 ? String(rem) : '')
    } else if (method === 'Wallet') {
      const rem = Math.max(0, target - cashVal - cardVal - c2cVal)
      const capped = Math.min(rem, availableWallet)
      setWalletInput(capped > 0 ? String(capped) : '')
    }
  }

  function handleSubmit(event) {
    event.preventDefault()
    if (!summary.isExactMatch || walletExceedsBalance || submitting) return
    onConfirm(summary.legs)
  }

  return (
    <div className="pos-modal-backdrop" onClick={() => !submitting && onClose()}>
      <div
        className="pos-modal pos-split-pay-modal"
        role="dialog"
        aria-modal="true"
        aria-labelledby="pos-split-pay-title"
        onClick={(event) => event.stopPropagation()}
      >
        <div className="pos-modal-head">
          <div>
            <h3 id="pos-split-pay-title">⚖️ ثبت پرداخت ترکیبی / چندروشی</h3>
            <p>مبلغ دریافتی از هر روش (نقدی، کارت‌خوان، کارت به کارت) را مشخص کنید.</p>
          </div>
          <button
            type="button"
            className="pos-modal-close"
            onClick={onClose}
            disabled={submitting}
            aria-label="بستن"
          >
            ✕
          </button>
        </div>

        <form onSubmit={handleSubmit} className="pos-split-pay-form">
          <div className="pos-split-pay-target">
            <span>مبلغ قابل پرداخت سفارش:</span>
            <strong>{formatPrice(summary.payableTotal)} تومان</strong>
          </div>

          <div className="pos-split-pay-rows">
            <div className="pos-split-pay-row">
              <div className="pos-split-pay-row-head">
                <label htmlFor="pos-split-cash">💵 دریافت نقدی</label>
                <div className="pos-split-pay-quick">
                  <button type="button" onClick={() => fillRemainingFor('Cash')}>
                    الباقی
                  </button>
                  {cashInput ? (
                    <button type="button" className="is-clear" onClick={() => setCashInput('')}>
                      پاک
                    </button>
                  ) : null}
                </div>
              </div>
              <input
                id="pos-split-cash"
                type="text"
                inputMode="numeric"
                dir="ltr"
                className="pos-meta-input ltr-input"
                placeholder="مبلغ نقدی به تومان..."
                value={cashInput}
                onChange={(event) => setCashInput(event.target.value)}
                autoFocus
              />
            </div>

            <div className="pos-split-pay-row">
              <div className="pos-split-pay-row-head">
                <label htmlFor="pos-split-card">💳 دستگاه کارت‌خوان (POS)</label>
                <div className="pos-split-pay-quick">
                  <button type="button" onClick={() => fillRemainingFor('Card')}>
                    الباقی
                  </button>
                  {cardInput ? (
                    <button type="button" className="is-clear" onClick={() => setCardInput('')}>
                      پاک
                    </button>
                  ) : null}
                </div>
              </div>
              <input
                id="pos-split-card"
                type="text"
                inputMode="numeric"
                dir="ltr"
                className="pos-meta-input ltr-input"
                placeholder="مبلغ کارت‌خوان به تومان..."
                value={cardInput}
                onChange={(event) => setCardInput(event.target.value)}
              />
            </div>

            <div className="pos-split-pay-row">
              <div className="pos-split-pay-row-head">
                <label htmlFor="pos-split-c2c">📲 کارت به کارت</label>
                <div className="pos-split-pay-quick">
                  <button type="button" onClick={() => fillRemainingFor('CardToCard')}>
                    الباقی
                  </button>
                  {cardToCardInput ? (
                    <button type="button" className="is-clear" onClick={() => setCardToCardInput('')}>
                      پاک
                    </button>
                  ) : null}
                </div>
              </div>
              <input
                id="pos-split-c2c"
                type="text"
                inputMode="numeric"
                dir="ltr"
                className="pos-meta-input ltr-input"
                placeholder="مبلغ کارت به کارت به تومان..."
                value={cardToCardInput}
                onChange={(event) => setCardToCardInput(event.target.value)}
              />
              {summary.cardToCardAmount > 0 ? (
                <>
                  {adminBankCards.length > 0 ? (
                    <div className="pos-c2c-quick-banks" style={{ marginTop: 6 }}>
                      {adminBankCards.map((card) => {
                        const active = selectedSplitBankCard?.id === card.id
                        return (
                          <button
                            key={card.id}
                            type="button"
                            className={`pos-c2c-bank-chip ${active ? 'is-selected' : ''}`}
                            onClick={() => setSplitBankCardId(card.id)}
                          >
                            {active ? '✓ ' : ''}
                            {card.bankName || card.title} (••••{String(card.cardNumber || '').slice(-4)})
                          </button>
                        )
                      })}
                    </div>
                  ) : null}
                  <input
                    type="text"
                    className="pos-meta-input pos-split-ref-input"
                    placeholder="شماره پیگیری / نام بانک (اختیاری)..."
                    value={cardToCardRef}
                    onChange={(event) => setCardToCardRef(event.target.value)}
                  />
                </>
              ) : null}
            </div>

            {walletEnabled && availableWallet > 0 ? (
              <div className="pos-split-pay-row">
                <div className="pos-split-pay-row-head">
                  <label htmlFor="pos-split-wallet">
                    👛 کیف پول مشتری <small style={{ opacity: 0.75 }}>(موجودی: {formatPrice(availableWallet)} ت)</small>
                  </label>
                  <div className="pos-split-pay-quick">
                    <button type="button" onClick={() => fillRemainingFor('Wallet')}>
                      حداکثر موجودی
                    </button>
                    {walletInput ? (
                      <button type="button" className="is-clear" onClick={() => setWalletInput('')}>
                        پاک
                      </button>
                    ) : null}
                  </div>
                </div>
                <input
                  id="pos-split-wallet"
                  type="text"
                  inputMode="numeric"
                  dir="ltr"
                  className="pos-meta-input ltr-input"
                  placeholder="مبلغ برداشت از کیف پول به تومان..."
                  value={walletInput}
                  onChange={(event) => setWalletInput(event.target.value)}
                />
                {walletExceedsBalance ? (
                  <small style={{ color: '#dc2626', fontSize: '0.74rem' }}>
                    مبلغ واردشده از موجودی کیف پول ({formatPrice(availableWallet)} تومان) بیشتر است.
                  </small>
                ) : null}
              </div>
            ) : null}
          </div>

          <div
            className={`pos-split-pay-status ${
              summary.isExactMatch
                ? 'is-balanced'
                : summary.excessAmount > 0
                  ? 'is-excess'
                  : 'is-remaining'
            }`}
          >
            <div className="pos-split-status-line">
              <span>جمع مبالغ واردشده:</span>
              <strong>{formatPrice(summary.allocatedTotal)} تومان</strong>
            </div>
            {summary.isExactMatch ? (
              <div className="pos-split-status-badge">
                ✓ تراز کامل ({formatPaymentBreakdown('Split', summary.legs)})
              </div>
            ) : summary.remainingAmount > 0 ? (
              <div className="pos-split-status-badge">
                ماندهٔ تسویه‌نشده: <strong>{formatPrice(summary.remainingAmount)} تومان</strong>
              </div>
            ) : (
              <div className="pos-split-status-badge">
                مبلغ واردشده <strong>{formatPrice(summary.excessAmount)} تومان</strong> بیشتر از جمع فاکتور است
              </div>
            )}
          </div>

          <div className="pos-modal-actions">
            <button
              type="button"
              className="pos-secondary-button"
              onClick={onClose}
              disabled={submitting}
            >
              انصراف
            </button>
            <button
              type="submit"
              className="pos-primary-button"
              disabled={!summary.isExactMatch || walletExceedsBalance || submitting}
            >
              {submitting ? 'در حال ثبت پرداخت...' : 'ثبت نهایی پرداخت ترکیبی'}
            </button>
          </div>
        </form>
      </div>
    </div>
  )
}

function PosManagerNoteModal({ order, token, onClose, onSaved }) {
  const [noteText, setNoteText] = useState(order?.managerNote ?? '')
  const [savingNote, setSavingNote] = useState(false)
  const [noteError, setNoteError] = useState('')

  useEscapeKey(!savingNote, onClose)

  async function handleSave(event) {
    event.preventDefault()
    setSavingNote(true)
    setNoteError('')
    try {
      const res = await apiRequest(`/admin/pos/orders/${order.id}/manager-note`, {
        method: 'PATCH',
        token,
        body: { managerNote: noteText },
      })
      onSaved(res?.managerNote ?? null)
    } catch (err) {
      setNoteError(getReadableError(err))
      setSavingNote(false)
    }
  }

  return (
    <div className="pos-modal-backdrop" onClick={() => !savingNote && onClose()}>
      <div
        className="pos-modal"
        role="dialog"
        aria-modal="true"
        aria-labelledby="pos-manager-note-modal-title"
        onClick={(event) => event.stopPropagation()}
      >
        <div className="pos-modal-head">
          <div>
            <h3 id="pos-manager-note-modal-title">
              🔒 یادداشت محرمانه مدیریت — سفارش #{order.trackingCode}
            </h3>
            <p>این یادداشت فقط برای مدیریت قابل مشاهده است و روی هیچ فیشی چاپ نمی‌شود.</p>
          </div>
          <button
            type="button"
            className="pos-modal-close"
            onClick={onClose}
            disabled={savingNote}
            aria-label="بستن"
          >
            ✕
          </button>
        </div>

        <form onSubmit={handleSave} className="pos-split-pay-form">
          <textarea
            rows={4}
            className="pos-meta-input"
            placeholder="یادداشت مدیریتی مربوط به این سفارش را بنویسید..."
            value={noteText}
            onChange={(event) => setNoteText(event.target.value)}
            maxLength={1000}
            autoFocus
          />
          {noteError ? <p className="pos-modal-error">{noteError}</p> : null}
          <div className="pos-modal-actions">
            <button
              type="button"
              className="pos-secondary-button"
              onClick={onClose}
              disabled={savingNote}
            >
              انصراف
            </button>
            <button type="submit" className="pos-primary-button" disabled={savingNote}>
              {savingNote ? 'در حال ذخیره...' : 'ذخیره یادداشت مدیریت'}
            </button>
          </div>
        </form>
      </div>
    </div>
  )
}

export function PosPage() {
  const {
    session,
    siteSettings,
    orderAlertSoundSettings,
    orderAlertSoundSaving,
    updateOrderAlertSoundSettings,
  } = useAdmin()
  const searchRef = useRef(null)

  const [bootstrap, setBootstrap] = useState(null)
  const [loading, setLoading] = useState(true)
  const [submitting, setSubmitting] = useState(false)
  const [error, setError] = useState('')
  const [message, setMessage] = useState('')

  const [search, setSearch] = useState('')
  const [activeCategory, setActiveCategory] = useState('all')
  const [sidePanel, setSidePanel] = useState('cart')
  const [mobilePane, setMobilePane] = useState('catalog') // 'catalog' | 'order'
  const [productModal, setProductModal] = useState(null)
  const [recipePreviewLine, setRecipePreviewLine] = useState(null)
  const [printModal, setPrintModal] = useState(null)
  const [loadingReceiptOrderId, setLoadingReceiptOrderId] = useState(null)
  const [localAgentHealth, setLocalAgentHealth] = useState({ connected: false, printerName: '' })
  const [serverPrintStatus, setServerPrintStatus] = useState({
    agentOnline: false,
    printerName: 'GA-E200I',
    pendingCount: 0,
    failedCount: 0,
  })
  const [splitPaymentModalOpen, setSplitPaymentModalOpen] = useState(false)
  const [splitPaymentInitialWallet, setSplitPaymentInitialWallet] = useState('')
  const [managerNoteModalOrder, setManagerNoteModalOrder] = useState(null)
  const [changePaymentModalOrder, setChangePaymentModalOrder] = useState(null)
  const [demandModalOpen, setDemandModalOpen] = useState(false)
  const [demandItem, setDemandItem] = useState('')
  const [demandCategory, setDemandCategory] = useState('HotDrink')
  const [demandPhone, setDemandPhone] = useState('')
  const [demandSaving, setDemandSaving] = useState(false)
  const [shiftModalOpen, setShiftModalOpen] = useState(false)
  const [shiftBoard, setShiftBoard] = useState(null)
  const [shiftBusy, setShiftBusy] = useState(false)
  const [shiftOpeningCash, setShiftOpeningCash] = useState('0')
  const [shiftCountedCash, setShiftCountedCash] = useState('')
  const [shiftNotes, setShiftNotes] = useState('')
  const [expandedLineNoteKey, setExpandedLineNoteKey] = useState(null)
  const [orderExtrasOpen, setOrderExtrasOpen] = useState(false)

  const [orderId, setOrderId] = useState(null)
  const [trackingCode, setTrackingCode] = useState('')
  const [amendingPaidOrder, setAmendingPaidOrder] = useState(null)
  const [amendSettlementMethod, setAmendSettlementMethod] = useState('Card')
  const [amendSettlementRef, setAmendSettlementRef] = useState('')
  const [amendReason, setAmendReason] = useState('')
  const [cart, setCart] = useState([])
  const [serviceType, setServiceType] = useState('DineIn')
  const [customerName, setCustomerName] = useState('')
  const [customerPhone, setCustomerPhone] = useState('')
  const [customerLookup, setCustomerLookup] = useState(null)
  const [attachedDebts, setAttachedDebts] = useState([])
  const [customerLookupLoading, setCustomerLookupLoading] = useState(false)
  const [customerNoteDraft, setCustomerNoteDraft] = useState('')
  const [customerNoteSaving, setCustomerNoteSaving] = useState(false)
  const [customerNoteEditing, setCustomerNoteEditing] = useState(false)
  const autoFilledCustomerNameRef = useRef('')
  const [customerSearchResults, setCustomerSearchResults] = useState([])
  const [customerSearchLoading, setCustomerSearchLoading] = useState(false)
  const [customerSearchOpen, setCustomerSearchOpen] = useState(false)
  const [customerSearchMode, setCustomerSearchMode] = useState('phone') // 'phone' | 'name'
  const skipNextCustomerSearchRef = useRef(false)
  const [adminBankCards, setAdminBankCards] = useState([])
  const [adminBankCardsLoading, setAdminBankCardsLoading] = useState(false)
  const [selectedBankCardId, setSelectedBankCardId] = useState('')
  const [c2cCustomBank, setC2cCustomBank] = useState('')
  const [c2cTransferRef, setC2cTransferRef] = useState('')
  const [c2cModalError, setC2cModalError] = useState('')
  const [cardToCardModalOpen, setCardToCardModalOpen] = useState(false)
  const [copiedCardNumber, setCopiedCardNumber] = useState(false)
  const [discountCode, setDiscountCode] = useState('')
  const [affiliatePreview, setAffiliatePreview] = useState(null)
  const [affiliatePreviewError, setAffiliatePreviewError] = useState('')
  const [affiliatePreviewBusy, setAffiliatePreviewBusy] = useState(false)
  const [redeemLoyaltyPoints, setRedeemLoyaltyPoints] = useState(false)
  const [orderNote, setOrderNote] = useState('')
  const [managerNote, setManagerNote] = useState('')
  const [managerNoteOpen, setManagerNoteOpen] = useState(false)
  const [personalCup, setPersonalCup] = useState(false)
  const [useSubscription, setUseSubscription] = useState(false)
  const [orderKind, setOrderKind] = useState('Standard') // 'Standard' | 'InternalUse' | 'Complimentary'
  const [complimentaryReason, setComplimentaryReason] = useState('')
  const [excludeFromAccounting, setExcludeFromAccounting] = useState(false)
  const [manualDiscountOpen, setManualDiscountOpen] = useState(false)
  const [manualExtraOpen, setManualExtraOpen] = useState(false)
  const [manualExtraAmount, setManualExtraAmount] = useState('')
  const [manualExtraReason, setManualExtraReason] = useState('')
  const [manualDiscountType, setManualDiscountType] = useState('Amount') // 'Amount' | 'Percent'
  const [manualDiscountValue, setManualDiscountValue] = useState('')
  const [manualDiscountReason, setManualDiscountReason] = useState('')
  const [excludedAutoDiscounts, setExcludedAutoDiscounts] = useState([])
  const [autoCampaigns, setAutoCampaigns] = useState([])
  const [salonTableId, setSalonTableId] = useState(null)
  const [deliveryMethodId, setDeliveryMethodId] = useState('')
  const [deliveryOptions, setDeliveryOptions] = useState([])
  const [packagingOpen, setPackagingOpen] = useState(false)
  const [selectedPackagings, setSelectedPackagings] = useState({})
  const [customPackagingFeeOverride, setCustomPackagingFeeOverride] = useState('')
  const [smartPackagingLines, setSmartPackagingLines] = useState([])
  const [smartPackagingSummary, setSmartPackagingSummary] = useState({
    totalCustomerCharge: 0,
    totalCost: 0,
    activeLinesCount: 0,
    freeLinesCount: 0,
  })
  const [splitBill, setSplitBill] = useState(EMPTY_SPLIT)

  const canSubmit = canSubmitPosOrder(session, orderId)
  const canEditCustomerNote = canSubmit || hasPermission(session, PERMISSIONS.customers.update)
  const canDelete = hasPermission(session, PERMISSIONS.pos.delete) || hasPermission(session, PERMISSIONS.orders.delete)
  const canApplyManualDiscount = hasPermission(session, PERMISSIONS.pos.applyDiscount)
  const canOverrideAutoDiscounts =
    Boolean(session?.isSuperAdmin) ||
    canApplyManualDiscount ||
    hasPermission(session, PERMISSIONS.discounts.update)
  const canManageManagerNote = hasPermission(session, PERMISSIONS.pos.managerNote)
  const canChangePaymentMethod = hasPermission(session, PERMISSIONS.orders.changePaymentMethod)
  const canAmendPaidOrder =
    Boolean(session?.isSuperAdmin) ||
    hasPermission(session, PERMISSIONS.pos.update) ||
    hasPermission(session, PERMISSIONS.orders.update)
  const canUseComplimentary = canApplyManualDiscount || hasPermission(session, PERMISSIONS.accounting.update)
  const canExcludeFromAccounting = hasPermission(session, PERMISSIONS.accounting.update)
  const submittingRef = useRef(false)

  const loadBootstrap = useCallback(async () => {
    setLoading(true)
    setError('')
    try {
      const payload = await apiRequest('/admin/pos/bootstrap', { token: session.token })
      setBootstrap(payload)
    } catch (loadError) {
      setError(getReadableError(loadError))
    } finally {
      setLoading(false)
    }
  }, [session.token])

  const loadAdminBankCards = useCallback(async () => {
    setAdminBankCardsLoading(true)
    try {
      const data = await apiRequest('/admin/bank-cards?activeOnly=true', { token: session.token })
      const list = Array.isArray(data) ? data : []
      setAdminBankCards(list)
      if (list.length > 0) {
        const defaultCard = list.find((c) => c.isDefault) || list[0]
        setSelectedBankCardId((prev) => (prev && list.some((c) => c.id === prev) ? prev : defaultCard.id))
      } else {
        setSelectedBankCardId('')
      }
    } catch {
      setAdminBankCards([])
    } finally {
      setAdminBankCardsLoading(false)
    }
  }, [session.token])

  useEffect(() => {
    loadBootstrap()

    apiRequest('/admin/delivery-methods/options', { token: session.token })
      .then((data) => setDeliveryOptions(Array.isArray(data) ? data : []))
      .catch(() => setDeliveryOptions([]))

    loadAdminBankCards()
  }, [loadBootstrap, loadAdminBankCards, session.token])

  useEffect(() => {
    let active = true

    const refreshPrintStatus = () => {
      apiRequest('/admin/pos/print-status', { token: session.token })
        .then((data) => {
          if (active && data) {
            setServerPrintStatus({
              agentOnline: Boolean(data.agentOnline),
              printerName: data.printerName || 'GA-E200I',
              pendingCount: Number(data.pendingCount || 0),
              failedCount: Number(data.failedCount || 0),
            })
          }
        })
        .catch(() => {})
    }

    // One ultra-fast 450ms check for localhost thermal agent + periodic server agent heartbeat
    fetchPrintAgentHealth().then((health) => {
      if (active && health) {
        setLocalAgentHealth({
          connected: Boolean(health.connected),
          printerName: health.printerName || '',
        })
      }
    })
    refreshPrintStatus()
    const timer = window.setInterval(refreshPrintStatus, 20000)

    return () => {
      active = false
      window.clearInterval(timer)
    }
  }, [session.token])

  const thermalPrinterStatus = useMemo(
    () => ({
      localConnected: localAgentHealth.connected,
      isOnline: localAgentHealth.connected || serverPrintStatus.agentOnline,
      printerName: localAgentHealth.printerName || serverPrintStatus.printerName || 'GA-E200I',
      pendingCount: serverPrintStatus.pendingCount,
      failedCount: serverPrintStatus.failedCount,
    }),
    [localAgentHealth, serverPrintStatus],
  )

  useEffect(() => {
    if (!message) return undefined
    const timer = window.setTimeout(() => setMessage(''), 4500)
    return () => window.clearTimeout(timer)
  }, [message])

  useEffect(() => {
    const rawDigits = String(customerPhone || '')
      .replace(/[۰-۹]/g, (d) => String('۰۱۲۳۴۵۶۷۸۹'.indexOf(d)))
      .replace(/[٠-٩]/g, (d) => String('٠١٢٣٤٥٦٧٨٩'.indexOf(d)))
      .replace(/\D/g, '')

    if (rawDigits.length < 10) {
      setCustomerLookup(null)
      setCustomerLookupLoading(false)
      setCustomerNoteDraft('')
      setCustomerNoteEditing(false)
      return undefined
    }

    let active = true
    setCustomerLookupLoading(true)
    const timer = window.setTimeout(async () => {
      try {
        const data = await apiRequest(
          `/admin/pos/customers/lookup?phone=${encodeURIComponent(customerPhone)}`,
          { token: session.token },
        )
        if (!active) return
        setCustomerLookup(data)
        setCustomerNoteDraft(data?.note ?? '')
        setCustomerNoteEditing(false)
        setExcludedAutoDiscounts((prev) => prev.filter((key) => String(key).startsWith('campaign:')))
        if (data?.persianName) {
          setCustomerName((prev) => {
            const trimmed = prev.trim()
            if (!trimmed || trimmed === autoFilledCustomerNameRef.current) {
              autoFilledCustomerNameRef.current = data.persianName
              return data.persianName
            }
            return prev
          })
        }
      } catch {
        if (active) {
          setCustomerLookup(null)
          setCustomerNoteDraft('')
          setCustomerNoteEditing(false)
        }
      } finally {
        if (active) setCustomerLookupLoading(false)
      }
    }, 300)

    return () => {
      active = false
      window.clearTimeout(timer)
    }
  }, [customerPhone, session.token])

  // Fast POS customer autocomplete:
  // - Phone mode: triggers as soon as the 5th digit is typed (e.g. 09123) and updates on every subsequent digit
  // - Name mode: triggers as soon as 2+ characters are typed
  useEffect(() => {
    if (skipNextCustomerSearchRef.current) {
      skipNextCustomerSearchRef.current = false
      return undefined
    }

    const query = customerSearchMode === 'phone' ? customerPhone : customerName
    const trimmed = String(query || '').trim()
    const latinDigits = trimmed
      .replace(/[۰-۹]/g, (d) => String('۰۱۲۳۴۵۶۷۸۹'.indexOf(d)))
      .replace(/[٠-٩]/g, (d) => String('٠١٢٣٤٥٦٧٨٩'.indexOf(d)))
      .replace(/\D/g, '')

    const shouldSearch =
      customerSearchMode === 'phone'
        ? latinDigits.length >= 5
        : trimmed.length >= 2

    if (!shouldSearch) {
      setCustomerSearchResults([])
      setCustomerSearchLoading(false)
      return undefined
    }

    let active = true
    setCustomerSearchLoading(true)
    const timer = window.setTimeout(async () => {
      try {
        const qParam = customerSearchMode === 'phone' ? latinDigits : trimmed
        const data = await apiRequest(
          `/admin/pos/customers/search?q=${encodeURIComponent(qParam)}&mode=${customerSearchMode}&limit=10`,
          { token: session.token },
        )
        if (!active) return
        setCustomerSearchResults(Array.isArray(data) ? data : [])
      } catch {
        if (active) setCustomerSearchResults([])
      } finally {
        if (active) setCustomerSearchLoading(false)
      }
    }, 180)

    return () => {
      active = false
      window.clearTimeout(timer)
    }
  }, [customerPhone, customerName, customerSearchMode, session.token])

  const handleSelectSearchedCustomer = useCallback((customer) => {
    skipNextCustomerSearchRef.current = true
    setCustomerPhone(customer.phoneNumber || '')
    setCustomerName(customer.persianName || '')
    autoFilledCustomerNameRef.current = customer.persianName || ''
    setCustomerSearchOpen(false)
    setCustomerSearchResults([])
  }, [])

  const saveCustomerNote = useCallback(async () => {
    if (customerNoteSaving) return
    const customerId = customerLookup?.customerId
    const phoneForNewCustomer = (customerLookup?.normalizedPhone || customerPhone || '').trim()
    const trimmed = customerNoteDraft.trim()

    if (!customerId && !phoneForNewCustomer) return
    if (!customerId && !trimmed) {
      setCustomerNoteEditing(false)
      return
    }

    setCustomerNoteSaving(true)
    setError('')
    try {
      if (customerId) {
        const data = await apiRequest(`/admin/pos/customers/${customerId}/note`, {
          method: 'PUT',
          token: session.token,
          body: { note: trimmed || null },
        })
        const savedNote = data?.note ?? (trimmed || null)
        setCustomerLookup((current) => (current ? { ...current, note: savedNote } : current))
        setCustomerNoteDraft(savedNote ?? '')
        setCustomerNoteEditing(false)
        setMessage(savedNote ? 'هشدار مشتری ذخیره شد و از این پس در صندوق نمایش داده می‌شود.' : 'هشدار مشتری پاک شد.')
      } else {
        const data = await apiRequest('/admin/pos/customers/note-by-phone', {
          method: 'PUT',
          token: session.token,
          body: {
            customerPhone: phoneForNewCustomer,
            customerName: customerName.trim() || null,
            note: trimmed,
          },
        })
        const savedNote = data?.note ?? trimmed
        setCustomerLookup((current) =>
          current
            ? {
                ...current,
                exists: Boolean(data?.customerId) || current.exists,
                customerId: data?.customerId ?? current.customerId,
                normalizedPhone: data?.normalizedPhone ?? current.normalizedPhone,
                persianName: current.persianName || data?.persianName || customerName.trim() || null,
                note: savedNote,
              }
            : current,
        )
        setCustomerNoteDraft(savedNote ?? '')
        setCustomerNoteEditing(false)
        setMessage('مشتری ثبت و هشدار او ذخیره شد؛ از این پس در صندوق نمایش داده می‌شود.')
      }
    } catch (requestError) {
      setError(getReadableError(requestError))
    } finally {
      setCustomerNoteSaving(false)
    }
  }, [
    customerLookup?.customerId,
    customerLookup?.normalizedPhone,
    customerName,
    customerNoteDraft,
    customerNoteSaving,
    customerPhone,
    session.token,
  ])

  const selectedBankCard = useMemo(
    () => adminBankCards.find((c) => c.id === selectedBankCardId) || adminBankCards[0] || null,
    [adminBankCards, selectedBankCardId],
  )

  const buildCardToCardReference = useCallback((card, customBankName, transferRef) => {
    const parts = []
    if (card) {
      const bankTitle = (card.bankName || card.title || '').trim()
      const last4 = String(card.cardNumber || '').replace(/\D/g, '').slice(-4)
      if (bankTitle && last4) {
        parts.push(`${bankTitle} (••••${last4})`)
      } else if (bankTitle) {
        parts.push(bankTitle)
      } else if (last4) {
        parts.push(`کارت ••••${last4}`)
      }
    } else if ((customBankName || '').trim()) {
      parts.push(customBankName.trim())
    }
    if ((transferRef || '').trim()) {
      parts.push(`پیگیری: ${transferRef.trim()}`)
    }
    return parts.join(' · ').slice(0, 100)
  }, [])

  const handleOpenCardToCard = useCallback(() => {
    setCopiedCardNumber(false)
    setC2cModalError('')
    setC2cTransferRef('')
    setCardToCardModalOpen(true)
    loadAdminBankCards()
  }, [loadAdminBankCards])

  const handleCopySelectedCardNumber = useCallback(async () => {
    if (!selectedBankCard?.cardNumber) return
    try {
      await navigator.clipboard.writeText(selectedBankCard.cardNumber)
      setCopiedCardNumber(true)
      window.setTimeout(() => setCopiedCardNumber(false), 2000)
    } catch {
      // Fallback ignored; number is selectable
    }
  }, [selectedBankCard])

  useEffect(() => {
    function onKeyDown(event) {
      if (submitting || submittingRef.current || shiftModalOpen || demandModalOpen || printModal || productModal || splitPaymentModalOpen || cardToCardModalOpen || managerNoteModalOrder || changePaymentModalOrder) {
        return
      }
      if (
        event.target.matches('input, textarea, select') &&
        event.key !== 'F2' &&
        event.key !== 'F4' &&
        event.key !== 'F5' &&
        event.key !== 'F6'
      ) {
        return
      }

      if (event.key === '/') {
        event.preventDefault()
        searchRef.current?.focus()
      }

      if (event.key === 'F2' && cart.length > 0 && !amendingPaidOrder) {
        event.preventDefault()
        submitOrder('Hold')
      }

      if (event.key === 'F4' && cart.length > 0 && canSubmit && orderKind === 'Standard' && !amendingPaidOrder) {
        event.preventDefault()
        submitOrder('PayCash')
      }

      if (event.key === 'F5' && cart.length > 0 && canSubmit && orderKind === 'Standard' && !amendingPaidOrder) {
        event.preventDefault()
        submitOrder('PayCard')
      }

      if (event.key === 'F6' && cart.length > 0 && canSubmit && orderKind === 'Standard' && !amendingPaidOrder) {
        event.preventDefault()
        handleOpenCardToCard()
      }
    }

    window.addEventListener('keydown', onKeyDown)
    return () => window.removeEventListener('keydown', onKeyDown)
  })

  const categories = bootstrap?.menu?.categories ?? []
  const items = bootstrap?.menu?.items ?? []
  const modifiers = bootstrap?.menu?.modifiers ?? []
  const activeTables = (bootstrap?.tables ?? []).filter((table) => table.isActive)
  const heldOrders = bootstrap?.heldOrders ?? []
  const recentOrders = bootstrap?.recentOrders ?? []

  const filteredItems = useMemo(() => {
    const query = search.trim().toLowerCase()
    return items.filter((item) => {
      if (!item.isOrderable) {
        return false
      }

      if (activeCategory !== 'all' && item.category !== activeCategory) {
        return false
      }

      if (!query) {
        return true
      }

      return [item.persianName, item.englishName, item.name, item.categoryLabel]
        .filter(Boolean)
        .some((value) => value.toLowerCase().includes(query))
    })
  }, [items, search, activeCategory])

  const cartQtyByItem = useMemo(() => {
    const counts = new Map()
    cart.forEach((line) => {
      counts.set(line.menuItemId, (counts.get(line.menuItemId) ?? 0) + line.quantity)
    })
    return counts
  }, [cart])

  const totalItemsCount = useMemo(
    () => cart.reduce((sum, line) => sum + line.quantity, 0),
    [cart],
  )

  const selectedDeliveryMethod = (deliveryOptions ?? []).find(
    (option) => option.id === deliveryMethodId,
  ) ?? null
  const packagingOptions = bootstrap?.packagingOptions ?? []
  const customPackagingLines = useMemo(
    () =>
      Object.entries(selectedPackagings)
        .filter(([, qty]) => Number(qty) > 0)
        .map(([ingredientId, qty]) => ({ ingredientId, quantity: Number(qty) })),
    [selectedPackagings],
  )
  const computedPackagingTotal = useMemo(() => {
    const byId = new Map(packagingOptions.map((item) => [item.id, item]))
    return Math.round(
      customPackagingLines.reduce((sum, line) => {
        const opt = byId.get(line.ingredientId)
        return sum + (opt ? Number(opt.unitCost || 0) * line.quantity : 0)
      }, 0),
    )
  }, [customPackagingLines, packagingOptions])
  const finalCustomPackagingFee = useMemo(() => {
    if (serviceType !== 'TakeAway') return 0
    if (customPackagingFeeOverride !== '') {
      const parsed = Number(customPackagingFeeOverride)
      return Number.isFinite(parsed) && parsed >= 0 ? Math.round(parsed) : 0
    }
    return computedPackagingTotal
  }, [serviceType, customPackagingFeeOverride, computedPackagingTotal])
  const shippingDeliveryFee =
    serviceType === 'TakeAway' ? (selectedDeliveryMethod?.deliveryFee ?? 0) : 0
  const packagingFeeAmount = smartPackagingSummary?.totalCustomerCharge ?? 0
  const deliveryFee = shippingDeliveryFee + packagingFeeAmount
  const cartTotals = useMemo(() => computeCartTotals(cart, deliveryFee), [cart, deliveryFee])

  const toggleExcludeAutoDiscount = useCallback(
    (key) => {
      if (!canOverrideAutoDiscounts || !key) return
      const normalized = String(key).trim().toLowerCase()
      setExcludedAutoDiscounts((prev) =>
        prev.includes(normalized)
          ? prev.filter((entry) => entry !== normalized)
          : [...prev, normalized],
      )
    },
    [canOverrideAutoDiscounts],
  )

  useEffect(() => {
    if (!session?.token || orderKind !== 'Standard' || cart.length === 0) {
      setAutoCampaigns([])
      return undefined
    }

    let active = true
    const timer = window.setTimeout(async () => {
      try {
        const res = await apiRequest('/admin/pos/discounts/preview-auto', {
          method: 'POST',
          token: session.token,
          body: {
            items: cart
              .map((line) => {
                const pricing = getLinePricingSummary(line)
                return {
                  menuItemId: line.menuItemId,
                  sizeKey: line.sizeKey || null,
                  quantity: pricing.billableQuantity,
                  unitPrice: pricing.effectiveUnitPrice,
                }
              })
              .filter((entry) => entry.quantity > 0),
            deliveryFee: Math.max(0, Number(deliveryFee) || 0),
            customerId: customerLookup?.customerId ?? null,
          },
        })
        if (active) {
          setAutoCampaigns(Array.isArray(res) ? res : [])
        }
      } catch {
        if (active) setAutoCampaigns([])
      }
    }, 240)

    return () => {
      active = false
      window.clearTimeout(timer)
    }
  }, [cart, customerLookup?.customerId, deliveryFee, orderKind, session?.token])

  const effectiveExcludedAutoDiscounts = useMemo(
    () => (canOverrideAutoDiscounts ? excludedAutoDiscounts : []),
    [canOverrideAutoDiscounts, excludedAutoDiscounts],
  )

  const autoCampaignPreview = useMemo(() => {
    if (orderKind !== 'Standard' || autoCampaigns.length === 0) {
      return { active: [], excluded: [], total: 0 }
    }
    const excludedSet = new Set(effectiveExcludedAutoDiscounts.map((k) => String(k).toLowerCase()))
    const active = []
    const excluded = []
    let remaining = Math.max(0, cartTotals.grandTotal)
    for (const item of autoCampaigns) {
      const key = String(item.key || '').toLowerCase()
      const rawAmount = Math.max(0, Math.round(Number(item.amount) || 0))
      if (!key || rawAmount <= 0) continue
      if (excludedSet.has('all_campaigns') || excludedSet.has(key)) {
        excluded.push({ key, label: item.name || 'کمپین خودکار', potentialAmount: rawAmount })
        continue
      }
      const clamped = Math.min(rawAmount, remaining)
      if (clamped > 0) {
        remaining -= clamped
        active.push({ key, label: item.name || 'کمپین خودکار', amount: clamped, removableAuto: true })
      }
    }
    return {
      active,
      excluded,
      total: active.reduce((sum, entry) => sum + entry.amount, 0),
    }
  }, [orderKind, autoCampaigns, effectiveExcludedAutoDiscounts, cartTotals.grandTotal])

  const grandTotalAfterAutoCampaigns = Math.max(0, cartTotals.grandTotal - autoCampaignPreview.total)

  const clubPreview = useMemo(
    () =>
      orderKind === 'Standard'
        ? computeCustomerClubPreview({
            itemsTotal: cartTotals.itemsTotal,
            grandTotalBeforeDiscounts: grandTotalAfterAutoCampaigns,
            customerLookup,
            personalCup,
            siteSettings,
            redeemPoints: redeemLoyaltyPoints
              ? Math.floor(Number(customerLookup?.loyaltyPoints || 0))
              : 0,
            discountCode,
            excludedAutoDiscounts: effectiveExcludedAutoDiscounts,
          })
        : {
            totalClubDiscount: 0,
            afterClubTotal: grandTotalAfterAutoCampaigns,
            breakdown: [],
            excludedBreakdown: [],
            cappedRedeemPoints: 0,
          },
    [
      orderKind,
      cartTotals.itemsTotal,
      grandTotalAfterAutoCampaigns,
      customerLookup,
      personalCup,
      siteSettings,
      redeemLoyaltyPoints,
      discountCode,
      effectiveExcludedAutoDiscounts,
    ],
  )

  const removedAutoDiscounts = useMemo(
    () => [...autoCampaignPreview.excluded, ...(clubPreview.excludedBreakdown ?? [])],
    [autoCampaignPreview.excluded, clubPreview.excludedBreakdown],
  )
  // Live Affiliate Coupon discount (customer discount ONLY — affiliate commission is NEVER deducted from invoice!)
  const affiliateDiscountPreview = useMemo(() => {
    if (orderKind !== 'Standard' || !affiliatePreview || !discountCode.trim()) {
      return { amount: 0, commissionAmount: 0, commissionPercent: 0, discountPercent: null }
    }
    const itemsSub = Math.max(0, Number(cartTotals.itemsTotal || 0))
    if (itemsSub <= 0) {
      return { amount: 0, commissionAmount: 0, commissionPercent: Number(affiliatePreview.commissionPercent || 0), discountPercent: null }
    }
    const isPct =
      affiliatePreview.discountType === 'Percentage' || affiliatePreview.discountType === 0
    const rawVal = Number(affiliatePreview.discountValue || 0)
    let rawDiscount = isPct ? Math.floor((itemsSub * rawVal) / 100) : rawVal
    if (affiliatePreview.maxDiscountAmount != null && rawDiscount > Number(affiliatePreview.maxDiscountAmount)) {
      rawDiscount = Number(affiliatePreview.maxDiscountAmount)
    }
    const clampedAmount = Math.max(0, Math.min(rawDiscount, clubPreview.afterClubTotal))
    const commPct = Number(affiliatePreview.commissionPercent || 0)
    const netForComm = Math.max(0, itemsSub - clampedAmount - clubPreview.totalClubDiscount)
    const estComm = commPct > 0 ? Math.floor((netForComm * commPct) / 100) : 0
    return {
      amount: clampedAmount,
      commissionAmount: estComm,
      commissionPercent: commPct,
      discountPercent: isPct ? rawVal : null,
    }
  }, [orderKind, affiliatePreview, discountCode, cartTotals.itemsTotal, clubPreview.afterClubTotal, clubPreview.totalClubDiscount])

  const afterClubAndAffiliateTotal = Math.max(0, clubPreview.afterClubTotal - affiliateDiscountPreview.amount)

  const manualDiscountPreview = useMemo(
    () =>
      canApplyManualDiscount && orderKind === 'Standard'
        ? computeManualDiscount(afterClubAndAffiliateTotal, manualDiscountType, manualDiscountValue)
        : { type: 'Amount', value: 0, amount: 0, finalTotal: afterClubAndAffiliateTotal, exceedsLimit: false },
    [canApplyManualDiscount, orderKind, afterClubAndAffiliateTotal, manualDiscountType, manualDiscountValue],
  )
  const totalCombinedDiscount =
    autoCampaignPreview.total + clubPreview.totalClubDiscount + affiliateDiscountPreview.amount + manualDiscountPreview.amount
  const parsedManualExtraAmount = useMemo(() => {
    if (orderKind !== 'Standard') return 0
    const cleaned = toEnglishDigits(String(manualExtraAmount ?? '')).replace(/[,،\s]/g, '')
    const num = Number(cleaned)
    return Number.isFinite(num) && num > 0 ? Math.round(num) : 0
  }, [manualExtraAmount, orderKind])
  const effectivePayableTotal =
    orderKind === 'Standard' ? manualDiscountPreview.finalTotal + parsedManualExtraAmount : 0
  const attachedDebtsTotal = useMemo(
    () =>
      orderKind === 'Standard'
        ? attachedDebts.reduce((sum, d) => sum + (Number(d.remainingAmount) || 0), 0)
        : 0,
    [attachedDebts, orderKind],
  )
  const combinedPayableTotal = effectivePayableTotal + attachedDebtsTotal

  const amendPreservedBurned = amendingPaidOrder
    ? Math.max(0, Number(amendingPaidOrder.preservedBurnedDiscountTotal || 0))
    : 0
  const amendedNewTotal = amendingPaidOrder
    ? Math.max(0, Math.round(effectivePayableTotal - amendPreservedBurned))
    : effectivePayableTotal
  const amendDifference = amendingPaidOrder
    ? Math.round(amendedNewTotal - Number(amendingPaidOrder.previousTotalAmount || 0))
    : 0
  const canUseWalletForAmend = Boolean(
    (customerLookup?.exists && customerLookup?.walletEnabled) ||
      (amendingPaidOrder?.customerId && siteSettings?.walletEnabled !== false),
  )
  const effectiveAmendSettlementMethod = useMemo(() => {
    if (amendDifference === 0) return null
    if (amendDifference < 0 && amendSettlementMethod === 'Card') return 'Cash'
    if (amendSettlementMethod === 'Wallet' && !canUseWalletForAmend) return 'Cash'
    return amendSettlementMethod
  }, [amendDifference, amendSettlementMethod, canUseWalletForAmend])

  const toggleAttachDebt = useCallback(
    (ord) => {
      if (!ord?.orderId || ord.orderId === orderId) return
      setAttachedDebts((prev) => {
        const exists = prev.some((d) => d.orderId === ord.orderId)
        if (exists) return prev.filter((d) => d.orderId !== ord.orderId)
        return [...prev, ord]
      })
    },
    [orderId],
  )

  const selectedTable = bootstrap?.tables?.find((table) => table.id === salonTableId) ?? null

  function resetCart() {
    setOrderId(null)
    setTrackingCode('')
    setAmendingPaidOrder(null)
    setAmendSettlementMethod('Card')
    setAmendSettlementRef('')
    setAmendReason('')
    setCart([])
    setCustomerName('')
    setCustomerPhone('')
    setCustomerLookup(null)
    setAttachedDebts([])
    setCustomerNoteDraft('')
    setCustomerNoteEditing(false)
    autoFilledCustomerNameRef.current = ''
    setDiscountCode('')
    setAffiliatePreview(null)
    setAffiliatePreviewError('')
    setRedeemLoyaltyPoints(false)
    setOrderNote('')
    setManagerNote('')
    setManagerNoteOpen(false)
    setPersonalCup(false)
    setUseSubscription(false)
    setOrderKind('Standard')
    setComplimentaryReason('')
    setExcludeFromAccounting(false)
    setManualDiscountOpen(false)
    setManualDiscountType('Amount')
    setManualDiscountValue('')
    setManualDiscountReason('')
    setExcludedAutoDiscounts([])
    setAutoCampaigns([])
    setManualExtraOpen(false)
    setManualExtraAmount('')
    setManualExtraReason('')
    setSalonTableId(null)
    setDeliveryMethodId('')
    setPackagingOpen(false)
    setSelectedPackagings({})
    setCustomPackagingFeeOverride('')
    setSplitBill(EMPTY_SPLIT)
    setSplitPaymentModalOpen(false)
    setExpandedLineNoteKey(null)
    setOrderExtrasOpen(false)
  }

  function addToCart(line, replaceCartKey = null) {
    setCart((current) => {
      const oldEntry = replaceCartKey ? current.find((entry) => entry.cartKey === replaceCartKey) : null
      const qty = Math.max(1, Number(line.quantity) || 1)
      const rawCompQty = Number(line.complimentaryQuantity ?? oldEntry?.complimentaryQuantity ?? 0)
      const isCompFlag = Boolean(line.isComplimentary ?? oldEntry?.isComplimentary)
      const complimentaryQuantity =
        Number.isFinite(rawCompQty) && rawCompQty > 0
          ? Math.min(qty, Math.floor(rawCompQty))
          : isCompFlag
            ? qty
            : 0
      const isComplimentary = complimentaryQuantity > 0
      const isFullComp = complimentaryQuantity >= qty
      const complimentaryReason = isComplimentary
        ? (line.complimentaryReason ?? oldEntry?.complimentaryReason ?? '')
        : ''
      const rawCatalogUnitPrice = Number(line.originalUnitPrice ?? line.unitPrice) || 0
      const normalizedLine = {
        ...line,
        quantity: qty,
        isComplimentary,
        complimentaryQuantity,
        complimentaryReason,
        originalUnitPrice: rawCatalogUnitPrice,
        unitPrice: isFullComp ? 0 : rawCatalogUnitPrice,
      }
      const cartKey = buildCartLineKey(
        normalizedLine.menuItemId,
        normalizedLine.sizeKey,
        normalizedLine.modifierIds,
        normalizedLine.optionIds,
        isComplimentary,
      )

      if (replaceCartKey) {
        const withoutOld = current.filter((entry) => entry.cartKey !== replaceCartKey)
        const existing = withoutOld.find((entry) => entry.cartKey === cartKey)
        if (existing) {
          return withoutOld.map((entry) => {
            if (entry.cartKey !== cartKey) return entry
            const mergedQty = entry.quantity + normalizedLine.quantity
            const existingComp = getLinePricingSummary(entry).complimentaryQuantity
            const mergedComp = Math.min(mergedQty, existingComp + complimentaryQuantity)
            const basePrice = Number(entry.originalUnitPrice ?? normalizedLine.originalUnitPrice) || 0
            return {
              ...entry,
              quantity: mergedQty,
              isComplimentary: mergedComp > 0,
              complimentaryQuantity: mergedComp,
              originalUnitPrice: basePrice,
              unitPrice: mergedComp >= mergedQty ? 0 : basePrice,
              baristaNote: normalizedLine.baristaNote || entry.baristaNote,
              complimentaryReason: normalizedLine.complimentaryReason || entry.complimentaryReason,
            }
          })
        }
        return current.map((entry) =>
          entry.cartKey === replaceCartKey ? { ...entry, ...normalizedLine, cartKey } : entry,
        )
      }

      const existing = current.find((entry) => entry.cartKey === cartKey)
      if (existing) {
        return current.map((entry) => {
          if (entry.cartKey !== cartKey) return entry
          const mergedQty = entry.quantity + normalizedLine.quantity
          const existingComp = getLinePricingSummary(entry).complimentaryQuantity
          const mergedComp = Math.min(mergedQty, existingComp + complimentaryQuantity)
          const basePrice = Number(entry.originalUnitPrice ?? normalizedLine.originalUnitPrice) || 0
          return {
            ...entry,
            quantity: mergedQty,
            isComplimentary: mergedComp > 0,
            complimentaryQuantity: mergedComp,
            originalUnitPrice: basePrice,
            unitPrice: mergedComp >= mergedQty ? 0 : basePrice,
            baristaNote: normalizedLine.baristaNote || entry.baristaNote,
          }
        })
      }

      return [...current, { ...normalizedLine, cartKey }]
    })
    setProductModal(null)
    setError('')
  }

  function updateLineQuantity(cartKey, delta) {
    setCart((current) =>
      current
        .map((line) => {
          if (line.cartKey !== cartKey) return line
          const nextQty = line.quantity + delta
          if (nextQty <= 0) return { ...line, quantity: 0 }
          const pricing = getLinePricingSummary(line)
          if (!pricing.isComplimentary) {
            return { ...line, quantity: nextQty }
          }
          const nextCompQty = Math.min(nextQty, pricing.complimentaryQuantity)
          return {
            ...line,
            quantity: nextQty,
            isComplimentary: nextCompQty > 0,
            complimentaryQuantity: nextCompQty,
            unitPrice: nextCompQty >= nextQty ? 0 : pricing.baseUnitPrice,
          }
        })
        .filter((line) => line.quantity > 0),
    )
  }

  function updateLineNote(cartKey, baristaNote) {
    setCart((current) =>
      current.map((line) => (line.cartKey === cartKey ? { ...line, baristaNote } : line)),
    )
  }

  function updateLineComplimentaryQuantity(cartKey, nextRawCompQty) {
    setCart((current) => {
      const target = current.find((line) => line.cartKey === cartKey)
      if (!target) return current
      const pricing = getLinePricingSummary(target)
      const clampedCompQty = Math.max(
        0,
        Math.min(target.quantity, Math.floor(Number(nextRawCompQty) || 0)),
      )
      const nextComp = clampedCompQty > 0
      const restoredPrice = pricing.baseUnitPrice
      const nextKey = buildCartLineKey(
        target.menuItemId,
        target.sizeKey,
        target.modifierIds,
        target.optionIds,
        nextComp,
      )
      const existingSibling = current.find(
        (line) => line.cartKey === nextKey && line.cartKey !== cartKey,
      )
      if (existingSibling) {
        return current
          .filter((line) => line.cartKey !== cartKey)
          .map((line) => {
            if (line.cartKey !== nextKey) return line
            const mergedQty = line.quantity + target.quantity
            const siblingComp = getLinePricingSummary(line).complimentaryQuantity
            const mergedComp = nextComp ? Math.min(mergedQty, siblingComp + clampedCompQty) : 0
            return {
              ...line,
              quantity: mergedQty,
              isComplimentary: mergedComp > 0,
              complimentaryQuantity: mergedComp,
              originalUnitPrice: restoredPrice,
              unitPrice: mergedComp >= mergedQty ? 0 : restoredPrice,
              baristaNote: line.baristaNote || target.baristaNote,
              complimentaryReason: nextComp
                ? line.complimentaryReason || target.complimentaryReason || ''
                : '',
            }
          })
      }
      return current.map((line) =>
        line.cartKey === cartKey
          ? {
              ...line,
              cartKey: nextKey,
              isComplimentary: nextComp,
              complimentaryQuantity: clampedCompQty,
              originalUnitPrice: restoredPrice,
              unitPrice: clampedCompQty >= target.quantity ? 0 : restoredPrice,
              complimentaryReason: nextComp ? (line.complimentaryReason ?? '') : '',
            }
          : line,
      )
    })
  }

  function toggleLineComplimentary(cartKey) {
    const target = cart.find((line) => line.cartKey === cartKey)
    if (!target) return
    const pricing = getLinePricingSummary(target)
    if (pricing.isComplimentary) {
      updateLineComplimentaryQuantity(cartKey, 0)
    } else {
      // Default to 1 complimentary unit when qty > 1 so partial comps (e.g. 2 of 6) take minimal clicks,
      // while qty === 1 makes the entire item free immediately.
      updateLineComplimentaryQuantity(cartKey, 1)
    }
  }

  function updateLineComplimentaryReason(cartKey, complimentaryReason) {
    setCart((current) =>
      current.map((line) =>
        line.cartKey === cartKey ? { ...line, complimentaryReason } : line,
      ),
    )
  }

  function removeLine(cartKey) {
    setCart((current) => current.filter((line) => line.cartKey !== cartKey))
    if (expandedLineNoteKey === cartKey) {
      setExpandedLineNoteKey(null)
    }
  }

  async function loadOrder(id) {
    setSubmitting(true)
    setError('')
    try {
      const order = await apiRequest(`/admin/pos/orders/${id}`, { token: session.token })
      setOrderId(order.id)
      setTrackingCode(order.trackingCode)
      setAttachedDebts([])
      setAmendingPaidOrder(null)
      setAmendSettlementMethod('Card')
      setAmendSettlementRef('')
      setAmendReason('')
      setCustomerName(order.customerName === 'مهمان' ? '' : order.customerName)
      setCustomerPhone(order.customerPhone === 'POS' ? '' : order.customerPhone)
      autoFilledCustomerNameRef.current = order.customerName === 'مهمان' ? '' : order.customerName
      setOrderNote(order.note ?? '')
      if (canManageManagerNote) {
        setManagerNote(order.managerNote ?? '')
        setManagerNoteOpen(Boolean(order.managerNote))
      } else {
        setManagerNote('')
        setManagerNoteOpen(false)
      }
      setServiceType(order.serviceType ?? 'TakeAway')
      setDeliveryMethodId(order.deliveryMethodId ?? '')
      setSalonTableId(order.salonTableId ?? null)
      setOrderKind(order.orderKind ?? 'Standard')
      setComplimentaryReason(order.complimentaryReason ?? '')
      setExcludeFromAccounting(Boolean(order.isExcludedFromAccounting))
      setExcludedAutoDiscounts([])
      if (canApplyManualDiscount && Number(order.manualDiscountValue) > 0) {
        setManualDiscountType(order.manualDiscountType === 'Percent' ? 'Percent' : 'Amount')
        setManualDiscountValue(String(order.manualDiscountValue))
        setManualDiscountReason(order.manualDiscountReason ?? '')
        setManualDiscountOpen(true)
      } else {
        setManualDiscountType('Amount')
        setManualDiscountValue('')
        setManualDiscountReason('')
        setManualExtraOpen(false)
        setManualExtraAmount('')
        setManualExtraReason('')
        setManualDiscountOpen(false)
      }
      setCart(orderToCart(order, items))
      setSplitBill({
        isSplitBill: Boolean(order.isSplitBill),
        splitBillMode: order.splitBillMode ?? 'ByItem',
        guestCount: order.guestCount ?? 2,
        splitShares: order.splitShares ?? [],
      })

      if (order.status === 'Paid' && (order.orderKind ?? 'Standard') === 'Standard' && canAmendPaidOrder) {
        setAmendingPaidOrder({
          orderId: order.id,
          trackingCode: order.trackingCode,
          previousTotalAmount: Number(order.totalAmount || 0),
          preservedBurnedDiscountTotal: Number(order.preservedBurnedDiscountTotal || 0),
          originalPaymentMethod: order.paymentMethod ?? null,
          customerId: order.customerId ?? null,
        })
        setAmendSettlementMethod(order.paymentMethod === 'Cash' ? 'Cash' : 'Card')
        setSidePanel('cart')
        setMobilePane('order')
        setMessage(`سفارش پرداخت‌شده #${order.trackingCode} آماده تغییر اقلام و تسویه مابه‌التفاوت است.`)
      } else {
        setSidePanel('cart')
        setMobilePane('order')
        setMessage(`سفارش ${order.trackingCode} بارگذاری شد.`)
      }
    } catch (loadError) {
      setError(getReadableError(loadError))
    } finally {
      setSubmitting(false)
    }
  }

  async function submitAmendPaidOrder() {
    if (!amendingPaidOrder) return
    if (!cart.length) {
      setError('حداقل یک آیتم در سفارش باید وجود داشته باشد.')
      return
    }
    if (!canAmendPaidOrder) {
      setError('شما مجوز تغییر سفارش پرداخت‌شده را ندارید.')
      return
    }

    for (const line of cart) {
      const menuItem = items.find((entry) => entry.id === line.menuItemId)
      const missing = findMissingRequiredOptionGroup(menuItem, line.optionIds)
      if (missing && menuItem) {
        setError(
          `برای «${menuItem.persianName}» انتخاب حداقل ${missing.min <= 1 ? 'یک' : toPersianNumber(missing.min)} گزینه از «${missing.group.persianName}» الزامی است.`,
        )
        setProductModal({ item: menuItem, initialLine: line })
        return
      }
    }

    if (submittingRef.current) return
    submittingRef.current = true
    setSubmitting(true)
    setError('')
    setMessage('')

    const basePayload = buildUpsertPayload({
      orderId: amendingPaidOrder.orderId,
      customerName,
      customerPhone,
      note: orderNote,
      serviceType,
      salonTableId,
      deliveryMethodId: serviceType === 'TakeAway' ? (deliveryMethodId || null) : null,
      cart,
      action: 'PayCard',
      personalCup,
      excludedAutoDiscounts: effectiveExcludedAutoDiscounts,
      manualDiscountType: canApplyManualDiscount ? manualDiscountType : null,
      manualDiscountValue: canApplyManualDiscount ? manualDiscountValue : null,
      manualDiscountReason: canApplyManualDiscount ? manualDiscountReason : '',
      managerNote: canManageManagerNote ? managerNote : undefined,
    })

    const amendBody = {
      items: basePayload.items,
      customerName: customerName.trim() || null,
      customerPhone: customerPhone.trim() || null,
      note: orderNote.trim() || null,
      managerNote: canManageManagerNote ? managerNote : null,
      serviceType,
      salonTableId: serviceType === 'DineIn' ? salonTableId : null,
      deliveryMethodId: serviceType === 'TakeAway' ? (deliveryMethodId || null) : null,
      personalCup,
      excludedAutoDiscounts: effectiveExcludedAutoDiscounts,
      manualDiscountType:
        canApplyManualDiscount && manualDiscountPreview.amount > 0 ? manualDiscountType : null,
      manualDiscountValue:
        canApplyManualDiscount && manualDiscountPreview.amount > 0 ? Number(manualDiscountValue) : null,
      manualDiscountReason:
        canApplyManualDiscount && manualDiscountPreview.amount > 0
          ? manualDiscountReason.trim() || null
          : null,
      settlementMethod: amendDifference !== 0 ? effectiveAmendSettlementMethod : null,
      settlementReference:
        amendDifference !== 0 && effectiveAmendSettlementMethod === 'CardToCard'
          ? amendSettlementRef.trim() || null
          : null,
      reason: amendReason.trim() || null,
      amendedByAdminUserId: session?.adminUserId ?? null,
    }

    try {
      const result = await apiRequest(`/admin/pos/orders/${amendingPaidOrder.orderId}/amend`, {
        method: 'POST',
        body: amendBody,
        token: session.token,
      })

      const cartSnapshot = cart.map((line) => ({ ...line }))
      const bundle = buildPosReceiptBundle({
        result: {
          ...result,
          totalAmount: result.newTotalAmount,
          paymentMethod: result.paymentMethod,
          paymentLegs: result.paymentLegs ?? [],
          orderKind: 'Standard',
          discountTotal: result.discountTotal ?? totalCombinedDiscount,
          manualDiscountType: manualDiscountPreview.amount > 0 ? manualDiscountType : null,
          manualDiscountValue: manualDiscountPreview.amount > 0 ? manualDiscountPreview.value : null,
          manualDiscountAmount: manualDiscountPreview.amount,
          manualDiscountReason: manualDiscountPreview.amount > 0 ? manualDiscountReason : '',
        },
        cart: cartSnapshot,
        customerName:
          result.customerName && result.customerName !== 'مهمان' ? result.customerName : customerName,
        customerPhone: result.customerPhone || customerPhone,
        orderNote,
        serviceType,
        tableName: selectedTable?.name ?? null,
        deliveryMethodName: selectedDeliveryMethod?.persianName ?? null,
        packagingFee: packagingFeeAmount,
        deliveryFee: shippingDeliveryFee,
        taxTotal: cartTotals.taxTotal,
        subtotalAmount: cartTotals.itemsTotal,
        siteSettings,
        amendment: {
          previousTotal: result.previousTotalAmount,
          newTotal: result.newTotalAmount,
          differenceAmount: result.differenceAmount,
          direction: result.direction,
          settlementMethod: result.settlementMethod,
          settlementReference: result.settlementReference,
          reason: result.reason,
        },
      })

      setPrintModal({
        orderId: amendingPaidOrder.orderId,
        bundle,
        alreadyAutoQueued: true,
      })
      const diffAbs = Math.abs(Number(result.differenceAmount || 0))
      const summaryMsg =
        result.direction === 'Collect'
          ? `سفارش #${result.trackingCode} اصلاح شد (+${formatPrice(diffAbs)} ت) و فیش به چاپگر حرارتی ارسال شد.`
          : result.direction === 'Refund'
            ? `سفارش #${result.trackingCode} اصلاح شد (استرداد ${formatPrice(diffAbs)} ت) و فیش به چاپگر حرارتی ارسال شد.`
            : `سفارش #${result.trackingCode} اصلاح شد و فیش به چاپگر حرارتی ارسال شد.`
      setMessage(summaryMsg)
      resetCart()
      void loadBootstrap()
    } catch (amendError) {
      setError(getReadableError(amendError))
    } finally {
      submittingRef.current = false
      setSubmitting(false)
    }
  }

  async function submitOrder(action, extraOptions = {}) {
    if (!cart.length) {
      setError('حداقل یک آیتم به سفارش اضافه کنید.')
      setMessage('')
      return
    }

    if (!canSubmit) {
      setError('مجوز ثبت یا ویرایش سفارش در صندوق را ندارید. از مدیر بخواهید مجوزهای صندوق فروش را فعال کند.')
      setMessage('')
      return
    }

    // Ensure every cart line satisfies its item's required option groups before calling the API.
    for (const line of cart) {
      const menuItem = items.find((entry) => entry.id === line.menuItemId)
      const missing = findMissingRequiredOptionGroup(menuItem, line.optionIds)
      if (missing && menuItem) {
        setError(
          `برای «${menuItem.persianName}» انتخاب حداقل ${missing.min <= 1 ? 'یک' : toPersianNumber(missing.min)} گزینه از «${missing.group.persianName}» الزامی است.`,
        )
        setMessage('')
        setProductModal({ item: menuItem, initialLine: line })
        return
      }
    }

    if (canApplyManualDiscount && orderKind === 'Standard' && manualDiscountPreview.exceedsLimit) {
      setError(
        manualDiscountType === 'Percent'
          ? 'درصد تخفیف دلخواه نمی‌تواند بیشتر از ۱۰۰ باشد.'
          : 'مبلغ تخفیف دلخواه نمی‌تواند بیشتر از جمع کل سفارش باشد.',
      )
      setMessage('')
      return
    }

    if (submittingRef.current) {
      return
    }

    submittingRef.current = true
    setSubmitting(true)
    setError('')
    setMessage('')

    const payload = buildUpsertPayload({
      orderId,
      customerName,
      customerPhone,
      note: orderNote,
      serviceType,
      salonTableId,
      deliveryMethodId: serviceType === 'TakeAway' ? (deliveryMethodId || null) : null,
      customPackagings: null,
      customPackagingFee: null,
      smartPackagings: smartPackagingLines,
      cart,
      action,
      splitBill: splitBill.isSplitBill,
      splitBillMode: splitBill.splitBillMode,
      guestCount: splitBill.guestCount,
      splitShares: splitBill.splitShares,
      personalCup,
      useSubscription,
      orderKind: canUseComplimentary ? orderKind : 'Standard',
      complimentaryReason: canUseComplimentary ? complimentaryReason : '',
      excludeFromAccounting: canExcludeFromAccounting ? excludeFromAccounting : false,
      excludedAutoDiscounts: effectiveExcludedAutoDiscounts,
      manualDiscountType: canApplyManualDiscount ? manualDiscountType : null,
      manualDiscountValue: canApplyManualDiscount ? manualDiscountValue : null,
      manualDiscountReason: canApplyManualDiscount ? manualDiscountReason : '',
      paymentAllocations: extraOptions.paymentAllocations ?? null,
      paymentReference: extraOptions.paymentReference ?? '',
      discountCode,
      redeemPoints: clubPreview.cappedRedeemPoints,
      managerNote: canManageManagerNote ? managerNote : undefined,
    })

    const isPaidRevenueSubmit =
      orderKind === 'Standard' &&
      ['PayCash', 'PayCard', 'PayCardToCard', 'PayWallet', 'PaySplit'].includes(action)
    if (isPaidRevenueSubmit && attachedDebts.length > 0) {
      payload.settleDebtOrderIds = attachedDebts
        .map((d) => d.orderId)
        .filter((id) => id && id !== orderId)
    }
    if (orderKind === 'Standard' && parsedManualExtraAmount > 0) {
      payload.manualExtraAmount = parsedManualExtraAmount
      payload.manualExtraReason = manualExtraReason.trim() || null
    }

    try {
      const result = orderId
        ? await apiRequest(`/admin/pos/orders/${orderId}`, {
            method: 'PUT',
            body: payload,
            token: session.token,
          })
        : await apiRequest('/admin/pos/orders', {
            method: 'POST',
            body: payload,
            token: session.token,
          })

      setSplitPaymentModalOpen(false)

      if (action === 'Hold') {
        setMessage(`سفارش ${result.trackingCode} نگه‌داشته شد.`)
        resetCart()
      } else {
        const cartSnapshot = cart.map((line) => ({ ...line }))
        const bundle = buildPosReceiptBundle({
          result,
          cart: cartSnapshot,
          customerName: result.customerName && result.customerName !== 'مهمان' ? result.customerName : customerName,
          customerPhone: result.customerPhone || customerPhone,
          orderNote,
          serviceType,
          tableName: selectedTable?.name ?? null,
          deliveryMethodName: selectedDeliveryMethod?.persianName ?? null,
          packagingFee: action === 'InternalUse' || action === 'Complimentary' ? 0 : packagingFeeAmount,
          deliveryFee: action === 'InternalUse' || action === 'Complimentary' ? 0 : shippingDeliveryFee,
          taxTotal: action === 'InternalUse' || action === 'Complimentary' ? 0 : cartTotals.taxTotal,
          subtotalAmount: cartTotals.itemsTotal,
          discountTotal: result.discountTotal ?? totalCombinedDiscount,
          manualDiscountType: result.manualDiscountType ?? (manualDiscountPreview.amount > 0 ? manualDiscountType : null),
          manualDiscountValue: result.manualDiscountValue ?? (manualDiscountPreview.amount > 0 ? manualDiscountPreview.value : null),
          manualDiscountAmount: result.manualDiscountAmount ?? manualDiscountPreview.amount,
          manualDiscountReason: result.manualDiscountReason ?? (manualDiscountPreview.amount > 0 ? manualDiscountReason : ''),
          paymentLegs:
            (result.paymentLegs && result.paymentLegs.length > 0)
              ? result.paymentLegs
              : extraOptions.paymentAllocations ??
                (action === 'PayCardToCard' && extraOptions.paymentReference
                  ? [{ method: 'CardToCard', amount: result.totalAmount ?? effectivePayableTotal, reference: extraOptions.paymentReference }]
                  : []),
          siteSettings,
          orderKind: result.orderKind ?? orderKind,
          complimentaryReason: result.complimentaryReason ?? complimentaryReason,
          manualExtraAmount: orderKind === 'Standard' ? parsedManualExtraAmount : 0,
          manualExtraReason: orderKind === 'Standard' ? manualExtraReason.trim() : '',
          settledDebts:
            Array.isArray(result.settledDebts) && result.settledDebts.length > 0
              ? result.settledDebts
              : isPaidRevenueSubmit && attachedDebts.length > 0
                ? attachedDebts.map((d) => ({
                    orderId: d.orderId,
                    trackingCode: d.trackingCode,
                    amountSettled: d.remainingAmount,
                    itemsSummary: d.itemsSummary,
                    createdAt: d.createdAt,
                  }))
                : null,
        })
        setPrintModal({
          orderId: result.orderId,
          bundle,
          alreadyAutoQueued: true,
        })
        setMessage(
          action === 'InternalUse'
            ? `سفارش مصرف داخلی #${result.trackingCode} ثبت شد و فیش به چاپگر ارسال شد.`
            : action === 'Complimentary'
              ? `سفارش مهمان / رایگان #${result.trackingCode} ثبت شد و فیش به چاپگر ارسال شد.`
              : `پرداخت سفارش #${result.trackingCode} ثبت شد و فیش مشتری و آشپزخانه به چاپگر ارسال شد.`,
        )
        resetCart()
      }

      void loadBootstrap()
      return { ok: true }
    } catch (submitError) {
      const readable = getReadableError(submitError)
      setError(readable)
      return { ok: false, error: readable }
    } finally {
      submittingRef.current = false
      setSubmitting(false)
    }
  }

  const enqueueServerPrint = useCallback(
    async (targetOrderId, copies) => {
      const res = await apiRequest(`/admin/pos/orders/${targetOrderId}/print`, {
        method: 'POST',
        body: { copies },
        token: session.token,
      })
      setServerPrintStatus((prev) => ({
        ...prev,
        agentOnline: Boolean(res?.agentOnline),
        printerName: res?.printerName || prev.printerName,
      }))
      return res
    },
    [session.token],
  )

  const quickPrintOrder = useCallback(
    async (targetOrderId, targetCode = '', copies = ['customer', 'barista'], optionalBundle = null) => {
      setError('')
      try {
        const res = await printPosReceiptsDirect({
          orderId: targetOrderId,
          bundle: optionalBundle,
          copies,
          localAgentConnected: localAgentHealth.connected,
          enqueueServerPrint,
        })
        const code = res.trackingCode || targetCode
        const copyLabel = formatCopiesLabel(res.copies)

        if (res.method === 'local-agent' || res.agentOnline) {
          setMessage(`✓ فیش ${copyLabel} سفارش #${code} به چاپگر حرارتی (${res.printerName || thermalPrinterStatus.printerName}) ارسال شد.`)
        } else {
          setMessage(`فیش ${copyLabel} سفارش #${code} در صف چاپ ثبت شد (چاپگر کافه فعلاً آفلاین است؛ پس از اتصال خودکار چاپ می‌شود).`)
        }
        return res
      } catch (printErr) {
        setError(getReadableError(printErr))
        throw printErr
      }
    },
    [enqueueServerPrint, localAgentHealth.connected, thermalPrinterStatus.printerName],
  )

  async function openReceiptPreview(id) {
    setLoadingReceiptOrderId(id)
    setError('')
    try {
      const order = await apiRequest(`/admin/pos/orders/${id}`, { token: session.token })
      const loadedCart = orderToCart(order, items)
      const tableObj = bootstrap?.tables?.find((t) => t.id === order.salonTableId) ?? null
      const deliveryObj = (deliveryOptions ?? []).find((d) => d.id === order.deliveryMethodId) ?? null
      const rawOrderFee = Number(order.deliveryFee ?? 0)
      const baseMethodFee = Number(deliveryObj?.deliveryFee ?? 0)
      const reprintPackagingFee =
        order.packagingFee != null
          ? Number(order.packagingFee || 0)
          : order.serviceType === 'TakeAway' && rawOrderFee > baseMethodFee
            ? rawOrderFee - baseMethodFee
            : 0
      const reprintShippingFee = Math.max(0, rawOrderFee - reprintPackagingFee)
      const bundle = buildPosReceiptBundle({
        result: {
          trackingCode: order.trackingCode,
          totalAmount: order.totalAmount,
          paymentMethod: order.paymentMethod,
          paymentLegs: order.paymentLegs ?? [],
          orderKind: order.orderKind,
          complimentaryReason: order.complimentaryReason,
          discountTotal: order.discountTotal,
          manualDiscountType: order.manualDiscountType,
          manualDiscountValue: order.manualDiscountValue,
          manualDiscountAmount: order.manualDiscountAmount,
          manualDiscountReason: order.manualDiscountReason,
        },
        cart: loadedCart,
        customerName: order.customerName === 'مهمان' ? '' : order.customerName,
        customerPhone: order.customerPhone === 'POS' ? '' : order.customerPhone,
        orderNote: order.note ?? '',
        serviceType: order.serviceType ?? 'TakeAway',
        tableName: tableObj?.name ?? order.salonTableName ?? null,
        deliveryMethodName: deliveryObj?.persianName ?? null,
        packagingFee: reprintPackagingFee,
        deliveryFee: reprintShippingFee,
        taxTotal: order.taxTotal ?? 0,
        siteSettings,
        createdAt: order.createdAt,
      })
      setPrintModal({ orderId: order.id, bundle })
    } catch (reprintError) {
      setError(getReadableError(reprintError))
    } finally {
      setLoadingReceiptOrderId((current) => (current === id ? null : current))
    }
  }

  async function cancelCurrentOrder() {
    if (!orderId) {
      resetCart()
      return
    }

    if (!canDelete) {
      setError('مجوز حذف سفارش ندارید.')
      return
    }

    if (!window.confirm('این سفارش حذف شود؟')) {
      return
    }

    setSubmitting(true)
    setError('')
    try {
      await apiRequest(`/admin/pos/orders/${orderId}`, {
        method: 'DELETE',
        token: session.token,
      })
      setMessage('سفارش حذف شد.')
      resetCart()
      await loadBootstrap()
    } catch (cancelError) {
      setError(getReadableError(cancelError))
    } finally {
      setSubmitting(false)
    }
  }

  async function copyOrder(id) {
    setSubmitting(true)
    setError('')
    try {
      const order = await apiRequest(`/admin/pos/orders/${id}/copy`, {
        method: 'POST',
        token: session.token,
      })
      await loadOrder(order.id)
      setMessage(`کپی سفارش ${order.trackingCode} آماده ویرایش است.`)
      await loadBootstrap()
    } catch (copyError) {
      setError(getReadableError(copyError))
    } finally {
      setSubmitting(false)
    }
  }

  function quickAddProduct(item) {
    const sizeKey = resolveDefaultSizeKey(item)
    const defaultOptionIds = []
    const defaultOptionObjects = []
    let optionsTotal = 0
    for (const group of item.optionGroups || []) {
      for (const opt of group.options || []) {
        if (opt.isDefault && opt.isAvailable !== false) {
          defaultOptionIds.push(opt.id)
          defaultOptionObjects.push({
            id: opt.id,
            groupId: group.id,
            groupName: group.persianName,
            optionName: opt.persianName,
            priceDelta: Number(opt.priceDelta) || 0,
            priceDeltaLabel: Number(opt.priceDelta) > 0 ? formatPrice(opt.priceDelta) : null,
          })
          optionsTotal += Number(opt.priceDelta) || 0
        }
      }
    }

    addToCart({
      menuItemId: item.id,
      name: item.persianName,
      imageUrl: item.imageUrl,
      sizeKey,
      sizeLabel: item.variants?.find((variant) => variant.key === sizeKey)?.label ?? null,
      quantity: 1,
      unitPrice: resolveItemPrice(item, sizeKey) + optionsTotal,
      taxPercent: item.taxPercent ?? 0,
      modifierIds: [],
      modifierLabels: [],
      optionIds: defaultOptionIds,
      options: defaultOptionObjects,
      isBundle: Boolean(item.isBundle && item.bundleItems?.length),
      bundleItems: item.bundleItems ?? [],
      bundleRegularTotal: item.bundleRegularTotal ?? null,
      bundleSavingsAmount: item.bundleSavingsAmount ?? null,
      baristaNote: '',
    })
  }

  if (loading && !bootstrap) {
    return (
      <div className="pos-layout" dir="rtl">
        <p className="pos-feedback">در حال بارگذاری صندوق فروش...</p>
      </div>
    )
  }

  const orderableCount = items.filter((item) => item.isOrderable).length
  const todayShamsiLabel = new Date().toLocaleDateString('fa-IR', {
    weekday: 'long',
    day: 'numeric',
    month: 'long',
    calendar: 'persian',
    numberingSystem: 'arabext',
    timeZone: 'Asia/Tehran',
  })

  return (
    <div className="pos-layout" dir="rtl">
      <div className={`pos-shell pos-shell--mobile-${mobilePane}`}>
        {/* ── ستون اصلی: کاتالوگ محصولات، جستجو و دسته‌بندی‌ها ─────────── */}
        <section className="pos-main">
          <header className="pos-header" aria-label="نوار ابزار صندوق فروش">
            <h1 className="pos-sr-only">صندوق فروش — {todayShamsiLabel}</h1>

            <div className="pos-search-row">
              <div className="pos-search">
                <svg
                  className="pos-search-icon"
                  viewBox="0 0 24 24"
                  width="15"
                  height="15"
                  fill="none"
                  stroke="currentColor"
                  strokeWidth="2"
                  strokeLinecap="round"
                  strokeLinejoin="round"
                  aria-hidden="true"
                >
                  <circle cx="11" cy="11" r="7" />
                  <path d="m20 20-3.5-3.5" />
                </svg>
                <input
                  ref={searchRef}
                  type="search"
                  placeholder="جستجوی محصول..."
                  aria-label="جستجوی سریع محصول"
                  value={search}
                  onChange={(event) => setSearch(event.target.value)}
                />
                {search ? (
                  <button
                    type="button"
                    className="pos-search-clear"
                    onClick={() => setSearch('')}
                    aria-label="پاک کردن جستجو"
                  >
                    <svg viewBox="0 0 24 24" width="12" height="12" fill="none" stroke="currentColor" strokeWidth="2.5" strokeLinecap="round" aria-hidden="true">
                      <path d="M18 6 6 18M6 6l12 12" />
                    </svg>
                  </button>
                ) : (
                  <kbd title="میانبر جستجو">/</kbd>
                )}
              </div>
              <span className="pos-search-tip">
                <Tip k="pos.search" />
              </span>
            </div>

            <HeaderAttendancePill />

            <div className="pos-header-actions">
              {hasPermission(session, PERMISSIONS.hr.myPortal) ? (
                <Link
                  to="/my-portal"
                  className="pos-hdr-btn"
                  title="پورتال شخصی من — حقوق، اضافه‌کاری، KPI و جریمه‌ها"
                  aria-label="پورتال من"
                >
                  <svg viewBox="0 0 24 24" width="15" height="15" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
                    <circle cx="12" cy="8" r="4" />
                    <path d="M5 20a7 7 0 0 1 14 0" />
                  </svg>
                  <span className="pos-hdr-label">پورتال</span>
                </Link>
              ) : null}
              <button
                type="button"
                className="pos-hdr-btn"
                onClick={async () => {
                  setShiftModalOpen(true)
                  setShiftBusy(true)
                  setError('')
                  try {
                    const data = await apiRequest('/admin/cash-shifts', { token: session.token })
                    setShiftBoard(data)
                    setShiftCountedCash('')
                    setShiftNotes('')
                  } catch (err) {
                    setError(getReadableError(err))
                  } finally {
                    setShiftBusy(false)
                  }
                }}
                title="باز کردن / بستن شیفت صندوق و گزارش Z-Report"
                aria-label="شیفت صندوق"
              >
                <svg viewBox="0 0 24 24" width="15" height="15" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
                  <path d="M4 3v18l3-2 3 2 2-2 2 2 3-2 3 2V3l-3 2-3-2-2 2-2-2-3 2z" />
                  <path d="M8 9h8M8 13h5" />
                </svg>
                <span className="pos-hdr-label">شیفت</span>
              </button>
              <button
                type="button"
                className="pos-hdr-btn"
                onClick={() => {
                  setDemandItem('')
                  setDemandPhone(customerPhone || '')
                  setDemandModalOpen(true)
                }}
                title="ثبت سریع محصول یا نوشیدنی درخواستی مشتری که در منو نیست"
                aria-label="تقاضای مشتری"
              >
                <svg viewBox="0 0 24 24" width="15" height="15" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
                  <path d="M9 18h6M10 22h4M12 2a7 7 0 0 0-4 12.7c.6.5 1 1.2 1 2v.3h6v-.3c0-.8.4-1.5 1-2A7 7 0 0 0 12 2z" />
                </svg>
                <span className="pos-hdr-label">تقاضا</span>
              </button>
              <span className="pos-header-divider" aria-hidden="true" />
              <button
                type="button"
                className={`pos-hdr-btn pos-hdr-btn--icon ${orderAlertSoundSettings.enabled ? 'is-sound-on' : 'is-sound-off'}`}
                disabled={orderAlertSoundSaving}
                aria-pressed={orderAlertSoundSettings.enabled}
                aria-label={orderAlertSoundSettings.enabled ? 'قطع صدای اعلان سفارش' : 'روشن کردن صدای اعلان سفارش'}
                title={
                  orderAlertSoundSettings.enabled
                    ? 'صدای اعلان سفارش روشن است (کلیک برای قطع)'
                    : 'صدای اعلان سفارش خاموش است (کلیک برای روشن کردن)'
                }
                onClick={() => {
                  const nextEnabled = !orderAlertSoundSettings.enabled
                  if (nextEnabled) {
                    playOrderAlertSound({ force: true })
                  }
                  updateOrderAlertSoundSettings({ enabled: nextEnabled })
                }}
              >
                {orderAlertSoundSettings.enabled ? (
                  <svg viewBox="0 0 24 24" width="15" height="15" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
                    <path d="M11 5 6 9H3v6h3l5 4z" />
                    <path d="M15.5 8.5a5 5 0 0 1 0 7M18.8 5.2a9.5 9.5 0 0 1 0 13.6" />
                  </svg>
                ) : (
                  <svg viewBox="0 0 24 24" width="15" height="15" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
                    <path d="M11 5 6 9H3v6h3l5 4z" />
                    <path d="m22 9-6 6M16 9l6 6" />
                  </svg>
                )}
              </button>
              <button
                type="button"
                className={`pos-hdr-btn pos-hdr-btn--icon ${loading ? 'is-spinning' : ''}`}
                onClick={loadBootstrap}
                disabled={loading}
                title="تازه‌سازی منو و سفارش‌ها"
                aria-label="تازه‌سازی"
              >
                <svg viewBox="0 0 24 24" width="15" height="15" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
                  <path d="M21 12a9 9 0 1 1-2.64-6.36" />
                  <path d="M21 3v6h-6" />
                </svg>
              </button>
              <Link
                to="/dashboard"
                className="pos-hdr-btn pos-hdr-btn--back"
                title={`بازگشت به پنل مدیریت · ${todayShamsiLabel}`}
                aria-label="بازگشت به پنل مدیریت"
              >
                <span className="pos-hdr-label">پنل</span>
                <svg viewBox="0 0 24 24" width="14" height="14" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
                  <path d="m15 18-6-6 6-6" />
                </svg>
              </Link>
            </div>
          </header>

          {/* ── نوار دسته‌بندی‌ها (ارتفاع ثابت، بدون فشردگی) ─────────── */}
          <div className="pos-categories-bar">
            <div className="pos-categories" role="tablist" aria-label="دسته‌بندی محصولات">
              <button
                type="button"
                role="tab"
                aria-selected={activeCategory === 'all'}
                className={`pos-category-card ${activeCategory === 'all' ? 'pos-category-card-active' : ''}`}
                onClick={() => setActiveCategory('all')}
              >
                <strong>همه محصولات</strong>
                <span>{toPersianNumber(orderableCount)}</span>
              </button>
              {categories.map((category) => {
                const count = items.filter((item) => item.category === category.slug && item.isOrderable).length
                return (
                  <button
                    key={category.id}
                    type="button"
                    role="tab"
                    aria-selected={activeCategory === category.slug}
                    className={`pos-category-card ${activeCategory === category.slug ? 'pos-category-card-active' : ''}`}
                    onClick={() => setActiveCategory(category.slug)}
                  >
                    <strong>{category.label}</strong>
                    <span>{toPersianNumber(count)}</span>
                  </button>
                )
              })}
            </div>
            <div className="pos-categories-tips">
              <Tip k="pos.categories" />
              <Tip k="pos.product_add" />
            </div>
          </div>

          {/* ── شبکه محصولات ──────────────────────────────────────────── */}
          {filteredItems.length === 0 ? (
            <div className="pos-empty-catalog">
              <p>محصولی مطابق فیلتر یا جستجوی شما پیدا نشد.</p>
              {(search || activeCategory !== 'all') ? (
                <button
                  type="button"
                  className="pos-secondary-button pos-btn-sm"
                  onClick={() => {
                    setSearch('')
                    setActiveCategory('all')
                  }}
                >
                  نمایش همه محصولات
                </button>
              ) : null}
            </div>
          ) : (
            <div className="pos-products">
              {filteredItems.map((item) => {
                const inCartQty = cartQtyByItem.get(item.id) || 0
                const hasOptionGroups = Boolean(item.optionGroups?.length)
                const hasSizesOrModifiers = Boolean(
                  item.variants?.length || modifiers.length || hasOptionGroups,
                )
                const openItem = () =>
                  hasSizesOrModifiers
                    ? setProductModal({ item, initialLine: null })
                    : quickAddProduct(item)

                return (
                  <article
                    key={item.id}
                    className={`pos-product-card ${inCartQty > 0 ? 'is-in-cart' : ''}`}
                    onClick={openItem}
                  >
                    {inCartQty > 0 ? (
                      <span className="pos-product-qty" title="تعداد در سبد">
                        {toPersianNumber(inCartQty)}
                      </span>
                    ) : null}
                    {item.isBundle || item.variants?.length > 1 || hasOptionGroups ? (
                      <div className="pos-product-tags">
                        {item.isBundle ? (
                          <span className="pos-product-option-tag" style={{ background: 'linear-gradient(135deg,#7c4a2d,#aa3171)', color: '#fff' }}>
                            باندل{item.bundleSavingsPercent > 0 ? ` · ${toPersianNumber(item.bundleSavingsPercent)}٪-` : ''}
                          </span>
                        ) : null}
                        {item.variants?.length > 1 ? (
                          <span className="pos-product-variant-tag">
                            {toPersianNumber(item.variants.length)} سایز
                          </span>
                        ) : null}
                        {hasOptionGroups ? (
                          <span className="pos-product-option-tag">
                            {toPersianNumber(item.optionGroups.length)} گزینه
                          </span>
                        ) : null}
                      </div>
                    ) : null}
                    <div className="pos-product-media">
                      {item.imageUrl ? (
                        <img src={item.imageUrl} alt={item.persianName} loading="lazy" />
                      ) : (
                        <div className="pos-product-placeholder" aria-hidden="true">☕</div>
                      )}
                    </div>
                    <div className="pos-product-body">
                      <h3>{item.persianName}</h3>
                      {item.isBundle && item.bundleItems?.length ? (
                        <small style={{ color: 'var(--text-muted)', fontSize: '0.74rem', lineHeight: 1.4, display: 'block', marginBottom: '0.25rem' }}>
                          {item.bundleItems.map((c) => `${toPersianNumber(c.quantity)}× ${c.persianName}`).join(' + ')}
                        </small>
                      ) : null}
                      <div className="pos-product-foot">
                        <p className="pos-product-price">
                          <strong>{formatPrice(resolveItemPrice(item, resolveDefaultSizeKey(item)))}</strong>
                          <small>تومان</small>
                          {item.isBundle && Number(item.bundleRegularTotal) > resolveItemPrice(item, resolveDefaultSizeKey(item)) ? (
                            <small style={{ textDecoration: 'line-through', opacity: 0.65, marginInlineStart: '0.35rem' }}>
                              {formatPrice(item.bundleRegularTotal)}
                            </small>
                          ) : null}
                        </p>
                        <button
                          type="button"
                          className="pos-product-add"
                          onClick={(event) => {
                            event.stopPropagation()
                            openItem()
                          }}
                          aria-label={`افزودن ${item.persianName}`}
                        >
                          +
                        </button>
                      </div>
                    </div>
                  </article>
                )
              })}
            </div>
          )}

          <p className="pos-shortcuts">
            میانبرها: <strong>/</strong> جستجو · <strong>F2</strong> نگه‌داشت · <strong>F4</strong> نقد · <strong>F5</strong> کارت‌خوان · <strong>F6</strong> کارت به کارت
          </p>
        </section>

        {/* ── ستون سایدبار: مدیریت سفارش، سبد، میزها و پرداخت ──────────── */}
        <aside className="pos-sidebar">
          {/* ── ناحیه ۱ (ثابت بالا): عنوان سفارش + تب‌های چهارگانه ── */}
          <div className="pos-sidebar-top">
            <div className="pos-sidebar-title-row">
              <div className="pos-order-badge-group">
                <h2>
                  {trackingCode ? (
                    <>
                      سفارش <span dir="ltr" data-latin-digits="true">#{trackingCode}</span>
                    </>
                  ) : (
                    'سفارش جدید'
                  )}
                </h2>
                {orderId ? (
                  <button
                    type="button"
                    className="pos-new-order-chip"
                    onClick={resetCart}
                    title="شروع سفارش جدید"
                  >
                    + جدید
                  </button>
                ) : null}
              </div>
              <Tip k="pos.side_panels" />
            </div>

            <div className="pos-panel-toggle" role="tablist" aria-label="پنل‌های کنار سبد">
              <button
                type="button"
                role="tab"
                aria-selected={sidePanel === 'cart'}
                className={sidePanel === 'cart' ? 'active' : ''}
                onClick={() => setSidePanel('cart')}
              >
                <span>سبد</span>
                {totalItemsCount > 0 ? (
                  <em className="pos-tab-badge">{toPersianNumber(totalItemsCount)}</em>
                ) : null}
              </button>
              <button
                type="button"
                role="tab"
                aria-selected={sidePanel === 'tables'}
                className={sidePanel === 'tables' ? 'active' : ''}
                onClick={() => setSidePanel('tables')}
              >
                <span>میزها</span>
                {selectedTable ? (
                  <em className="pos-tab-badge pos-tab-badge--gold">{selectedTable.name}</em>
                ) : null}
              </button>
              <button
                type="button"
                role="tab"
                aria-selected={sidePanel === 'held'}
                className={sidePanel === 'held' ? 'active' : ''}
                onClick={() => setSidePanel('held')}
              >
                <span>نگه‌داشته</span>
                {heldOrders.length > 0 ? (
                  <em className="pos-tab-badge">{toPersianNumber(heldOrders.length)}</em>
                ) : null}
              </button>
              <button
                type="button"
                role="tab"
                aria-selected={sidePanel === 'recent'}
                className={sidePanel === 'recent' ? 'active' : ''}
                onClick={() => setSidePanel('recent')}
              >
                <span>اخیر</span>
              </button>
            </div>
          </div>

          {/* ── ناحیه ۲ (میانی کاملاً اسکرول‌پذیر): هرگز فشرده یا بریده نمی‌شود ── */}
          <div className="pos-sidebar-body">
            {sidePanel === 'cart' ? (
              <>
                {amendingPaidOrder ? (
                  <div className="pos-amend-banner" role="status" aria-live="polite">
                    <div className="pos-amend-banner-info">
                      <strong>
                        ✎ در حال تغییر سفارش پرداخت‌شده{' '}
                        <span dir="ltr">#{amendingPaidOrder.trackingCode}</span>
                      </strong>
                      <small>
                        مبلغ پرداخت‌شده قبلی: {formatPrice(amendingPaidOrder.previousTotalAmount)} تومان
                        {amendPreservedBurned > 0
                          ? ` · تخفیف امتیاز/اشتراک محفوظ: ${formatPrice(amendPreservedBurned)} ت`
                          : ''}
                      </small>
                    </div>
                    <button
                      type="button"
                      className="pos-amend-cancel-btn"
                      onClick={resetCart}
                      disabled={submitting}
                    >
                      انصراف
                    </button>
                  </div>
                ) : null}

                {/* مشخصات فشرده و تمیز سفارش */}
                <div className="pos-meta-card">
                  <div className="pos-service-toggle" role="group" aria-label="نوع سرو">
                    <button
                      type="button"
                      className={serviceType === 'DineIn' ? 'active' : ''}
                      aria-pressed={serviceType === 'DineIn'}
                      onClick={() => setServiceType('DineIn')}
                    >
                      🍽️ داخل سالن
                    </button>
                    <button
                      type="button"
                      className={serviceType === 'TakeAway' ? 'active' : ''}
                      aria-pressed={serviceType === 'TakeAway'}
                      onClick={() => setServiceType('TakeAway')}
                    >
                      🛍️ بیرون‌بر
                    </button>
                  </div>

                  <div className="pos-customer-fields-wrap">
                    <div className="pos-compact-fields">
                      <input
                        id="pos-customer-phone-input"
                        type="tel"
                        className="pos-meta-input pos-meta-input--phone"
                        placeholder="شماره موبایل مشتری..."
                        value={customerPhone}
                        onFocus={() => {
                          setCustomerSearchMode('phone')
                          setCustomerSearchOpen(true)
                        }}
                        onBlur={() => {
                          window.setTimeout(() => setCustomerSearchOpen(false), 160)
                        }}
                        onChange={(event) => {
                          setCustomerSearchMode('phone')
                          setCustomerSearchOpen(true)
                          setCustomerPhone(event.target.value)
                        }}
                      />
                      <input
                        id="pos-customer-name-input"
                        type="text"
                        className="pos-meta-input"
                        placeholder="نام مشتری..."
                        value={customerName}
                        onFocus={() => {
                          setCustomerSearchMode('name')
                          setCustomerSearchOpen(true)
                        }}
                        onBlur={() => {
                          window.setTimeout(() => setCustomerSearchOpen(false), 160)
                        }}
                        onChange={(event) => {
                          setCustomerSearchMode('name')
                          setCustomerSearchOpen(true)
                          setCustomerName(event.target.value)
                        }}
                      />
                    </div>

                    {customerSearchOpen && (customerSearchLoading || customerSearchResults.length > 0) ? (
                      <div className="pos-customer-suggest" role="listbox" aria-label="نتایج جستجوی مشتری">
                        {customerSearchLoading ? (
                          <div className="pos-customer-suggest-empty">در حال جستجوی مشتریان قبلی...</div>
                        ) : (
                          customerSearchResults.map((customer) => (
                            <button
                              key={customer.id}
                              type="button"
                              className="pos-customer-suggest-item"
                              onMouseDown={(event) => {
                                event.preventDefault()
                                handleSelectSearchedCustomer(customer)
                              }}
                            >
                              <div>
                                <div className="pos-customer-suggest-name">
                                  {customer.persianName || 'مشتری بدون نام'}
                                </div>
                                {customer.membershipTierName ? (
                                  <div className="pos-customer-suggest-meta">
                                    🏅 {customer.membershipTierName}
                                  </div>
                                ) : null}
                              </div>
                              <span className="pos-customer-suggest-phone" dir="ltr">
                                {customer.phoneNumber}
                              </span>
                            </button>
                          ))
                        )}
                      </div>
                    ) : null}
                  </div>

                  {customerLookupLoading ? (
                    <div className="pos-customer-club-banner pos-customer-club-banner--loading">
                      <span>در حال بررسی شماره در باشگاه مشتریان...</span>
                    </div>
                  ) : customerLookup?.normalizedPhone ? (
                    customerLookup.exists ? (
                      <div className="pos-customer-club-banner pos-customer-club-banner--member">
                        <div className="pos-club-banner-top">
                          <strong>
                            👤 {customerLookup.persianName || customerLookup.normalizedPhone}
                            <em className="pos-club-member-tag">عضو باشگاه</em>
                          </strong>
                          {customerLookup.paidOrdersCount > 0 ? (
                            <small>{toPersianNumber(customerLookup.paidOrdersCount)} خرید قبلی</small>
                          ) : null}
                        </div>
                        {customerLookup.totalDebtAmount > 0 ? (
                          <div className="pos-customer-debt-alert" role="alert" aria-live="assertive">
                            <div className="pos-debt-alert-head">
                              <strong>
                                🚨 بدهی پرداخت‌نشده: {formatPrice(customerLookup.totalDebtAmount)} تومان
                              </strong>
                              <small>{toPersianNumber(customerLookup.unpaidOrdersCount)} سفارش</small>
                            </div>
                            <ul className="pos-debt-order-list">
                              {(customerLookup.unpaidOrders ?? []).map((ord) => {
                                const isAttached = attachedDebts.some((d) => d.orderId === ord.orderId)
                                const isCurrent = ord.orderId === orderId
                                return (
                                  <li key={ord.orderId} className={`pos-debt-order-row ${isAttached ? 'is-attached' : ''}`}>
                                    <div className="pos-debt-order-info">
                                      <span className="pos-debt-order-code" dir="ltr">#{ord.trackingCode}</span>
                                      <span className="pos-debt-order-amt">
                                        {formatPrice(ord.remainingAmount)} ت
                                      </span>
                                      {ord.itemsSummary ? (
                                        <small className="pos-debt-order-items">{ord.itemsSummary}</small>
                                      ) : null}
                                      <small className="pos-debt-order-meta">
                                        {ord.status === 'PartiallyPaid'
                                          ? 'پرداخت جزئی'
                                          : ord.status === 'Held'
                                            ? 'نگه‌داشته'
                                            : 'منتظر پرداخت'}
                                        {' · '}
                                        {formatDateTime(ord.createdAt)}
                                      </small>
                                    </div>
                                    <div className="pos-debt-actions">
                                      {!isCurrent ? (
                                        <button
                                          type="button"
                                          className={`pos-debt-attach-btn ${isAttached ? 'is-attached' : ''}`}
                                          onClick={() => toggleAttachDebt(ord)}
                                          title="اضافه کردن مبلغ این بدهی به سفارش فعلی و تسویه یکجا"
                                        >
                                          {isAttached ? '✓ افزوده شد' : '+ با سفارش فعلی'}
                                        </button>
                                      ) : null}
                                      <button
                                        type="button"
                                        className="pos-debt-settle-btn"
                                        onClick={() => loadOrder(ord.orderId)}
                                        title="باز کردن خود این سفارش برای تسویه مستقل"
                                      >
                                        پرداخت مستقل
                                      </button>
                                    </div>
                                  </li>
                                )
                              })}
                            </ul>
                          </div>
                        ) : null}
                        {customerLookup.note ? (
                          <div className="pos-customer-note" role="note" aria-live="polite">
                            ⚠️ {customerLookup.note}
                          </div>
                        ) : null}
                        {canEditCustomerNote ? (
                          customerNoteEditing ? (
                            <form
                              className="pos-customer-note-editor"
                              onSubmit={(event) => {
                                event.preventDefault()
                                saveCustomerNote()
                              }}
                            >
                              <input
                                type="text"
                                aria-label="هشدار مشتری"
                                value={customerNoteDraft}
                                maxLength={500}
                                placeholder="هشدار مشتری برای مراجعه بعدی... (خالی = حذف)"
                                onChange={(event) => setCustomerNoteDraft(event.target.value)}
                                autoFocus
                              />
                              <button type="submit" disabled={customerNoteSaving}>
                                {customerNoteSaving ? '...' : 'ذخیره'}
                              </button>
                              <button
                                type="button"
                                className="pos-customer-note-cancel"
                                disabled={customerNoteSaving}
                                onClick={() => {
                                  setCustomerNoteDraft(customerLookup.note ?? '')
                                  setCustomerNoteEditing(false)
                                }}
                              >
                                انصراف
                              </button>
                            </form>
                          ) : (
                            <button
                              type="button"
                              className="pos-customer-note-edit-btn"
                              onClick={() => {
                                setCustomerNoteDraft(customerLookup.note ?? '')
                                setCustomerNoteEditing(true)
                              }}
                            >
                              {customerLookup.note ? '✎ ویرایش هشدار مشتری' : '＋ ثبت هشدار مشتری'}
                            </button>
                          )
                        ) : null}
                        <div className="pos-club-chips">
                          {customerLookup.membershipTierName ? (
                            canOverrideAutoDiscounts && customerLookup.membershipTierDiscountPercent > 0 ? (
                              <button
                                type="button"
                                className={`pos-club-chip pos-club-chip--action ${
                                  effectiveExcludedAutoDiscounts.includes('tier') ? 'is-excluded' : ''
                                }`}
                                onClick={() => toggleExcludeAutoDiscount('tier')}
                                title={
                                  effectiveExcludedAutoDiscounts.includes('tier')
                                    ? 'کلیک برای بازگرداندن تخفیف سطح عضویت'
                                    : 'کلیک برای حذف تخفیف خودکار سطح عضویت در این سفارش'
                                }
                              >
                                🏅 {customerLookup.membershipTierName} (
                                {toPersianNumber(customerLookup.membershipTierDiscountPercent)}٪)
                                {effectiveExcludedAutoDiscounts.includes('tier') ? ' · حذف‌شده ↺' : ' ×'}
                              </button>
                            ) : (
                              <span className="pos-club-chip">
                                🏅 {customerLookup.membershipTierName}
                                {customerLookup.membershipTierDiscountPercent > 0
                                  ? ` (${toPersianNumber(customerLookup.membershipTierDiscountPercent)}٪)`
                                  : ''}
                              </span>
                            )
                          ) : null}
                          {customerLookup.activeGroupName ? (
                            canOverrideAutoDiscounts && customerLookup.activeGroupDiscountPercent > 0 ? (
                              <button
                                type="button"
                                className={`pos-club-chip pos-club-chip--action ${
                                  effectiveExcludedAutoDiscounts.includes('group') ? 'is-excluded' : ''
                                }`}
                                onClick={() => toggleExcludeAutoDiscount('group')}
                                title={
                                  effectiveExcludedAutoDiscounts.includes('group')
                                    ? 'کلیک برای بازگرداندن تخفیف گروه مشتری'
                                    : 'کلیک برای حذف تخفیف خودکار گروه مشتری در این سفارش'
                                }
                              >
                                👥 {customerLookup.activeGroupName} (
                                {toPersianNumber(customerLookup.activeGroupDiscountPercent)}٪)
                                {effectiveExcludedAutoDiscounts.includes('group') ? ' · حذف‌شده ↺' : ' ×'}
                              </button>
                            ) : (
                              <span className="pos-club-chip">
                                👥 {customerLookup.activeGroupName}
                                {customerLookup.activeGroupDiscountPercent > 0
                                  ? ` (${toPersianNumber(customerLookup.activeGroupDiscountPercent)}٪)`
                                  : ''}
                              </span>
                            )
                          ) : null}
                          {customerLookup.isBirthdayDiscountActive ? (
                            canOverrideAutoDiscounts ? (
                              <button
                                type="button"
                                className={`pos-club-chip pos-club-chip--highlight pos-club-chip--action ${
                                  effectiveExcludedAutoDiscounts.includes('birthday') ? 'is-excluded' : ''
                                }`}
                                onClick={() => toggleExcludeAutoDiscount('birthday')}
                                title={
                                  effectiveExcludedAutoDiscounts.includes('birthday')
                                    ? 'کلیک برای بازگرداندن هدیه تولد'
                                    : 'کلیک برای حذف تخفیف خودکار تولد در این سفارش'
                                }
                              >
                                🎂 هدیه تولد ({toPersianNumber(customerLookup.birthdayDiscountPercent)}٪)
                                {effectiveExcludedAutoDiscounts.includes('birthday') ? ' · حذف‌شده ↺' : ' ×'}
                              </button>
                            ) : (
                              <span className="pos-club-chip pos-club-chip--highlight">
                                🎂 هدیه تولد ({toPersianNumber(customerLookup.birthdayDiscountPercent)}٪)
                              </span>
                            )
                          ) : null}
                          {customerLookup.hasActiveStampReward ? (
                            canOverrideAutoDiscounts ? (
                              <button
                                type="button"
                                className={`pos-club-chip pos-club-chip--highlight pos-club-chip--action ${
                                  effectiveExcludedAutoDiscounts.includes('stamp') ? 'is-excluded' : ''
                                }`}
                                onClick={() => toggleExcludeAutoDiscount('stamp')}
                                title={
                                  effectiveExcludedAutoDiscounts.includes('stamp')
                                    ? 'کلیک برای بازگرداندن پاداش کارت وفاداری'
                                    : 'کلیک برای حذف پاداش خودکار کارت وفاداری در این سفارش (پاداش مشتری محفوظ می‌ماند)'
                                }
                              >
                                🎫 پاداش کارت وفاداری ({toPersianNumber(customerLookup.stampRewardPercent)}٪)
                                {effectiveExcludedAutoDiscounts.includes('stamp') ? ' · حذف‌شده ↺' : ' ×'}
                              </button>
                            ) : (
                              <span className="pos-club-chip pos-club-chip--highlight">
                                🎫 پاداش کارت وفاداری ({toPersianNumber(customerLookup.stampRewardPercent)}٪)
                              </span>
                            )
                          ) : null}
                          {customerLookup.loyaltyEnabled && customerLookup.loyaltyPoints > 0 ? (
                            <button
                              type="button"
                              className={`pos-club-chip pos-club-chip--action ${redeemLoyaltyPoints ? 'is-active' : ''}`}
                              onClick={() => setRedeemLoyaltyPoints((prev) => !prev)}
                              title="کلیک برای مصرف امتیاز در این سفارش"
                            >
                              ⭐ امتیاز: {formatPrice(Math.floor(customerLookup.loyaltyPoints))}
                              {customerLookup.loyaltyRedeemTomanPerPoint > 0
                                ? redeemLoyaltyPoints
                                  ? ' · در حال کسر ✓'
                                  : ' · مصرف امتیاز'
                                : ''}
                            </button>
                          ) : null}
                          {customerLookup.subscriptionRemainingUnits > 0 ? (
                            <button
                              type="button"
                              className={`pos-club-chip pos-club-chip--action ${useSubscription ? 'is-active' : ''}`}
                              onClick={() => setUseSubscription((prev) => !prev)}
                            >
                              ☕ اشتراک: {toPersianNumber(customerLookup.subscriptionRemainingUnits)} واحد
                              {useSubscription ? ' ✓' : ''}
                            </button>
                          ) : null}
                          {customerLookup.walletEnabled && customerLookup.walletBalance > 0 ? (
                            <span className="pos-club-chip">
                              👛 کیف پول: {formatPrice(customerLookup.walletBalance)} ت
                            </span>
                          ) : null}
                        </div>
                      </div>
                    ) : (
                      <div className="pos-customer-club-banner pos-customer-club-banner--new">
                        <span>
                          ✨ مخاطب جدید — با ثبت سفارش خودکار به <strong>مشتریان</strong> و{' '}
                          <strong>مخاطبین پیامک</strong> اضافه می‌شود.
                        </span>
                        {customerLookup.note ? (
                          <div className="pos-customer-note" role="note" aria-live="polite">
                            ⚠️ {customerLookup.note}
                          </div>
                        ) : null}
                        {canEditCustomerNote ? (
                          customerNoteEditing ? (
                            <form
                              className="pos-customer-note-editor"
                              onSubmit={(event) => {
                                event.preventDefault()
                                saveCustomerNote()
                              }}
                            >
                              <input
                                type="text"
                                aria-label="هشدار مشتری"
                                value={customerNoteDraft}
                                maxLength={500}
                                placeholder="هشدار مشتری برای مراجعه بعدی..."
                                onChange={(event) => setCustomerNoteDraft(event.target.value)}
                                autoFocus
                              />
                              <button type="submit" disabled={customerNoteSaving}>
                                {customerNoteSaving ? '...' : 'ذخیره'}
                              </button>
                              <button
                                type="button"
                                className="pos-customer-note-cancel"
                                disabled={customerNoteSaving}
                                onClick={() => {
                                  setCustomerNoteDraft(customerLookup.note ?? '')
                                  setCustomerNoteEditing(false)
                                }}
                              >
                                انصراف
                              </button>
                            </form>
                          ) : (
                            <button
                              type="button"
                              className="pos-customer-note-edit-btn"
                              onClick={() => {
                                setCustomerNoteDraft(customerLookup.note ?? '')
                                setCustomerNoteEditing(true)
                              }}
                            >
                              {customerLookup.note ? '✎ ویرایش هشدار مشتری' : '＋ ثبت هشدار مشتری'}
                            </button>
                          )
                        ) : null}
                        {customerLookup.totalDebtAmount > 0 ? (
                          <div className="pos-customer-debt-alert" role="alert" aria-live="assertive">
                            <div className="pos-debt-alert-head">
                              <strong>
                                🚨 بدهی پرداخت‌نشده: {formatPrice(customerLookup.totalDebtAmount)} تومان
                              </strong>
                              <small>{toPersianNumber(customerLookup.unpaidOrdersCount)} سفارش</small>
                            </div>
                            <ul className="pos-debt-order-list">
                              {(customerLookup.unpaidOrders ?? []).map((ord) => {
                                const isAttached = attachedDebts.some((d) => d.orderId === ord.orderId)
                                const isCurrent = ord.orderId === orderId
                                return (
                                  <li key={ord.orderId} className={`pos-debt-order-row ${isAttached ? 'is-attached' : ''}`}>
                                    <div className="pos-debt-order-info">
                                      <span className="pos-debt-order-code" dir="ltr">#{ord.trackingCode}</span>
                                      <span className="pos-debt-order-amt">
                                        {formatPrice(ord.remainingAmount)} ت
                                      </span>
                                      {ord.itemsSummary ? (
                                        <small className="pos-debt-order-items">{ord.itemsSummary}</small>
                                      ) : null}
                                      <small className="pos-debt-order-meta">
                                        {ord.status === 'PartiallyPaid'
                                          ? 'پرداخت جزئی'
                                          : ord.status === 'Held'
                                            ? 'نگه‌داشته'
                                            : 'منتظر پرداخت'}
                                        {' · '}
                                        {formatDateTime(ord.createdAt)}
                                      </small>
                                    </div>
                                    <div className="pos-debt-actions">
                                      {!isCurrent ? (
                                        <button
                                          type="button"
                                          className={`pos-debt-attach-btn ${isAttached ? 'is-attached' : ''}`}
                                          onClick={() => toggleAttachDebt(ord)}
                                          title="اضافه کردن مبلغ این بدهی به سفارش فعلی و تسویه یکجا"
                                        >
                                          {isAttached ? '✓ افزوده شد' : '+ با سفارش فعلی'}
                                        </button>
                                      ) : null}
                                      <button
                                        type="button"
                                        className="pos-debt-settle-btn"
                                        onClick={() => loadOrder(ord.orderId)}
                                        title="باز کردن خود این سفارش برای تسویه مستقل"
                                      >
                                        پرداخت مستقل
                                      </button>
                                    </div>
                                  </li>
                                )
                              })}
                            </ul>
                          </div>
                        ) : null}
                      </div>
                    )
                  ) : null}

                  {serviceType === 'DineIn' ? (
                    <button
                      type="button"
                      className={`pos-table-picker-btn ${selectedTable ? 'has-table' : ''}`}
                      onClick={() => setSidePanel('tables')}
                    >
                      <span>{selectedTable ? `میز انتخاب‌شده: ${selectedTable.name}` : '🪑 انتخاب میز سالن از نقشه...'}</span>
                      {selectedTable ? (
                        <small
                          onClick={(event) => {
                            event.stopPropagation()
                            setSalonTableId(null)
                          }}
                          title="حذف میز"
                        >
                          ✕
                        </small>
                      ) : (
                        <small>▾</small>
                      )}
                    </button>
                  ) : null}

                  {serviceType === 'TakeAway' && (deliveryOptions ?? []).length > 0 ? (
                    <select
                      className="pos-delivery-select"
                      value={deliveryMethodId}
                      onChange={(event) => setDeliveryMethodId(event.target.value)}
                    >
                      <option value="">تحویل حضوری / بدون پیک (بدون هزینه)</option>
                      {deliveryOptions.map((option) => (
                        <option key={option.id} value={option.id}>
                          {option.persianName}
                          {Number(option.deliveryFee) > 0 ? ` (+${formatPrice(option.deliveryFee)} ت)` : ''}
                        </option>
                      ))}
                    </select>
                  ) : null}

                  <PosSmartPackagingPanel
                    token={session?.token}
                    serviceType={serviceType}
                    cart={cart}
                    lines={smartPackagingLines}
                    onLinesChange={setSmartPackagingLines}
                    onSummaryChange={setSmartPackagingSummary}
                    isOpen={packagingOpen}
                    onToggleOpen={() => setPackagingOpen((v) => !v)}
                    canEdit={canSubmit}
                  />

                  {/* کشوی جمع‌شوندهٔ یادداشت کلی و گزینه‌های ویژه (فضای اقلام سفارش را آزاد نگه می‌دارد) */}
                  <div className={`pos-extras-accordion ${orderExtrasOpen ? 'is-open' : ''}`}>
                    <button
                      type="button"
                      className="pos-extras-toggle"
                      aria-expanded={orderExtrasOpen}
                      onClick={() => setOrderExtrasOpen((open) => !open)}
                    >
                      <span className="pos-extras-toggle-label">
                        <span>یادداشت و گزینه‌های ویژه</span>
                        <span className="pos-extras-summary-badges">
                          {orderNote.trim() ? <em className="pos-mini-badge">یادداشت</em> : null}
                          {discountCode.trim() ? <em className="pos-mini-badge">کد تخفیف</em> : null}
                          {personalCup ? <em className="pos-mini-badge">لیوان شخصی</em> : null}
                          {useSubscription ? <em className="pos-mini-badge">اشتراک</em> : null}
                          {splitBill.isSplitBill ? (
                            <em className="pos-mini-badge">تقسیم {toPersianNumber(splitBill.guestCount)} نفر</em>
                          ) : null}
                        </span>
                      </span>
                      <small>{orderExtrasOpen ? 'بستن ▴' : 'باز کردن ▾'}</small>
                    </button>

                    {orderExtrasOpen ? (
                      <div className="pos-extras-body">
                        <input
                          type="text"
                          className="pos-meta-input"
                          placeholder="یادداشت کلی سفارش (چاپ روی فیش آشپزخانه)..."
                          value={orderNote}
                          onChange={(event) => setOrderNote(event.target.value)}
                        />
                        {orderKind === 'Standard' ? (
                          <div style={{ display: 'flex', flexDirection: 'column', gap: '0.35rem' }}>
                            <div style={{ display: 'flex', gap: '0.4rem', alignItems: 'center' }}>
                              <input
                                type="text"
                                dir="ltr"
                                className="pos-meta-input ltr-input"
                                style={{ flex: 1 }}
                                placeholder="کد معرف / تخفیف (مثلاً ALI15)..."
                                value={discountCode}
                                onChange={(event) => {
                                  setDiscountCode(event.target.value)
                                  setAffiliatePreview(null)
                                  setAffiliatePreviewError('')
                                }}
                              />
                              <button
                                type="button"
                                className="ghost-button"
                                style={{ whiteSpace: 'nowrap', padding: '0.4rem 0.65rem', fontSize: '0.78rem' }}
                                disabled={!discountCode.trim() || affiliatePreviewBusy}
                                onClick={async () => {
                                  if (!discountCode.trim() || !session?.token) return
                                  setAffiliatePreviewBusy(true)
                                  setAffiliatePreviewError('')
                                  try {
                                    const params = new URLSearchParams({
                                      code: discountCode.trim(),
                                      subtotal: String(cartTotals.itemsTotal || 0),
                                    })
                                    if (customerLookup?.customerId) {
                                      params.set('customerId', customerLookup.customerId)
                                    }
                                    const res = await apiRequest(`/admin/pos/affiliate-coupon?${params.toString()}`, {
                                      token: session.token,
                                    })
                                    setAffiliatePreview(res)
                                  } catch (err) {
                                    setAffiliatePreview(null)
                                    setAffiliatePreviewError(err.message || 'کد معرف یافت نشد (اگر کد تخفیف معمولی است هنگام ثبت اعمال می‌شود).')
                                  } finally {
                                    setAffiliatePreviewBusy(false)
                                  }
                                }}
                              >
                                {affiliatePreviewBusy ? '...' : 'بررسی معرف'}
                              </button>
                            </div>
                            {affiliatePreview ? (
                              <div
                                style={{
                                  display: 'flex',
                                  flexDirection: 'column',
                                  gap: '0.2rem',
                                  padding: '0.45rem 0.65rem',
                                  borderRadius: '8px',
                                  background: 'var(--ok-soft, rgba(16,185,129,0.1))',
                                  border: '1px solid rgba(16,185,129,0.3)',
                                  fontSize: '0.76rem',
                                }}
                              >
                                <strong style={{ color: 'var(--ok, #059669)' }}>
                                  ✓ کد معرف {affiliatePreview.code} ({affiliatePreview.affiliateName})
                                </strong>
                                <span>
                                  • تخفیف مشتری (کسر از فاکتور):{' '}
                                  <strong>
                                    {affiliateDiscountPreview.discountPercent != null
                                      ? `${toPersianNumber(affiliateDiscountPreview.discountPercent)}٪ — `
                                      : ''}
                                    {toPersianNumber(affiliateDiscountPreview.amount)} تومان
                                  </strong>
                                </span>
                                {affiliateDiscountPreview.commissionPercent > 0 ? (
                                  <span style={{ color: 'var(--muted)' }}>
                                    • پورسانت بازاریاب (واریز به حساب بازاریاب · از فاکتور کسر نمی‌شود):{' '}
                                    <strong>
                                      {toPersianNumber(affiliateDiscountPreview.commissionPercent)}٪ (~
                                      {toPersianNumber(affiliateDiscountPreview.commissionAmount)} تومان)
                                    </strong>
                                  </span>
                                ) : null}
                              </div>
                            ) : null}
                            {affiliatePreviewError ? (
                              <small style={{ color: '#b45309' }}>{affiliatePreviewError}</small>
                            ) : null}
                          </div>
                        ) : null}

                        <div className="pos-options-strip" role="group" aria-label="گزینه‌های ویژه سفارش">
                          <label className={`pos-option-switch-row ${personalCup ? 'is-active' : ''}`}>
                            <span className="pos-option-switch-label">لیوان شخصی</span>
                            <input
                              type="checkbox"
                              checked={Boolean(personalCup)}
                              onChange={(event) => setPersonalCup(event.target.checked)}
                            />
                          </label>

                          <label className={`pos-option-switch-row ${useSubscription ? 'is-active' : ''}`}>
                            <span className="pos-option-switch-label">اشتراک ماهانه</span>
                            <input
                              type="checkbox"
                              checked={Boolean(useSubscription)}
                              onChange={(event) => setUseSubscription(event.target.checked)}
                            />
                          </label>

                          <label className={`pos-option-switch-row ${splitBill.isSplitBill ? 'is-active' : ''}`}>
                            <span className="pos-option-switch-label">تسویه جداگانه</span>
                            <input
                              type="checkbox"
                              checked={Boolean(splitBill.isSplitBill)}
                              onChange={(event) =>
                                setSplitBill((current) => ({ ...current, isSplitBill: event.target.checked }))
                              }
                            />
                          </label>
                        </div>

                        {splitBill.isSplitBill ? (
                          <div className="pos-split-config">
                            <label>
                              <span>تعداد نفرات:</span>
                              <select
                                value={splitBill.guestCount}
                                onChange={(event) =>
                                  setSplitBill((current) => ({
                                    ...current,
                                    guestCount: Number(event.target.value) || 2,
                                  }))
                                }
                              >
                                {[2, 3, 4, 5, 6, 7, 8].map((count) => (
                                  <option key={count} value={count}>
                                    {toPersianNumber(count)} نفر
                                  </option>
                                ))}
                              </select>
                            </label>
                            <label>
                              <span>روش تقسیم:</span>
                              <select
                                value={splitBill.splitBillMode}
                                onChange={(event) =>
                                  setSplitBill((current) => ({
                                    ...current,
                                    splitBillMode: event.target.value,
                                  }))
                                }
                              >
                                <option value="ByItem">بر اساس آیتم</option>
                                <option value="ByPercentage">درصدی / مساوی</option>
                                <option value="ByCustomAmount">مبلغ دلخواه</option>
                              </select>
                            </label>
                          </div>
                        ) : null}
                      </div>
                    ) : null}
                  </div>
                </div>

                {/* لیست اقلام سفارش */}
                <div className="pos-cart-section">
                  <div className="pos-panel-head">
                    <span>
                      اقلام سفارش{' '}
                      {totalItemsCount > 0 ? `(${toPersianNumber(totalItemsCount)} مورد)` : ''}
                    </span>
                    <span className="pos-panel-tips">
                      <Tip k="pos.cart_qty" />
                    </span>
                  </div>

                  {cart.length === 0 ? (
                    <div className="pos-empty-cart">
                      <span className="pos-empty-cart-icon" aria-hidden="true">🧾</span>
                      <p>سبد سفارش خالی است</p>
                      <small>روی محصولات سمت راست کلیک کنید تا به سفارش اضافه شوند.</small>
                    </div>
                  ) : (
                    <div className="pos-cart-items-list">
                      {cart.map((line) => {
                        const showNoteInput =
                          expandedLineNoteKey === line.cartKey || Boolean(line.baristaNote)
                        const menuItem = items.find((entry) => entry.id === line.menuItemId)
                        const canEditOptions = Boolean(
                          menuItem &&
                            (menuItem.variants?.length ||
                              modifiers.length ||
                              menuItem.optionGroups?.length),
                        )
                        const missingRequired = findMissingRequiredOptionGroup(menuItem, line.optionIds)
                        const linePricing = getLinePricingSummary(line)
                        const isLineComp = linePricing.isComplimentary
                        const isPartialComp = linePricing.isPartialComplimentary
                        const originalLineTotal = isLineComp ? linePricing.originalLineTotal : 0
                        return (
                          <div
                            key={line.cartKey}
                            className={`pos-cart-line ${isLineComp ? 'pos-cart-line--complimentary' : ''}`}
                          >
                            <div className="pos-cart-line-top">
                              {line.imageUrl ? (
                                <img src={line.imageUrl} alt="" className="pos-cart-thumb" />
                              ) : (
                                <div className="pos-cart-thumb pos-cart-thumb--placeholder" aria-hidden="true">
                                  ☕
                                </div>
                              )}
                              <div className="pos-cart-line-info">
                                <div className="pos-cart-line-title-row">
                                  <div style={{ display: 'inline-flex', alignItems: 'center', gap: '0.4rem', flexWrap: 'wrap', minWidth: 0 }}>
                                    <h4>{line.name}</h4>
                                    {isLineComp ? (
                                      <span className={`pos-cart-comp-badge ${isPartialComp ? 'pos-cart-comp-badge--partial' : ''}`}>
                                        {isPartialComp
                                          ? `🎁 ${toPersianNumber(linePricing.complimentaryQuantity)} از ${toPersianNumber(line.quantity)} رایگان`
                                          : 'رایگان'}
                                      </span>
                                    ) : null}
                                    {line.menuItemId ? (
                                      <RecipeQuickBadge
                                        title={`مشاهده رسپی ${line.name}`}
                                        onClick={() =>
                                          setRecipePreviewLine({
                                            menuItemId: line.menuItemId,
                                            itemName: line.name,
                                            sizeLabel: line.sizeLabel || '',
                                            quantity: line.quantity || 1,
                                          })
                                        }
                                      />
                                    ) : null}
                                  </div>
                                  <strong className={`pos-cart-line-total ${isLineComp ? 'pos-cart-line-total--free' : ''}`}>
                                    {isLineComp ? (
                                      <>
                                        {originalLineTotal > 0 ? (
                                          <s className="pos-cart-line-orig-price">
                                            {formatPrice(originalLineTotal)}
                                          </s>
                                        ) : null}
                                        <span>
                                          {linePricing.isFullComplimentary
                                            ? '۰'
                                            : formatPrice(linePricing.lineTotal)}{' '}
                                          <small>ت</small>
                                        </span>
                                      </>
                                    ) : (
                                      <>
                                        {formatPrice(linePricing.lineTotal)} <small>ت</small>
                                      </>
                                    )}
                                  </strong>
                                </div>
                                <div className="pos-cart-line-meta">
                                  {line.sizeLabel ? (
                                    <span className="pos-cart-chip">{line.sizeLabel}</span>
                                  ) : null}
                                  {line.options?.map((opt, optIdx) => (
                                    <span key={opt.id || optIdx} className="pos-cart-chip pos-cart-chip--option">
                                      {typeof opt === 'string' ? opt : opt.optionName}
                                    </span>
                                  ))}
                                  {line.modifierLabels?.map((mod) => (
                                    <span key={mod} className="pos-cart-chip pos-cart-chip--mod">
                                      {mod}
                                    </span>
                                  ))}
                                  <small className="pos-cart-unit-price">
                                    {isPartialComp
                                      ? `${toPersianNumber(linePricing.billableQuantity)} حساب شده × ${formatPrice(linePricing.baseUnitPrice)} · ${toPersianNumber(linePricing.complimentaryQuantity)} رایگان (−${formatPrice(linePricing.complimentarySavings)})`
                                      : isLineComp
                                        ? `رایگان${linePricing.baseUnitPrice > 0 ? ` (اصلی: ${formatPrice(linePricing.baseUnitPrice)})` : ''}`
                                        : `واحد: ${formatPrice(linePricing.baseUnitPrice)}`}
                                  </small>
                                </div>
                              </div>
                            </div>

                            <div className="pos-cart-line-bottom">
                              <div className="pos-qty-stepper">
                                <button
                                  type="button"
                                  className="pos-qty-button"
                                  onClick={() => updateLineQuantity(line.cartKey, -1)}
                                  aria-label="کاهش تعداد"
                                >
                                  −
                                </button>
                                <span>{toPersianNumber(line.quantity)}</span>
                                <button
                                  type="button"
                                  className="pos-qty-button"
                                  onClick={() => updateLineQuantity(line.cartKey, 1)}
                                  aria-label="افزایش تعداد"
                                >
                                  +
                                </button>
                              </div>

                              <div className="pos-cart-line-tools">
                                {orderKind === 'Standard' ? (
                                  <button
                                    type="button"
                                    className={`pos-note-toggle-btn pos-comp-toggle-btn ${isLineComp ? 'active' : ''}`}
                                    onClick={() => toggleLineComplimentary(line.cartKey)}
                                    title={isLineComp ? 'بازگرداندن قیمت عادی کل آیتم' : 'رایگان کردن یک یا چند عدد از این آیتم برای مشتری'}
                                  >
                                    {isPartialComp
                                      ? `✓ ${toPersianNumber(linePricing.complimentaryQuantity)}/${toPersianNumber(line.quantity)} رایگان`
                                      : isLineComp
                                        ? '✓ رایگان'
                                        : '🎁 رایگان'}
                                  </button>
                                ) : null}
                                {canEditOptions ? (
                                  <button
                                    type="button"
                                    className={`pos-note-toggle-btn ${missingRequired ? 'pos-edit-options-btn--missing' : ''}`}
                                    onClick={() => setProductModal({ item: menuItem, initialLine: line })}
                                  >
                                    {missingRequired
                                      ? `⚠ انتخاب «${missingRequired.group.persianName}»`
                                      : '⚙ گزینه‌ها'}
                                  </button>
                                ) : null}
                                <button
                                  type="button"
                                  className={`pos-note-toggle-btn ${showNoteInput ? 'active' : ''}`}
                                  onClick={() =>
                                    setExpandedLineNoteKey((current) =>
                                      current === line.cartKey ? null : line.cartKey,
                                    )
                                  }
                                >
                                  ✎ توضیح
                                </button>
                                <button
                                  type="button"
                                  className="pos-line-remove-btn"
                                  onClick={() => removeLine(line.cartKey)}
                                  title="حذف آیتم از سبد"
                                  aria-label={`حذف ${line.name}`}
                                >
                                  حذف
                                </button>
                              </div>
                            </div>

                            {isLineComp ? (
                              <div className="pos-line-comp-box">
                                {line.quantity > 1 ? (
                                  <div className="pos-line-comp-qty-row">
                                    <span className="pos-line-comp-qty-label">تعداد رایگان:</span>
                                    <div className="pos-comp-qty-stepper">
                                      <button
                                        type="button"
                                        className="pos-comp-qty-btn"
                                        onClick={() =>
                                          updateLineComplimentaryQuantity(
                                            line.cartKey,
                                            linePricing.complimentaryQuantity - 1,
                                          )
                                        }
                                        aria-label="کاهش تعداد رایگان"
                                      >
                                        −
                                      </button>
                                      <span className="pos-comp-qty-val">
                                        <strong>{toPersianNumber(linePricing.complimentaryQuantity)}</strong>
                                        <small> از {toPersianNumber(line.quantity)}</small>
                                      </span>
                                      <button
                                        type="button"
                                        className="pos-comp-qty-btn"
                                        disabled={linePricing.complimentaryQuantity >= line.quantity}
                                        onClick={() =>
                                          updateLineComplimentaryQuantity(
                                            line.cartKey,
                                            linePricing.complimentaryQuantity + 1,
                                          )
                                        }
                                        aria-label="افزایش تعداد رایگان"
                                      >
                                        +
                                      </button>
                                    </div>
                                    <button
                                      type="button"
                                      className="pos-line-comp-quick-btn"
                                      onClick={() =>
                                        updateLineComplimentaryQuantity(
                                          line.cartKey,
                                          linePricing.isFullComplimentary ? 1 : line.quantity,
                                        )
                                      }
                                    >
                                      {linePricing.isFullComplimentary
                                        ? 'فقط ۱ عدد'
                                        : `همه (${toPersianNumber(line.quantity)})`}
                                    </button>
                                    {linePricing.complimentarySavings > 0 ? (
                                      <span className="pos-line-comp-savings">
                                        −{formatPrice(linePricing.complimentarySavings)} ت
                                      </span>
                                    ) : null}
                                  </div>
                                ) : null}
                                <input
                                  type="text"
                                  maxLength={250}
                                  className="pos-line-comp-input"
                                  placeholder="دلیل رایگان شدن آیتم (اختیاری) — در فیش و تاریخچه ثبت می‌شود..."
                                  value={line.complimentaryReason ?? ''}
                                  onChange={(event) =>
                                    updateLineComplimentaryReason(line.cartKey, event.target.value)
                                  }
                                />
                                <div className="pos-line-comp-presets">
                                  {['مهمان مجموعه', 'جبران خطا / تاخیر', 'هدیه مشتری', 'تست / سمپل'].map(
                                    (preset) => (
                                      <button
                                        key={preset}
                                        type="button"
                                        className={`pos-line-comp-preset ${line.complimentaryReason === preset ? 'active' : ''}`}
                                        onClick={() =>
                                          updateLineComplimentaryReason(
                                            line.cartKey,
                                            line.complimentaryReason === preset ? '' : preset,
                                          )
                                        }
                                      >
                                        {preset}
                                      </button>
                                    ),
                                  )}
                                </div>
                              </div>
                            ) : null}

                            {showNoteInput ? (
                              <input
                                type="text"
                                className="pos-line-note-input"
                                placeholder="توضیح باریستا برای این آیتم..."
                                value={line.baristaNote ?? ''}
                                onChange={(event) => updateLineNote(line.cartKey, event.target.value)}
                              />
                            ) : null}
                          </div>
                        )
                      })}
                    </div>
                  )}
                </div>

                {/* تنظیمات تسویه: نوع ثبت سفارش + خارج از حسابداری + تخفیف دلخواه (داخل بخش اسکرول‌پذیر) */}
                <div className="pos-checkout-options">
                  <div className="pos-order-kind-panel">
                    <div className="pos-order-kind-pills" role="group" aria-label="نوع ثبت سفارش">
                      <button
                        type="button"
                        className={`pos-kind-pill ${orderKind === 'Standard' ? 'active' : ''}`}
                        onClick={() => setOrderKind('Standard')}
                      >
                        💳 فروش عادی
                      </button>
                      {canUseComplimentary ? (
                        <>
                          <button
                            type="button"
                            className={`pos-kind-pill pos-kind-pill--internal ${orderKind === 'InternalUse' ? 'active' : ''}`}
                            onClick={() => setOrderKind('InternalUse')}
                          >
                            ☕ مصرف داخلی
                          </button>
                          <button
                            type="button"
                            className={`pos-kind-pill pos-kind-pill--complimentary ${orderKind === 'Complimentary' ? 'active' : ''}`}
                            onClick={() => setOrderKind('Complimentary')}
                          >
                            🎁 مهمان / آشنا
                          </button>
                        </>
                      ) : null}
                    </div>
                    {canUseComplimentary && orderKind !== 'Standard' ? (
                      <input
                        type="text"
                        className="pos-kind-reason-input"
                        placeholder={
                          orderKind === 'InternalUse'
                            ? 'بابت / علت مصرف داخلی (مثلاً پرسنل شیفت صبح، تست کیفیت...)'
                            : 'بابت / نام مهمان یا آشنا (مثلاً مهمان مدیریت...)'
                        }
                        value={complimentaryReason}
                        onChange={(event) => setComplimentaryReason(event.target.value)}
                      />
                    ) : null}
                    {canExcludeFromAccounting ? (
                      <label className="pos-exclude-accounting-toggle">
                        <input
                          type="checkbox"
                          checked={excludeFromAccounting}
                          onChange={(event) => setExcludeFromAccounting(event.target.checked)}
                        />
                        <span>خارج از حسابداری ثبت شود</span>
                      </label>
                    ) : null}
                  </div>

                  {canApplyManualDiscount && orderKind === 'Standard' ? (
                    <div className={`pos-manual-discount-box ${manualDiscountPreview.amount > 0 ? 'is-active' : ''}`}>
                      <div className="pos-manual-discount-head">
                        <button
                          type="button"
                          className="pos-manual-discount-toggle"
                          onClick={() => setManualDiscountOpen((open) => !open)}
                        >
                          <span>🏷 تخفیف دلخواه در لحظه</span>
                          {manualDiscountPreview.amount > 0 ? (
                            <strong className="pos-manual-discount-badge">
                              −{formatPrice(manualDiscountPreview.amount)} ت
                              {manualDiscountType === 'Percent' && manualDiscountPreview.value > 0
                                ? ` (${toPersianNumber(manualDiscountPreview.value)}٪)`
                                : ''}
                            </strong>
                          ) : (
                            <small>{manualDiscountOpen ? 'بستن ▴' : 'افزودن ▾'}</small>
                          )}
                        </button>
                        {manualDiscountPreview.amount > 0 ? (
                          <button
                            type="button"
                            className="pos-manual-discount-clear"
                            title="حذف تخفیف دلخواه"
                            onClick={() => {
                              setManualDiscountValue('')
                              setManualDiscountReason('')
    setManualExtraOpen(false)
    setManualExtraAmount('')
    setManualExtraReason('')
                              setManualDiscountOpen(false)
                            }}
                          >
                            حذف
                          </button>
                        ) : null}
                      </div>

                      {manualDiscountOpen ? (
                        <div className="pos-manual-discount-body">
                          <div className="pos-manual-discount-row">
                            <div className="pos-manual-discount-mode" role="group" aria-label="نوع تخفیف دلخواه">
                              <button
                                type="button"
                                className={manualDiscountType === 'Amount' ? 'active' : ''}
                                onClick={() => {
                                  setManualDiscountType('Amount')
                                  setManualDiscountValue('')
                                }}
                              >
                                مبلغ (تومان)
                              </button>
                              <button
                                type="button"
                                className={manualDiscountType === 'Percent' ? 'active' : ''}
                                onClick={() => {
                                  setManualDiscountType('Percent')
                                  setManualDiscountValue('')
                                }}
                              >
                                درصد (٪)
                              </button>
                            </div>
                            <input
                              type="text"
                              inputMode="decimal"
                              className="pos-manual-discount-input ltr-input"
                              placeholder={manualDiscountType === 'Percent' ? 'مثلاً ۱۰' : 'مبلغ به تومان'}
                              value={manualDiscountValue}
                              onChange={(event) => setManualDiscountValue(event.target.value)}
                            />
                          </div>

                          {manualDiscountType === 'Percent' ? (
                            <div className="pos-manual-discount-presets">
                              {[5, 10, 15, 20, 25, 50].map((pct) => (
                                <button
                                  key={pct}
                                  type="button"
                                  className={`pos-discount-preset-btn ${Number(manualDiscountValue) === pct ? 'active' : ''}`}
                                  onClick={() => setManualDiscountValue(String(pct))}
                                >
                                  {toPersianNumber(pct)}٪
                                </button>
                              ))}
                            </div>
                          ) : null}

                          <input
                            type="text"
                            className="pos-kind-reason-input"
                            placeholder="علت یا توضیح تخفیف (اختیاری، مثلاً مشتری وفادار...)"
                            value={manualDiscountReason}
                            onChange={(event) => setManualDiscountReason(event.target.value)}
                          />

                          {manualDiscountPreview.exceedsLimit ? (
                            <small className="pos-manual-discount-warn">
                              {manualDiscountType === 'Percent'
                                ? 'درصد تخفیف باید حداکثر ۱۰۰ باشد.'
                                : 'مبلغ تخفیف بیشتر از مبلغ سفارش است.'}
                            </small>
                          ) : null}
                        </div>
                      ) : null}
                    </div>
                  ) : null}

                  {orderKind === 'Standard' ? (
                      <div className={`pos-manual-discount-box ${parsedManualExtraAmount > 0 ? 'is-active' : ''}`}>
                        <div className="pos-manual-discount-head">
                          <button
                            type="button"
                            className="pos-manual-discount-toggle"
                            onClick={() => setManualExtraOpen((open) => !open)}
                            aria-expanded={manualExtraOpen}
                          >
                            <span>➕ مبلغ اضافه دستی</span>
                            {parsedManualExtraAmount > 0 ? (
                              <strong className="pos-manual-discount-badge">
                                +{formatPrice(parsedManualExtraAmount)} ت
                              </strong>
                            ) : (
                              <small>{manualExtraOpen ? 'بستن ▴' : 'افزودن ▾'}</small>
                            )}
                          </button>
                          {parsedManualExtraAmount > 0 ? (
                            <button
                              type="button"
                              className="pos-manual-discount-clear"
                              title="حذف مبلغ اضافه"
                              onClick={() => {
                                setManualExtraAmount('')
                                setManualExtraReason('')
                                setManualExtraOpen(false)
                              }}
                            >
                              ×
                            </button>
                          ) : null}
                        </div>

                        {manualExtraOpen ? (
                          <div className="pos-manual-discount-body">
                            <div className="pos-manual-discount-row">
                              <input
                                type="text"
                                inputMode="numeric"
                                className="pos-manual-discount-input ltr-input"
                                placeholder="مبلغ به تومان (مثلاً ۲۰۰۰۰)"
                                value={manualExtraAmount}
                                onChange={(event) => setManualExtraAmount(event.target.value)}
                              />
                            </div>
                            <input
                              type="text"
                              className="pos-kind-reason-input"
                              placeholder="بابت / دلیل (اختیاری، مثلاً سرویس ویژه، شارژ اضافه...)"
                              value={manualExtraReason}
                              onChange={(event) => setManualExtraReason(event.target.value)}
                            />
                          </div>
                        ) : null}
                      </div>
                    ) : null}

                  {canManageManagerNote ? (
                    <div className={`pos-manager-note-box ${managerNote.trim() ? 'is-active' : ''}`}>
                      <div className="pos-manager-note-head">
                        <button
                          type="button"
                          className="pos-manager-note-toggle"
                          aria-expanded={managerNoteOpen}
                          onClick={() => setManagerNoteOpen((open) => !open)}
                        >
                          <span>🔒 یادداشت محرمانه مدیریت</span>
                          {managerNote.trim() ? (
                            <strong className="pos-manager-note-badge">ثبت‌شده</strong>
                          ) : (
                            <small>{managerNoteOpen ? 'بستن ▴' : 'افزودن ▾'}</small>
                          )}
                        </button>
                        {managerNote.trim() ? (
                          <button
                            type="button"
                            className="pos-manual-discount-clear"
                            title="پاک کردن یادداشت مدیریت"
                            onClick={() => {
                              setManagerNote('')
                              setManagerNoteOpen(false)
                            }}
                          >
                            پاک
                          </button>
                        ) : null}
                      </div>
                      {managerNoteOpen ? (
                        <div className="pos-manager-note-body">
                          <small className="pos-manager-note-hint">
                            فقط کاربران دارای دسترسی مدیریت این متن را می‌بینند؛ روی هیچ فیشی چاپ نمی‌شود.
                          </small>
                          <textarea
                            id="pos-manager-note-input"
                            rows={2}
                            maxLength={1000}
                            className="pos-meta-input"
                            placeholder="یادداشت داخلی مدیریت برای این سفارش..."
                            value={managerNote}
                            onChange={(event) => setManagerNote(event.target.value)}
                          />
                        </div>
                      ) : null}
                    </div>
                  ) : null}
                </div>
              </>
            ) : null}

            {sidePanel === 'tables' ? (
              <div className="pos-side-panel-section">
                <div className="pos-panel-head">
                  <span>نقشهٔ میزهای سالن ({toPersianNumber(activeTables.length)} میز)</span>
                  <Tip k="pos.tables_grid" />
                </div>
                <div className="pos-table-grid">
                  {activeTables.map((table) => (
                    <button
                      key={table.id}
                      type="button"
                      className={`pos-table-card ${salonTableId === table.id ? 'selected' : ''} ${table.isOccupied ? 'occupied' : ''}`}
                      onClick={() => {
                        setSalonTableId(table.id)
                        setServiceType('DineIn')
                        setSidePanel('cart')
                      }}
                    >
                      <div className="pos-table-card-head">
                        <h4>{table.name}</h4>
                        <span className={`pos-table-status-dot ${table.isOccupied ? 'is-busy' : 'is-free'}`} />
                      </div>
                      <p>ظرفیت {toPersianNumber(table.capacity)} نفر</p>
                      <p className="pos-table-state">
                        {table.isOccupied ? `اشغال · ${formatDuration(table.durationMinutes)}` : 'آزاد'}
                      </p>
                      {table.currentBalance > 0 ? (
                        <strong className="pos-table-balance">
                          {formatPrice(table.currentBalance)} تومان
                        </strong>
                      ) : null}
                    </button>
                  ))}
                </div>
              </div>
            ) : null}

            {sidePanel === 'held' ? (
              <div className="pos-side-panel-section">
                <div className="pos-panel-head">
                  <span>سفارش‌های نگه‌داشته ({toPersianNumber(heldOrders.length)})</span>
                  <Tip k="pos.held_orders" />
                </div>
                <div className="pos-held-list">
                  {heldOrders.length === 0 ? <p className="pos-empty-muted">سفارش نگه‌داشته‌شده‌ای وجود ندارد.</p> : null}
                  {heldOrders.map((order) => (
                    <div key={order.id} className="pos-held-item">
                      <div className="pos-held-head">
                        <div className="pos-held-title-group">
                          <strong dir="ltr" data-latin-digits="true">#{order.trackingCode}</strong>
                          <span className="pos-held-customer">
                            {order.customerName}
                            {order.customerPhone && order.customerPhone !== 'POS' ? (
                              <>
                                {' '}
                                (<span dir="ltr">{toPersianDigits(order.customerPhone)}</span>)
                              </>
                            ) : null}
                          </span>
                        </div>
                        <strong className="pos-held-amount">{formatPrice(order.totalAmount)} ت</strong>
                      </div>
                      <div className="pos-held-meta">
                        <span>{toPersianNumber(order.lineCount)} قلم</span>
                      </div>
                      {canManageManagerNote && order.managerNote ? (
                        <div className="pos-manager-note-snippet">🔒 {order.managerNote}</div>
                      ) : null}
                      <div className="pos-held-actions">
                        <button type="button" className="pos-primary-button pos-btn-sm" onClick={() => loadOrder(order.id)}>
                          ادامه
                        </button>
                        <button type="button" className="pos-secondary-button pos-btn-sm" onClick={() => copyOrder(order.id)}>
                          کپی
                        </button>
                        {canManageManagerNote ? (
                          <button
                            type="button"
                            className="pos-secondary-button pos-btn-sm pos-btn-icon"
                            title="یادداشت مدیریت"
                            onClick={() => setManagerNoteModalOrder(order)}
                          >
                            🔒
                          </button>
                        ) : null}
                      </div>
                    </div>
                  ))}
                </div>
              </div>
            ) : null}

            {sidePanel === 'recent' ? (
              <div className="pos-side-panel-section">
                <div className="pos-panel-head">
                  <div style={{ display: 'inline-flex', alignItems: 'center', gap: 8 }}>
                    <span>سفارش‌های اخیر</span>
                    <Tip k="pos.recent_orders" />
                  </div>
                  <span
                    className={`pos-printer-pill ${thermalPrinterStatus.isOnline ? 'is-online' : 'is-offline'}`}
                    title={
                      thermalPrinterStatus.isOnline
                        ? `چاپگر حرارتی ${thermalPrinterStatus.printerName} متصل است — چاپ با یک کلیک بدون پنجره مرورگر`
                        : 'ایجنت چاپگر کافه فعلاً آفلاین است — فیش‌ها در صف چاپ ذخیره می‌شوند'
                    }
                  >
                    <span className="pos-printer-dot" aria-hidden="true" />
                    {thermalPrinterStatus.isOnline ? 'چاپگر متصل' : 'چاپگر آفلاین'}
                  </span>
                </div>
                <div className="pos-recent-list">
                  {recentOrders.length === 0 ? <p className="pos-empty-muted">سفارش اخیری ثبت نشده است.</p> : null}
                  {recentOrders.map((order) => (
                    <div key={order.id} className="pos-held-item">
                      <div className="pos-held-head">
                        <div className="pos-held-title-group">
                          <strong dir="ltr" data-latin-digits="true">#{order.trackingCode}</strong>
                          <span className="pos-held-customer">{order.customerName || 'مهمان'}</span>
                        </div>
                        <strong className="pos-held-amount">{formatPrice(order.totalAmount)} ت</strong>
                      </div>

                      <div className="pos-held-meta">
                        <span className="pos-held-payment-badge">
                          {order.orderKind === 'InternalUse'
                            ? 'مصرف داخلی'
                            : order.orderKind === 'Complimentary'
                              ? 'مهمان / رایگان'
                              : formatPaymentBreakdown(order.paymentMethod, order.paymentLegs)}
                        </span>
                        {order.complimentaryLineCount > 0 && (order.orderKind ?? 'Standard') === 'Standard' ? (
                          <span className="pos-held-payment-badge pos-held-payment-badge--comp">
                            🎁 {toPersianNumber(order.complimentaryLineCount)} آیتم رایگان
                          </span>
                        ) : null}
                        {order.isExcludedFromAccounting ? (
                          <span className="pos-held-payment-badge pos-held-payment-badge--warn">خارج از حسابداری</span>
                        ) : null}
                        <span className="pos-held-time">{formatDateTime(order.createdAt)}</span>
                      </div>

                      {canManageManagerNote && order.managerNote ? (
                        <div className="pos-manager-note-snippet">🔒 {order.managerNote}</div>
                      ) : null}

                      <div className="pos-held-actions">
                        <button
                          type="button"
                          className="pos-primary-button pos-btn-sm"
                          disabled={loadingReceiptOrderId === order.id}
                          title="مشاهده و چاپ سریع فیش روی چاپگر حرارتی"
                          onClick={() => openReceiptPreview(order.id)}
                        >
                          {loadingReceiptOrderId === order.id ? 'در حال آماده‌سازی…' : '🖨 چاپ فیش'}
                        </button>
                        {canAmendPaidOrder &&
                        order.status === 'Paid' &&
                        (order.orderKind ?? 'Standard') === 'Standard' ? (
                          <button
                            type="button"
                            className="pos-secondary-button pos-btn-sm pos-amend-trigger-btn"
                            title="تغییر اقلام سفارش، تسویه مابه‌التفاوت و صدور فیش مجدد"
                            onClick={() => loadOrder(order.id)}
                          >
                            ✎ تغییر سفارش
                          </button>
                        ) : null}
                        {canChangePaymentMethod &&
                        order.orderKind === 'Standard' &&
                        order.paymentMethod !== 'Wallet' &&
                        Number(order.totalAmount || 0) > 0 ? (
                          <button
                            type="button"
                            className="pos-secondary-button pos-btn-sm"
                            title="تغییر نحوه پرداخت سفارش"
                            onClick={() => setChangePaymentModalOrder(order)}
                          >
                            تغییر پرداخت
                          </button>
                        ) : null}
                        {!(order.status === 'Paid' && (order.orderKind ?? 'Standard') === 'Standard') ? (
                          <button type="button" className="pos-secondary-button pos-btn-sm" onClick={() => loadOrder(order.id)}>
                            بارگذاری
                          </button>
                        ) : null}
                        <button type="button" className="pos-secondary-button pos-btn-sm" onClick={() => copyOrder(order.id)}>
                          تکرار
                        </button>
                        {canManageManagerNote ? (
                          <button
                            type="button"
                            className="pos-secondary-button pos-btn-sm pos-btn-icon"
                            title="مشاهده / ویرایش یادداشت مدیریت"
                            onClick={() => setManagerNoteModalOrder(order)}
                          >
                            🔒
                          </button>
                        ) : null}
                      </div>
                    </div>
                  ))}
                </div>
              </div>
            ) : null}
          </div>

          {/* ── ناحیه ۳ (فوتر ثابت و فشردهٔ پرداخت — همیشه ۱۰۰٪ قابل مشاهده) ── */}
          <div className="pos-cart-footer">
            {error ? (
              <div className="pos-action-feedback pos-feedback-error" role="alert">
                <span>{error}</span>
                <button type="button" className="pos-feedback-close" onClick={() => setError('')} aria-label="بستن پیام">
                  ✕
                </button>
              </div>
            ) : null}
            {message ? (
              <div className="pos-action-feedback pos-feedback-success" role="status">
                <span>{message}</span>
                <button type="button" className="pos-feedback-close" onClick={() => setMessage('')} aria-label="بستن پیام">
                  ✕
                </button>
              </div>
            ) : null}
            {!canSubmit ? (
              <div className="pos-action-feedback pos-feedback-error">
                <span>برای ثبت سفارش به مجوز «ثبت / نگه‌داشت» یا «ویرایش سفارش» در صندوق نیاز دارید.</span>
              </div>
            ) : null}

            <div className="pos-totals-box">
              {orderKind === 'Standard' &&
              (totalCombinedDiscount > 0 ||
                removedAutoDiscounts.length > 0 ||
                cartTotals.taxTotal > 0 ||
                deliveryFee > 0) ? (
                <div className="pos-totals-breakdown">
                  {totalCombinedDiscount > 0 ? (
                    <div className="pos-total-row">
                      <span>جمع قبل از تخفیف</span>
                      <span>{formatPrice(cartTotals.grandTotal)} ت</span>
                    </div>
                  ) : null}
                  {cartTotals.taxTotal > 0 ? (
                    <div className="pos-total-row">
                      <span>مالیات بر ارزش افزوده</span>
                      <span>{formatPrice(cartTotals.taxTotal)} ت</span>
                    </div>
                  ) : null}
                  {packagingFeeAmount > 0 ? (
                    <div className="pos-total-row">
                      <span>هزینه بسته‌بندی</span>
                      <span>{formatPrice(packagingFeeAmount)} ت</span>
                    </div>
                  ) : null}
                  {shippingDeliveryFee > 0 ? (
                    <div className="pos-total-row">
                      <span>هزینه تحویل{selectedDeliveryMethod ? ` (${selectedDeliveryMethod.persianName})` : ''}</span>
                      <span>{formatPrice(shippingDeliveryFee)} ت</span>
                    </div>
                  ) : null}
                  {autoCampaignPreview.active.map((row) => (
                    <div key={row.key} className="pos-total-row pos-discount-row">
                      <span>✨ {row.label} (خودکار)</span>
                      <span className="pos-discount-row-end">
                        <strong>−{formatPrice(row.amount)} ت</strong>
                        {canOverrideAutoDiscounts ? (
                          <button
                            type="button"
                            className="pos-auto-discount-remove-btn"
                            title="حذف و لغو این تخفیف خودکار برای سفارش فعلی"
                            onClick={() => toggleExcludeAutoDiscount(row.key)}
                          >
                            × حذف
                          </button>
                        ) : null}
                      </span>
                    </div>
                  ))}
                  {clubPreview.breakdown.map((row) => (
                    <div key={row.key} className="pos-total-row pos-discount-row">
                      <span>{row.label}</span>
                      <span className="pos-discount-row-end">
                        <strong>−{formatPrice(row.amount)} ت</strong>
                        {canOverrideAutoDiscounts && row.removableAuto ? (
                          <button
                            type="button"
                            className="pos-auto-discount-remove-btn"
                            title="حذف و لغو این تخفیف خودکار برای سفارش فعلی"
                            onClick={() => toggleExcludeAutoDiscount(row.key)}
                          >
                            × حذف
                          </button>
                        ) : null}
                      </span>
                    </div>
                  ))}
                  {canOverrideAutoDiscounts && removedAutoDiscounts.length > 0 ? (
                    <div className="pos-removed-auto-discounts" aria-label="تخفیف‌های خودکار حذف‌شده">
                      {removedAutoDiscounts.map((item) => (
                        <div key={item.key} className="pos-removed-auto-chip">
                          <span className="pos-removed-auto-label">
                            {item.label} (−{formatPrice(item.potentialAmount)} ت)
                          </span>
                          <button
                            type="button"
                            className="pos-auto-discount-restore-btn"
                            onClick={() => toggleExcludeAutoDiscount(item.key)}
                            title="بازگرداندن این تخفیف خودکار"
                          >
                            ↺ بازگرداندن
                          </button>
                        </div>
                      ))}
                    </div>
                  ) : null}
                  {affiliateDiscountPreview.amount > 0 && affiliatePreview ? (
                    <div className="pos-total-row pos-discount-row">
                      <span>
                        تخفیف کد معرف {affiliatePreview.code}
                        {affiliateDiscountPreview.discountPercent != null
                          ? ` (${toPersianNumber(affiliateDiscountPreview.discountPercent)}٪)`
                          : ''}
                      </span>
                      <strong>−{formatPrice(affiliateDiscountPreview.amount)} ت</strong>
                    </div>
                  ) : null}
                  {manualDiscountPreview.amount > 0 ? (
                    <div className="pos-total-row pos-discount-row">
                      <span>
                        تخفیف دلخواه
                        {manualDiscountType === 'Percent' && manualDiscountPreview.value > 0
                          ? ` (${toPersianNumber(manualDiscountPreview.value)}٪)`
                          : ''}
                      </span>
                      <strong>−{formatPrice(manualDiscountPreview.amount)} ت</strong>
                    </div>
                  ) : null}
                </div>
              ) : null}
              {orderKind !== 'Standard' && cartTotals.itemsTotal > 0 ? (
                <div className="pos-total-row">
                  <span>ارزش اقلام (کسر از انبار)</span>
                  <span>{formatPrice(cartTotals.itemsTotal)} ت</span>
                </div>
              ) : null}
              {orderKind === 'Standard' && parsedManualExtraAmount > 0 ? (
                <div className="pos-total-row">
                  <span>{manualExtraReason.trim() ? `مبلغ اضافه (${manualExtraReason.trim()})` : 'مبلغ اضافه دستی'}</span>
                  <strong>+{formatPrice(parsedManualExtraAmount)} ت</strong>
                </div>
              ) : null}
              {orderKind === 'Standard' && attachedDebts.length > 0 ? (
                <div className="pos-attached-debts-box">
                  <div className="pos-attached-debts-head">
                    <span>تسویه بدهی قبلی (همراه همین سفارش)</span>
                    <strong>+{formatPrice(attachedDebtsTotal)} ت</strong>
                  </div>
                  <ul className="pos-attached-debts-list">
                    {attachedDebts.map((d) => (
                      <li key={d.orderId}>
                        <span>
                          <strong dir="ltr">#{d.trackingCode}</strong>
                          {d.itemsSummary ? ` (${d.itemsSummary})` : ''}
                        </span>
                        <span className="pos-attached-debt-amt">
                          {formatPrice(d.remainingAmount)} ت
                          <button
                            type="button"
                            onClick={() => toggleAttachDebt(d)}
                            title="حذف از جمع این سفارش"
                            aria-label="حذف بدهی از سفارش فعلی"
                          >
                            ×
                          </button>
                        </span>
                      </li>
                    ))}
                  </ul>
                </div>
              ) : null}
              <div className="pos-total-row pos-grand-total-row">
                <span className="pos-grand-total-label">
                  {amendingPaidOrder
                    ? 'مبلغ جدید سفارش'
                    : orderKind === 'InternalUse'
                      ? 'مبلغ دریافتی (مصرف داخلی)'
                      : orderKind === 'Complimentary'
                        ? 'مبلغ دریافتی (مهمان / رایگان)'
                        : attachedDebts.length > 0
                          ? 'جمع کل پرداختی (با بدهی)'
                          : 'جمع کل قابل پرداخت'}
                </span>
                <strong className="pos-grand-total-value">
                  {amendingPaidOrder
                    ? formatPrice(amendedNewTotal)
                    : orderKind === 'Standard'
                      ? formatPrice(combinedPayableTotal)
                      : '۰'}{' '}
                  <small>تومان</small>
                </strong>
              </div>
            </div>

            {amendingPaidOrder ? (
              <div className="pos-amend-settlement-box">
                <div className="pos-amend-diff-row">
                  <span className="pos-amend-prev-label">
                    قبلی: <strong>{formatPrice(amendingPaidOrder.previousTotalAmount)} ت</strong>
                  </span>
                  <span
                    className={`pos-amend-diff-badge ${
                      amendDifference > 0
                        ? 'is-collect'
                        : amendDifference < 0
                          ? 'is-refund'
                          : 'is-even'
                    }`}
                  >
                    {amendDifference > 0
                      ? `دریافت مابه‌التفاوت: +${formatPrice(amendDifference)} ت`
                      : amendDifference < 0
                        ? `استرداد به مشتری: ${formatPrice(Math.abs(amendDifference))} ت`
                        : 'بدون اختلاف مبلغ (تعویض برابر)'}
                  </span>
                </div>

                {amendDifference !== 0 ? (
                  <div className="pos-amend-methods" role="radiogroup" aria-label="روش تسویه مابه‌التفاوت">
                    <button
                      type="button"
                      className={`pos-amend-method-btn ${effectiveAmendSettlementMethod === 'Cash' ? 'active' : ''}`}
                      onClick={() => setAmendSettlementMethod('Cash')}
                    >
                      💵 نقد
                    </button>
                    {amendDifference > 0 ? (
                      <button
                        type="button"
                        className={`pos-amend-method-btn ${effectiveAmendSettlementMethod === 'Card' ? 'active' : ''}`}
                        onClick={() => setAmendSettlementMethod('Card')}
                      >
                        💳 کارت‌خوان
                      </button>
                    ) : null}
                    <button
                      type="button"
                      className={`pos-amend-method-btn ${effectiveAmendSettlementMethod === 'CardToCard' ? 'active' : ''}`}
                      onClick={() => setAmendSettlementMethod('CardToCard')}
                    >
                      📲 کارت به کارت
                    </button>
                    {canUseWalletForAmend ? (
                      <button
                        type="button"
                        className={`pos-amend-method-btn ${effectiveAmendSettlementMethod === 'Wallet' ? 'active' : ''}`}
                        onClick={() => setAmendSettlementMethod('Wallet')}
                        title={
                          amendDifference > 0
                            ? `کسر از کیف پول مشتری${customerLookup?.walletBalance != null ? ` (موجودی: ${formatPrice(customerLookup.walletBalance)} ت)` : ''}`
                            : 'واریز مابه‌التفاوت به کیف پول مشتری'
                        }
                      >
                        👛 {amendDifference < 0 ? 'واریز به کیف پول' : 'کیف پول'}
                      </button>
                    ) : null}
                  </div>
                ) : null}

                <div className="pos-amend-inputs">
                  {amendDifference !== 0 && effectiveAmendSettlementMethod === 'CardToCard' ? (
                    <input
                      type="text"
                      className="pos-meta-input ltr-input"
                      placeholder="کد پیگیری / شماره کارت (اختیاری)"
                      value={amendSettlementRef}
                      onChange={(event) => setAmendSettlementRef(event.target.value)}
                      maxLength={80}
                    />
                  ) : null}
                  <input
                    type="text"
                    className="pos-meta-input"
                    placeholder="توضیح یا علت تغییر سفارش (اختیاری، مثلاً تعویض سایز / آیتم)"
                    value={amendReason}
                    onChange={(event) => setAmendReason(event.target.value)}
                    maxLength={250}
                  />
                </div>

                <div className="pos-amend-actions">
                  <button
                    type="button"
                    className={`pos-primary-button pos-amend-submit-btn ${amendDifference < 0 ? 'is-refund' : ''}`}
                    onClick={submitAmendPaidOrder}
                    disabled={submitting || !cart.length}
                  >
                    {submitting
                      ? 'در حال ثبت و صدور فیش...'
                      : amendDifference > 0
                        ? `✓ دریافت ${formatPrice(amendDifference)} ت و چاپ فیش مجدد`
                        : amendDifference < 0
                          ? `↺ استرداد ${formatPrice(Math.abs(amendDifference))} ت و چاپ فیش مجدد`
                          : '✓ ثبت تغییر سفارش و چاپ فیش مجدد'}
                  </button>
                  <button
                    type="button"
                    className="pos-secondary-button pos-amend-abort-btn"
                    onClick={resetCart}
                    disabled={submitting}
                  >
                    انصراف
                  </button>
                </div>
              </div>
            ) : (
            <div className="pos-actions">
              {orderKind === 'Standard' ? (
                <>
                  <button
                    type="button"
                    className="pos-primary-button pos-pay-btn"
                    onClick={() => submitOrder('PayCash')}
                    disabled={submitting || !cart.length}
                  >
                    <span>💵 نقد</span>
                    <kbd>F4</kbd>
                  </button>

                  <button
                    type="button"
                    className="pos-primary-button pos-pay-btn pos-pay-card-btn"
                    onClick={() => submitOrder('PayCard')}
                    disabled={submitting || !cart.length}
                  >
                    <span>💳 کارت‌خوان</span>
                    <kbd>F5</kbd>
                  </button>

                  <button
                    type="button"
                    className="pos-primary-button pos-pay-btn pos-pay-c2c-btn"
                    onClick={handleOpenCardToCard}
                    disabled={submitting || !cart.length}
                  >
                    <span>📲 کارت به کارت</span>
                    <kbd>F6</kbd>
                  </button>

                  <button
                    type="button"
                    className="pos-primary-button pos-pay-btn pos-pay-wallet-btn"
                    onClick={() => {
                      const available = customerLookup?.walletEnabled ? Math.floor(Number(customerLookup?.walletBalance) || 0) : 0
                      if (!customerLookup?.exists || available <= 0) {
                        setError('برای پرداخت با کیف پول، ابتدا مشتری دارای موجودی کیف پول انتخاب کنید.')
                        return
                      }
                      if (available >= combinedPayableTotal) {
                        submitOrder('PayWallet')
                      } else {
                        setSplitPaymentInitialWallet(String(available))
                        setSplitPaymentModalOpen(true)
                      }
                    }}
                    disabled={
                      submitting ||
                      !cart.length ||
                      !customerLookup?.exists ||
                      !customerLookup?.walletEnabled ||
                      (Number(customerLookup?.walletBalance) || 0) <= 0
                    }
                    title={
                      customerLookup?.exists && customerLookup?.walletEnabled && (Number(customerLookup?.walletBalance) || 0) > 0
                        ? (Number(customerLookup.walletBalance) >= combinedPayableTotal
                          ? `پرداخت کامل از کیف پول (موجودی: ${formatPrice(customerLookup.walletBalance)} تومان)`
                          : `پرداخت بخشی از کیف پول (${formatPrice(customerLookup.walletBalance)} تومان) + الباقی نقدی/کارت`)
                        : 'ابتدا مشتری دارای موجودی کیف پول انتخاب کنید'
                    }
                  >
                    <span>👛 کیف پول</span>
                  </button>

                  <button
                    type="button"
                    className="pos-secondary-button pos-pay-btn pos-pay-split-btn"
                    onClick={() => {
                      setSplitPaymentInitialWallet('')
                      setSplitPaymentModalOpen(true)
                    }}
                    disabled={submitting || !cart.length || effectivePayableTotal <= 0}
                  >
                    <span>⚖️ پرداخت ترکیبی</span>
                  </button>
                </>
              ) : (
                <button
                  type="button"
                  className={`pos-primary-button pos-pay-btn pos-action-cell--wide ${orderKind === 'InternalUse' ? 'pos-internal-submit-btn' : 'pos-complimentary-submit-btn'}`}
                  onClick={() => submitOrder(orderKind)}
                  disabled={submitting || !cart.length}
                >
                  <span>
                    {orderKind === 'InternalUse'
                      ? '☕ ثبت مصرف داخلی (رایگان)'
                      : '🎁 ثبت سفارش مهمان / آشنا (رایگان)'}
                  </span>
                </button>
              )}

              <button
                type="button"
                className="pos-secondary-button pos-sub-action-btn"
                onClick={() => submitOrder('Hold')}
                disabled={submitting || !cart.length}
              >
                <span>⏸ نگه‌داشت</span>
                <kbd>F2</kbd>
              </button>

              <button
                type="button"
                className="pos-danger-button pos-sub-action-btn"
                onClick={cancelCurrentOrder}
                disabled={submitting || (!orderId && !cart.length)}
              >
                <span>{orderId ? '🗑 حذف سفارش' : 'پاک کردن سبد'}</span>
              </button>
            </div>
            )}
          </div>
        </aside>
      </div>

      {/* ── نوار تغییر وضعیت شناور ویژه موبایل و تبلت ─────────────────── */}
      <nav className="pos-mobile-dock" aria-label="تغییر نمای صندوق در موبایل">
        <button
          type="button"
          className={`pos-mobile-dock-btn ${mobilePane === 'catalog' ? 'active' : ''}`}
          onClick={() => setMobilePane('catalog')}
        >
          <span>☕ منوی محصولات</span>
          <small>{toPersianNumber(filteredItems.length)} آیتم</small>
        </button>
        <button
          type="button"
          className={`pos-mobile-dock-btn pos-mobile-dock-btn--cart ${mobilePane === 'order' ? 'active' : ''}`}
          onClick={() => setMobilePane('order')}
        >
          <span>🧾 سبد و تسویه ({toPersianNumber(totalItemsCount)})</span>
          <strong>{formatPrice(effectivePayableTotal)} ت</strong>
        </button>
      </nav>

      {cardToCardModalOpen ? (
        <div
          className="pos-modal-backdrop"
          onClick={() => !submitting && setCardToCardModalOpen(false)}
        >
          <div
            className="pos-modal pos-c2c-modal"
            onClick={(event) => event.stopPropagation()}
            role="dialog"
            aria-modal="true"
            aria-label="انتخاب کارت بانکی برای پرداخت کارت به کارت"
          >
            <div className="pos-modal-head">
              <div>
                <h3>📲 پرداخت کارت به کارت</h3>
                <p>بانک / کارت مقصد را انتخاب کنید تا روی سفارش و فیش ثبت شود.</p>
              </div>
              <button
                type="button"
                className="pos-modal-close"
                disabled={submitting}
                onClick={() => setCardToCardModalOpen(false)}
                aria-label="بستن"
              >
                ×
              </button>
            </div>

            <div className="pos-c2c-body">
              <div className="pos-c2c-amount-bar">
                <span>مبلغ قابل پرداخت</span>
                <strong>{formatPrice(effectivePayableTotal)} تومان</strong>
              </div>

              {adminBankCardsLoading && adminBankCards.length === 0 ? (
                <div className="pos-empty-hint" style={{ textAlign: 'center', padding: '0.8rem' }}>
                  در حال بارگذاری کارت‌های بانکی...
                </div>
              ) : adminBankCards.length > 0 ? (
                <>
                  <div className="pos-c2c-section-label">انتخاب بانک مقصد</div>
                  <div className="pos-c2c-card-picker" role="radiogroup" aria-label="انتخاب کارت بانکی">
                    {adminBankCards.map((card) => {
                      const isSelected = selectedBankCard?.id === card.id
                      return (
                        <button
                          key={card.id}
                          type="button"
                          role="radio"
                          aria-checked={isSelected}
                          className={`pos-c2c-card-pill ${isSelected ? 'is-selected' : ''}`}
                          onClick={() => {
                            setSelectedBankCardId(card.id)
                            setCopiedCardNumber(false)
                            setC2cModalError('')
                          }}
                        >
                          <span className="pos-c2c-card-pill-top">
                            <strong>{card.bankName || card.title || 'کارت بانکی'}</strong>
                            {isSelected ? <span className="pos-c2c-selected-check">✓</span> : null}
                          </span>
                          <span className="pos-c2c-card-holder">{card.cardHolderName}</span>
                          <small className="pos-c2c-card-last4" dir="ltr" data-latin-digits="true">
                            •••• {String(card.cardNumber || '').slice(-4)}
                          </small>
                        </button>
                      )
                    })}
                  </div>

                  {selectedBankCard ? (
                    <div className="pos-c2c-stage">
                      <BankCardVisual card={selectedBankCard} size="normal" />
                      <div className="pos-c2c-bold-strip">
                        <div>
                          <div className="pos-c2c-strip-caption">
                            شماره کارت ({selectedBankCard.bankName} — {selectedBankCard.cardHolderName})
                          </div>
                          <div className="pos-c2c-bold-number" dir="ltr" data-latin-digits="true">
                            {formatCardNumberGroups(selectedBankCard.cardNumber)}
                          </div>
                        </div>
                        <button
                          type="button"
                          className="pos-secondary-button"
                          onClick={handleCopySelectedCardNumber}
                        >
                          {copiedCardNumber ? 'کپی شد ✓' : '📋 کپی شماره'}
                        </button>
                      </div>
                    </div>
                  ) : null}
                </>
              ) : (
                <div className="pos-c2c-fallback-box">
                  <div className="pos-c2c-section-label">انتخاب بانک مقصد (سریع)</div>
                  <div className="pos-c2c-quick-banks">
                    {['بانک ملت', 'بانک سامان', 'بلوبانک', 'بانک ملی', 'بانک پاسارگاد', 'بانک کشاورزی', 'بانک تجارت', 'بانک صادرات'].map(
                      (bankName) => (
                        <button
                          key={bankName}
                          type="button"
                          className={`pos-c2c-bank-chip ${c2cCustomBank === bankName ? 'is-selected' : ''}`}
                          onClick={() => {
                            setC2cCustomBank(bankName)
                            setC2cModalError('')
                          }}
                        >
                          {c2cCustomBank === bankName ? '✓ ' : ''}
                          {bankName}
                        </button>
                      ),
                    )}
                  </div>
                  <input
                    type="text"
                    className="pos-meta-input"
                    placeholder="یا نام بانک دلخواه را بنویسید (مثلاً بانک شهر)..."
                    value={c2cCustomBank}
                    onChange={(event) => {
                      setC2cCustomBank(event.target.value)
                      setC2cModalError('')
                    }}
                  />
                  <p className="pos-c2c-settings-hint">
                    برای نمایش کارت گرافیکی و شماره کارت ثابت، از{' '}
                    <Link to="/admin/site-settings" onClick={() => setCardToCardModalOpen(false)}>
                      تنظیمات سایت ← کارت‌های بانکی ادمین
                    </Link>{' '}
                    کارت‌های کافه را ثبت کنید.
                  </p>
                </div>
              )}

              <div className="pos-c2c-ref-wrap">
                <label htmlFor="pos-c2c-transfer-ref">شماره پیگیری / ۴ رقم آخر کارت مشتری (اختیاری)</label>
                <input
                  id="pos-c2c-transfer-ref"
                  type="text"
                  className="pos-meta-input"
                  placeholder="مثلاً ۴۵۱۲ یا کد رهگیری انتقال..."
                  value={c2cTransferRef}
                  onChange={(event) => setC2cTransferRef(event.target.value)}
                />
              </div>

              {c2cModalError ? (
                <div className="pos-modal-error" role="alert">
                  {c2cModalError}
                </div>
              ) : null}
            </div>

            <div className="pos-c2c-footer">
              <button
                type="button"
                className="pos-secondary-button"
                disabled={submitting}
                onClick={() => setCardToCardModalOpen(false)}
              >
                انصراف
              </button>
              <button
                type="button"
                className="pos-primary-button"
                disabled={submitting || !cart.length}
                onClick={async () => {
                  setC2cModalError('')
                  const paymentReference = buildCardToCardReference(
                    selectedBankCard,
                    c2cCustomBank,
                    c2cTransferRef,
                  )
                  const outcome = await submitOrder('PayCardToCard', { paymentReference })
                  if (outcome?.ok) {
                    setCardToCardModalOpen(false)
                  } else if (outcome?.error) {
                    setC2cModalError(outcome.error)
                  }
                }}
              >
                {submitting ? 'در حال ثبت و آماده‌سازی فیش...' : '✓ تایید پرداخت و چاپ فیش'}
              </button>
            </div>
          </div>
        </div>
      ) : null}

      {productModal ? (
        <ProductModal
          key={productModal.initialLine?.cartKey || productModal.item.id}
          item={productModal.item}
          initialLine={productModal.initialLine}
          modifiers={modifiers}
          onClose={() => setProductModal(null)}
          onConfirm={(line) => addToCart(line, productModal.initialLine?.cartKey ?? null)}
        />
      ) : null}

      {splitPaymentModalOpen ? (
        <PosSplitPaymentModal
          payableTotal={combinedPayableTotal}
          walletEnabled={Boolean(customerLookup?.exists && customerLookup?.walletEnabled)}
          walletBalance={Number(customerLookup?.walletBalance) || 0}
          initialWalletAmount={splitPaymentInitialWallet}
          adminBankCards={adminBankCards}
          submitting={submitting}
          onClose={() => {
            setSplitPaymentModalOpen(false)
            setSplitPaymentInitialWallet('')
          }}
          onConfirm={(legs) => submitOrder('PaySplit', { paymentAllocations: legs })}
        />
      ) : null}

      {managerNoteModalOrder && canManageManagerNote ? (
        <PosManagerNoteModal
          order={managerNoteModalOrder}
          token={session.token}
          onClose={() => setManagerNoteModalOrder(null)}
          onSaved={async () => {
            setManagerNoteModalOrder(null)
            setMessage('یادداشت محرمانه مدیریت ذخیره شد.')
            await loadBootstrap()
          }}
        />
      ) : null}

      {changePaymentModalOrder && canChangePaymentMethod ? (
        <ChangePaymentMethodModal
          order={changePaymentModalOrder}
          token={session.token}
          onClose={() => setChangePaymentModalOrder(null)}
          onSaved={async (updatedOrder) => {
            setChangePaymentModalOrder(null)
            setMessage(`نحوه پرداخت سفارش #${updatedOrder?.trackingCode ?? changePaymentModalOrder.trackingCode} با موفقیت تغییر کرد و در حسابداری اعمال شد.`)
            await loadBootstrap()
          }}
        />
      ) : null}

      {shiftModalOpen ? (
        <div
          className="pos-modal-backdrop"
          onClick={() => !shiftBusy && setShiftModalOpen(false)}
        >
          <div
            className="pos-modal"
            style={{ maxWidth: '540px', maxHeight: '88vh', overflowY: 'auto' }}
            onClick={(e) => e.stopPropagation()}
          >
            <div className="pos-modal-head">
              <h3>🧾 مدیریت شیفت صندوق (Z-Report)</h3>
              <button
                type="button"
                className="pos-modal-close"
                disabled={shiftBusy}
                onClick={() => setShiftModalOpen(false)}
              >
                ×
              </button>
            </div>
            <div className="pos-modal-body" style={{ display: 'grid', gap: '0.85rem' }}>
              {shiftBusy && !shiftBoard ? (
                <p>در حال بارگذاری اطلاعات شیفت...</p>
              ) : shiftBoard?.activeShift ? (
                (() => {
                  const active = shiftBoard.activeShift
                  const countedNum = Number(shiftCountedCash || 0)
                  const variance = shiftCountedCash !== '' ? countedNum - (active.expectedCashAmount ?? 0) : null
                  return (
                    <form
                      style={{ display: 'grid', gap: '0.75rem' }}
                      onSubmit={async (e) => {
                        e.preventDefault()
                        if (shiftBusy || shiftCountedCash === '') return
                        setShiftBusy(true)
                        setError('')
                        try {
                          const closed = await apiRequest(`/admin/cash-shifts/${active.shift.id}/close`, {
                            method: 'POST',
                            token: session.token,
                            body: {
                              countedCashAmount: Number(shiftCountedCash) || 0,
                              notes: shiftNotes.trim() || null,
                            },
                          })
                          const refreshed = await apiRequest('/admin/cash-shifts', { token: session.token })
                          setShiftBoard(refreshed)
                          setShiftCountedCash('')
                          setShiftNotes('')
                          setMessage(`شیفت ${closed.shiftCode} با موفقیت بسته شد.`)
                        } catch (err) {
                          setError(getReadableError(err))
                        } finally {
                          setShiftBusy(false)
                        }
                      }}
                    >
                      <div style={{ display: 'grid', gridTemplateColumns: 'repeat(2, minmax(0, 1fr))', gap: '0.5rem', fontSize: '0.86rem' }}>
                        <div>کد شیفت: <strong>{active.shift.shiftCode}</strong></div>
                        <div>تعداد فاکتور: <strong>{toPersianNumber(active.totalOrderCount)}</strong></div>
                        <div>موجودی اول شیفت: <strong>{formatPrice(active.shift.openingCashAmount)} ت</strong></div>
                        <div>فروش نقدی: <strong>{formatPrice(active.cashSalesTotal)} ت</strong></div>
                        <div>کارت‌خوان: <strong>{formatPrice(active.cardSalesTotal)} ت</strong></div>
                        <div>کارت‌به‌کارت: <strong>{formatPrice(active.cardToCardSalesTotal)} ت</strong></div>
                        <div>کیف پول: <strong>{formatPrice(active.walletSalesTotal)} ت</strong></div>
                        <div>جمع کل فروش: <strong>{formatPrice(active.totalSalesAmount)} ت</strong></div>
                      </div>
                      <div className="feedback feedback-success" style={{ margin: 0 }}>
                        نقد مورد انتظار در دخل: <strong>{formatPrice(active.expectedCashAmount)} تومان</strong>
                      </div>
                      <label style={{ display: 'grid', gap: '0.3rem' }}>
                        <span>نقد شمارش‌شده داخل دخل (تومان) *</span>
                        <input
                          type="number"
                          min="0"
                          required
                          className="ltr-input"
                          placeholder={String(Math.round(active.expectedCashAmount ?? 0))}
                          value={shiftCountedCash}
                          onChange={(e) => setShiftCountedCash(e.target.value)}
                        />
                      </label>
                      {variance !== null ? (
                        <div style={{ fontSize: '0.85rem', fontWeight: 700, color: variance === 0 ? '#16a34a' : variance > 0 ? '#0284c7' : '#dc2626' }}>
                          {variance === 0
                            ? '✅ دخل کاملاً تراز است (بدون کسری یا اضافی)'
                            : variance > 0
                              ? `➕ اضافی صندوق: ${formatPrice(variance)} تومان`
                              : `⚠️ کسری صندوق: ${formatPrice(Math.abs(variance))} تومان`}
                        </div>
                      ) : null}
                      <label style={{ display: 'grid', gap: '0.3rem' }}>
                        <span>توضیحات پایان شیفت (اختیاری)</span>
                        <input
                          type="text"
                          value={shiftNotes}
                          onChange={(e) => setShiftNotes(e.target.value)}
                          placeholder="مثلاً تحویل به شیفت عصر..."
                        />
                      </label>
                      <button type="submit" className="pos-primary-button" disabled={shiftBusy || shiftCountedCash === ''}>
                        {shiftBusy ? 'در حال ثبت...' : '✓ بستن شیفت و ثبت Z-Report'}
                      </button>
                    </form>
                  )
                })()
              ) : (
                <form
                  style={{ display: 'grid', gap: '0.75rem' }}
                  onSubmit={async (e) => {
                    e.preventDefault()
                    if (shiftBusy) return
                    setShiftBusy(true)
                    setError('')
                    try {
                      const opened = await apiRequest('/admin/cash-shifts/open', {
                        method: 'POST',
                        token: session.token,
                        body: {
                          openingCashAmount: Number(shiftOpeningCash) || 0,
                          notes: shiftNotes.trim() || null,
                        },
                      })
                      const refreshed = await apiRequest('/admin/cash-shifts', { token: session.token })
                      setShiftBoard(refreshed)
                      setShiftNotes('')
                      setMessage(`شیفت ${opened.shiftCode} باز شد.`)
                    } catch (err) {
                      setError(getReadableError(err))
                    } finally {
                      setShiftBusy(false)
                    }
                  }}
                >
                  <p style={{ margin: 0, fontSize: '0.88rem' }}>هم‌اکنون شیفت بازی ثبت نشده است. برای شروع شیفت جدید موجودی اولیه صندوق را وارد کنید:</p>
                  <label style={{ display: 'grid', gap: '0.3rem' }}>
                    <span>موجودی اولیه صندوق (تومان)</span>
                    <input
                      type="number"
                      min="0"
                      className="ltr-input"
                      value={shiftOpeningCash}
                      onChange={(e) => setShiftOpeningCash(e.target.value)}
                    />
                  </label>
                  <label style={{ display: 'grid', gap: '0.3rem' }}>
                    <span>یادداشت شروع شیفت (اختیاری)</span>
                    <input
                      type="text"
                      value={shiftNotes}
                      onChange={(e) => setShiftNotes(e.target.value)}
                      placeholder="مثلاً شیفت صبح..."
                    />
                  </label>
                  <button type="submit" className="pos-primary-button" disabled={shiftBusy}>
                    {shiftBusy ? 'در حال ثبت...' : '▶ شروع شیفت جدید'}
                  </button>
                </form>
              )}

              {shiftBoard?.recentShifts?.length > 0 ? (
                <div style={{ borderTop: '1px solid var(--border)', paddingTop: '0.65rem' }}>
                  <h4 style={{ margin: '0 0 0.5rem', fontSize: '0.88rem' }}>شیفت‌های بسته‌شده اخیر</h4>
                  <div style={{ display: 'grid', gap: '0.4rem', fontSize: '0.8rem' }}>
                    {shiftBoard.recentShifts.slice(0, 5).map((s) => (
                      <div key={s.id} style={{ display: 'flex', justifyContent: 'space-between', gap: '0.5rem', padding: '0.4rem 0.55rem', borderRadius: '8px', background: 'var(--surface-soft, var(--surface))' }}>
                        <span><strong>{s.shiftCode}</strong> ({s.closedByName || s.openedByName})</span>
                        <span>فروش: {formatPrice(s.totalSalesAmount)} ت · اختلاف: {formatPrice(s.cashVariance ?? 0)} ت</span>
                      </div>
                    ))}
                  </div>
                </div>
              ) : null}
            </div>
          </div>
        </div>
      ) : null}

      {demandModalOpen ? (
        <div
          className="pos-modal-backdrop"
          onClick={() => !demandSaving && setDemandModalOpen(false)}
        >
          <form
            className="pos-modal"
            style={{ maxWidth: '420px' }}
            onClick={(e) => e.stopPropagation()}
            onSubmit={async (e) => {
              e.preventDefault()
              if (!demandItem.trim() || demandSaving) return
              setDemandSaving(true)
              setError('')
              try {
                await apiRequest('/admin/customer-demands', {
                  method: 'POST',
                  token: session.token,
                  body: {
                    requestedItem: demandItem.trim(),
                    category: demandCategory,
                    requestedCount: 1,
                    channel: 'POS',
                    customerName: customerName.trim() || null,
                    customerPhone: demandPhone.trim() || null,
                  },
                })
                const savedItem = demandItem.trim()
                setDemandModalOpen(false)
                setDemandItem('')
                setDemandPhone('')
                setDemandCategory('HotDrink')
                setMessage(`تقاضای مشتری برای «${savedItem}» با موفقیت ثبت شد و در بخش نیازمندی‌های مشتریان قرار گرفت.`)
              } catch (err) {
                setError(getReadableError(err))
              } finally {
                setDemandSaving(false)
              }
            }}
          >
            <div className="pos-modal-head">
              <h3>💡 ثبت سریع تقاضای مشتری</h3>
              <button
                type="button"
                className="pos-modal-close"
                disabled={demandSaving}
                onClick={() => setDemandModalOpen(false)}
              >
                ×
              </button>
            </div>
            <div className="pos-modal-body" style={{ display: 'grid', gap: '0.75rem' }}>
              <label style={{ display: 'grid', gap: '0.3rem' }}>
                <span>نام محصول یا نوشیدنی درخواستی *</span>
                <input
                  type="text"
                  required
                  autoFocus
                  placeholder="مثلاً: ماچا لاته، شیر بادام، چیزکیک..."
                  value={demandItem}
                  onChange={(e) => setDemandItem(e.target.value)}
                />
              </label>
              <label style={{ display: 'grid', gap: '0.3rem' }}>
                <span>دسته‌بندی</span>
                <select
                  value={demandCategory}
                  onChange={(e) => setDemandCategory(e.target.value)}
                >
                  <option value="HotDrink">نوشیدنی گرم</option>
                  <option value="ColdDrink">نوشیدنی سرد</option>
                  <option value="CakeAndDessert">کیک و دسر</option>
                  <option value="BakeryAndFood">بیکری و غذا</option>
                  <option value="MilkOrAddon">شیر گیاهی / افزودنی</option>
                  <option value="ServiceOrFacility">سرویس و امکانات</option>
                  <option value="Other">سایر</option>
                </select>
              </label>
              <label style={{ display: 'grid', gap: '0.3rem' }}>
                <span>شماره موبایل مشتری (اختیاری — برای اطلاع‌رسانی)</span>
                <input
                  type="tel"
                  className="ltr-input"
                  placeholder="0912..."
                  value={demandPhone}
                  onChange={(e) => setDemandPhone(e.target.value)}
                />
              </label>
            </div>
            <div className="pos-modal-actions" style={{ display: 'flex', gap: '0.5rem', justifyContent: 'flex-end', marginTop: '0.75rem' }}>
              <button
                type="button"
                className="pos-secondary-button"
                disabled={demandSaving}
                onClick={() => setDemandModalOpen(false)}
              >
                انصراف
              </button>
              <button
                type="submit"
                className="pos-primary-button"
                disabled={demandSaving || !demandItem.trim()}
              >
                {demandSaving ? 'در حال ثبت...' : 'ثبت تقاضا'}
              </button>
            </div>
          </form>
        </div>
      ) : null}

      {printModal ? (
        <PosPrintModal
          orderId={printModal.orderId}
          bundle={printModal.bundle}
          alreadyAutoQueued={Boolean(printModal.alreadyAutoQueued)}
          thermalPrinterStatus={thermalPrinterStatus}
          onDirectPrint={quickPrintOrder}
          onClose={() => setPrintModal(null)}
        />
      ) : null}

      {recipePreviewLine ? (
        <RecipeQuickModal
          menuItemId={recipePreviewLine.menuItemId}
          itemName={recipePreviewLine.itemName}
          sizeLabel={recipePreviewLine.sizeLabel}
          orderQuantity={recipePreviewLine.quantity}
          token={session.token}
          onClose={() => setRecipePreviewLine(null)}
        />
      ) : null}
    </div>
  )
}
