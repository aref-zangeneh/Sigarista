import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { useAdmin } from '../context/AdminContext'
import { apiRequest, getReadableError } from '../utils/adminApi'
import { formatDateTime, toPersianNumber } from '../utils/adminFormatters'
import { hasPermission, PERMISSIONS } from '../utils/adminPermissions'
import './AiAssistantPage.css'

const GEMINI_MODEL_PRESETS = [
  { value: 'gemini-2.5-flash', label: 'Gemini 2.5 Flash (سریع و پیشنهادی)' },
  { value: 'gemini-2.5-pro', label: 'Gemini 2.5 Pro (تحلیل عمیق‌تر)' },
  { value: 'gemini-2.0-flash', label: 'Gemini 2.0 Flash' },
]

const OPENAI_MODEL_PRESETS = [
  { value: 'google/gemini-2.0-flash-exp:free', label: 'OpenRouter: Gemini 2.0 Flash (رایگان)' },
  { value: 'meta-llama/llama-3.3-70b-instruct:free', label: 'OpenRouter: Llama 3.3 70B (رایگان)' },
  { value: 'qwen/qwen-2.5-72b-instruct:free', label: 'OpenRouter: Qwen 2.5 72B (رایگان)' },
  { value: 'gpt-4o-mini', label: 'GPT-4o Mini (سرویس‌های داخلی/OpenAI)' },
  { value: 'qwen2.5:7b', label: 'Ollama محلی: Qwen 2.5 7B (آفلاین)' },
]

const PROMPT_SUGGESTIONS = [
  'خلاصه فروش امروز و اقلام کم‌موجود انبار رو بهم گزارش بده',
  'لیست دسته‌بندی‌های منو رو نشون بده',
  'یک محصول جدید به اسم «آیس لاته پسته» در دسته آیس کافی با قیمت ۲۸۵۰۰۰ تومان و توضیح جذاب تعریف کن',
  'یک کد تخفیف ۱۵ درصدی با کد WINTER15 برای ۷ روز آینده بساز',
]

const CLOUDFLARE_WORKER_SNIPPET = `export default {
  async fetch(request) {
    const url = new URL(request.url);
    const target = "https://generativelanguage.googleapis.com" + url.pathname + url.search;
    const headers = new Headers(request.headers);
    headers.delete("host");
    return fetch(target, {
      method: request.method,
      headers,
      body: request.method === "GET" || request.method === "HEAD" ? undefined : request.body,
    });
  },
};`

const HYSTERIA_SOCKS_SNIPPET = `# فایل config.yaml برای کلاینت سبک Hysteria2 (فقط پراکسی محلی بدون VPN شدن سرور)
server: YOUR_VPS_IP:443
auth: YOUR_HYSTERIA2_PASSWORD

tls:
  sni: YOUR_SNI_DOMAIN
  insecure: false

# فقط پورت SOCKS5 و HTTP داخلی باز می‌شود (بدون TUN و بدون تغییر روت سرور!)
socks5:
  listen: 0.0.0.0:10808
http:
  listen: 0.0.0.0:10809`

const HYSTERIA_DOCKER_SNIPPET = `# افزودن سرویس سبک کلاینت Hysteria2 کنار api در docker-compose.override.yml
services:
  hysteria-proxy:
    image: tobyxdd/hysteria:v2
    restart: unless-stopped
    command: ["client", "-c", "/etc/hysteria/config.yaml"]
    volumes:
      - ./hysteria-config.yaml:/etc/hysteria/config.yaml:ro
    # هیچ پورتی به بیرون اینترنت باز نمی‌شود — فقط داخل شبکه Docker برای API در دسترس است!
    # سپس در تنظیمات همین صفحه، آدرس پراکسی را بزنید:
    # socks5://hysteria-proxy:10808`

function outcomeMeta(outcome) {
  switch (String(outcome || '').toLowerCase()) {
    case 'approved':
      return { label: 'تأیید و اجرا شد', tone: 'ok' }
    case 'proposed':
      return { label: 'پیشنهاد (منتظر تأیید)', tone: 'warn' }
    case 'read':
      return { label: 'خواندنی', tone: 'info' }
    case 'rejected':
      return { label: 'رد شد', tone: 'muted' }
    case 'blocked':
      return { label: 'مسدود (سیاست امنیتی)', tone: 'danger' }
    case 'failed':
      return { label: 'خطا', tone: 'danger' }
    default:
      return { label: 'موفق', tone: 'ok' }
  }
}

