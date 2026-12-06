import { useEffect, useMemo, useState } from 'react'
import { apiRequest, getReadableError } from '../utils/adminApi'
import { toPersianNumber } from '../utils/adminFormatters'
import { useEscapeKey } from '../hooks/useEscapeKey'
import './ChangePaymentMethodModal.css'

const METHOD_OPTIONS = [
  { value: 'CardToCard', label: 'کارت به کارت' },
  { value: 'Card', label: 'کارت‌خوان (پوز)' },
  { value: 'Cash', label: 'نقدی' },
  { value: 'Split', label: 'پرداخت ترکیبی' },
]

const SPLIT_LEG_METHODS = [
  { value: 'Card', label: 'کارت‌خوان' },
  { value: 'CardToCard', label: 'کارت به کارت' },
  { value: 'Cash', label: 'نقدی' },
]

const QUICK_REASONS = [
  'خرابی یا قطعی دستگاه کارت‌خوان',
  'تغییر روش پرداخت به درخواست مشتری',
  'اصلاح اشتباه ثبت صندوقدار',
]

function methodLabelFa(method) {
  switch (method) {
    case 'Cash':
      return 'نقدی'
    case 'Card':
      return 'کارت‌خوان (پوز)'
    case 'CardToCard':
      return 'کارت به کارت'
    case 'Split':
      return 'پرداخت ترکیبی'
    case 'OnlineGateway':
      return 'درگاه آنلاین'
    case 'Wallet':
      return 'کیف پول'
    default:
      return method || 'نامشخص'
  }
}

