import { useCallback, useEffect, useState } from 'react'
import { hasPermission, PERMISSIONS } from '../utils/adminPermissions'
import { toPersianNumber } from '../utils/adminFormatters'
import { NumericInput } from './NumericInput.jsx'
import './PaymentMethodsPanel.css'

const PROVIDERS = [
  { value: 0, key: 'Sandbox', label: 'درگاه تست اختصاصی (Sandbox)' },
  { value: 1, key: 'ZarinPal', label: 'زرین‌پال (ZarinPal)' },
  { value: 2, key: 'BehPardakht', label: 'به‌پرداخت ملت (BehPardakht)' },
  { value: 3, key: 'Saman', label: 'درگاه سامان (SEP)' },
  { value: 4, key: 'Zibal', label: 'زیبال (Zibal)' },
  { value: 5, key: 'Custom', label: 'درگاه اختصاصی / سایر PSPها' },
]

const SANDBOX_OUTCOMES = [
  { value: 0, label: 'انتخاب دستی در صفحه شبیه‌ساز (توصیه‌شده)' },
  { value: 1, label: 'همیشه پرداخت موفق (Auto-Success)' },
  { value: 2, label: 'همیشه خطای بانکی (Auto-Fail)' },
  { value: 3, label: 'همیشه انصراف کاربر (Auto-Cancel)' },
]

const EMPTY_FORM = {
  id: '',
  key: '',
  title: '',
  providerType: 1,
  isEnabled: false,
  isDefault: false,
  isSandbox: false,
  merchantId: '',
  terminalPassword: '',
  callbackUrl: 'https://sugarista.ir/api/payments/callback',
  sandboxDefaultOutcome: 0,
  sandboxDelayMs: 400,
  description: '',
  displayOrder: 1,
}

function providerLabel(val) {
  return PROVIDERS.find((p) => p.value === val || p.key === val)?.label || String(val || '')
}