export function AiAssistantPage() {
  const { session } = useAdmin()
  const navigate = useNavigate()

  const canUse = hasPermission(session, PERMISSIONS['ai-assistant'].use)
  const canManage = hasPermission(session, PERMISSIONS['ai-assistant'].manage)
  const canViewLogs = canManage || hasPermission(session, PERMISSIONS['ai-assistant'].logs)

  const [activeTab, setActiveTab] = useState(() => (canUse ? 'chat' : canManage ? 'scopes' : 'logs'))
  const [status, setStatus] = useState(null)
  const [settings, setSettings] = useState(null)
  const [logs, setLogs] = useState([])
  const [loadingInit, setLoadingInit] = useState(true)
  const [banner, setBanner] = useState({ type: '', text: '' })

  // Chat state
  const [messages, setMessages] = useState([])
  const [pendingProposals, setPendingProposals] = useState([])
  const [draftMessage, setDraftMessage] = useState('')
  const [sendingChat, setSendingChat] = useState(false)
  const [busyProposalId, setBusyProposalId] = useState(null)
  const chatEndRef = useRef(null)

  // Settings form state
  const [form, setForm] = useState({
    enabled: true,
    provider: 'gemini',
    model: 'gemini-2.5-flash',
    apiKey: '',
    clearApiKey: false,
    customBaseUrl: '',
    proxyEnabled: false,
    proxyUrl: '',
    proxyUsername: '',
    proxyPassword: '',
    clearProxyPassword: false,
    maxToolSteps: 6,
    requestTimeoutSeconds: 45,
    enabledScopes: {},
  })
  const [savingSettings, setSavingSettings] = useState(false)
  const [togglingProxy, setTogglingProxy] = useState(false)
  const [testingConn, setTestingConn] = useState(false)
  const [testResult, setTestResult] = useState(null)
  const [copiedId, setCopiedId] = useState('')

  const showBanner = useCallback((type, text) => {
    setBanner({ type, text })
  }, [])

  const hydrateFormFromSettings = useCallback((data) => {
    const scopeMap = {}
    for (const s of data.scopes ?? []) {
      scopeMap[s.id] = Boolean(s.policyEnabled)
    }
    setForm({
      enabled: Boolean(data.enabled),
      provider: data.provider || 'gemini',
      model: data.model || 'gemini-2.5-flash',
      apiKey: '',
      clearApiKey: false,
      customBaseUrl: data.customBaseUrl || '',
      proxyEnabled: Boolean(data.proxyEnabled),
      proxyUrl: data.proxyUrl || '',
      proxyUsername: data.proxyUsername || '',
      proxyPassword: '',
      clearProxyPassword: false,
      maxToolSteps: Number(data.maxToolSteps) || 6,
      requestTimeoutSeconds: Number(data.requestTimeoutSeconds) || 45,
      enabledScopes: scopeMap,
    })
  }, [])

  const loadAll = useCallback(async () => {
    if (!session?.token) return
    setLoadingInit(true)
    try {
      const jobs = [apiRequest('/admin/ai-agent/status', { token: session.token })]
      if (canManage) jobs.push(apiRequest('/admin/ai-agent/settings', { token: session.token }))
      if (canUse) jobs.push(apiRequest('/admin/ai-agent/proposals', { token: session.token }))
      if (canViewLogs) jobs.push(apiRequest('/admin/ai-agent/logs?limit=100', { token: session.token }))

      const results = await Promise.all(jobs)
      let idx = 0
      setStatus(results[idx++])
      if (canManage) {
        const loadedSettings = results[idx++]
        setSettings(loadedSettings)
        hydrateFormFromSettings(loadedSettings)
      }
      if (canUse) {
        const list = results[idx++]
        setPendingProposals(Array.isArray(list) ? list : [])
      }
      if (canViewLogs) {
        const logList = results[idx++]
        setLogs(Array.isArray(logList) ? logList : [])
      }
    } catch (err) {
      showBanner('error', getReadableError(err))
    } finally {
      setLoadingInit(false)
    }
  }, [session?.token, canManage, canUse, canViewLogs, hydrateFormFromSettings, showBanner])

  useEffect(() => {
    loadAll()
  }, [loadAll])

  useEffect(() => {
    chatEndRef.current?.scrollIntoView({ behavior: 'smooth', block: 'end' })
  }, [messages, sendingChat])

  const groupedScopes = useMemo(() => {
    const source = settings?.scopes ?? status?.scopes ?? []
    const groups = new Map()
    for (const scope of source) {
      if (!groups.has(scope.sectionId)) {
        groups.set(scope.sectionId, {
          sectionId: scope.sectionId,
          sectionTitle: scope.sectionTitle,
          items: [],
        })
      }
      groups.get(scope.sectionId).items.push(scope)
    }
    return Array.from(groups.values())
  }, [settings, status])

  const activePendingCount = useMemo(
    () => pendingProposals.filter((p) => p.status === 'Pending').length,
    [pendingProposals],
  )

  const handleQuickProxyToggle = async () => {
    if (!canManage || togglingProxy) return
    const nextState = !(status?.proxyEnabled ?? form.proxyEnabled)
    setTogglingProxy(true)
    setBanner({ type: '', text: '' })
    try {
      const updated = await apiRequest('/admin/ai-agent/proxy-toggle', {
        method: 'POST',
        token: session.token,
        body: { proxyEnabled: nextState },
      })
      setSettings(updated)
      hydrateFormFromSettings(updated)
      const freshStatus = await apiRequest('/admin/ai-agent/status', { token: session.token })
      setStatus(freshStatus)
      showBanner(
        'success',
        nextState
          ? `پراکسی لحظه‌ای هوش مصنوعی روشن شد (${updated.proxyUrl}).`
          : 'پراکسی لحظه‌ای هوش مصنوعی خاموش شد.',
      )
    } catch (err) {
      showBanner('error', getReadableError(err))
    } finally {
      setTogglingProxy(false)
    }
  }

  const handleSaveSettings = async (overridePayload = null, successText = 'تنظیمات هوش مصنوعی با موفقیت ذخیره شد.') => {
    if (!canManage || savingSettings) return
    setSavingSettings(true)
    setBanner({ type: '', text: '' })
    try {
      const payload = overridePayload ?? {
        enabled: form.enabled,
        provider: form.provider,
        model: form.model.trim(),
        apiKey: form.apiKey.trim() || null,
        clearApiKey: form.clearApiKey,
        customBaseUrl: form.customBaseUrl.trim(),
        proxyEnabled: form.proxyEnabled,
        proxyUrl: form.proxyUrl.trim(),
        proxyUsername: form.proxyUsername.trim(),
        proxyPassword: form.proxyPassword.trim() || null,
        clearProxyPassword: form.clearProxyPassword,
        maxToolSteps: Number(form.maxToolSteps) || 6,
        requestTimeoutSeconds: Number(form.requestTimeoutSeconds) || 45,
        enabledScopes: form.enabledScopes,
      }

      const updated = await apiRequest('/admin/ai-agent/settings', {
        method: 'PUT',
        token: session.token,
        body: payload,
      })
      setSettings(updated)
      hydrateFormFromSettings(updated)
      const freshStatus = await apiRequest('/admin/ai-agent/status', { token: session.token })
      setStatus(freshStatus)
      showBanner('success', successText)
    } catch (err) {
      showBanner('error', getReadableError(err))
    } finally {
      setSavingSettings(false)
    }
  }

  const handleSetReadOnlySafeMode = () => {
    const nextScopes = { ...form.enabledScopes }
    for (const s of settings?.scopes ?? []) {
      if (s.isWrite) {
        nextScopes[s.id] = false
      }
    }
    setForm((prev) => ({ ...prev, enabledScopes: nextScopes }))
    handleSaveSettings(
      { enabledScopes: nextScopes },
      'حالت فقط خواندنی ایمن فعال شد — تمام دسترسی‌های نوشتنی ایجنت بسته شدند.',
    )
  }

  const handleTestConnection = async () => {
    if (!canManage || testingConn) return
    setTestingConn(true)
    setTestResult(null)
    try {
      const res = await apiRequest('/admin/ai-agent/test', {
        method: 'POST',
        token: session.token,
      })
      setTestResult(res)
    } catch (err) {
      setTestResult({
        success: false,
        message: getReadableError(err),
        proxyUsed: form.proxyEnabled,
        elapsedMs: 0,
      })
    } finally {
      setTestingConn(false)
    }
  }

  const handleSendChat = async (textOverride = null) => {
    const content = (textOverride ?? draftMessage).trim()
    if (!content || sendingChat || !canUse) return

    setBanner({ type: '', text: '' })
    const userTurn = { id: `u-${Date.now()}`, role: 'user', content }
    const historyPayload = messages
      .filter((m) => m.role === 'user' || m.role === 'assistant')
      .slice(-10)
      .map((m) => ({ role: m.role, content: m.content }))

    setMessages((prev) => [...prev, userTurn])
    setDraftMessage('')
    setSendingChat(true)

    try {
      const res = await apiRequest('/admin/ai-agent/chat', {
        method: 'POST',
        token: session.token,
        body: { message: content, history: historyPayload },
      })

      const assistantTurn = {
        id: `a-${Date.now()}`,
        role: 'assistant',
        content: res.reply,
        model: res.model,
        proxyUsed: res.proxyUsed,
        toolTraces: res.toolTraces ?? [],
        proposals: res.pendingProposals ?? [],
      }

      setMessages((prev) => [...prev, assistantTurn])
      if (Array.isArray(res.pendingProposals) && res.pendingProposals.length > 0) {
        setPendingProposals((prev) => {
          const existingIds = new Set(prev.map((p) => p.proposalId))
          const additions = res.pendingProposals.filter((p) => !existingIds.has(p.proposalId))
          return [...additions, ...prev]
        })
      }
      if (canViewLogs) {
        apiRequest('/admin/ai-agent/logs?limit=100', { token: session.token })
          .then((list) => setLogs(Array.isArray(list) ? list : []))
          .catch(() => {})
      }
    } catch (err) {
      const errText = getReadableError(err)
      setMessages((prev) => [
        ...prev,
        {
          id: `e-${Date.now()}`,
          role: 'error',
          content: errText,
        },
      ])
    } finally {
      setSendingChat(false)
    }
  }

  const updateProposalInState = (proposalId, updater) => {
    setPendingProposals((prev) =>
      prev.map((p) => (p.proposalId === proposalId ? updater(p) : p)),
    )
    setMessages((prev) =>
      prev.map((m) =>
        m.proposals?.length
          ? {
              ...m,
              proposals: m.proposals.map((p) => (p.proposalId === proposalId ? updater(p) : p)),
            }
          : m,
      ),
    )
  }

  const handleProposalDecision = async (proposalId, action) => {
    if (busyProposalId) return
    setBusyProposalId(proposalId)
    setBanner({ type: '', text: '' })
    try {
      const res = await apiRequest(`/admin/ai-agent/proposals/${proposalId}/${action}`, {
        method: 'POST',
        token: session.token,
      })

      updateProposalInState(proposalId, (p) => ({
        ...p,
        status: res.status,
        executionMessage: res.message,
        createdEntityId: res.entityId ?? p.createdEntityId,
      }))
      showBanner('success', res.message)
      if (canViewLogs) {
        apiRequest('/admin/ai-agent/logs?limit=100', { token: session.token })
          .then((list) => setLogs(Array.isArray(list) ? list : []))
          .catch(() => {})
      }
    } catch (err) {
      showBanner('error', getReadableError(err))
    } finally {
      setBusyProposalId(null)
    }
  }

  const handleCopySnippet = async (id, text) => {
    try {
      await navigator.clipboard.writeText(text)
      setCopiedId(id)
      window.setTimeout(() => setCopiedId(''), 2000)
    } catch {
      showBanner('error', 'کپی خودکار انجام نشد؛ لطفاً متن را دستی انتخاب و کپی کنید.')
    }
  }

  const renderProposalCard = (proposal) => {
    const isPending = proposal.status === 'Pending'
    const isExecuted = proposal.status === 'Executed'
    const isRejected = proposal.status === 'Rejected'
    const isExpired = proposal.status === 'Expired'
    const isBusy = busyProposalId === proposal.proposalId

    return (
      <div
        key={proposal.proposalId}
        className={`ai-proposal-card is-${String(proposal.status || 'pending').toLowerCase()}`}
      >
        <div className="ai-proposal-head">
          <div>
            <span className="ai-proposal-kicker">پیشنهاد عملیاتی ایجنت (نیازمند تأیید شما)</span>
            <h4>{proposal.title}</h4>
          </div>
          <span className={`ai-status-pill is-${isExecuted ? 'ok' : isPending ? 'warn' : 'muted'}`}>
            {isPending
              ? 'منتظر تأیید'
              : isExecuted
                ? 'اجرا شد'
                : isRejected
                  ? 'رد شد'
                  : isExpired
                    ? 'منقضی'
                    : proposal.status}
          </span>
        </div>

        <p className="ai-proposal-summary">{proposal.summary}</p>

        <dl className="ai-proposal-fields">
          {(proposal.previewFields ?? []).map((f, i) => (
            <div key={i} className="ai-proposal-field">
              <dt>{f.label}</dt>
              <dd>{f.value}</dd>
            </div>
          ))}
        </dl>

        {proposal.executionMessage ? (
          <p className={`ai-proposal-result ${isExecuted ? 'is-ok' : ''}`}>
            {proposal.executionMessage}
          </p>
        ) : null}

        <div className="ai-proposal-actions">
          {isPending ? (
            <>
              <button
                type="button"
                className="ai-btn-approve"
                disabled={isBusy}
                onClick={() => handleProposalDecision(proposal.proposalId, 'approve')}
              >
                {isBusy ? 'در حال ثبت...' : 'تأیید و ثبت نهایی'}
              </button>
              <button
                type="button"
                className="ghost-button"
                disabled={isBusy}
                onClick={() => handleProposalDecision(proposal.proposalId, 'reject')}
              >
                رد کردن
              </button>
            </>
          ) : null}

          {isExecuted && proposal.targetRoute ? (
            <button
              type="button"
              className="ghost-button"
              onClick={() => navigate(proposal.targetRoute)}
            >
              مشاهده در پنل ←
            </button>
          ) : null}
        </div>
      </div>
    )
  }

  return (
    <section className="ai-hub">
      {/* ── Dedicated AI Hub Header + Instant Momentary Proxy Control ── */}
      <header className="ai-hub-header panel">
        <div className="ai-hub-title-block">
          <div className="ai-hub-badge-row">
            <span className="ai-hub-eyebrow">AI AGENT HUB</span>
            <span className={`ai-status-pill is-${status?.enabled ? 'ok' : 'danger'}`}>
              {status?.enabled ? 'ایجنت فعال' : 'ایجنت متوقف'}
            </span>
            {status?.model ? (
              <span className="ai-status-pill is-info ltr-text">{status.model}</span>
            ) : null}
          </div>
          <h2>مرکز هوش مصنوعی و ایجنت شوگریستا</h2>
          <p>
            مدیریت کاملاً مجزا از تنظیمات سایت — با کنترل داینامیک سطح دسترسی هر بخش، تأیید اجباری
            قبل از هر تغییر دیتابیس و پراکسی لحظه‌ای اختصاصی.
          </p>
        </div>

        <div className="ai-hub-quick-controls">
          {canManage ? (
            <button
              type="button"
              className={`ai-proxy-switch ${status?.proxyEnabled ? 'is-on' : 'is-off'}`}
              disabled={togglingProxy || loadingInit}
              onClick={handleQuickProxyToggle}
              title="پراکسی فقط روی درخواست‌های هوش مصنوعی اعمال می‌شود و هیچ اثری روی بقیه سایت ندارد"
            >
              <span className="ai-proxy-dot" aria-hidden="true" />
              <span>
                پراکسی لحظه‌ای:{' '}
                <strong>{status?.proxyEnabled ? 'روشن' : 'خاموش'}</strong>
              </span>
            </button>
          ) : (
            <span className={`ai-status-pill is-${status?.proxyEnabled ? 'ok' : 'muted'}`}>
              پراکسی لحظه‌ای: {status?.proxyEnabled ? 'روشن' : 'خاموش'}
            </span>
          )}

          {status ? (
            <div className="ai-hub-counters">
              <span>خواندنی فعال: {toPersianNumber(status.activeReadScopeCount)}</span>
              <span>نوشتنی با تأیید: {toPersianNumber(status.activeWriteScopeCount)}</span>
            </div>
          ) : null}
        </div>
      </header>

      {banner.text ? (
        <p className={`feedback ${banner.type === 'error' ? 'feedback-error' : 'feedback-success'}`}>
          {banner.text}
        </p>
      ) : null}

      {/* ── Navigation Tabs ── */}
      <nav className="ai-tabs" aria-label="بخش‌های مرکز هوش مصنوعی">
        {canUse ? (
          <button
            type="button"
            className={`ai-tab-btn${activeTab === 'chat' ? ' is-active' : ''}`}
            onClick={() => setActiveTab('chat')}
          >
            گفتگو با ایجنت
            {activePendingCount > 0 ? (
              <span className="ai-tab-badge">{toPersianNumber(activePendingCount)}</span>
            ) : null}
          </button>
        ) : null}
        {canManage ? (
          <button
            type="button"
            className={`ai-tab-btn${activeTab === 'scopes' ? ' is-active' : ''}`}
            onClick={() => setActiveTab('scopes')}
          >
            دسترسی‌های داینامیک ایجنت
          </button>
        ) : null}
        {canManage ? (
          <button
            type="button"
            className={`ai-tab-btn${activeTab === 'connection' ? ' is-active' : ''}`}
            onClick={() => setActiveTab('connection')}
          >
            تنظیمات اتصال و پراکسی
          </button>
        ) : null}
        {canViewLogs ? (
          <button
            type="button"
            className={`ai-tab-btn${activeTab === 'logs' ? ' is-active' : ''}`}
            onClick={() => setActiveTab('logs')}
          >
            تاریخچه و لاگ عملیات
          </button>
        ) : null}
        <button
          type="button"
          className={`ai-tab-btn${activeTab === 'guide' ? ' is-active' : ''}`}
          onClick={() => setActiveTab('guide')}
        >
          راهنمای اتصال (Worker + Hysteria2)
        </button>
      </nav>

      {/* ═══════════════════════════════════════════════════════════════
          TAB 1: CHAT & HUMAN-IN-THE-LOOP APPROVALS
      ═══════════════════════════════════════════════════════════════ */}
      {activeTab === 'chat' && canUse ? (
        <div className="ai-chat-layout">
          <section className="panel ai-chat-panel">
            {!status?.isConfigured && !loadingInit ? (
              <div className="ai-callout is-warn">
                <strong>کلید API هنوز تنظیم نشده است.</strong>
                <span>
                  ابتدا از تب «تنظیمات اتصال و پراکسی» کلید API (مثلاً Gemini یا OpenRouter) و در
                  صورت نیاز پراکسی لحظه‌ای یا BaseUrl را تنظیم و تست کنید.
                </span>
                {canManage ? (
                  <button
                    type="button"
                    className="ghost-button"
                    onClick={() => setActiveTab('connection')}
                  >
                    رفتن به تنظیمات اتصال ←
                  </button>
                ) : null}
              </div>
            ) : null}

            <div className="ai-chat-messages">
              {messages.length === 0 ? (
                <div className="ai-chat-empty">
                  <h3>چطور می‌تونم کمکتون کنم؟</h3>
                  <p>
                    هر دستور مدیریتی را به فارسی طبیعی بنویسید. عملیات‌های خواندنی فوراً انجام
                    می‌شوند و برای هر تغییر در دیتابیس ابتدا کارت پیش‌نمایش و دکمه تأیید نمایش
                    داده می‌شود.
                  </p>
                  <div className="ai-prompt-chips">
                    {PROMPT_SUGGESTIONS.map((prompt, idx) => (
                      <button
                        key={idx}
                        type="button"
                        className="ai-prompt-chip"
                        disabled={sendingChat}
                        onClick={() => handleSendChat(prompt)}
                      >
                        {prompt}
                      </button>
                    ))}
                  </div>
                </div>
              ) : (
                messages.map((msg) => (
                  <article key={msg.id} className={`ai-msg is-${msg.role}`}>
                    <div className="ai-msg-meta">
                      <strong>
                        {msg.role === 'user'
                          ? 'شما'
                          : msg.role === 'error'
                            ? 'خطای سیستم'
                            : 'ایجنت شوگریستا'}
                      </strong>
                      {msg.model ? (
                        <span className="ai-msg-tags">
                          <code className="ltr-text">{msg.model}</code>
                          <span>{msg.proxyUsed ? '• پراکسی' : '• مستقیم/BaseUrl'}</span>
                        </span>
                      ) : null}
                    </div>

                    <div className="ai-msg-body">{msg.content}</div>

                    {msg.toolTraces?.length > 0 ? (
                      <div className="ai-trace-list">
                        {msg.toolTraces.map((trace, tIdx) => (
                          <span
                            key={tIdx}
                            className={`ai-trace-pill is-${trace.succeeded ? 'ok' : 'danger'}`}
                            title={trace.summary}
                          >
                            <code className="ltr-text">{trace.toolName}</code>
                            <span>{trace.summary}</span>
                          </span>
                        ))}
                      </div>
                    ) : null}

                    {msg.proposals?.length > 0 ? (
                      <div className="ai-msg-proposals">
                        {msg.proposals.map(renderProposalCard)}
                      </div>
                    ) : null}
                  </article>
                ))
              )}

              {sendingChat ? (
                <div className="ai-msg is-assistant is-thinking">
                  <div className="ai-msg-body">ایجنت در حال بررسی درخواست و ابزارهای مجاز است...</div>
                </div>
              ) : null}
              <div ref={chatEndRef} />
            </div>

            <form
              className="ai-chat-composer"
              onSubmit={(e) => {
                e.preventDefault()
                handleSendChat()
              }}
            >
              <textarea
                rows={2}
                placeholder="مثلاً: یک آیتم جدید به اسم آیس موکا کارامل در دسته آیس کافی با قیمت ۲۶۰ هزار تومان تعریف کن..."
                value={draftMessage}
                onChange={(e) => setDraftMessage(e.target.value)}
                onKeyDown={(e) => {
                  if (e.key === 'Enter' && !e.shiftKey) {
                    e.preventDefault()
                    handleSendChat()
                  }
                }}
                disabled={sendingChat}
              />
              <div className="ai-composer-actions">
                <button
                  type="submit"
                  disabled={sendingChat || !draftMessage.trim() || !status?.enabled}
                >
                  {sendingChat ? 'در حال پردازش...' : 'ارسال به ایجنت'}
                </button>
                {messages.length > 0 ? (
                  <button
                    type="button"
                    className="ghost-button"
                    onClick={() => setMessages([])}
                  >
                    پاک‌کردن چت
                  </button>
                ) : null}
              </div>
            </form>
          </section>

          <aside className="panel ai-chat-sidebar">
            <div className="ai-side-block">
              <h4>پیشنهادهای منتظر تأیید ({toPersianNumber(activePendingCount)})</h4>
              {pendingProposals.filter((p) => p.status === 'Pending').length === 0 ? (
                <p className="ai-muted-note">
                  در حال حاضر هیچ پیشنهاد بازِ منتظر تأییدی وجود ندارد.
                </p>
              ) : (
                <div className="ai-side-proposals">
                  {pendingProposals
                    .filter((p) => p.status === 'Pending')
                    .map(renderProposalCard)}
                </div>
              )}
            </div>

            <div className="ai-side-block">
              <h4>دسترسی‌های فعال شما در این لحظه</h4>
              <ul className="ai-active-scope-list">
                {(status?.scopes ?? []).map((s) => (
                  <li key={s.id} className={s.effectiveAllowed ? 'is-on' : 'is-off'}>
                    <span>
                      {s.sectionTitle} — {s.label}
                    </span>
                    <small>{s.effectiveAllowed ? (s.isWrite ? 'با تأیید' : 'فعال') : 'بسته'}</small>
                  </li>
                ))}
              </ul>
            </div>
          </aside>
        </div>
      ) : null}

      {/* ═══════════════════════════════════════════════════════════════
          TAB 2: DYNAMIC PER-SECTION ACCESS CONTROL
      ═══════════════════════════════════════════════════════════════ */}
      {activeTab === 'scopes' && canManage ? (
        <section className="panel ai-scopes-panel">
          <div className="ai-section-head">
            <div>
              <h3>کنترل داینامیک سطح دسترسی ایجنت</h3>
              <p>
                دقیقاً تعیین کنید ایجنت به کدام بخش‌ها دسترسی داشته باشد. حتی در صورت فعال بودن
                دسترسی نوشتن، ایجنت <strong>هرگز خودسر تغییری ثبت نمی‌کند</strong> و همیشه قبل از
                ذخیره کارت تأیید نشان می‌دهد. همچنین دسترسی نهایی هر کاربر برابر اشتراک «سیاست
                ایجنت» و «مجوز RBAC خود آن کاربر» است.
              </p>
            </div>
            <div className="ai-section-actions">
              <button
                type="button"
                className="ghost-button"
                disabled={savingSettings}
                onClick={handleSetReadOnlySafeMode}
              >
                حالت فقط خواندنی ایمن
              </button>
              <button
                type="button"
                disabled={savingSettings}
                onClick={() =>
                  handleSaveSettings(
                    { enabled: form.enabled, enabledScopes: form.enabledScopes },
                    'سیاست دسترسی‌های داینامیک ایجنت با موفقیت ذخیره شد.',
                  )
                }
              >
                {savingSettings ? 'در حال ذخیره...' : 'ذخیره دسترسی‌ها'}
              </button>
            </div>
          </div>

          <div className={`ai-killswitch-card ${form.enabled ? 'is-on' : 'is-off'}`}>
            <div>
              <strong>کلید اصلی روشن / خاموش کل ایجنت (Kill Switch)</strong>
              <p>
                با خاموش کردن این کلید، چت و اجرای تمام پیشنهادهای ایجنت برای همه کاربران بلافاصله
                متوقف می‌شود.
              </p>
            </div>
            <label className="ai-switch-label">
              <input
                type="checkbox"
                checked={form.enabled}
                onChange={(e) => setForm((prev) => ({ ...prev, enabled: e.target.checked }))}
              />
              <span>{form.enabled ? 'ایجنت روشن است' : 'ایجنت خاموش است'}</span>
            </label>
          </div>

          <div className="ai-scope-groups">
            {groupedScopes.map((group) => (
              <div key={group.sectionId} className="ai-scope-group-card">
                <h4>{group.sectionTitle}</h4>
                <div className="ai-scope-rows">
                  {group.items.map((scope) => {
                    const checked = Boolean(form.enabledScopes[scope.id])
                    return (
                      <label
                        key={scope.id}
                        className={`ai-scope-row ${scope.isWrite ? 'is-write' : 'is-read'} ${checked ? 'is-enabled' : ''}`}
                      >
                        <div className="ai-scope-info">
                          <div className="ai-scope-title-line">
                            <strong>{scope.label}</strong>
                            <span className={`ai-status-pill is-${scope.isWrite ? 'warn' : 'info'}`}>
                              {scope.isWrite ? 'نوشتنی (تأیید اجباری)' : 'خواندنی'}
                            </span>
                          </div>
                          <p>{scope.description}</p>
                        </div>
                        <input
                          type="checkbox"
                          checked={checked}
                          onChange={(e) =>
                            setForm((prev) => ({
                              ...prev,
                              enabledScopes: {
                                ...prev.enabledScopes,
                                [scope.id]: e.target.checked,
                              },
                            }))
                          }
                        />
                      </label>
                    )
                  })}
                </div>
              </div>
            ))}
          </div>
        </section>
      ) : null}

      {/* ═══════════════════════════════════════════════════════════════
          TAB 3: CONNECTION, CUSTOM BASE URL & MOMENTARY PROXY
      ═══════════════════════════════════════════════════════════════ */}
      {activeTab === 'connection' && canManage ? (
        <form
          className="ai-conn-grid"
          onSubmit={(e) => {
            e.preventDefault()
            handleSaveSettings()
          }}
        >
          <section className="panel ai-conn-card">
            <h3>۱. ارائه‌دهنده، مدل و روش BaseUrl (Cloudflare Worker / رایگان)</h3>
            <p className="ai-muted-note">
              کلید API به‌صورت رمزنگاری‌شده (DataProtection) در سرور ذخیره می‌شود و هرگز به‌صورت
              متن خام برگردانده نمی‌شود.
            </p>

            <div className="ai-form-grid">
              <label className="ai-field">
                <span>ارائه‌دهنده (Provider)</span>
                <select
                  value={form.provider}
                  onChange={(e) => {
                    const nextProv = e.target.value
                    setForm((prev) => ({
                      ...prev,
                      provider: nextProv,
                      model:
                        nextProv === 'openai_compatible'
                          ? 'google/gemini-2.0-flash-exp:free'
                          : 'gemini-2.5-flash',
                    }))
                  }}
                >
                  <option value="gemini">Google Gemini API (بومی)</option>
                  <option value="openai_compatible">
                    OpenAI-Compatible (OpenRouter / Groq / AvalAI / Ollama)
                  </option>
                </select>
              </label>

              <label className="ai-field">
                <span>انتخاب سریع مدل پیشنهادی</span>
                <select
                  value=""
                  onChange={(e) => {
                    if (e.target.value) {
                      setForm((prev) => ({ ...prev, model: e.target.value }))
                    }
                  }}
                >
                  <option value="">— انتخاب مدل آماده —</option>
                  {(form.provider === 'gemini' ? GEMINI_MODEL_PRESETS : OPENAI_MODEL_PRESETS).map(
                    (m) => (
                      <option key={m.value} value={m.value}>
                        {m.label}
                      </option>
                    ),
                  )}
                </select>
              </label>

              <label className="ai-field ai-field-full">
                <span>نام دقیق مدل</span>
                <input
                  type="text"
                  className="ltr-text"
                  dir="ltr"
                  value={form.model}
                  onChange={(e) => setForm((prev) => ({ ...prev, model: e.target.value }))}
                  placeholder="gemini-2.5-flash"
                />
              </label>

              <label className="ai-field ai-field-full">
                <span>
                  کلید API{' '}
                  {settings?.hasApiKey ? (
                    <small className="ai-saved-key ltr-text">
                      (ذخیره‌شده: {settings.maskedApiKey})
                    </small>
                  ) : null}
                </span>
                <input
                  type="password"
                  className="ltr-text"
                  dir="ltr"
                  autoComplete="new-password"
                  value={form.apiKey}
                  onChange={(e) =>
                    setForm((prev) => ({ ...prev, apiKey: e.target.value, clearApiKey: false }))
                  }
                  placeholder={
                    settings?.hasApiKey
                      ? 'برای تغییر کلید، کلید جدید را وارد کنید (خالی = حفظ کلید فعلی)'
                      : 'AIza... یا sk-or-...'
                  }
                />
              </label>

              {settings?.hasApiKey ? (
                <label className="ai-check-inline ai-field-full">
                  <input
                    type="checkbox"
                    checked={form.clearApiKey}
                    onChange={(e) =>
                      setForm((prev) => ({ ...prev, clearApiKey: e.target.checked, apiKey: '' }))
                    }
                  />
                  <span>حذف کلید API ذخیره‌شده</span>
                </label>
              ) : null}

              <label className="ai-field ai-field-full">
                <span>آدرس BaseUrl دلخواه (اختیاری — روش ۱: Cloudflare Worker / سرویس واسط / Ollama)</span>
                <input
                  type="url"
                  className="ltr-text"
                  dir="ltr"
                  value={form.customBaseUrl}
                  onChange={(e) => setForm((prev) => ({ ...prev, customBaseUrl: e.target.value }))}
                  placeholder={
                    form.provider === 'gemini'
                      ? 'خالی = https://generativelanguage.googleapis.com یا آدرس Worker شما'
                      : 'https://openrouter.ai/api/v1 یا http://localhost:11434/v1'
                  }
                />
                <small>
                  آدرس مؤثر فعلی:{' '}
                  <code className="ltr-text">{settings?.effectiveBaseUrl || '—'}</code>
                </small>
              </label>
            </div>
          </section>

          <section className="panel ai-conn-card">
            <h3>۲. پراکسی لحظه‌ای اختصاصی (روش ۲: SOCKS5 / HTTP / Hysteria2)</h3>
            <div className="ai-callout is-info">
              <strong>ایزوله و بدون اثر روی کل سرور:</strong>
              <span>
                این پراکسی فقط روی <code>HttpClient</code> اختصاصی ایجنت اعمال می‌شود. درگاه بانکی،
                پیامک، اینماد و ترافیک کاربران سایت ۱۰۰٪ مستقیم می‌مانند.
              </span>
            </div>

            <div className="ai-form-grid">
              <label className="ai-check-inline ai-field-full ai-proxy-toggle-box">
                <input
                  type="checkbox"
                  checked={form.proxyEnabled}
                  onChange={(e) => setForm((prev) => ({ ...prev, proxyEnabled: e.target.checked }))}
                />
                <span>
                  <strong>روشن بودن پراکسی لحظه‌ای</strong> (هر زمان نیاز نداشتید خاموش کنید)
                </span>
              </label>

              <label className="ai-field ai-field-full">
                <span>آدرس پراکسی (SOCKS5 یا HTTP)</span>
                <input
                  type="text"
                  className="ltr-text"
                  dir="ltr"
                  value={form.proxyUrl}
                  onChange={(e) => setForm((prev) => ({ ...prev, proxyUrl: e.target.value }))}
                  placeholder="socks5://hysteria-proxy:10808 یا socks5://127.0.0.1:10808"
                />
                <small>
                  برای سرور Hysteria2/Hiddify، کلاینت را در حالت SOCKS5 محلی اجرا کرده و آدرس
                  پورت SOCKS5 آن را اینجا وارد کنید (راهنما در تب آخر).
                </small>
              </label>

              <label className="ai-field">
                <span>نام کاربری پراکسی (اختیاری)</span>
                <input
                  type="text"
                  className="ltr-text"
                  dir="ltr"
                  value={form.proxyUsername}
                  onChange={(e) => setForm((prev) => ({ ...prev, proxyUsername: e.target.value }))}
                  placeholder="اختیاری"
                />
              </label>

              <label className="ai-field">
                <span>
                  رمز عبور پراکسی (اختیاری){' '}
                  {settings?.hasProxyPassword ? <small>(ذخیره شده)</small> : null}
                </span>
                <input
                  type="password"
                  className="ltr-text"
                  dir="ltr"
                  autoComplete="new-password"
                  value={form.proxyPassword}
                  onChange={(e) =>
                    setForm((prev) => ({
                      ...prev,
                      proxyPassword: e.target.value,
                      clearProxyPassword: false,
                    }))
                  }
                  placeholder="اختیاری"
                />
              </label>

              <label className="ai-field">
                <span>حداکثر گام ابزار در هر پیام (۱ تا ۱۲)</span>
                <input
                  type="number"
                  min={1}
                  max={12}
                  value={form.maxToolSteps}
                  onChange={(e) => setForm((prev) => ({ ...prev, maxToolSteps: e.target.value }))}
                />
              </label>

              <label className="ai-field">
                <span>مهلت پاسخ مدل (ثانیه: ۱۰ تا ۱۲۰)</span>
                <input
                  type="number"
                  min={10}
                  max={120}
                  value={form.requestTimeoutSeconds}
                  onChange={(e) =>
                    setForm((prev) => ({ ...prev, requestTimeoutSeconds: e.target.value }))
                  }
                />
              </label>
            </div>

            <div className="ai-conn-footer">
              <button type="submit" disabled={savingSettings}>
                {savingSettings ? 'در حال ذخیره...' : 'ذخیره تنظیمات اتصال'}
              </button>
              <button
                type="button"
                className="ghost-button"
                disabled={testingConn || savingSettings}
                onClick={handleTestConnection}
              >
                {testingConn ? 'در حال تست اتصال...' : 'تست اتصال زنده'}
              </button>
            </div>

            {testResult ? (
              <div className={`ai-callout ${testResult.success ? 'is-ok' : 'is-danger'}`}>
                <strong>{testResult.success ? 'اتصال موفق' : 'خطا در اتصال'}</strong>
                <span>{testResult.message}</span>
                {testResult.endpointHost ? (
                  <small className="ltr-text">
                    Host: {testResult.endpointHost} | Proxy: {testResult.proxyUsed ? 'ON' : 'OFF'} |{' '}
                    {testResult.elapsedMs}ms
                  </small>
                ) : null}
              </div>
            ) : null}
          </section>
        </form>
      ) : null}

      {/* ═══════════════════════════════════════════════════════════════
          TAB 4: AUDIT LOGS
      ═══════════════════════════════════════════════════════════════ */}
      {activeTab === 'logs' && canViewLogs ? (
        <section className="panel ai-logs-panel">
          <div className="ai-section-head">
            <div>
              <h3>تاریخچه و لاگ کامل عملیات ایجنت</h3>
              <p>
                تمام خواندن‌ها، پیشنهادها، تأییدها، رد کردن‌ها و تلاش‌های مسدودشده توسط سیاست
                امنیتی اینجا ثبت می‌شوند.
              </p>
            </div>
            <button
              type="button"
              className="ghost-button"
              onClick={async () => {
                try {
                  const list = await apiRequest('/admin/ai-agent/logs?limit=100', {
                    token: session.token,
                  })
                  setLogs(Array.isArray(list) ? list : [])
                } catch (err) {
                  showBanner('error', getReadableError(err))
                }
              }}
            >
              بروزرسانی لاگ
            </button>
          </div>

          {logs.length === 0 ? (
            <p className="ai-muted-note">هنوز هیچ فعالیتی برای ایجنت ثبت نشده است.</p>
          ) : (
            <div className="table-wrap">
              <table className="admin-table">
                <thead>
                  <tr>
                    <th>زمان</th>
                    <th>کاربر</th>
                    <th>ابزار / حوزه</th>
                    <th>وضعیت</th>
                    <th>مسیر</th>
                    <th>توضیحات</th>
                  </tr>
                </thead>
                <tbody>
                  {logs.map((entry) => {
                    const meta = outcomeMeta(entry.outcome)
                    return (
                      <tr key={entry.id}>
                        <td>{formatDateTime(entry.timestampUtc)}</td>
                        <td className="ltr-text">{entry.actorName}</td>
                        <td>
                          <code className="ltr-text">{entry.toolName}</code>
                          <div className="table-subtext ltr-text">{entry.scopeId}</div>
                        </td>
                        <td>
                          <span className={`ai-status-pill is-${meta.tone}`}>{meta.label}</span>
                        </td>
                        <td>{entry.proxyUsed ? 'پراکسی' : 'مستقیم'}</td>
                        <td>{entry.summary}</td>
                      </tr>
                    )
                  })}
                </tbody>
              </table>
            </div>
          )}
        </section>
      ) : null}

      {/* ═══════════════════════════════════════════════════════════════
          TAB 5: STEP-BY-STEP SETUP GUIDE (WORKER + HYSTERIA2)
      ═══════════════════════════════════════════════════════════════ */}
      {activeTab === 'guide' ? (
        <section className="ai-guide-grid">
          <article className="panel ai-guide-card">
            <h3>روش ۱ (ساده‌ترین و رایگان): Cloudflare Worker</h3>
            <p className="ai-muted-note">
              بدون نصب هیچ نرم‌افزاری روی سرور ایران، تا ۱۰۰ هزار درخواست رایگان در روز.
            </p>
            <ol className="ai-guide-steps">
              <li>وارد حساب Cloudflare شوید ← بخش <strong>Workers &amp; Pages</strong> ← گزینه <strong>Create Worker</strong>.</li>
              <li>کد زیر را جایگزین کد پیش‌فرض کرده و <strong>Deploy</strong> بزنید.</li>
              <li>اگر <code>*.workers.dev</code> از سرور ایران باز نشد، از تب <strong>Triggers → Custom Domains</strong> یک ساب‌دامین اختصاصی (مثل <code>ai-relay.yourdomain.com</code>) وصل کنید.</li>
              <li>در تب «تنظیمات اتصال و پراکسی»، آدرس Worker را در فیلد <strong>BaseUrl</strong> بگذارید، کلید رایگان Google AI Studio را وارد کنید و <strong>پراکسی را خاموش</strong> بگذارید.</li>
            </ol>
            <div className="ai-code-box">
              <div className="ai-code-head">
                <span className="ltr-text">worker.js</span>
                <button
                  type="button"
                  className="ghost-button"
                  onClick={() => handleCopySnippet('worker', CLOUDFLARE_WORKER_SNIPPET)}
                >
                  {copiedId === 'worker' ? 'کپی شد ✓' : 'کپی کد'}
                </button>
              </div>
              <pre className="ltr-text" dir="ltr">
                <code>{CLOUDFLARE_WORKER_SNIPPET}</code>
              </pre>
            </div>
          </article>

          <article className="panel ai-guide-card">
            <h3>روش ۲ (با سرور Hysteria2 / Hiddify خودتان — فقط SOCKS5)</h3>
            <p className="ai-muted-note">
              کل سرور، درگاه بانکی، پیامک و کاربران سایت ۱۰۰٪ بدون VPN می‌مانند و فقط ایجنت از
              تانل Hysteria2 رد می‌شود.
            </p>
            <ol className="ai-guide-steps">
              <li>کنار فایل <code>docker-compose.yml</code> سرور، یک فایل <code>hysteria-config.yaml</code> با اطلاعات سرور Hysteria2 خودتان بسازید (حالت <code>socks5</code> بدون TUN).</li>
              <li>سرویس <code>hysteria-proxy</code> را با فایل <code>docker-compose.override.yml</code> اجرا کنید تا فقط داخل شبکه داخلی Docker پورت <code>10808</code> را باز کند.</li>
              <li>در تب «تنظیمات اتصال و پراکسی»، آدرس پراکسی را <code>socks5://hysteria-proxy:10808</code> وارد کنید (یا اگر مستقیم روی هاست اجرا کردید <code>socks5://127.0.0.1:10808</code>).</li>
              <li>هر زمان نیاز به ایجنت داشتید دکمه <strong>«پراکسی لحظه‌ای»</strong> بالای صفحه را روشن و بعد از اتمام کار خاموش کنید.</li>
            </ol>

            <div className="ai-code-box">
              <div className="ai-code-head">
                <span className="ltr-text">hysteria-config.yaml</span>
                <button
                  type="button"
                  className="ghost-button"
                  onClick={() => handleCopySnippet('hy-cfg', HYSTERIA_SOCKS_SNIPPET)}
                >
                  {copiedId === 'hy-cfg' ? 'کپی شد ✓' : 'کپی کانفیگ'}
                </button>
              </div>
              <pre className="ltr-text" dir="ltr">
                <code>{HYSTERIA_SOCKS_SNIPPET}</code>
              </pre>
            </div>

            <div className="ai-code-box">
              <div className="ai-code-head">
                <span className="ltr-text">docker-compose.override.yml</span>
                <button
                  type="button"
                  className="ghost-button"
                  onClick={() => handleCopySnippet('hy-dc', HYSTERIA_DOCKER_SNIPPET)}
                >
                  {copiedId === 'hy-dc' ? 'کپی شد ✓' : 'کپی Docker'}
                </button>
              </div>
              <pre className="ltr-text" dir="ltr">
                <code>{HYSTERIA_DOCKER_SNIPPET}</code>
              </pre>
            </div>
          </article>
        </section>
      ) : null}
    </section>
  )
}
