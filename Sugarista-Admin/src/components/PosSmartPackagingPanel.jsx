import { useEffect, useMemo, useRef, useState } from 'react'
import { apiRequest } from '../utils/adminApi'
import { toPersianNumber } from '../utils/adminFormatters'

function formatPrice(v) {
  return toPersianNumber(Math.round(Number(v) || 0))
}

function scopeLabel(scope) {
  if (scope === 0 || scope === 'Product') return 'محصول'
  if (scope === 1 || scope === 'Order') return 'سفارش'
  return 'اختیاری'
}

function normalizeScope(scope) {
  if (scope === 0 || scope === 'Product') return 'Product'
  if (scope === 1 || scope === 'Order') return 'Order'
  return 'Optional'
}

function normalizeStatus(status) {
  if (status === 0 || status === 'Suggested') return 'Suggested'
  if (status === 1 || status === 'Accepted') return 'Accepted'
  if (status === 2 || status === 'Modified') return 'Modified'
  if (status === 3 || status === 'Removed') return 'Removed'
  if (status === 4 || status === 'Rejected') return 'Rejected'
  return 'Suggested'
}

export function PosSmartPackagingPanel({
  token,
  serviceType,
  cart,
  lines,
  onLinesChange,
  onSummaryChange,
  isOpen,
  onToggleOpen,
  canEdit = false,
}) {
  const [catalog, setCatalog] = useState([])
  const [optionalSearch, setOptionalSearch] = useState('')
  const [evaluating, setEvaluating] = useState(false)
  const linesRef = useRef(lines)
  linesRef.current = lines

  // Load active packaging catalog once for Optional quick-add
  useEffect(() => {
    if (!token) return
    let active = true
    apiRequest('/admin/smart-packaging/catalog?includeInactive=false', { token })
      .then((data) => {
        if (active && Array.isArray(data)) setCatalog(data)
      })
      .catch(() => {})
    return () => {
      active = false
    }
  }, [token])

  const cartSignature = useMemo(
    () =>
      (cart ?? [])
        .map((c) => {
          const opts = Array.isArray(c.optionIds) ? [...c.optionIds].sort().join(',') : ''
          return `${c.menuItemId}:${c.quantity}:${c.sizeKey || ''}:${opts}`
        })
        .sort()
        .join('|'),
    [cart],
  )

  const evaluateFromServer = async (resetManualOverrides = false) => {
    if (!token) return
    const items = (cart ?? [])
      .filter((c) => c.menuItemId && Number(c.quantity) > 0)
      .map((c) => ({
        menuItemId: c.menuItemId,
        quantity: Number(c.quantity),
        sizeKey: c.sizeKey || null,
        sizeLabel: c.sizeLabel || null,
        optionIds: Array.isArray(c.optionIds) ? c.optionIds : [],
      }))

    if (items.length === 0) {
      onLinesChange([])
      onSummaryChange({ totalCustomerCharge: 0, totalCost: 0, activeLinesCount: 0, freeLinesCount: 0 })
      return
    }

    setEvaluating(true)
    try {
      const existingLines = resetManualOverrides
        ? []
        : (linesRef.current ?? []).map((l) => ({
            ingredientId: l.ingredientId,
            scope: normalizeScope(l.scope),
            status: normalizeStatus(l.status),
            suggestedQuantity: l.suggestedQuantity ?? 0,
            quantity: l.quantity ?? 0,
            manualUnitPriceOverride: l.manualUnitPriceOverride ?? null,
            isChargeableOverride: l.isChargeableOverride ?? null,
            isSystemGenerated: Boolean(l.isSystemGenerated),
            isManuallyModified: Boolean(l.isManuallyModified),
            sourceRuleId: l.sourceRuleId ?? null,
            sourceReason: l.sourceReason ?? null,
            relatedMenuItemId: l.relatedMenuItemId ?? null,
            note: l.note ?? null,
          }))

      const res = await apiRequest('/admin/smart-packaging/evaluate', {
        method: 'POST',
        token,
        body: {
          serviceType,
          items,
          existingLines,
          resetManualOverrides,
        },
      })

      const pricedLines = (res?.lines ?? []).map((l) => ({
        ...l,
        scope: normalizeScope(l.scope),
        status: normalizeStatus(l.status),
      }))
      onLinesChange(pricedLines)
      onSummaryChange({
        totalCustomerCharge: Number(res?.totalCustomerCharge ?? 0),
        totalCost: Number(res?.totalCost ?? 0),
        activeLinesCount: Number(res?.activeLinesCount ?? 0),
        freeLinesCount: Number(res?.freeLinesCount ?? 0),
      })
    } catch {
      // Non-blocking in POS
    } finally {
      setEvaluating(false)
    }
  }

  // Reconcile automatically when cart or serviceType changes (debounced 220ms)
  useEffect(() => {
    const timer = setTimeout(() => {
      evaluateFromServer(false)
    }, 220)
    return () => clearTimeout(timer)
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [cartSignature, serviceType, token])

  function recalcAndEmit(nextLines) {
    onLinesChange(nextLines)
    const active = nextLines.filter(
      (l) => !['Removed', 'Rejected'].includes(normalizeStatus(l.status)) && Number(l.quantity) > 0,
    )
    const totalCustomerCharge = Math.round(
      active.reduce((sum, l) => sum + (l.isChargeable ? Number(l.quantity) * Number(l.unitCustomerPriceSnapshot || 0) : 0), 0),
    )
    const totalCost = Math.round(
      active.reduce((sum, l) => sum + Number(l.quantity) * Number(l.unitCostSnapshot || 0), 0),
    )
    const freeLinesCount = active.filter((l) => !l.isChargeable || Number(l.unitCustomerPriceSnapshot || 0) <= 0).length
    onSummaryChange({
      totalCustomerCharge,
      totalCost,
      activeLinesCount: active.length,
      freeLinesCount,
    })
  }

  function stepLineQty(target, delta) {
    if (!canEdit) return
    const nextLines = (lines ?? []).map((l) => {
      if (l.ingredientId !== target.ingredientId || normalizeScope(l.scope) !== normalizeScope(target.scope)) return l
      const nextQty = Math.max(0, Number(l.quantity || 0) + delta)
      if (nextQty <= 0) {
        return {
          ...l,
          quantity: 0,
          status: 'Removed',
          isManuallyModified: true,
          totalCustomerCharge: 0,
          totalCost: 0,
        }
      }
      return {
        ...l,
        quantity: nextQty,
        status: 'Modified',
        isManuallyModified: true,
        totalCustomerCharge: l.isChargeable ? Math.round(nextQty * Number(l.unitCustomerPriceSnapshot || 0)) : 0,
        totalCost: Math.round(nextQty * Number(l.unitCostSnapshot || 0)),
      }
    })
    recalcAndEmit(nextLines)
  }

  function addOptionalItem(catItem) {
    if (!canEdit) return
    const existingIdx = (lines ?? []).findIndex(
      (l) => l.ingredientId === catItem.ingredientId && normalizeScope(l.scope) === 'Optional',
    )
    if (existingIdx >= 0) {
      stepLineQty(lines[existingIdx], 1)
      return
    }
    const newLine = {
      ingredientId: catItem.ingredientId,
      packagingName: catItem.name,
      packagingCode: catItem.code,
      unit: catItem.unit,
      scope: 'Optional',
      status: 'Accepted',
      suggestedQuantity: 0,
      quantity: 1,
      unitCostSnapshot: Number(catItem.unitCost || 0),
      unitCustomerPriceSnapshot: Number(catItem.customerPrice || 0),
      totalCost: Number(catItem.unitCost || 0),
      totalCustomerCharge: catItem.isChargeable ? Number(catItem.customerPrice || 0) : 0,
      isChargeable: Boolean(catItem.isChargeable),
      isSystemGenerated: false,
      isManuallyModified: true,
      sourceRuleId: null,
      sourceReason: 'انتخاب دستی',
      relatedMenuItemId: null,
      note: null,
    }
    recalcAndEmit([...(lines ?? []), newLine])
  }

  const activeLines = useMemo(
    () => (lines ?? []).filter((l) => !['Removed', 'Rejected'].includes(normalizeStatus(l.status)) && Number(l.quantity) > 0),
    [lines],
  )
  const productLines = activeLines.filter((l) => normalizeScope(l.scope) === 'Product')
  const orderLines = activeLines.filter((l) => normalizeScope(l.scope) === 'Order')
  const optionalLines = activeLines.filter((l) => normalizeScope(l.scope) === 'Optional')
  const totalCharge = activeLines.reduce(
    (sum, l) => sum + (l.isChargeable ? Math.round(Number(l.quantity) * Number(l.unitCustomerPriceSnapshot || 0)) : 0),
    0,
  )

  const optionalCatalogMatches = useMemo(() => {
    const q = optionalSearch.trim().toLowerCase()
    return catalog
      .filter((c) => c.isOptionalAvailable)
      .filter((c) => !q || c.name.toLowerCase().includes(q) || (c.code || '').toLowerCase().includes(q))
      .slice(0, 8)
  }, [catalog, optionalSearch])

  const renderLineRow = (line) => (
    <div key={`${line.ingredientId}-${line.scope}`} className="pos-packaging-row is-checked" style={{ padding: '6px 8px' }}>
      <div className="pos-packaging-name-block" style={{ minWidth: 0 }}>
        <span className="pos-packaging-name" style={{ fontSize: '0.79rem' }}>
          {line.packagingName}
          {line.isManuallyModified ? <small style={{ marginRight: 5, opacity: 0.7 }}>(دستی)</small> : null}
        </span>
        <span className="pos-packaging-unit-cost" style={{ fontSize: '0.7rem' }}>
          {line.isChargeable && Number(line.unitCustomerPriceSnapshot) > 0
            ? `${formatPrice(line.unitCustomerPriceSnapshot)} ت`
            : 'رایگان'}
          {line.sourceReason ? ` · ${line.sourceReason}` : ''}
        </span>
      </div>
      {canEdit ? (
        <div className="pos-packaging-stepper">
          <button type="button" className="pos-packaging-step-btn" onClick={() => stepLineQty(line, 1)}>+</button>
          <strong className="pos-packaging-qty">{toPersianNumber(line.quantity)}</strong>
          <button type="button" className="pos-packaging-step-btn" onClick={() => stepLineQty(line, -1)}>−</button>
        </div>
      ) : (
        <strong className="pos-packaging-qty">{toPersianNumber(line.quantity)}</strong>
      )}
    </div>
  )

  return (
    <div className={`pos-packaging-card ${isOpen ? 'is-open' : ''} ${activeLines.length > 0 ? 'has-items' : ''}`}>
      <button type="button" className="pos-packaging-trigger" onClick={onToggleOpen} aria-expanded={isOpen}>
        <span className="pos-packaging-trigger-main">
          <span className="pos-packaging-icon" aria-hidden="true">📦</span>
          <span className="pos-packaging-title-wrap">
            <strong>{serviceType === 'TakeAway' ? 'بسته‌بندی هوشمند بیرون‌بر' : 'بسته‌بندی اختیاری (سالن)'}</strong>
            {activeLines.length > 0 ? (
              <span className="pos-packaging-summary-pill">
                {toPersianNumber(activeLines.length)} قلم · {formatPrice(totalCharge)} ت
              </span>
            ) : (
              <small>{evaluating ? 'در حال پیشنهاد...' : 'افزودن یا بررسی بسته‌بندی'}</small>
            )}
          </span>
        </span>
        <span className={`pos-packaging-chevron ${isOpen ? 'is-open' : ''}`} aria-hidden="true">▾</span>
      </button>

      {isOpen ? (
        <div className="pos-packaging-body" style={{ display: 'grid', gap: 10 }}>
          {productLines.length > 0 && (
            <div style={{ display: 'grid', gap: 5 }}>
              <small style={{ fontWeight: 800, opacity: 0.78 }}>۱. بسته‌بندی اختصاصی محصولات</small>
              {productLines.map(renderLineRow)}
            </div>
          )}

          {orderLines.length > 0 && (
            <div style={{ display: 'grid', gap: 5 }}>
              <small style={{ fontWeight: 800, opacity: 0.78 }}>۲. بسته‌بندی مشترک سفارش</small>
              {orderLines.map(renderLineRow)}
            </div>
          )}

          <div style={{ display: 'grid', gap: 5 }}>
            <small style={{ fontWeight: 800, opacity: 0.78 }}>۳. بسته‌بندی اختیاری</small>
            {optionalLines.map(renderLineRow)}
            {canEdit ? (
              <>
                <input
                  type="text"
                  placeholder="جستجو و افزودن (کاتلری، هدیه، پاکت اضافه)..."
                  value={optionalSearch}
                  onChange={(e) => setOptionalSearch(e.target.value)}
                  style={{ fontSize: '0.77rem', padding: '5px 8px', borderRadius: 8 }}
                />
                {optionalCatalogMatches.length > 0 && (
                  <div style={{ display: 'flex', flexWrap: 'wrap', gap: 5 }}>
                    {optionalCatalogMatches.map((c) => (
                      <button
                        key={c.ingredientId}
                        type="button"
                        className="pos-secondary-button"
                        style={{ fontSize: '0.71rem', padding: '3px 8px' }}
                        onClick={() => addOptionalItem(c)}
                      >
                        + {c.name} ({c.isChargeable ? `${formatPrice(c.customerPrice)} ت` : 'رایگان'})
                      </button>
                    ))}
                  </div>
                )}
              </>
            ) : (
              <small style={{ opacity: 0.75 }}>فقط مشاهده — برای تغییر بسته‌بندی به دسترسی ثبت/ویرایش سفارش نیاز دارید.</small>
            )}
          </div>

          <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', paddingTop: 6, borderTop: '1px dashed var(--pos-border)' }}>
            <strong style={{ fontSize: '0.8rem' }}>جمع بسته‌بندی: {formatPrice(totalCharge)} ت</strong>
            {canEdit ? (
              <button
                type="button"
                className="pos-secondary-button"
                style={{ fontSize: '0.72rem', padding: '3px 8px' }}
                onClick={() => evaluateFromServer(true)}
              >
                ↻ بازنشانی پیشنهادها
              </button>
            ) : null}
          </div>
        </div>
      ) : null}
    </div>
  )
}