export function PaymentMethodsPanel({ session, apiRequest, getReadableError }) {
  const canUpdate = hasPermission(session, PERMISSIONS['site-settings'].update)
  const [items, setItems] = useState([])
  const [callbackInfo, setCallbackInfo] = useState(null)
  const [loading, setLoading] = useState(true)
  const [saving, setSaving] = useState(false)
  const [togglingId, setTogglingId] = useState('')
  const [testingSandbox, setTestingSandbox] = useState(false)
  const [testResult, setTestResult] = useState(null)
  const [copiedKey, setCopiedKey] = useState('')
  const [feedback, setFeedback] = useState('')
  const [error, setError] = useState('')
  const [showForm, setShowForm] = useState(false)
  const [form, setForm] = useState(EMPTY_FORM)

  const loadMethods = useCallback(async () => {
    if (!session?.token) return
    setLoading(true)
    setError('')
    try {
      const data = await apiRequest('/admin/payment-methods', { token: session.token })
      setItems(Array.isArray(data?.items) ? data.items : [])
      setCallbackInfo(data?.callbackInfo || null)
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setLoading(false)
    }
  }, [session?.token, apiRequest, getReadableError])

  useEffect(() => {
    loadMethods()
  }, [loadMethods])

  const copyText = async (key, text) => {
    try {
      await navigator.clipboard.writeText(String(text))
      setCopiedKey(key)
      setTimeout(() => setCopiedKey((c) => (c === key ? '' : c)), 1800)
    } catch {
      // ignore clipboard error
    }
  }

  const handleToggle = async (item) => {
    if (!canUpdate || togglingId) return
    setTogglingId(item.id)
    setError('')
    setFeedback('')
    try {
      const nextEnabled = !item.isEnabled
      await apiRequest(`/admin/payment-methods/${item.id}/toggle`, {
        method: 'POST',
        token: session.token,
        body: { isEnabled: nextEnabled },
      })
      setFeedback(
        nextEnabled
          ? `«${item.title}» فعال شد.`
          : `«${item.title}» غیرفعال شد.`,
      )
      await loadMethods()
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setTogglingId('')
    }
  }

  const handleEdit = (item) => {
    setForm({
      id: item.id,
      key: item.key,
      title: item.title,
      providerType: item.providerTypeValue ?? 0,
      isEnabled: Boolean(item.isEnabled),
      isDefault: Boolean(item.isDefault),
      isSandbox: Boolean(item.isSandbox),
      merchantId: item.merchantId || '',
      terminalPassword: '',
      callbackUrl: item.callbackUrl || 'https://sugarista.ir/api/payments/callback',
      sandboxDefaultOutcome: item.sandboxDefaultOutcomeValue ?? 0,
      sandboxDelayMs: item.sandboxDelayMs ?? 400,
      description: item.description || '',
      displayOrder: item.displayOrder ?? 0,
    })
    setShowForm(true)
    setFeedback('')
    setError('')
  }

  const handleSubmit = async (e) => {
    e.preventDefault()
    if (!canUpdate || saving) return
    setSaving(true)
    setError('')
    setFeedback('')
    try {
      const payload = {
        key: form.key || null,
        title: form.title,
        providerType: Number(form.providerType),
        isEnabled: Boolean(form.isEnabled),
        isDefault: Boolean(form.isDefault),
        isSandbox: Boolean(form.isSandbox) || Number(form.providerType) === 0,
        merchantId: form.merchantId || null,
        terminalPassword: form.terminalPassword ? form.terminalPassword : null,
        callbackUrl: form.callbackUrl || 'https://sugarista.ir/api/payments/callback',
        sandboxDefaultOutcome: Number(form.sandboxDefaultOutcome) || 0,
        sandboxDelayMs: Number(form.sandboxDelayMs) || 0,
        description: form.description || null,
        displayOrder: Number(form.displayOrder) || 0,
      }
      if (form.id) {
        await apiRequest(`/admin/payment-methods/${form.id}`, {
          method: 'PUT',
          token: session.token,
          body: payload,
        })
        setFeedback('تغییرات روش پرداخت ذخیره شد.')
      } else {
        await apiRequest('/admin/payment-methods', {
          method: 'POST',
          token: session.token,
          body: payload,
        })
        setFeedback('روش پرداخت جدید اضافه شد.')
      }
      setForm(EMPTY_FORM)
      setShowForm(false)
      await loadMethods()
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setSaving(false)
    }
  }

  const handleDelete = async (item) => {
    if (!canUpdate || item.isBuiltIn) return
    if (!window.confirm(`روش پرداخت «${item.title}» حذف شود؟`)) return
    setError('')
    try {
      await apiRequest(`/admin/payment-methods/${item.id}`, {
        method: 'DELETE',
        token: session.token,
      })
      setFeedback(`«${item.title}» حذف شد.`)
      await loadMethods()
    } catch (err) {
      setError(getReadableError(err))
    }
  }

  const handleSandboxTest = async () => {
    if (!canUpdate || testingSandbox) return
    setTestingSandbox(true)
    setTestResult(null)
    setError('')
    try {
      const res = await apiRequest('/admin/payment-methods/sandbox/test-transaction', {
        method: 'POST',
        token: session.token,
        body: { amount: 10000 },
      })
      setTestResult(res)
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setTestingSandbox(false)
    }
  }

  const cbUrl = callbackInfo?.productionCallbackUrl || 'https://sugarista.ir/api/payments/callback'
  const cbPort = callbackInfo?.callbackPort || 443
  const serverIp = callbackInfo?.serverIp || '193.176.242.144'

  return (
    <section id="settings-payment-methods" className="panel settings-section pmp-section">
      <div className="panel-head">
        <div className="settings-section-head">
          <span className="settings-section-badge">💳</span>
          <div>
            <h2>روش‌های پرداخت و درگاه سندباکس</h2>
            <p>مدیریت درگاه‌های پرداخت آنلاین، فعال/غیرفعال‌سازی درگاه تست اختصاصی (Sandbox) و اطلاعات کال‌بک بانکی</p>
          </div>
        </div>
        {canUpdate && (
          <button
            type="button"
            className="primary-button"
            onClick={() => {
              setForm(EMPTY_FORM)
              setShowForm((s) => !s)
            }}
          >
            {showForm ? 'بستن فرم' : '+ افزودن درگاه پرداخت'}
          </button>
        )}
      </div>

      {/* Callback Metadata Card for Iranian Bank PSPs */}
      <div className="pmp-callback-box">
        <div className="pmp-callback-head">
          <strong>اطلاعات فنی جهت ارائه به شرکت پرداخت‌یار / بانک (PSP)</strong>
          <span className="pmp-proto-pill">HTTPS • GET &amp; POST</span>
        </div>
        <div className="pmp-callback-grid">
          <div className="pmp-meta-tile">
            <span className="pmp-meta-label">آدرس کال‌بک (Callback URL)</span>
            <div className="pmp-meta-val-row">
              <code className="ltr-text">{cbUrl}</code>
              <button type="button" className="pmp-copy-btn" onClick={() => copyText('url', cbUrl)}>
                {copiedKey === 'url' ? 'کپی شد ✓' : 'کپی'}
              </button>
            </div>
          </div>
          <div className="pmp-meta-tile">
            <span className="pmp-meta-label">پورت کال‌بک (Port)</span>
            <div className="pmp-meta-val-row">
              <code className="ltr-text">{cbPort}</code>
              <button type="button" className="pmp-copy-btn" onClick={() => copyText('port', cbPort)}>
                {copiedKey === 'port' ? 'کپی شد ✓' : 'کپی'}
              </button>
            </div>
          </div>
          <div className="pmp-meta-tile">
            <span className="pmp-meta-label">آی‌پی سرور (Server IP)</span>
            <div className="pmp-meta-val-row">
              <code className="ltr-text">{serverIp}</code>
              <button type="button" className="pmp-copy-btn" onClick={() => copyText('ip', serverIp)}>
                {copiedKey === 'ip' ? 'کپی شد ✓' : 'کپی'}
              </button>
            </div>
          </div>
        </div>
      </div>

      {error && <p className="feedback feedback-error">{error}</p>}
      {feedback && <p className="feedback feedback-success">{feedback}</p>}

      {testResult && (
        <div className={`pmp-test-result ${testResult.success ? 'is-ok' : 'is-warn'}`}>
          <strong>{testResult.success ? '✓ تست درگاه سندباکس موفق بود' : '⚠ نتیجه شبیه‌سازی سندباکس'}</strong>
          <p>{testResult.message}</p>
          <div className="pmp-test-meta ltr-text">
            <span>Status: {testResult.status}</span>
            <span>Authority: {testResult.authority}</span>
            {testResult.referenceId && <span>RefId: {testResult.referenceId}</span>}
          </div>
        </div>
      )}

      {/* Add / Edit Payment Gateway Form */}
      {showForm && canUpdate && (
        <form className="pmp-form" onSubmit={handleSubmit}>
          <h3>{form.id ? `ویرایش: ${form.title}` : 'تعریف درگاه پرداخت جدید'}</h3>
          <div className="pmp-form-grid">
            <label className="pmp-field">
              <span>عنوان نمایشی *</span>
              <input
                required
                value={form.title}
                onChange={(e) => setForm((f) => ({ ...f, title: e.target.value }))}
                placeholder="مثلاً درگاه زرین‌پال / درگاه تست سندباکس"
              />
            </label>

            <label className="pmp-field">
              <span>نوع سرویس‌دهنده</span>
              <select
                disabled={form.key === 'sandbox'}
                value={form.providerType}
                onChange={(e) => {
                  const pt = Number(e.target.value)
                  setForm((f) => ({ ...f, providerType: pt, isSandbox: pt === 0 ? true : f.isSandbox }))
                }}
              >
                {PROVIDERS.map((p) => (
                  <option key={p.value} value={p.value}>{p.label}</option>
                ))}
              </select>
            </label>

            <label className="pmp-field">
              <span>مرچنت / ترمینال (Merchant / Terminal ID)</span>
              <input
                className="ltr-input"
                value={form.merchantId}
                onChange={(e) => setForm((f) => ({ ...f, merchantId: e.target.value }))}
                placeholder="شناسه پذیرنده یا کد ترمینال"
              />
            </label>

            <label className="pmp-field">
              <span>رمز ترمینال / کلید مخفی (اختیاری)</span>
              <input
                type="password"
                className="ltr-input"
                value={form.terminalPassword}
                onChange={(e) => setForm((f) => ({ ...f, terminalPassword: e.target.value }))}
                placeholder={form.id ? 'برای حفظ رمز قبلی خالی بگذارید' : 'در صورت نیاز PSP وارد کنید'}
              />
            </label>

            <label className="pmp-field">
              <span>آدرس کال‌بک (Callback URL)</span>
              <input
                className="ltr-input"
                value={form.callbackUrl}
                onChange={(e) => setForm((f) => ({ ...f, callbackUrl: e.target.value }))}
              />
            </label>

            {(form.isSandbox || Number(form.providerType) === 0) && (
              <>
                <label className="pmp-field">
                  <span>رفتار پیش‌فرض شبیه‌ساز سندباکس</span>
                  <select
                    value={form.sandboxDefaultOutcome}
                    onChange={(e) => setForm((f) => ({ ...f, sandboxDefaultOutcome: Number(e.target.value) }))}
                  >
                    {SANDBOX_OUTCOMES.map((o) => (
                      <option key={o.value} value={o.value}>{o.label}</option>
                    ))}
                  </select>
                </label>

                <label className="pmp-field">
                  <span>تأخیر شبیه‌سازی بانک (میلی‌ثانیه)</span>
                  <NumericInput
                    min={0}
                    max={5000}
                    value={form.sandboxDelayMs}
                    onValueChange={(v) => setForm((f) => ({ ...f, sandboxDelayMs: v }))}
                  />
                </label>
              </>
            )}
          </div>

          <label className="pmp-field">
            <span>توضیحات</span>
            <input
              value={form.description}
              onChange={(e) => setForm((f) => ({ ...f, description: e.target.value }))}
              placeholder="توضیح کوتاه برای مدیران..."
            />
          </label>

          <div className="pmp-checks">
            <label>
              <input
                type="checkbox"
                checked={form.isEnabled}
                onChange={(e) => setForm((f) => ({ ...f, isEnabled: e.target.checked }))}
              />
              <span>فعال باشد</span>
            </label>
            <label>
              <input
                type="checkbox"
                checked={form.isDefault}
                onChange={(e) => setForm((f) => ({ ...f, isDefault: e.target.checked }))}
              />
              <span>درگاه پیش‌فرض سایت</span>
            </label>
            {form.key !== 'sandbox' && (
              <label>
                <input
                  type="checkbox"
                  checked={form.isSandbox}
                  onChange={(e) => setForm((f) => ({ ...f, isSandbox: e.target.checked }))}
                />
                <span>حالت تست (Sandbox)</span>
              </label>
            )}
          </div>

          <div className="pmp-form-actions">
            <button type="submit" className="primary-button" disabled={saving}>
              {saving ? 'در حال ذخیره...' : 'ذخیره روش پرداخت'}
            </button>
            <button
              type="button"
              className="ghost-button"
              onClick={() => {
                setShowForm(false)
                setForm(EMPTY_FORM)
              }}
            >
              انصراف
            </button>
          </div>
        </form>
      )}

      {/* Payment Methods List */}
      <div className="pmp-list">
        {loading ? (
          <p className="pmp-empty">در حال بارگذاری روش‌های پرداخت...</p>
        ) : items.length === 0 ? (
          <p className="pmp-empty">روش پرداختی تعریف نشده است.</p>
        ) : (
          items.map((item) => (
            <article
              key={item.id}
              className={`pmp-card ${item.isSandbox ? 'is-sandbox' : ''} ${item.isEnabled ? 'is-active' : ''}`}
            >
              <div className="pmp-card-main">
                <div className="pmp-card-title-row">
                  <strong>{item.title}</strong>
                  {item.isSandbox && <span className="pmp-badge pmp-badge--sandbox">سندباکس / تست</span>}
                  {item.isDefault && <span className="pmp-badge pmp-badge--default">پیش‌فرض</span>}
                  <span className={`pmp-badge ${item.isEnabled ? 'pmp-badge--on' : 'pmp-badge--off'}`}>
                    {item.isEnabled ? 'فعال' : 'غیرفعال'}
                  </span>
                </div>
                <div className="pmp-card-sub">
                  <span>{providerLabel(item.providerTypeValue)}</span>
                  {item.merchantId && <span className="ltr-text">ID: {item.merchantId}</span>}
                  {item.isSandbox && (
                    <span>تأخیر شبیه‌ساز: {toPersianNumber(item.sandboxDelayMs)}ms</span>
                  )}
                </div>
                {item.description && <p className="pmp-card-desc">{item.description}</p>}
              </div>

              <div className="pmp-card-actions">
                {canUpdate && (
                  <label className="pmp-toggle-label" title={item.isEnabled ? 'غیرفعال‌سازی' : 'فعال‌سازی'}>
                    <span className={`switch ${item.isEnabled ? 'switch-on' : ''}`}>
                      <input
                        type="checkbox"
                        disabled={togglingId === item.id}
                        checked={Boolean(item.isEnabled)}
                        onChange={() => handleToggle(item)}
                      />
                      <span className="switch-track">
                        <span className="switch-thumb" />
                      </span>
                    </span>
                  </label>
                )}

                {canUpdate && item.isBuiltIn && (
                  <button
                    type="button"
                    className="ghost-button"
                    disabled={testingSandbox || !item.isEnabled}
                    onClick={handleSandboxTest}
                    title={!item.isEnabled ? 'ابتدا درگاه سندباکس را فعال کنید' : 'اجرای تراکنش تستی'}
                  >
                    {testingSandbox ? 'در حال تست...' : 'تست تراکنش'}
                  </button>
                )}

                {canUpdate && (
                  <button type="button" className="ghost-button" onClick={() => handleEdit(item)}>
                    تنظیمات
                  </button>
                )}

                {canUpdate && !item.isBuiltIn && (
                  <button type="button" className="ghost-button pmp-danger-btn" onClick={() => handleDelete(item)}>
                    حذف
                  </button>
                )}
              </div>
            </article>
          ))
        )}
      </div>
    </section>
  )
}