export function ChangePaymentMethodModal({ order, token, onClose, onSaved }) {
  const orderTotal = Math.round(Number(order?.totalAmount || 0))
  const [selectedMethod, setSelectedMethod] = useState('CardToCard')
  const [reference, setReference] = useState('')
  const [reason, setReason] = useState('')
  const [legs, setLegs] = useState([
    { _key: 'l1', method: 'CardToCard', amount: '', reference: '' },
    { _key: 'l2', method: 'Cash', amount: '', reference: '' },
  ])
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState('')

  useEffect(() => {
    if (!order?.id) return
    const current = order.paymentMethod || 'Card'
    const defaultNext = current === 'Card' ? 'CardToCard' : current === 'CardToCard' ? 'Card' : 'CardToCard'
    setSelectedMethod(defaultNext)
    setReference('')
    setReason('')
    setError('')
    const total = Math.round(Number(order?.totalAmount || 0))
    const half = Math.floor(total / 2)
    setLegs([
      { _key: 'l1', method: 'CardToCard', amount: half > 0 ? String(half) : '', reference: '' },
      { _key: 'l2', method: 'Cash', amount: total - half > 0 ? String(total - half) : '', reference: '' },
    ])
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [order?.id])

  useEscapeKey(Boolean(order && !saving), onClose)

  const splitSum = useMemo(
    () => legs.reduce((sum, l) => sum + Math.round(Number(l.amount || 0)), 0),
    [legs],
  )
  const splitRemaining = orderTotal - splitSum

  if (!order) return null

  const handleSubmit = async (event) => {
    event.preventDefault()
    if (saving) return
    setError('')

    let body
    if (selectedMethod === 'Split') {
      const validLegs = legs
        .map((l) => ({
          method: l.method,
          amount: Math.round(Number(l.amount || 0)),
          reference: l.reference?.trim() || null,
        }))
        .filter((l) => l.amount > 0)

      if (validLegs.length < 2) {
        setError('برای پرداخت ترکیبی حداقل دو بخش با مبلغ مثبت وارد کنید.')
        return
      }
      if (splitRemaining !== 0) {
        setError('مجموع مبالغ بخش‌ها باید دقیقاً برابر مبلغ سفارش باشد.')
        return
      }
      body = {
        paymentMethod: 'Split',
        reason: reason.trim() || null,
        paymentAllocations: validLegs,
      }
    } else {
      body = {
        paymentMethod: selectedMethod,
        reference: reference.trim() || null,
        reason: reason.trim() || null,
      }
    }

    setSaving(true)
    try {
      const updated = await apiRequest(`/admin/orders/${order.id}/payment-method`, {
        method: 'PATCH',
        token,
        body,
      })
      onSaved?.(updated)
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setSaving(false)
    }
  }

  return (
    <div
      className="cpm-backdrop"
      onClick={(e) => {
        e.stopPropagation()
        if (e.target === e.currentTarget && !saving) onClose?.()
      }}
    >
      <div
        className="cpm-modal"
        role="dialog"
        aria-modal="true"
        aria-label="تغییر نحوه پرداخت سفارش"
        onClick={(e) => e.stopPropagation()}
      >
        <div className="cpm-header">
          <h3>
            <span>تغییر نحوه پرداخت سفارش</span>
            <span dir="ltr" data-latin-digits="true">#{order.trackingCode}</span>
          </h3>
          <button type="button" className="cpm-close" onClick={onClose} disabled={saving}>
            ✕
          </button>
        </div>

        <form onSubmit={handleSubmit}>
          <div className="cpm-body">
            <div className="cpm-summary">
              <span>
                روش فعلی: <strong>{methodLabelFa(order.paymentMethod)}</strong>
              </span>
              <span>
                مبلغ سفارش: <strong>{toPersianNumber(orderTotal)} تومان</strong>
              </span>
            </div>

            {error ? <div className="cpm-error">{error}</div> : null}

            <div className="cpm-field">
              <label>روش پرداخت جدید را انتخاب کنید:</label>
              <div className="cpm-methods-grid">
                {METHOD_OPTIONS.map((opt) => (
                  <button
                    key={opt.value}
                    type="button"
                    className={`cpm-method-btn ${selectedMethod === opt.value ? 'cpm-method-btn--active' : ''}`}
                    onClick={() => setSelectedMethod(opt.value)}
                    disabled={saving}
                  >
                    {opt.label}
                  </button>
                ))}
              </div>
            </div>

            {selectedMethod !== 'Split' && selectedMethod !== 'Cash' ? (
              <div className="cpm-field">
                <label>کد پیگیری / ۴ رقم آخر کارت (اختیاری)</label>
                <input
                  type="text"
                  placeholder="مثلاً ۵۸۴۲ یا شماره پیگیری واریز..."
                  value={reference}
                  onChange={(e) => setReference(e.target.value)}
                  disabled={saving}
                />
              </div>
            ) : null}

            {selectedMethod === 'Split' ? (
              <div className="cpm-split-box">
                <div className="cpm-split-status">
                  <span>بخش‌های پرداخت ترکیبی</span>
                  <span className={splitRemaining === 0 ? 'cpm-split-status--ok' : 'cpm-split-status--bad'}>
                    {splitRemaining === 0
                      ? 'تراز کامل ✓'
                      : splitRemaining > 0
                        ? `باقی‌مانده: ${toPersianNumber(splitRemaining)} تومان`
                        : `اضافی: ${toPersianNumber(Math.abs(splitRemaining))} تومان`}
                  </span>
                </div>

                {legs.map((leg, idx) => (
                  <div key={leg._key} className="cpm-split-row">
                    <select
                      value={leg.method}
                      disabled={saving}
                      onChange={(e) =>
                        setLegs((prev) =>
                          prev.map((l) => (l._key === leg._key ? { ...l, method: e.target.value } : l)),
                        )
                      }
                    >
                      {SPLIT_LEG_METHODS.map((m) => (
                        <option key={m.value} value={m.value}>
                          {m.label}
                        </option>
                      ))}
                    </select>

                    <input
                      type="number"
                      min={0}
                      step={1000}
                      placeholder="مبلغ (تومان)"
                      disabled={saving}
                      value={leg.amount}
                      onChange={(e) =>
                        setLegs((prev) =>
                          prev.map((l) => (l._key === leg._key ? { ...l, amount: e.target.value } : l)),
                        )
                      }
                    />

                    <input
                      type="text"
                      placeholder="پیگیری (اختیاری)"
                      disabled={saving || leg.method === 'Cash'}
                      value={leg.reference}
                      onChange={(e) =>
                        setLegs((prev) =>
                          prev.map((l) => (l._key === leg._key ? { ...l, reference: e.target.value } : l)),
                        )
                      }
                    />

                    {legs.length > 2 ? (
                      <button
                        type="button"
                        className="cpm-close"
                        onClick={() => setLegs((prev) => prev.filter((l) => l._key !== leg._key))}
                        disabled={saving}
                      >
                        ✕
                      </button>
                    ) : (
                      <span style={{ fontSize: '0.72rem', color: 'var(--muted)', textAlign: 'center' }}>
                        {toPersianNumber(idx + 1)}
                      </span>
                    )}
                  </div>
                ))}

                {legs.length < 3 ? (
                  <button
                    type="button"
                    className="cpm-btn"
                    style={{ alignSelf: 'flex-start', padding: '0.32rem 0.65rem', fontSize: '0.76rem' }}
                    onClick={() =>
                      setLegs((prev) => [
                        ...prev,
                        {
                          _key: `l-${Date.now()}`,
                          method: 'Card',
                          amount: splitRemaining > 0 ? String(splitRemaining) : '',
                          reference: '',
                        },
                      ])
                    }
                    disabled={saving}
                  >
                    + افزودن بخش دیگر
                  </button>
                ) : null}
              </div>
            ) : null}

            <div className="cpm-field">
              <label>علت تغییر (اختیاری — در لاگ فعالیت ثبت می‌شود)</label>
              <input
                type="text"
                placeholder="مثلاً خرابی دستگاه کارت‌خوان..."
                value={reason}
                onChange={(e) => setReason(e.target.value)}
                disabled={saving}
              />
              <div className="cpm-reason-chips">
                {QUICK_REASONS.map((txt) => (
                  <button
                    key={txt}
                    type="button"
                    className="cpm-chip"
                    onClick={() => setReason(txt)}
                    disabled={saving}
                  >
                    {txt}
                  </button>
                ))}
              </div>
            </div>

            <div className="cpm-safe-note">
              تغییر نحوه پرداخت به‌صورت کاملاً ایمن در سفارش، ردیف پرداخت‌ها، سند حسابداری (صندوق / بانک) و لاگ فعالیت‌ها اعمال می‌شود و هیچ تغییری در موجودی انبار یا امتیاز باشگاه مشتریان ایجاد نمی‌کند.
            </div>
          </div>

          <div className="cpm-footer">
            <button type="button" className="cpm-btn" onClick={onClose} disabled={saving}>
              انصراف
            </button>
            <button type="submit" className="cpm-btn cpm-btn-primary" disabled={saving}>
              {saving ? 'در حال ثبت...' : 'تایید و تغییر نحوه پرداخت'}
            </button>
          </div>
        </form>
      </div>
    </div>
  )
}
