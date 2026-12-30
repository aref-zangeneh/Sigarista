import { useCallback, useEffect, useState } from 'react'
import { useAdmin } from '../context/AdminContext'
import { apiRequest, getReadableError } from '../utils/adminApi'
import { formatDateTime, toPersianNumber } from '../utils/adminFormatters'
import { hasPermission, PERMISSIONS } from '../utils/adminPermissions'
import { NumericInput } from '../components/NumericInput.jsx'
import './PaymentMethodsPage.css'

const PROVIDERS = [
  { value: 3, key: 'Saman', label: 'درگاه پرداخت الکترونیک سامان (سپ / SEP)' },
  { value: 0, key: 'Sandbox', label: 'درگاه تست اختصاصی (Sandbox)' },
  { value: 1, key: 'ZarinPal', label: 'زرین‌پال (ZarinPal)' },
  { value: 2, key: 'BehPardakht', label: 'به‌پرداخت ملت (BehPardakht)' },
  { value: 4, key: 'Zibal', label: 'زیبال (Zibal)' },
  { value: 5, key: 'Custom', label: 'درگاه اختصاصی / سایر PSPها' },
]

const SANDBOX_OUTCOMES = [
  { value: 0, label: 'انتخاب دستی در صفحه شبیه‌ساز (توصیه‌شده)' },
  { value: 1, label: 'همیشه پرداخت موفق (Auto-Success)' },
  { value: 2, label: 'همیشه خطای بانکی (Auto-Fail)' },
  { value: 3, label: 'همیشه انصراف کاربر (Auto-Cancel)' },
]

const DEFAULT_SEP_SETTINGS = {
  redirectMethod: 'PostForm',
  getMethodCallback: false,
  useNeoPg: false,
  tokenExpiryInMin: 20,
  sendCellNumber: true,
  useTxnRandomSessionKey: true,
  amountMultiplier: 10,
  settlementMode: 'Single',
  wageRials: 0,
  settlementIbans: [],
  allowedCardHashes: [],
  resNum1Template: '{TrackingCode}',
  resNum2Template: 'Sugarista',
  resNum3Template: '',
  resNum4Template: '',
  tokenEndpointUrl: 'https://sep.shaparak.ir/onlinepg/onlinepg',
  paymentPageUrl: 'https://sep.shaparak.ir/OnlinePG/OnlinePG',
  sendTokenUrl: 'https://sep.shaparak.ir/OnlinePG/SendToken',
  verifyEndpointUrl: 'https://sep.shaparak.ir/verifyTxnRandomSessionkey/ipg/VerifyTransaction',
  reverseEndpointUrl: 'https://sep.shaparak.ir/verifyTxnRandomSessionkey/ipg/ReverseTransaction',
  verifyRetryCount: 3,
}

const EMPTY_FORM = {
  id: '',
  key: '',
  title: '',
  providerType: 3,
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
  sepSettings: { ...DEFAULT_SEP_SETTINGS },
}

const TX_STATUS_META = {
  Initiated: { label: 'شروع‌شده', tone: 'neutral' },
  TokenIssued: { label: 'در انتظار پرداخت', tone: 'info' },
  CallbackReceived: { label: 'در حال تایید', tone: 'info' },
  Verified: { label: 'تاییدشده (موفق)', tone: 'success' },
  Failed: { label: 'ناموفق', tone: 'danger' },
  Cancelled: { label: 'انصراف کاربر', tone: 'warn' },
  Reversed: { label: 'برگشت‌خورده (Reverse)', tone: 'warn' },
  DoubleSpendBlocked: { label: 'ضدتکرار مسدودشده', tone: 'danger' },
  AmountMismatchReversed: { label: 'مغایرت مبلغ / برگشت', tone: 'danger' },
}

function providerLabel(val) {
  return PROVIDERS.find((p) => p.value === val || p.key === val)?.label || String(val || '')
}

function formatToman(val) {
  return `${Math.round(Number(val) || 0).toLocaleString('fa-IR')} ت`
}

function formatRial(val) {
  return `${Math.round(Number(val) || 0).toLocaleString('fa-IR')} ریال`
}

function mergeSepSettings(raw) {
  if (!raw || typeof raw !== 'object') {
    return { ...DEFAULT_SEP_SETTINGS, settlementIbans: [], allowedCardHashes: [] }
  }
  return {
    ...DEFAULT_SEP_SETTINGS,
    ...raw,
    settlementIbans: Array.isArray(raw.settlementIbans) ? raw.settlementIbans : [],
    allowedCardHashes: Array.isArray(raw.allowedCardHashes) ? raw.allowedCardHashes : [],
  }
}

export function PaymentMethodsPage() {
  const { session } = useAdmin()
  const canUpdate = hasPermission(session, PERMISSIONS['site-settings'].update)

  const [activeTab, setActiveTab] = useState('gateways') // 'gateways' | 'transactions'
  const [items, setItems] = useState([])
  const [callbackInfo, setCallbackInfo] = useState(null)
  const [stats, setStats] = useState(null)
  const [loading, setLoading] = useState(true)
  const [saving, setSaving] = useState(false)
  const [busyId, setBusyId] = useState('')
  const [testResult, setTestResult] = useState(null)
  const [copiedKey, setCopiedKey] = useState('')
  const [feedback, setFeedback] = useState('')
  const [error, setError] = useState('')

  const [showForm, setShowForm] = useState(false)
  const [form, setForm] = useState(EMPTY_FORM)
  const [openSepSections, setOpenSepSections] = useState({
    core: true,
    settlement: false,
    security: false,
    advanced: false,
  })
  const [cardInput, setCardInput] = useState('')
  const [cardHashing, setCardHashing] = useState(false)

  // Transactions tab state
  const [txRows, setTxRows] = useState([])
  const [txLoading, setTxLoading] = useState(false)
  const [txPage, setTxPage] = useState(1)
  const [txTotalPages, setTxTotalPages] = useState(1)
  const [txTotalCount, setTxTotalCount] = useState(0)
  const [txSearch, setTxSearch] = useState('')
  const [txStatusFilter, setTxStatusFilter] = useState('')
  const [reversingId, setReversingId] = useState('')

  const loadMethods = useCallback(async () => {
    if (!session?.token) return
    setLoading(true)
    setError('')
    try {
      const data = await apiRequest('/admin/payment-methods', { token: session.token })
      setItems(Array.isArray(data?.items) ? data.items : [])
      setCallbackInfo(data?.callbackInfo || null)
      setStats(data?.stats || null)
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setLoading(false)
    }
  }, [session?.token])

  const loadTransactions = useCallback(
    async (targetPage = txPage) => {
      if (!session?.token) return
      setTxLoading(true)
      try {
        const qs = new URLSearchParams({
          page: String(targetPage),
          pageSize: '20',
        })
        if (txStatusFilter) qs.set('status', txStatusFilter)
        if (txSearch.trim()) qs.set('search', txSearch.trim())
        const data = await apiRequest(`/admin/payment-methods/transactions?${qs.toString()}`, {
          token: session.token,
        })
        setTxRows(Array.isArray(data?.items) ? data.items : [])
        setTxPage(Number(data?.page || 1))
        setTxTotalPages(Math.max(1, Number(data?.totalPages || 1)))
        setTxTotalCount(Number(data?.totalCount || 0))
      } catch (err) {
        setError(getReadableError(err))
      } finally {
        setTxLoading(false)
      }
    },
    [session?.token, txPage, txSearch, txStatusFilter],
  )

  useEffect(() => {
    loadMethods()
  }, [loadMethods])

  useEffect(() => {
    if (activeTab === 'transactions') {
      loadTransactions(1)
    }
  }, [activeTab, txStatusFilter, loadTransactions])

  const copyText = async (key, text) => {
    try {
      await navigator.clipboard.writeText(String(text))
      setCopiedKey(key)
      window.setTimeout(() => setCopiedKey((c) => (c === key ? '' : c)), 1800)
    } catch {
      // ignore clipboard errors
    }
  }

  const updateSep = (patch) => {
    setForm((prev) => ({
      ...prev,
      sepSettings: { ...prev.sepSettings, ...patch },
    }))
  }

  const toggleSepSection = (key) => {
    setOpenSepSections((prev) => ({ ...prev, [key]: !prev[key] }))
  }

  const openSepPresetForm = () => {
    setForm({
      ...EMPTY_FORM,
      key: 'saman-sep',
      title: 'درگاه پرداخت اینترنتی سامان (سپ)',
      providerType: 3,
      isEnabled: false,
      isDefault: false,
      isSandbox: false,
      callbackUrl: callbackInfo?.productionCallbackUrl || 'https://sugarista.ir/api/payments/callback',
      description: 'پرداخت آنلاین امن با کلیه کارت‌های عضو شتاب از طریق درگاه پرداخت الکترونیک سامان (SEP).',
      displayOrder: 1,
      sepSettings: { ...DEFAULT_SEP_SETTINGS, settlementIbans: [], allowedCardHashes: [] },
    })
    setOpenSepSections({ core: true, settlement: false, security: false, advanced: false })
    setShowForm(true)
    setError('')
    setFeedback('')
  }

  const handleEdit = (item) => {
    const sep = mergeSepSettings(item.sepSettings)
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
      sepSettings: sep,
    })
    setOpenSepSections({
      core: true,
      settlement: sep.settlementMode !== 'Single' || sep.settlementIbans.length > 0 || Number(sep.wageRials) > 0,
      security: sep.allowedCardHashes.length > 0,
      advanced: false,
    })
    setShowForm(true)
    setFeedback('')
    setError('')
  }

  const handleToggle = async (item) => {
    if (!canUpdate || busyId) return
    setBusyId(item.id)
    setError('')
    setFeedback('')
    try {
      const nextEnabled = !item.isEnabled
      await apiRequest(`/admin/payment-methods/${item.id}/toggle`, {
        method: 'POST',
        token: session.token,
        body: { isEnabled: nextEnabled },
      })
      setFeedback(nextEnabled ? `«${item.title}» فعال شد.` : `«${item.title}» غیرفعال شد.`)
      await loadMethods()
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setBusyId('')
    }
  }

  const handleSetDefault = async (item) => {
    if (!canUpdate || busyId) return
    setBusyId(item.id)
    setError('')
    setFeedback('')
    try {
      await apiRequest(`/admin/payment-methods/${item.id}/set-default`, {
        method: 'POST',
        token: session.token,
      })
      setFeedback(`«${item.title}» به عنوان درگاه پیش‌فرض انتخاب شد.`)
      await loadMethods()
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setBusyId('')
    }
  }

  const handleDelete = async (item) => {
    if (!canUpdate || item.isBuiltIn || busyId) return
    if (!window.confirm(`درگاه «${item.title}» حذف شود؟`)) return
    setBusyId(item.id)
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
    } finally {
      setBusyId('')
    }
  }

  const handleSubmit = async (e) => {
    e.preventDefault()
    if (!canUpdate || saving) return
    setSaving(true)
    setError('')
    setFeedback('')
    try {
      const isSaman = Number(form.providerType) === 3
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
        sepSettings: isSaman
          ? {
              ...form.sepSettings,
              tokenExpiryInMin: Number(form.sepSettings.tokenExpiryInMin) || 20,
              amountMultiplier: Number(form.sepSettings.amountMultiplier) === 1 ? 1 : 10,
              wageRials: Math.max(0, Number(form.sepSettings.wageRials) || 0),
              verifyRetryCount: Number(form.sepSettings.verifyRetryCount) || 3,
              settlementIbans: (form.sepSettings.settlementIbans || []).map((row) => ({
                iban: (row.iban || '').trim(),
                shareMode: row.shareMode || 'Percent',
                shareValue: Number(row.shareValue) || 0,
                purchaseId: (row.purchaseId || '').trim() || null,
                label: (row.label || '').trim() || null,
              })),
            }
          : null,
      }

      if (form.id) {
        await apiRequest(`/admin/payment-methods/${form.id}`, {
          method: 'PUT',
          token: session.token,
          body: payload,
        })
        setFeedback('تنظیمات درگاه پرداخت با موفقیت ذخیره شد.')
      } else {
        await apiRequest('/admin/payment-methods', {
          method: 'POST',
          token: session.token,
          body: payload,
        })
        setFeedback('درگاه پرداخت جدید با موفقیت ایجاد شد.')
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

  const handleTestSep = async (item) => {
    if (!canUpdate || busyId) return
    setBusyId(item.id)
    setTestResult(null)
    setError('')
    try {
      const res = await apiRequest(`/admin/payment-methods/${item.id}/test-sep`, {
        method: 'POST',
        token: session.token,
      })
      setTestResult({
        type: 'sep',
        success: Boolean(res?.configValid && res?.endpointReachable),
        title: res?.configValid && res?.endpointReachable
          ? `✓ بررسی درگاه سامان (${item.title}) موفق بود`
          : `⚠ نتیجه بررسی درگاه سامان (${item.title})`,
        message: res?.summary,
        errors: res?.validationErrors || [],
        meta: [
          res?.configValid ? 'پیکربندی معتبر' : 'پیکربندی ناقص',
          res?.endpointReachable ? `اتصال برقرار (${res.latencyMs}ms)` : 'عدم دسترسی شبکه',
          res?.httpStatusCode ? `HTTP ${res.httpStatusCode}` : null,
        ].filter(Boolean),
      })
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setBusyId('')
    }
  }

  const handleTestSandbox = async () => {
    if (!canUpdate || busyId) return
    setBusyId('sandbox-test')
    setTestResult(null)
    setError('')
    try {
      const res = await apiRequest('/admin/payment-methods/sandbox/test-transaction', {
        method: 'POST',
        token: session.token,
        body: { amount: 10000 },
      })
      setTestResult({
        type: 'sandbox',
        success: Boolean(res?.success),
        title: res?.success ? '✓ تست درگاه سندباکس موفق بود' : '⚠ نتیجه شبیه‌سازی سندباکس',
        message: res?.message,
        errors: [],
        meta: [
          res?.status ? `Status: ${res.status}` : null,
          res?.authority ? `Authority: ${res.authority}` : null,
          res?.referenceId ? `RefId: ${res.referenceId}` : null,
        ].filter(Boolean),
      })
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setBusyId('')
    }
  }

  const handleAddCardHash = async () => {
    if (!cardInput.trim() || cardHashing) return
    setCardHashing(true)
    setError('')
    try {
      const res = await apiRequest('/admin/payment-methods/hash-card', {
        method: 'POST',
        token: session.token,
        body: { cardNumber: cardInput },
      })
      if (res?.hash) {
        const existing = form.sepSettings.allowedCardHashes || []
        if (existing.length >= 10) {
          setError('حداکثر ۱۰ کارت مجاز (HashedCardNumber) قابل ثبت است.')
        } else if (!existing.includes(res.hash)) {
          updateSep({ allowedCardHashes: [...existing, res.hash] })
        }
        setCardInput('')
      }
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setCardHashing(false)
    }
  }

  const addSettlementRow = () => {
    const current = form.sepSettings.settlementIbans || []
    if (current.length >= 9) return
    updateSep({
      settlementIbans: [
        ...current,
        {
          iban: '',
          shareMode: current.length === 0 ? 'Percent' : 'Remainder',
          shareValue: current.length === 0 ? 100 : 0,
          purchaseId: '',
          label: current.length === 0 && form.sepSettings.settlementMode === 'Government' ? 'شبای دولتی (ردیف اول)' : '',
        },
      ],
    })
  }

  const updateSettlementRow = (idx, patch) => {
    const next = (form.sepSettings.settlementIbans || []).map((row, i) =>
      i === idx ? { ...row, ...patch } : row,
    )
    updateSep({ settlementIbans: next })
  }

  const removeSettlementRow = (idx) => {
    updateSep({
      settlementIbans: (form.sepSettings.settlementIbans || []).filter((_, i) => i !== idx),
    })
  }

  const handleReverseTx = async (tx) => {
    if (!canUpdate || reversingId) return
    const ok = window.confirm(
      `آیا از برگشت وجه (Reverse) تراکنش شماره ${tx.resNum} به مبلغ ${formatToman(tx.amountToman)} اطمینان دارید؟ مبلغ به حساب دارنده کارت بازمی‌گردد.`,
    )
    if (!ok) return

    setReversingId(tx.id)
    setError('')
    setFeedback('')
    try {
      const res = await apiRequest(`/admin/payment-methods/transactions/${tx.id}/reverse`, {
        method: 'POST',
        token: session.token,
      })
      setFeedback(res?.message || 'برگشت وجه با موفقیت انجام شد.')
      await Promise.all([loadTransactions(txPage), loadMethods()])
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setReversingId('')
    }
  }

  const cbUrl = callbackInfo?.productionCallbackUrl || 'https://sugarista.ir/api/payments/callback'
  const cbPort = callbackInfo?.callbackPort || 443
  const serverIp = callbackInfo?.serverIp || '193.176.242.144'
  const activeDefaultGateway = items.find((g) => g.isEnabled && g.isDefault) || items.find((g) => g.isEnabled) || null
  const hasSamanConfigured = items.some((g) => g.providerType === 'Saman')
  const isSamanForm = Number(form.providerType) === 3

  return (
    <div className="pm-page">
      <header className="pm-hero">
        <div className="pm-hero-text">
          <h1>روش‌های پرداخت و درگاه‌های بانکی</h1>
          <p>مدیریت کامل درگاه پرداخت الکترونیک سامان (سپ)، درگاه سندباکس و مانیتورینگ تراکنش‌های آنلاین</p>
        </div>
        {canUpdate && (
          <div className="pm-hero-actions">
            {!hasSamanConfigured && (
              <button type="button" className="primary-button" onClick={openSepPresetForm}>
                + راه‌اندازی سریع درگاه سامان (سپ)
              </button>
            )}
            <button
              type="button"
              className={hasSamanConfigured ? 'primary-button' : 'secondary-button'}
              onClick={() => {
                if (showForm && !form.id) {
                  setShowForm(false)
                } else {
                  openSepPresetForm()
                }
              }}
            >
              {showForm ? 'بستن فرم' : '+ افزودن درگاه پرداخت'}
            </button>
          </div>
        )}
      </header>

      {/* Minimal KPI Summary Strip */}
      <div className="pm-kpi-grid">
        <div className="pm-kpi-card">
          <span className="pm-kpi-label">درگاه فعال پیش‌فرض</span>
          <strong className={`pm-kpi-val ${activeDefaultGateway ? 'is-ok' : 'is-muted'}`}>
            {activeDefaultGateway ? activeDefaultGateway.title : 'هیچ درگاهی فعال نیست'}
          </strong>
          <small className="pm-kpi-sub">
            {activeDefaultGateway
              ? activeDefaultGateway.isSandbox
                ? 'حالت تست (Sandbox)'
                : 'آماده دریافت پرداخت واقعی'
              : 'یک درگاه را فعال کنید'}
          </small>
        </div>
        <div className="pm-kpi-card">
          <span className="pm-kpi-label">تراکنش‌های تاییدشده</span>
          <strong className="pm-kpi-val">{toPersianNumber(stats?.verifiedCount ?? 0)}</strong>
          <small className="pm-kpi-sub">{formatToman(stats?.verifiedAmountToman ?? 0)}</small>
        </div>
        <div className="pm-kpi-card">
          <span className="pm-kpi-label">ناموفق / لغو کاربر</span>
          <strong className="pm-kpi-val">{toPersianNumber(stats?.failedCount ?? 0)}</strong>
          <small className="pm-kpi-sub">بدون کسر نهایی از سفارش</small>
        </div>
        <div className="pm-kpi-card">
          <span className="pm-kpi-label">برگشت وجه / ضدتکرار</span>
          <strong className="pm-kpi-val">
            {toPersianNumber((stats?.reversedCount ?? 0) + (stats?.doubleSpendBlockedCount ?? 0))}
          </strong>
          <small className="pm-kpi-sub">
            {toPersianNumber(stats?.reversedCount ?? 0)} برگشت · {toPersianNumber(stats?.doubleSpendBlockedCount ?? 0)} ضدتکرار
          </small>
        </div>
      </div>

      {/* Minimal Tab Switcher */}
      <div className="pm-tabs" role="tablist">
        <button
          type="button"
          role="tab"
          aria-selected={activeTab === 'gateways'}
          className={`pm-tab ${activeTab === 'gateways' ? 'is-active' : ''}`}
          onClick={() => setActiveTab('gateways')}
        >
          درگاه‌ها و تنظیمات
          <span className="pm-tab-count">{toPersianNumber(items.length)}</span>
        </button>
        <button
          type="button"
          role="tab"
          aria-selected={activeTab === 'transactions'}
          className={`pm-tab ${activeTab === 'transactions' ? 'is-active' : ''}`}
          onClick={() => setActiveTab('transactions')}
        >
          تراکنش‌های درگاه بانکی
          <span className="pm-tab-count">
            {toPersianNumber(
              (stats?.verifiedCount ?? 0) + (stats?.failedCount ?? 0) + (stats?.reversedCount ?? 0),
            )}
          </span>
        </button>
      </div>

      {error && <div className="feedback feedback-error">{error}</div>}
      {feedback && <div className="feedback feedback-success">{feedback}</div>}

      {testResult && (
        <div className={`pm-test-banner ${testResult.success ? 'is-ok' : 'is-warn'}`}>
          <div className="pm-test-banner-head">
            <strong>{testResult.title}</strong>
            <button type="button" className="pm-close-x" onClick={() => setTestResult(null)} aria-label="بستن">
              ×
            </button>
          </div>
          <p>{testResult.message}</p>
          {testResult.errors?.length > 0 && (
            <ul className="pm-test-errors">
              {testResult.errors.map((errText, i) => (
                <li key={i}>{errText}</li>
              ))}
            </ul>
          )}
          {testResult.meta?.length > 0 && (
            <div className="pm-test-meta ltr-text">
              {testResult.meta.map((m, i) => (
                <span key={i}>{m}</span>
              ))}
            </div>
          )}
        </div>
      )}

      {activeTab === 'gateways' && (
        <div className="pm-tab-body">
          {/* Technical Callback & IP Bar */}
          <section className="pm-callback-strip">
            <div className="pm-callback-strip-head">
              <strong>مشخصات فنی جهت ثبت در پنل سپ (پرداخت الکترونیک سامان)</strong>
              <span className="pm-proto-pill">HTTPS • POST &amp; GET</span>
            </div>
            <div className="pm-callback-grid">
              <div className="pm-meta-tile">
                <span>آدرس بازگشت (Callback / RedirectUrl)</span>
                <div className="pm-meta-row">
                  <code className="ltr-text">{cbUrl}</code>
                  <button type="button" className="pm-copy-btn" onClick={() => copyText('url', cbUrl)}>
                    {copiedKey === 'url' ? 'کپی شد ✓' : 'کپی'}
                  </button>
                </div>
              </div>
              <div className="pm-meta-tile">
                <span>پورت</span>
                <div className="pm-meta-row">
                  <code className="ltr-text">{cbPort}</code>
                  <button type="button" className="pm-copy-btn" onClick={() => copyText('port', cbPort)}>
                    {copiedKey === 'port' ? 'کپی شد ✓' : 'کپی'}
                  </button>
                </div>
              </div>
              <div className="pm-meta-tile">
                <span>آی‌پی سرور (IP Whitelist در سپ)</span>
                <div className="pm-meta-row">
                  <code className="ltr-text">{serverIp}</code>
                  <button type="button" className="pm-copy-btn" onClick={() => copyText('ip', serverIp)}>
                    {copiedKey === 'ip' ? 'کپی شد ✓' : 'کپی'}
                  </button>
                </div>
              </div>
            </div>
          </section>

          {/* Add / Edit Gateway Form */}
          {showForm && canUpdate && (
            <form className="pm-form-card" onSubmit={handleSubmit}>
              <div className="pm-form-head">
                <h2>{form.id ? `ویرایش درگاه: ${form.title}` : 'تعریف درگاه پرداخت جدید'}</h2>
                <button type="button" className="pm-close-x" onClick={() => setShowForm(false)} aria-label="بستن">
                  ×
                </button>
              </div>

              <div className="pm-grid-2">
                <label className="pm-field">
                  <span>عنوان نمایشی *</span>
                  <input
                    required
                    value={form.title}
                    onChange={(e) => setForm((f) => ({ ...f, title: e.target.value }))}
                    placeholder="درگاه پرداخت اینترنتی سامان (سپ)"
                  />
                </label>

                <label className="pm-field">
                  <span>سرویس‌دهنده پرداخت (PSP)</span>
                  <select
                    disabled={form.key === 'sandbox'}
                    value={form.providerType}
                    onChange={(e) => {
                      const pt = Number(e.target.value)
                      setForm((f) => ({
                        ...f,
                        providerType: pt,
                        isSandbox: pt === 0 ? true : false,
                      }))
                    }}
                  >
                    {PROVIDERS.map((p) => (
                      <option key={p.value} value={p.value}>
                        {p.label}
                      </option>
                    ))}
                  </select>
                </label>

                <label className="pm-field">
                  <span>{isSamanForm ? 'شماره ترمینال سپ (TerminalId / MID) *' : 'شناسه پذیرنده (Merchant / Terminal ID)'}</span>
                  <input
                    className="ltr-input"
                    required={isSamanForm && form.isEnabled}
                    value={form.merchantId}
                    onChange={(e) => setForm((f) => ({ ...f, merchantId: e.target.value }))}
                    placeholder={isSamanForm ? 'مثلاً 14012345 (عدد صحیح اعلامی از سپ)' : 'شناسه پذیرنده'}
                  />
                </label>

                <label className="pm-field">
                  <span>رمز ترمینال / پنل گزارش سپ (اختیاری)</span>
                  <input
                    type="password"
                    className="ltr-input"
                    value={form.terminalPassword}
                    onChange={(e) => setForm((f) => ({ ...f, terminalPassword: e.target.value }))}
                    placeholder={form.id ? 'برای حفظ رمز قبلی خالی بگذارید' : 'با رمزنگاری امن ذخیره می‌شود'}
                  />
                </label>

                <label className="pm-field pm-field-wide">
                  <span>آدرس بازگشت (RedirectUrl / Callback URL)</span>
                  <input
                    className="ltr-input"
                    value={form.callbackUrl}
                    onChange={(e) => setForm((f) => ({ ...f, callbackUrl: e.target.value }))}
                    placeholder="https://sugarista.ir/api/payments/callback"
                  />
                </label>

                <label className="pm-field pm-field-wide">
                  <span>توضیحات کوتاه برای مشتری (اختیاری)</span>
                  <input
                    value={form.description}
                    onChange={(e) => setForm((f) => ({ ...f, description: e.target.value }))}
                    placeholder="پرداخت آنلاین امن با کلیه کارت‌های عضو شتاب"
                  />
                </label>
              </div>

              {/* Sandbox-specific options */}
              {(Number(form.providerType) === 0 || form.isSandbox) && (
                <div className="pm-subbox">
                  <h4>تنظیمات شبیه‌ساز سندباکس</h4>
                  <div className="pm-grid-2">
                    <label className="pm-field">
                      <span>نتیجه پیش‌فرض شبیه‌ساز</span>
                      <select
                        value={form.sandboxDefaultOutcome}
                        onChange={(e) => setForm((f) => ({ ...f, sandboxDefaultOutcome: Number(e.target.value) }))}
                      >
                        {SANDBOX_OUTCOMES.map((o) => (
                          <option key={o.value} value={o.value}>
                            {o.label}
                          </option>
                        ))}
                      </select>
                    </label>
                    <label className="pm-field">
                      <span>تأخیر شبیه‌سازی (میلی‌ثانیه)</span>
                      <NumericInput
                        value={form.sandboxDelayMs}
                        onChange={(val) => setForm((f) => ({ ...f, sandboxDelayMs: Number(val) || 0 }))}
                        placeholder="400"
                      />
                    </label>
                  </div>
                </div>
              )}

              {/* Full Dynamic Saman SEP Options */}
              {isSamanForm && (
                <div className="pm-sep-accordions">
                  {/* Section 1: Core SEP Connection & Behavior */}
                  <div className="pm-acc">
                    <button type="button" className="pm-acc-head" onClick={() => toggleSepSection('core')}>
                      <span>۱. تنظیمات اتصال، Neo-PG و رفتار درگاه سامان (سپ)</span>
                      <span className="pm-acc-chevron">{openSepSections.core ? '▾' : '◂'}</span>
                    </button>
                    {openSepSections.core && (
                      <div className="pm-acc-body">
                        <div className="pm-grid-2">
                          <label className="pm-field">
                            <span>روش هدایت خریدار به درگاه</span>
                            <select
                              value={form.sepSettings.redirectMethod}
                              onChange={(e) =>
                                updateSep({
                                  redirectMethod: e.target.value,
                                  getMethodCallback: e.target.value === 'PostForm' ? form.sepSettings.getMethodCallback : false,
                                })
                              }
                            >
                              <option value="PostForm">ارسال فرم خودکار POST (استاندارد و توصیه‌شده)</option>
                              <option value="GetSendToken">لینک مستقیم GET (SendToken?token=...)</option>
                            </select>
                          </label>

                          <label className="pm-field">
                            <span>مدت اعتبار توکن (TokenExpiryInMin — ۲۰ تا ۳۶۰۰ دقیقه)</span>
                            <NumericInput
                              value={form.sepSettings.tokenExpiryInMin}
                              onChange={(val) => updateSep({ tokenExpiryInMin: Number(val) || 20 })}
                              placeholder="20"
                            />
                          </label>

                          <label className="pm-field">
                            <span>واحد تبدیل مبلغ ارسالی به سپ</span>
                            <select
                              value={form.sepSettings.amountMultiplier}
                              onChange={(e) => updateSep({ amountMultiplier: Number(e.target.value) })}
                            >
                              <option value={10}>تومان به ریال (ضریب ۱۰ — استاندارد شوگریستا)</option>
                              <option value={1}>بدون تبدیل (ضریب ۱ — فقط اگر قیمت‌ها ریالی باشد)</option>
                            </select>
                          </label>

                          <label className="pm-field">
                            <span>مبلغ کارمزد اختیاری تسهیم (Wage به ریال)</span>
                            <NumericInput
                              value={form.sepSettings.wageRials}
                              onChange={(val) => updateSep({ wageRials: Number(val) || 0 })}
                              placeholder="0"
                            />
                          </label>
                        </div>

                        <div className="pm-toggles-grid">
                          <label className="pm-toggle-item">
                            <input
                              type="checkbox"
                              checked={Boolean(form.sepSettings.sendCellNumber)}
                              onChange={(e) => updateSep({ sendCellNumber: e.target.checked })}
                            />
                            <div>
                              <strong>ارسال شماره موبایل خریدار (CellNumber)</strong>
                              <small>نمایش لیست کارت‌های ذخیره‌شده خریدار در صفحه سپ برای پرداخت سریع‌تر</small>
                            </div>
                          </label>

                          <label className="pm-toggle-item">
                            <input
                              type="checkbox"
                              checked={Boolean(form.sepSettings.useTxnRandomSessionKey)}
                              onChange={(e) => updateSep({ useTxnRandomSessionKey: e.target.checked })}
                            />
                            <div>
                              <strong>کلید امنیتی تصادفی (TxnRandomSessionKey)</strong>
                              <small>تولید کلید تصادفی رمزنگاری‌شده برای هر توکن و تطبیق در مرحله Verify</small>
                            </div>
                          </label>

                          <label className="pm-toggle-item">
                            <input
                              type="checkbox"
                              checked={Boolean(form.sepSettings.useNeoPg)}
                              onChange={(e) => updateSep({ useNeoPg: e.target.checked })}
                            />
                            <div>
                              <strong>درگاه نسل جدید Neo-PG (هدر X-IPG-Url)</strong>
                              <small>در صورت فعال بودن روی ترمینال، هدایت خودکار به آدرس X-IPG-Url ارسالی سپ</small>
                            </div>
                          </label>

                          <label className="pm-toggle-item">
                            <input
                              type="checkbox"
                              disabled={form.sepSettings.redirectMethod !== 'PostForm'}
                              checked={Boolean(form.sepSettings.getMethodCallback)}
                              onChange={(e) => updateSep({ getMethodCallback: e.target.checked })}
                            />
                            <div>
                              <strong>بازگشت با متد GET (GetMethod=true)</strong>
                              <small>دریافت پارامترهای بازگشت در QueryString (فقط در حالت هدایت POST)</small>
                            </div>
                          </label>
                        </div>
                      </div>
                    )}
                  </div>

                  {/* Section 2: Multi-Account Settlement & Government Purchase */}
                  <div className="pm-acc">
                    <button type="button" className="pm-acc-head" onClick={() => toggleSepSection('settlement')}>
                      <span>
                        ۲. تسهیم چندحسابی و خرید دولتی با شناسه
                        {form.sepSettings.settlementMode !== 'Single' && (
                          <em className="pm-acc-badge">
                            {form.sepSettings.settlementMode === 'Government' ? 'دولتی' : 'چندحسابی'} (
                            {toPersianNumber(form.sepSettings.settlementIbans.length)} شبا)
                          </em>
                        )}
                      </span>
                      <span className="pm-acc-chevron">{openSepSections.settlement ? '▾' : '◂'}</span>
                    </button>
                    {openSepSections.settlement && (
                      <div className="pm-acc-body">
                        <div className="pm-mode-pills">
                          {[
                            { key: 'Single', label: 'تسویه عادی تک‌حسابی (پیش‌فرض)' },
                            { key: 'MultiAccount', label: 'تسهیم به چند حساب (تا ۹ شبا)' },
                            { key: 'Government', label: 'خرید دولتی با شناسه (TranType=Government)' },
                          ].map((m) => (
                            <button
                              key={m.key}
                              type="button"
                              className={`pm-mode-pill ${form.sepSettings.settlementMode === m.key ? 'is-active' : ''}`}
                              onClick={() => updateSep({ settlementMode: m.key })}
                            >
                              {m.label}
                            </button>
                          ))}
                        </div>

                        {form.sepSettings.settlementMode !== 'Single' && (
                          <div className="pm-settlement-box">
                            <p className="pm-hint">
                              {form.sepSettings.settlementMode === 'Government'
                                ? 'طبق مستند سپ، ردیف اول باید شبای دولتی همراه با شناسه ۳۰ رقمی (PurchaseId) باشد. برای سایر شباهای عادی در صورت خالی ماندن شناسه، به‌صورت خودکار ۳۰ رقم صفر ارسال می‌شود.'
                                : 'حداکثر ۹ شماره شبا (IR + ۲۴ رقم) قابل تعریف است. مجموع سهم‌ها به‌صورت خودکار با کل مبلغ ریالی سفارش تطبیق داده می‌شود.'}
                            </p>

                            {(form.sepSettings.settlementIbans || []).map((row, idx) => (
                              <div key={idx} className="pm-iban-row">
                                <div className="pm-iban-row-head">
                                  <strong>
                                    حساب #{toPersianNumber(idx + 1)}
                                    {idx === 0 && form.sepSettings.settlementMode === 'Government' ? ' (شبای دولتی الزامی)' : ''}
                                  </strong>
                                  <button
                                    type="button"
                                    className="pm-link-danger"
                                    onClick={() => removeSettlementRow(idx)}
                                  >
                                    حذف
                                  </button>
                                </div>
                                <div className="pm-iban-grid">
                                  <label className="pm-field">
                                    <span>شماره شبا (IBAN) *</span>
                                    <input
                                      className="ltr-input"
                                      value={row.iban || ''}
                                      onChange={(e) => updateSettlementRow(idx, { iban: e.target.value })}
                                      placeholder="IR000000000000000000000000"
                                    />
                                  </label>
                                  <label className="pm-field">
                                    <span>نحوه سهم‌بندی</span>
                                    <select
                                      value={row.shareMode || 'Percent'}
                                      onChange={(e) => updateSettlementRow(idx, { shareMode: e.target.value })}
                                    >
                                      <option value="Percent">درصدی (%)</option>
                                      <option value="FixedRial">مبلغ ثابت (ریال)</option>
                                      <option value="Remainder">باقیمانده مبلغ</option>
                                    </select>
                                  </label>
                                  {row.shareMode !== 'Remainder' && (
                                    <label className="pm-field">
                                      <span>{row.shareMode === 'FixedRial' ? 'مبلغ (ریال)' : 'درصد سهم'}</span>
                                      <NumericInput
                                        value={row.shareValue ?? 0}
                                        onChange={(val) => updateSettlementRow(idx, { shareValue: Number(val) || 0 })}
                                      />
                                    </label>
                                  )}
                                  <label className="pm-field">
                                    <span>شناسه واریز ۳۰ رقمی (PurchaseId)</span>
                                    <input
                                      className="ltr-input"
                                      maxLength={30}
                                      value={row.purchaseId || ''}
                                      onChange={(e) => updateSettlementRow(idx, { purchaseId: e.target.value })}
                                      placeholder={
                                        idx === 0 && form.sepSettings.settlementMode === 'Government'
                                          ? 'الزامی — ۳۰ رقم عددی'
                                          : 'اختیاری (در حالت ترکیبی ۳۰ صفر خودکار)'
                                      }
                                    />
                                  </label>
                                  <label className="pm-field">
                                    <span>عنوان حساب (اختیاری)</span>
                                    <input
                                      value={row.label || ''}
                                      onChange={(e) => updateSettlementRow(idx, { label: e.target.value })}
                                      placeholder="مثلاً حساب اصلی کافه"
                                    />
                                  </label>
                                </div>
                              </div>
                            ))}

                            {(form.sepSettings.settlementIbans || []).length < 9 && (
                              <button type="button" className="secondary-button" onClick={addSettlementRow}>
                                + افزودن حساب شبا ({toPersianNumber((form.sepSettings.settlementIbans || []).length)} از ۹)
                              </button>
                            )}
                          </div>
                        )}
                      </div>
                    )}
                  </div>

                  {/* Section 3: Card Hash Restriction & Report Tags */}
                  <div className="pm-acc">
                    <button type="button" className="pm-acc-head" onClick={() => toggleSepSection('security')}>
                      <span>
                        ۳. محدودیت کارت مجاز (HashedCardNumber) و فیلدهای گزارش سپ (ResNum1..4)
                        {form.sepSettings.allowedCardHashes.length > 0 && (
                          <em className="pm-acc-badge">
                            {toPersianNumber(form.sepSettings.allowedCardHashes.length)} کارت مجاز
                          </em>
                        )}
                      </span>
                      <span className="pm-acc-chevron">{openSepSections.security ? '▾' : '◂'}</span>
                    </button>
                    {openSepSections.security && (
                      <div className="pm-acc-body">
                        <div className="pm-card-hash-box">
                          <span className="pm-sublabel">
                            محدود کردن پرداخت به کارت‌های خاص (حداکثر ۱۰ کارت — فقط هش MD5 ذخیره می‌شود و شماره کارت هرگز ذخیره نمی‌گردد)
                          </span>
                          <div className="pm-card-hash-row">
                            <input
                              className="ltr-input"
                              value={cardInput}
                              maxLength={19}
                              onChange={(e) => setCardInput(e.target.value)}
                              placeholder="شماره کارت ۱۶ رقمی جهت تبدیل امن به هش MD5..."
                            />
                            <button
                              type="button"
                              className="secondary-button"
                              disabled={cardHashing || !cardInput.trim()}
                              onClick={handleAddCardHash}
                            >
                              {cardHashing ? 'در حال هش...' : 'محاسبه MD5 و افزودن'}
                            </button>
                          </div>
                          {form.sepSettings.allowedCardHashes.length > 0 && (
                            <div className="pm-hash-chips">
                              {form.sepSettings.allowedCardHashes.map((hash) => (
                                <span key={hash} className="pm-hash-chip ltr-text">
                                  <code>{hash}</code>
                                  <button
                                    type="button"
                                    onClick={() =>
                                      updateSep({
                                        allowedCardHashes: form.sepSettings.allowedCardHashes.filter((h) => h !== hash),
                                      })
                                    }
                                    aria-label="حذف هش"
                                  >
                                    ×
                                  </button>
                                </span>
                              ))}
                            </div>
                          )}
                        </div>

                        <div className="pm-resnum-box">
                          <span className="pm-sublabel">
                            فیلدهای گزارش‌گیری پنل پذیرنده سپ (حداکثر ۵۰ کاراکتر — متغیرهای مجاز: <code>{'{TrackingCode}'}</code>،{' '}
                            <code>{'{CustomerName}'}</code>، <code>{'{CustomerPhone}'}</code>، <code>{'{Channel}'}</code>)
                          </span>
                          <div className="pm-grid-2">
                            {['resNum1Template', 'resNum2Template', 'resNum3Template', 'resNum4Template'].map((field, i) => (
                              <label key={field} className="pm-field">
                                <span>ResNum{i + 1}</span>
                                <input
                                  maxLength={50}
                                  value={form.sepSettings[field] || ''}
                                  onChange={(e) => updateSep({ [field]: e.target.value })}
                                  placeholder="اختیاری"
                                />
                              </label>
                            ))}
                          </div>
                        </div>
                      </div>
                    )}
                  </div>

                  {/* Section 4: Advanced Endpoints & Verify Retries */}
                  <div className="pm-acc">
                    <button type="button" className="pm-acc-head" onClick={() => toggleSepSection('advanced')}>
                      <span>۴. تنظیمات پیشرفته آدرس وب‌سرویس‌ها و تلاش مجدد Verify</span>
                      <span className="pm-acc-chevron">{openSepSections.advanced ? '▾' : '◂'}</span>
                    </button>
                    {openSepSections.advanced && (
                      <div className="pm-acc-body">
                        <div className="pm-grid-2">
                          <label className="pm-field">
                            <span>آدرس دریافت توکن (Token Endpoint)</span>
                            <input
                              className="ltr-input"
                              value={form.sepSettings.tokenEndpointUrl}
                              onChange={(e) => updateSep({ tokenEndpointUrl: e.target.value })}
                            />
                          </label>
                          <label className="pm-field">
                            <span>آدرس صفحه پرداخت POST</span>
                            <input
                              className="ltr-input"
                              value={form.sepSettings.paymentPageUrl}
                              onChange={(e) => updateSep({ paymentPageUrl: e.target.value })}
                            />
                          </label>
                          <label className="pm-field">
                            <span>آدرس تایید تراکنش (VerifyTransaction)</span>
                            <input
                              className="ltr-input"
                              value={form.sepSettings.verifyEndpointUrl}
                              onChange={(e) => updateSep({ verifyEndpointUrl: e.target.value })}
                            />
                          </label>
                          <label className="pm-field">
                            <span>آدرس برگشت تراکنش (ReverseTransaction)</span>
                            <input
                              className="ltr-input"
                              value={form.sepSettings.reverseEndpointUrl}
                              onChange={(e) => updateSep({ reverseEndpointUrl: e.target.value })}
                            />
                          </label>
                          <label className="pm-field">
                            <span>تعداد تلاش مجدد Verify در خطای شبکه (۱ تا ۵)</span>
                            <NumericInput
                              value={form.sepSettings.verifyRetryCount}
                              onChange={(val) => updateSep({ verifyRetryCount: Number(val) || 3 })}
                            />
                          </label>
                        </div>
                        <button
                          type="button"
                          className="secondary-button"
                          onClick={() =>
                            updateSep({
                              tokenEndpointUrl: DEFAULT_SEP_SETTINGS.tokenEndpointUrl,
                              paymentPageUrl: DEFAULT_SEP_SETTINGS.paymentPageUrl,
                              sendTokenUrl: DEFAULT_SEP_SETTINGS.sendTokenUrl,
                              verifyEndpointUrl: DEFAULT_SEP_SETTINGS.verifyEndpointUrl,
                              reverseEndpointUrl: DEFAULT_SEP_SETTINGS.reverseEndpointUrl,
                              verifyRetryCount: 3,
                            })
                          }
                        >
                          بازنشانی به آدرس‌های رسمی سپ
                        </button>
                      </div>
                    )}
                  </div>
                </div>
              )}

              <div className="pm-form-checks">
                <label className="pm-inline-check">
                  <input
                    type="checkbox"
                    checked={form.isEnabled}
                    onChange={(e) => setForm((f) => ({ ...f, isEnabled: e.target.checked }))}
                  />
                  <span>درگاه فعال باشد</span>
                </label>
                <label className="pm-inline-check">
                  <input
                    type="checkbox"
                    checked={form.isDefault}
                    onChange={(e) => setForm((f) => ({ ...f, isDefault: e.target.checked }))}
                  />
                  <span>درگاه پیش‌فرض پرداخت آنلاین</span>
                </label>
              </div>

              <div className="pm-form-footer">
                <button type="submit" className="primary-button" disabled={saving}>
                  {saving ? 'در حال ذخیره...' : form.id ? 'ذخیره تغییرات' : 'ایجاد درگاه'}
                </button>
                <button type="button" className="secondary-button" onClick={() => setShowForm(false)}>
                  انصراف
                </button>
              </div>
            </form>
          )}

          {/* Configured Gateways Cards */}
          {loading ? (
            <p className="pm-empty">در حال بارگذاری درگاه‌های پرداخت...</p>
          ) : (
            <div className="pm-cards-grid">
              {items.map((item) => {
                const sep = item.sepSettings
                return (
                  <article
                    key={item.id}
                    className={`pm-card ${item.isEnabled ? 'is-enabled' : 'is-disabled'} ${
                      item.isDefault ? 'is-default' : ''
                    }`}
                  >
                    <div className="pm-card-head">
                      <div>
                        <div className="pm-card-badges">
                          <span className={`pm-pill ${item.isEnabled ? 'pm-pill-ok' : 'pm-pill-off'}`}>
                            {item.isEnabled ? 'فعال' : 'غیرفعال'}
                          </span>
                          {item.isDefault && <span className="pm-pill pm-pill-primary">پیش‌فرض</span>}
                          {item.providerType === 'Saman' && <span className="pm-pill pm-pill-sep">SEP سامان</span>}
                          {item.isSandbox && <span className="pm-pill pm-pill-sandbox">Sandbox</span>}
                        </div>
                        <h3>{item.title}</h3>
                        <span className="pm-card-provider">{providerLabel(item.providerType)}</span>
                      </div>

                      {canUpdate && (
                        <button
                          type="button"
                          className={`pm-switch ${item.isEnabled ? 'is-on' : ''}`}
                          disabled={busyId === item.id}
                          onClick={() => handleToggle(item)}
                          title={item.isEnabled ? 'غیرفعال‌سازی' : 'فعال‌سازی'}
                          aria-label={item.isEnabled ? 'غیرفعال‌سازی درگاه' : 'فعال‌سازی درگاه'}
                        >
                          <span className="pm-switch-thumb" />
                        </button>
                      )}
                    </div>

                    {item.description && <p className="pm-card-desc">{item.description}</p>}

                    <div className="pm-card-meta">
                      {item.merchantId && (
                        <span>
                          {item.providerType === 'Saman' ? 'ترمینال:' : 'مرچنت:'}{' '}
                          <code className="ltr-text">{item.merchantId}</code>
                        </span>
                      )}
                      {sep && (
                        <>
                          <span>هدایت: {sep.redirectMethod === 'GetSendToken' ? 'GET' : 'POST'}</span>
                          {sep.useNeoPg && <span className="pm-tag-accent">Neo-PG</span>}
                          {sep.getMethodCallback && <span>کال‌بک GET</span>}
                          {sep.useTxnRandomSessionKey && <span>SessionKey امن</span>}
                          {sep.settlementMode !== 'Single' && (
                            <span className="pm-tag-accent">
                              {sep.settlementMode === 'Government' ? 'دولتی' : 'تسهیم'} (
                              {toPersianNumber(sep.settlementIbans?.length || 0)} شبا)
                            </span>
                          )}
                          {sep.allowedCardHashes?.length > 0 && (
                            <span>محدود به {toPersianNumber(sep.allowedCardHashes.length)} کارت</span>
                          )}
                          <span>انقضا: {toPersianNumber(sep.tokenExpiryInMin)} دقیقه</span>
                        </>
                      )}
                    </div>

                    <div className="pm-card-actions">
                      {canUpdate && (
                        <button type="button" className="secondary-button" onClick={() => handleEdit(item)}>
                          تنظیمات
                        </button>
                      )}
                      {canUpdate && item.isEnabled && !item.isDefault && (
                        <button
                          type="button"
                          className="secondary-button"
                          disabled={busyId === item.id}
                          onClick={() => handleSetDefault(item)}
                        >
                          انتخاب پیش‌فرض
                        </button>
                      )}
                      {canUpdate && item.providerType === 'Saman' && (
                        <button
                          type="button"
                          className="secondary-button"
                          disabled={busyId === item.id}
                          onClick={() => handleTestSep(item)}
                        >
                          {busyId === item.id ? 'در حال بررسی...' : 'تست اتصال سپ'}
                        </button>
                      )}
                      {canUpdate && item.isBuiltIn && (
                        <button
                          type="button"
                          className="secondary-button"
                          disabled={busyId === 'sandbox-test' || !item.isEnabled}
                          onClick={handleTestSandbox}
                        >
                          {busyId === 'sandbox-test' ? 'در حال تست...' : 'تست سلامت'}
                        </button>
                      )}
                      {canUpdate && !item.isBuiltIn && (
                        <button
                          type="button"
                          className="pm-btn-danger"
                          disabled={busyId === item.id}
                          onClick={() => handleDelete(item)}
                        >
                          حذف
                        </button>
                      )}
                    </div>
                  </article>
                )
              })}
            </div>
          )}
        </div>
      )}

      {activeTab === 'transactions' && (
        <div className="pm-tab-body">
          <div className="pm-tx-toolbar">
            <form
              className="pm-tx-search"
              onSubmit={(e) => {
                e.preventDefault()
                loadTransactions(1)
              }}
            >
              <input
                value={txSearch}
                onChange={(e) => setTxSearch(e.target.value)}
                placeholder="جستجو بر اساس ResNum، RefNum، RRN، کد سفارش یا شماره کارت..."
              />
              <button type="submit" className="secondary-button">
                جستجو
              </button>
            </form>

            <select
              className="pm-tx-filter"
              value={txStatusFilter}
              onChange={(e) => setTxStatusFilter(e.target.value)}
            >
              <option value="">همه وضعیت‌ها</option>
              <option value="Verified">تاییدشده (موفق)</option>
              <option value="Failed">ناموفق</option>
              <option value="Cancelled">انصراف کاربر</option>
              <option value="Reversed">برگشت‌خورده (Reverse)</option>
              <option value="DoubleSpendBlocked">ضدتکرار مسدودشده</option>
              <option value="TokenIssued">در انتظار پرداخت</option>
            </select>
          </div>

          {txLoading ? (
            <p className="pm-empty">در حال بارگذاری تراکنش‌ها...</p>
          ) : txRows.length === 0 ? (
            <div className="pm-empty-card">
              <p>تراکنش درگاه بانکی برای نمایش وجود ندارد.</p>
              <small>پس از انجام پرداخت آنلاین از طریق درگاه سامان (سپ)، جزئیات کامل هر تراکنش اینجا ثبت می‌شود.</small>
            </div>
          ) : (
            <>
              <div className="pm-tx-table-wrap">
                <table className="pm-tx-table">
                  <thead>
                    <tr>
                      <th>سفارش / ResNum</th>
                      <th>مبلغ</th>
                      <th>رسید و رهگیری (RefNum / RRN / کارت)</th>
                      <th>وضعیت</th>
                      <th>زمان</th>
                      <th>عملیات</th>
                    </tr>
                  </thead>
                  <tbody>
                    {txRows.map((tx) => {
                      const meta = TX_STATUS_META[tx.status] || { label: tx.status, tone: 'neutral' }
                      return (
                        <tr key={tx.id}>
                          <td>
                            <div className="pm-tx-cell-main">
                              {tx.trackingCode && <strong className="ltr-text">#{tx.trackingCode}</strong>}
                              <code className="pm-tx-code ltr-text">{tx.resNum}</code>
                            </div>
                          </td>
                          <td>
                            <div className="pm-tx-cell-main">
                              <strong>{formatToman(tx.amountToman)}</strong>
                              <small>{formatRial(tx.amountRials)}</small>
                            </div>
                          </td>
                          <td>
                            <div className="pm-tx-refs ltr-text">
                              {tx.rrn && <span>RRN: {tx.rrn}</span>}
                              {tx.traceNo && <span>Trace: {tx.traceNo}</span>}
                              {tx.maskedPan && <span>Card: {tx.maskedPan}</span>}
                              {tx.refNum && <span title={tx.refNum}>RefNum: {tx.refNum.slice(0, 18)}{tx.refNum.length > 18 ? '…' : ''}</span>}
                            </div>
                          </td>
                          <td>
                            <span className={`pm-status-badge tone-${meta.tone}`}>{meta.label}</span>
                            {tx.errorMessage && <div className="pm-tx-error">{tx.errorMessage}</div>}
                          </td>
                          <td className="pm-tx-time">{formatDateTime(tx.createdAt)}</td>
                          <td>
                            {canUpdate && tx.canReverse ? (
                              <button
                                type="button"
                                className="pm-btn-danger"
                                disabled={reversingId === tx.id}
                                onClick={() => handleReverseTx(tx)}
                                title="ارسال درخواست ReverseTransaction به سپ (تا ۵۰ دقیقه پس از تراکنش)"
                              >
                                {reversingId === tx.id
                                  ? 'در حال برگشت...'
                                  : `برگشت وجه (${toPersianNumber(tx.reverseRemainingMinutes)} دق)`}
                              </button>
                            ) : (
                              <span className="pm-tx-na">—</span>
                            )}
                          </td>
                        </tr>
                      )
                    })}
                  </tbody>
                </table>
              </div>

              {txTotalPages > 1 && (
                <div className="pm-pagination">
                  <button
                    type="button"
                    className="secondary-button"
                    disabled={txPage <= 1}
                    onClick={() => loadTransactions(txPage - 1)}
                  >
                    قبلی
                  </button>
                  <span>
                    صفحه {toPersianNumber(txPage)} از {toPersianNumber(txTotalPages)} ({toPersianNumber(txTotalCount)} تراکنش)
                  </span>
                  <button
                    type="button"
                    className="secondary-button"
                    disabled={txPage >= txTotalPages}
                    onClick={() => loadTransactions(txPage + 1)}
                  >
                    بعدی
                  </button>
                </div>
              )}
            </>
          )}
        </div>
      )}
    </div>
  )
}
