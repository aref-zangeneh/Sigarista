import { useCallback, useEffect, useState } from 'react'
import { NumericInput } from '../components/NumericInput.jsx'
import './SuperAdminPage.css'

const STORAGE_KEY = 'sugarista_superadmin_token'
const API_BASE = '/api/superadmin'

const BILLING_CYCLES = [
  { value: 0, label: 'هفتگی' },
  { value: 1, label: 'ماهانه' },
  { value: 2, label: 'سالانه' },
]

const QUOTA_PERIODS = [
  { value: 0, label: 'هفتگی' },
  { value: 1, label: 'ماهانه' },
]

function formatToman(amount) {
  if (!amount || Number(amount) === 0) return 'رایگان'
  return `${Number(amount).toLocaleString('fa-IR')} تومان`
}

async function saFetch(path, { method = 'GET', body, token } = {}) {
  const headers = { 'Content-Type': 'application/json' }
  if (token) headers.Authorization = `Bearer ${token}`

  const res = await fetch(`${API_BASE}${path}`, {
    method,
    headers,
    body: body !== undefined ? JSON.stringify(body) : undefined,
  })

  const data = await res.json().catch(() => ({}))
  if (!res.ok) {
    const err = new Error(data.message || `خطا (${res.status})`)
    err.status = res.status
    throw err
  }
  return data
}

const EMPTY_TENANT_FORM = {
  slug: '',
  displayName: '',
  initialAdminUsername: 'admin',
  initialAdminDisplayName: '',
  initialAdminPassword: '',
  ownerContactPhone: '',
  customDomain: '',
  planId: '',
  isBillingExempt: false,
}

const EMPTY_PLAN_FORM = {
  id: null,
  code: '',
  name: '',
  description: '',
  priceToman: 0,
  billingCycle: 1,
  unlimitedOrders: false,
  maxOrdersPerPeriod: 200,
  quotaPeriod: 0,
  softBlockGraceHours: 24,
  softBlockGraceOrders: 10,
  enabledFeatures: {},
  isDefaultFree: false,
  isActive: true,
  displayOrder: 1,
}

export function SuperAdminPage() {
  const [token, setToken] = useState(() => localStorage.getItem(STORAGE_KEY) || '')
  const [profile, setProfile] = useState(null)
  const [loginForm, setLoginForm] = useState({ username: '', password: '' })
  const [loginError, setLoginError] = useState('')
  const [loginBusy, setLoginBusy] = useState(false)

  const [tab, setTab] = useState('tenants')
  const [loading, setLoading] = useState(false)
  const [toast, setToast] = useState(null)

  const [baseDomain, setBaseDomain] = useState('sugarista.ir')
  const [multiTenancyEnabled, setMultiTenancyEnabled] = useState(false)
  const [tenants, setTenants] = useState([])
  const [plans, setPlans] = useState([])
  const [featureCatalog, setFeatureCatalog] = useState([])

  // Modals
  const [createTenantOpen, setCreateTenantOpen] = useState(false)
  const [tenantForm, setTenantForm] = useState(EMPTY_TENANT_FORM)
  const [savingTenant, setSavingTenant] = useState(false)

  const [domainModalTenant, setDomainModalTenant] = useState(null)
  const [newDomainHost, setNewDomainHost] = useState('')

  const [subModalTenant, setSubModalTenant] = useState(null)
  const [subForm, setSubForm] = useState({ planId: '', durationDays: '', customOrderLimitOverride: '', notes: '' })

  const [planModalOpen, setPlanModalOpen] = useState(false)
  const [planForm, setPlanForm] = useState(EMPTY_PLAN_FORM)
  const [savingPlan, setSavingPlan] = useState(false)

  const showToast = useCallback((type, text) => {
    setToast({ type, text })
    window.clearTimeout(window.__saToastTimer)
    window.__saToastTimer = window.setTimeout(() => setToast(null), 4000)
  }, [])

  const logout = useCallback(() => {
    localStorage.removeItem(STORAGE_KEY)
    setToken('')
    setProfile(null)
  }, [])

  const loadAll = useCallback(async (activeToken) => {
    if (!activeToken) return
    setLoading(true)
    try {
      const [me, tenantsRes, plansRes] = await Promise.all([
        saFetch('/auth/me', { token: activeToken }),
        saFetch('/tenants', { token: activeToken }),
        saFetch('/plans', { token: activeToken }),
      ])
      setProfile(me)
      setBaseDomain(tenantsRes.baseDomain || me.baseDomain || 'sugarista.ir')
      setMultiTenancyEnabled(Boolean(tenantsRes.multiTenancyEnabled))
      setTenants(tenantsRes.tenants || [])
      setPlans(plansRes.plans || [])
      setFeatureCatalog(plansRes.featureCatalog || [])
    } catch (err) {
      if (err.status === 401 || err.status === 403) {
        logout()
      } else {
        showToast('error', err.message)
      }
    } finally {
      setLoading(false)
    }
  }, [logout, showToast])

  useEffect(() => {
    if (token) {
      loadAll(token)
    }
  }, [token, loadAll])

  async function handleLogin(e) {
    e.preventDefault()
    setLoginError('')
    setLoginBusy(true)
    try {
      const res = await saFetch('/auth/login', {
        method: 'POST',
        body: { username: loginForm.username, password: loginForm.password },
      })
      localStorage.setItem(STORAGE_KEY, res.token)
      setToken(res.token)
    } catch (err) {
      setLoginError(err.message)
    } finally {
      setLoginBusy(false)
    }
  }

  async function handleCreateTenant(e) {
    e.preventDefault()
    setSavingTenant(true)
    try {
      await saFetch('/tenants', {
        method: 'POST',
        token,
        body: {
          ...tenantForm,
          planId: tenantForm.planId || null,
          customDomain: tenantForm.customDomain.trim() || null,
          ownerContactPhone: tenantForm.ownerContactPhone.trim() || null,
          initialAdminDisplayName: tenantForm.initialAdminDisplayName.trim() || null,
        },
      })
      showToast('success', `کافه «${tenantForm.displayName}» با دیتابیس اختصاصی ساخته و فعال شد.`)
      setCreateTenantOpen(false)
      setTenantForm(EMPTY_TENANT_FORM)
      await loadAll(token)
    } catch (err) {
      showToast('error', err.message)
    } finally {
      setSavingTenant(false)
    }
  }

  async function handleToggleSuspend(tenant) {
    const suspend = tenant.status !== 'Suspended'
    const confirmMsg = suspend
      ? `آیا مطمئن هستید که کافه «${tenant.displayName}» موقتاً معلق شود؟`
      : `آیا کافه «${tenant.displayName}» دوباره فعال شود؟`
    if (!window.confirm(confirmMsg)) return

    try {
      await saFetch(`/tenants/${tenant.id}/status`, {
        method: 'POST',
        token,
        body: { suspend, reason: suspend ? 'تعلیق توسط سوپرادمین' : null },
      })
      showToast('success', suspend ? 'تننت معلق شد.' : 'تننت فعال شد.')
      await loadAll(token)
    } catch (err) {
      showToast('error', err.message)
    }
  }

  async function handleRotatePrintKey(tenant) {
    if (!window.confirm(`کلید PrintAgent کافه «${tenant.displayName}» بازتولید شود؟`)) return
    try {
      await saFetch(`/tenants/${tenant.id}/rotate-print-key`, { method: 'POST', token })
      showToast('success', 'کلید جدید PrintAgent صادر شد.')
      await loadAll(token)
    } catch (err) {
      showToast('error', err.message)
    }
  }

  async function handleAddDomain(e) {
    e.preventDefault()
    if (!domainModalTenant || !newDomainHost.trim()) return
    try {
      await saFetch(`/tenants/${domainModalTenant.id}/domains`, {
        method: 'POST',
        token,
        body: { hostname: newDomainHost.trim(), isPrimary: false, isVerified: true },
      })
      setNewDomainHost('')
      showToast('success', 'دامنه جدید متصل شد.')
      await loadAll(token)
      const updated = (await saFetch('/tenants', { token })).tenants?.find((x) => x.id === domainModalTenant.id)
      if (updated) setDomainModalTenant(updated)
    } catch (err) {
      showToast('error', err.message)
    }
  }

  async function handleRemoveDomain(tenantId, domainId) {
    try {
      await saFetch(`/tenants/${tenantId}/domains/${domainId}`, { method: 'DELETE', token })
      showToast('success', 'دامنه حذف شد.')
      await loadAll(token)
      const updated = (await saFetch('/tenants', { token })).tenants?.find((x) => x.id === tenantId)
      if (updated) setDomainModalTenant(updated)
    } catch (err) {
      showToast('error', err.message)
    }
  }

  async function handleAssignSubscription(e) {
    e.preventDefault()
    if (!subModalTenant || !subForm.planId) return
    try {
      await saFetch(`/tenants/${subModalTenant.id}/subscription`, {
        method: 'POST',
        token,
        body: {
          planId: subForm.planId,
          durationDays: subForm.durationDays ? Number(subForm.durationDays) : null,
          customOrderLimitOverride: subForm.customOrderLimitOverride ? Number(subForm.customOrderLimitOverride) : null,
          notes: subForm.notes.trim() || null,
        },
      })
      showToast('success', 'پلن اشتراک با موفقیت برای کافه اعمال شد.')
      setSubModalTenant(null)
      await loadAll(token)
    } catch (err) {
      showToast('error', err.message)
    }
  }

  function openNewPlanModal() {
    const defaults = {}
    featureCatalog.forEach((f) => {
      defaults[f.key] = Boolean(f.defaultInFree)
    })
    setPlanForm({ ...EMPTY_PLAN_FORM, enabledFeatures: defaults, displayOrder: plans.length + 1 })
    setPlanModalOpen(true)
  }

  function openEditPlanModal(plan) {
    setPlanForm({
      id: plan.id,
      code: plan.code,
      name: plan.name,
      description: plan.description || '',
      priceToman: plan.priceToman ?? 0,
      billingCycle: plan.billingCycle ?? 1,
      unlimitedOrders: plan.maxOrdersPerPeriod === null || plan.maxOrdersPerPeriod === undefined,
      maxOrdersPerPeriod: plan.maxOrdersPerPeriod ?? 200,
      quotaPeriod: plan.quotaPeriod ?? 0,
      softBlockGraceHours: plan.softBlockGraceHours ?? 24,
      softBlockGraceOrders: plan.softBlockGraceOrders ?? 10,
      enabledFeatures: { ...(plan.enabledFeatures || {}) },
      isDefaultFree: Boolean(plan.isDefaultFree),
      isActive: Boolean(plan.isActive),
      displayOrder: plan.displayOrder ?? 1,
    })
    setPlanModalOpen(true)
  }

  async function handleSavePlan(e) {
    e.preventDefault()
    setSavingPlan(true)
    try {
      const payload = {
        code: planForm.code,
        name: planForm.name,
        description: planForm.description,
        priceToman: Number(planForm.priceToman) || 0,
        billingCycle: Number(planForm.billingCycle),
        maxOrdersPerPeriod: planForm.unlimitedOrders ? null : Number(planForm.maxOrdersPerPeriod) || 0,
        quotaPeriod: Number(planForm.quotaPeriod),
        softBlockGraceHours: Number(planForm.softBlockGraceHours) || 0,
        softBlockGraceOrders: Number(planForm.softBlockGraceOrders) || 0,
        enabledFeatures: planForm.enabledFeatures,
        isDefaultFree: Boolean(planForm.isDefaultFree),
        isActive: Boolean(planForm.isActive),
        displayOrder: Number(planForm.displayOrder) || 0,
      }

      if (planForm.id) {
        await saFetch(`/plans/${planForm.id}`, { method: 'PUT', token, body: payload })
        showToast('success', 'تغییرات پلن ذخیره شد.')
      } else {
        await saFetch('/plans', { method: 'POST', token, body: payload })
        showToast('success', 'پلن جدید ساخته شد.')
      }
      setPlanModalOpen(false)
      await loadAll(token)
    } catch (err) {
      showToast('error', err.message)
    } finally {
      setSavingPlan(false)
    }
  }

  async function handleDeletePlan(plan) {
    if (!window.confirm(`پلن «${plan.name}» حذف / غیرفعال شود؟`)) return
    try {
      const res = await saFetch(`/plans/${plan.id}`, { method: 'DELETE', token })
      showToast('success', res.message || 'انجام شد.')
      await loadAll(token)
    } catch (err) {
      showToast('error', err.message)
    }
  }

  if (!token) {
    return (
      <div className="sa-login-shell" dir="rtl">
        <form className="sa-login-card" onSubmit={handleLogin}>
          <span className="sa-badge-owner">پنل مرکزی پلتفرم SaaS</span>
          <h1>ورود سوپرادمین شوگاریستا</h1>
          <p className="sa-muted">مدیریت تننت‌ها (کافه‌ها)، دامنه‌ها و پلن‌های اشتراک</p>
          {loginError && <div className="sa-alert sa-alert--error">{loginError}</div>}
          <label className="sa-field">
            <span>نام کاربری</span>
            <input
              type="text"
              required
              autoFocus
              value={loginForm.username}
              onChange={(e) => setLoginForm((f) => ({ ...f, username: e.target.value }))}
            />
          </label>
          <label className="sa-field">
            <span>رمز عبور</span>
            <input
              type="password"
              required
              value={loginForm.password}
              onChange={(e) => setLoginForm((f) => ({ ...f, password: e.target.value }))}
            />
          </label>
          <button type="submit" className="sa-btn sa-btn--primary" disabled={loginBusy}>
            {loginBusy ? 'در حال ورود...' : 'ورود به پنل سوپرادمین'}
          </button>
        </form>
      </div>
    )
  }

  const activeCount = tenants.filter((t) => t.status === 'Active').length
  const suspendedCount = tenants.filter((t) => t.status === 'Suspended').length
  const standardCount = tenants.filter((t) => !t.isPlatformOwner).length

  return (
    <div className="sa-page" dir="rtl">
      {toast && <div className={`sa-toast sa-toast--${toast.type}`}>{toast.text}</div>}

      <header className="sa-header">
        <div>
          <div className="sa-header-title-row">
            <h1>پنل مدیریت پلتفرم Multi-Tenant</h1>
            <span className={`sa-pill ${multiTenancyEnabled ? 'sa-pill--ok' : 'sa-pill--warn'}`}>
              {multiTenancyEnabled ? 'Multi-Tenancy فعال' : 'حالت آماده (MultiTenancy:Enabled = false)'}
            </span>
          </div>
          <p className="sa-muted">
            دامنه پایه ساب‌دامین‌ها: <code dir="ltr">*.{baseDomain}</code> — کاربر: {profile?.displayName}
          </p>
        </div>
        <div className="sa-header-actions">
          <button type="button" className="sa-btn sa-btn--ghost" onClick={() => loadAll(token)} disabled={loading}>
            {loading ? 'در حال بروزرسانی...' : 'بروزرسانی'}
          </button>
          <button type="button" className="sa-btn sa-btn--danger-ghost" onClick={logout}>
            خروج
          </button>
        </div>
      </header>

      <section className="sa-kpis">
        <div className="sa-kpi">
          <span>کل کافه‌های ثبت‌شده</span>
          <strong>{tenants.length.toLocaleString('fa-IR')}</strong>
        </div>
        <div className="sa-kpi">
          <span>تننت‌های مشتری (خارج از شوگاریستا)</span>
          <strong>{standardCount.toLocaleString('fa-IR')}</strong>
        </div>
        <div className="sa-kpi">
          <span>فعال</span>
          <strong className="sa-text-ok">{activeCount.toLocaleString('fa-IR')}</strong>
        </div>
        <div className="sa-kpi">
          <span>معلق</span>
          <strong className="sa-text-warn">{suspendedCount.toLocaleString('fa-IR')}</strong>
        </div>
      </section>

      <nav className="sa-tabs">
        <button
          type="button"
          className={`sa-tab ${tab === 'tenants' ? 'is-active' : ''}`}
          onClick={() => setTab('tenants')}
        >
          کافه‌ها و تننت‌ها ({tenants.length})
        </button>
        <button
          type="button"
          className={`sa-tab ${tab === 'plans' ? 'is-active' : ''}`}
          onClick={() => setTab('plans')}
        >
          پلن‌های اشتراک و ماژول‌ها ({plans.length})
        </button>
      </nav>

      {tab === 'tenants' && (
        <section className="sa-section">
          <div className="sa-section-head">
            <h2>لیست تننت‌ها</h2>
            <button type="button" className="sa-btn sa-btn--primary" onClick={() => setCreateTenantOpen(true)}>
              + ساخت کافه جدید (با دیتابیس اختصاصی)
            </button>
          </div>

          <div className="sa-tenant-grid">
            {tenants.map((t) => (
              <article key={t.id} className={`sa-card ${t.isPlatformOwner ? 'sa-card--owner' : ''}`}>
                <div className="sa-card-head">
                  <div>
                    <h3>{t.displayName}</h3>
                    <div className="sa-subline">
                      <code dir="ltr">{t.slug}</code>
                      <span>•</span>
                      <code dir="ltr">{t.databaseName}</code>
                    </div>
                  </div>
                  <div className="sa-badges">
                    {t.isPlatformOwner ? (
                      <span className="sa-badge-owner">مالک پلتفرم • معاف از پلن</span>
                    ) : t.isBillingExempt ? (
                      <span className="sa-pill sa-pill--info">معاف از صورتحساب</span>
                    ) : null}
                    <span className={`sa-pill ${t.status === 'Active' ? 'sa-pill--ok' : 'sa-pill--warn'}`}>
                      {t.status === 'Active' ? 'فعال' : t.status === 'Suspended' ? 'معلق' : t.status}
                    </span>
                  </div>
                </div>

                <div className="sa-card-row">
                  <span className="sa-label">دامنه‌ها:</span>
                  <div className="sa-chips">
                    {(t.domains || []).map((d) => (
                      <span key={d.id} className="sa-chip" dir="ltr">
                        {d.hostname} {d.isPrimary ? '★' : ''}
                      </span>
                    ))}
                  </div>
                </div>

                {!t.isPlatformOwner && (
                  <div className="sa-card-row">
                    <span className="sa-label">پلن و سهمیه:</span>
                    <span>
                      {t.subscription ? (
                        <>
                          <strong>{t.subscription.planName}</strong> — سقف:{' '}
                          {t.subscription.effectiveOrderLimit != null
                            ? `${Number(t.subscription.effectiveOrderLimit).toLocaleString('fa-IR')} سفارش`
                            : 'نامحدود'}
                          {t.currentUsage && (
                            <> (مصرف دوره: {Number(t.currentUsage.ordersCount).toLocaleString('fa-IR')})</>
                          )}
                        </>
                      ) : (
                        <span className="sa-muted">بدون پلن فعال</span>
                      )}
                    </span>
                  </div>
                )}

                <div className="sa-card-row">
                  <span className="sa-label">کلید PrintAgent:</span>
                  <code className="sa-code-sm" dir="ltr">{t.printAgentApiKey}</code>
                </div>

                <div className="sa-card-actions">
                  <button
                    type="button"
                    className="sa-btn sa-btn--sm"
                    onClick={() => {
                      setDomainModalTenant(t)
                      setNewDomainHost('')
                    }}
                  >
                    مدیریت دامنه‌ها
                  </button>
                  {!t.isPlatformOwner && (
                    <button
                      type="button"
                      className="sa-btn sa-btn--sm"
                      onClick={() => {
                        setSubModalTenant(t)
                        setSubForm({
                          planId: t.subscription?.planId || plans[0]?.id || '',
                          durationDays: '',
                          customOrderLimitOverride: '',
                          notes: '',
                        })
                      }}
                    >
                      تخصیص / شارژ پلن
                    </button>
                  )}
                  <button type="button" className="sa-btn sa-btn--sm" onClick={() => handleRotatePrintKey(t)}>
                    تعویض کلید پرینتر
                  </button>
                  {!t.isPlatformOwner && (
                    <button
                      type="button"
                      className={`sa-btn sa-btn--sm ${t.status === 'Suspended' ? 'sa-btn--ok' : 'sa-btn--danger-ghost'}`}
                      onClick={() => handleToggleSuspend(t)}
                    >
                      {t.status === 'Suspended' ? 'فعال‌سازی مجدد' : 'تعلیق کافه'}
                    </button>
                  )}
                </div>
              </article>
            ))}
          </div>
        </section>
      )}

      {tab === 'plans' && (
        <section className="sa-section">
          <div className="sa-section-head">
            <h2>پلن‌های اشتراک (۱۰۰٪ قابل ویرایش)</h2>
            <button type="button" className="sa-btn sa-btn--primary" onClick={openNewPlanModal}>
              + تعریف پلن جدید
            </button>
          </div>

          <div className="sa-plan-grid">
            {plans.map((p) => {
              const enabledList = featureCatalog.filter((f) => p.enabledFeatures?.[f.key])
              return (
                <article key={p.id} className={`sa-card ${!p.isActive ? 'sa-card--inactive' : ''}`}>
                  <div className="sa-card-head">
                    <div>
                      <h3>{p.name}</h3>
                      <code dir="ltr" className="sa-muted">{p.code}</code>
                    </div>
                    <div className="sa-badges">
                      {p.isDefaultFree && <span className="sa-pill sa-pill--info">پلن رایگان پیش‌فرض</span>}
                      <span className={`sa-pill ${p.isActive ? 'sa-pill--ok' : 'sa-pill--warn'}`}>
                        {p.isActive ? 'فعال' : 'غیرفعال'}
                      </span>
                    </div>
                  </div>

                  <div className="sa-plan-price">
                    <strong>{formatToman(p.priceToman)}</strong>
                    <span>/ {BILLING_CYCLES.find((c) => c.value === p.billingCycle)?.label || 'ماهانه'}</span>
                  </div>

                  {p.description && <p className="sa-muted">{p.description}</p>}

                  <ul className="sa-plan-specs">
                    <li>
                      سقف سفارش:{' '}
                      <strong>
                        {p.maxOrdersPerPeriod == null
                          ? 'نامحدود'
                          : `${Number(p.maxOrdersPerPeriod).toLocaleString('fa-IR')} سفارش (${QUOTA_PERIODS.find((q) => q.value === p.quotaPeriod)?.label || 'هفتگی'})`}
                      </strong>
                    </li>
                    <li>
                      بلاک نرم POS:{' '}
                      <strong>
                        {p.softBlockGraceHours} ساعت مهلت / {p.softBlockGraceOrders} سفارش اضطراری
                      </strong>
                    </li>
                    <li>
                      ماژول‌های فعال ({enabledList.length}/{featureCatalog.length}):
                      <div className="sa-chips" style={{ marginTop: 6 }}>
                        {enabledList.map((f) => (
                          <span key={f.key} className="sa-chip sa-chip--feature">{f.label}</span>
                        ))}
                      </div>
                    </li>
                  </ul>

                  <div className="sa-card-actions">
                    <button type="button" className="sa-btn sa-btn--sm" onClick={() => openEditPlanModal(p)}>
                      ویرایش کامل پلن
                    </button>
                    <button
                      type="button"
                      className="sa-btn sa-btn--sm sa-btn--danger-ghost"
                      onClick={() => handleDeletePlan(p)}
                    >
                      حذف / غیرفعال
                    </button>
                  </div>
                </article>
              )
            })}
          </div>
        </section>
      )}

      {/* Modal 1: Create Tenant */}
      {createTenantOpen && (
        <div className="sa-modal-backdrop" onClick={() => setCreateTenantOpen(false)}>
          <form className="sa-modal" onClick={(e) => e.stopPropagation()} onSubmit={handleCreateTenant}>
            <h3>ساخت کافه / رستوران جدید (یک کلیکی)</h3>
            <p className="sa-muted">
              یک دیتابیس PostgreSQL اختصاصی می‌سازد، جداول را میگریت می‌کند و اولین مدیر کافه را می‌سازد (بدون هیچ اثری روی دیتابیس شوگاریستا).
            </p>
            <div className="sa-form-grid">
              <label className="sa-field">
                <span>شناسه انگلیسی (Slug) *</span>
                <input
                  dir="ltr"
                  required
                  placeholder="مثلاً cafex"
                  value={tenantForm.slug}
                  onChange={(e) => setTenantForm((f) => ({ ...f, slug: e.target.value.toLowerCase().replace(/[^a-z0-9-]/g, '') }))}
                />
                {tenantForm.slug && (
                  <small className="sa-muted" dir="ltr">
                    ساب‌دامین: {tenantForm.slug}.{baseDomain}
                  </small>
                )}
              </label>
              <label className="sa-field">
                <span>نام کافه / رستوران *</span>
                <input
                  required
                  placeholder="مثلاً کافه ایکس"
                  value={tenantForm.displayName}
                  onChange={(e) => setTenantForm((f) => ({ ...f, displayName: e.target.value }))}
                />
              </label>
              <label className="sa-field">
                <span>نام کاربری مدیر اول *</span>
                <input
                  dir="ltr"
                  required
                  value={tenantForm.initialAdminUsername}
                  onChange={(e) => setTenantForm((f) => ({ ...f, initialAdminUsername: e.target.value }))}
                />
              </label>
              <label className="sa-field">
                <span>رمز عبور مدیر اول (حداقل ۶ کاراکتر) *</span>
                <input
                  dir="ltr"
                  type="password"
                  required
                  minLength={6}
                  value={tenantForm.initialAdminPassword}
                  onChange={(e) => setTenantForm((f) => ({ ...f, initialAdminPassword: e.target.value }))}
                />
              </label>
              <label className="sa-field">
                <span>دامنه اختصاصی (اختیاری)</span>
                <input
                  dir="ltr"
                  placeholder="menu.cafex.ir"
                  value={tenantForm.customDomain}
                  onChange={(e) => setTenantForm((f) => ({ ...f, customDomain: e.target.value }))}
                />
              </label>
              <label className="sa-field">
                <span>تلفن مالک کافه (اختیاری)</span>
                <input
                  dir="ltr"
                  placeholder="0912..."
                  value={tenantForm.ownerContactPhone}
                  onChange={(e) => setTenantForm((f) => ({ ...f, ownerContactPhone: e.target.value }))}
                />
              </label>
              <label className="sa-field">
                <span>پلن اولیه</span>
                <select
                  value={tenantForm.planId}
                  onChange={(e) => setTenantForm((f) => ({ ...f, planId: e.target.value }))}
                >
                  <option value="">پلن رایگان پیش‌فرض</option>
                  {plans.filter((p) => p.isActive).map((p) => (
                    <option key={p.id} value={p.id}>
                      {p.name} ({formatToman(p.priceToman)})
                    </option>
                  ))}
                </select>
              </label>
              <label className="sa-check">
                <input
                  type="checkbox"
                  checked={tenantForm.isBillingExempt}
                  onChange={(e) => setTenantForm((f) => ({ ...f, isBillingExempt: e.target.checked }))}
                />
                <span>معاف از صورتحساب و محدودیت پلن (ویژه شعب خودمان)</span>
              </label>
            </div>

            <div className="sa-modal-actions">
              <button type="button" className="sa-btn sa-btn--ghost" onClick={() => setCreateTenantOpen(false)}>
                انصراف
              </button>
              <button type="submit" className="sa-btn sa-btn--primary" disabled={savingTenant}>
                {savingTenant ? 'در حال ساخت دیتابیس و راه‌اندازی...' : 'ساخت و راه‌اندازی کافه'}
              </button>
            </div>
          </form>
        </div>
      )}

      {/* Modal 2: Manage Domains */}
      {domainModalTenant && (
        <div className="sa-modal-backdrop" onClick={() => setDomainModalTenant(null)}>
          <div className="sa-modal" onClick={(e) => e.stopPropagation()}>
            <h3>مدیریت دامنه‌های «{domainModalTenant.displayName}»</h3>
            <p className="sa-muted">
              برای اتصال دامنه اختصاصی (مثل <code dir="ltr">menu.cafex.ir</code>)، مالک کافه باید یک رکورد{' '}
              <code dir="ltr">CNAME</code> به <code dir="ltr">{baseDomain}</code> یا رکورد <code dir="ltr">A</code> به IP سرور شما تنظیم کند.
            </p>

            <ul className="sa-domain-list">
              {(domainModalTenant.domains || []).map((d) => (
                <li key={d.id}>
                  <code dir="ltr">{d.hostname} {d.isPrimary ? '(اصلی)' : ''}</code>
                  {(domainModalTenant.domains || []).length > 1 && (
                    <button
                      type="button"
                      className="sa-btn sa-btn--sm sa-btn--danger-ghost"
                      onClick={() => handleRemoveDomain(domainModalTenant.id, d.id)}
                    >
                      حذف
                    </button>
                  )}
                </li>
              ))}
            </ul>

            <form className="sa-inline-form" onSubmit={handleAddDomain}>
              <input
                dir="ltr"
                required
                placeholder="menu.cafex.ir"
                value={newDomainHost}
                onChange={(e) => setNewDomainHost(e.target.value)}
              />
              <button type="submit" className="sa-btn sa-btn--primary">افزودن دامنه</button>
            </form>

            <div className="sa-modal-actions">
              <button type="button" className="sa-btn sa-btn--ghost" onClick={() => setDomainModalTenant(null)}>
                بستن
              </button>
            </div>
          </div>
        </div>
      )}

      {/* Modal 3: Assign Subscription */}
      {subModalTenant && (
        <div className="sa-modal-backdrop" onClick={() => setSubModalTenant(null)}>
          <form className="sa-modal" onClick={(e) => e.stopPropagation()} onSubmit={handleAssignSubscription}>
            <h3>تخصیص / شارژ دستی پلن برای «{subModalTenant.displayName}»</h3>
            <div className="sa-form-grid">
              <label className="sa-field">
                <span>انتخاب پلن *</span>
                <select
                  required
                  value={subForm.planId}
                  onChange={(e) => setSubForm((f) => ({ ...f, planId: e.target.value }))}
                >
                  <option value="">انتخاب کنید...</option>
                  {plans.map((p) => (
                    <option key={p.id} value={p.id}>
                      {p.name} — {formatToman(p.priceToman)}
                    </option>
                  ))}
                </select>
              </label>
              <label className="sa-field">
                <span>مدت اعتبار (روز — اختیاری)</span>
                <NumericInput
                  min={1}
                  placeholder="پیش‌فرض دوره پلن"
                  value={subForm.durationDays}
                  onChange={(val) => setSubForm((f) => ({ ...f, durationDays: val }))}
                />
              </label>
              <label className="sa-field">
                <span>سقف سفارش سفارشی (اختیاری)</span>
                <NumericInput
                  min={1}
                  placeholder="پیش‌فرض پلن"
                  value={subForm.customOrderLimitOverride}
                  onChange={(val) => setSubForm((f) => ({ ...f, customOrderLimitOverride: val }))}
                />
              </label>
              <label className="sa-field">
                <span>یادداشت (اختیاری)</span>
                <input
                  value={subForm.notes}
                  onChange={(e) => setSubForm((f) => ({ ...f, notes: e.target.value }))}
                />
              </label>
            </div>
            <div className="sa-modal-actions">
              <button type="button" className="sa-btn sa-btn--ghost" onClick={() => setSubModalTenant(null)}>
                انصراف
              </button>
              <button type="submit" className="sa-btn sa-btn--primary">
                اعمال پلن
              </button>
            </div>
          </form>
        </div>
      )}

      {/* Modal 4: Create / Edit Subscription Plan */}
      {planModalOpen && (
        <div className="sa-modal-backdrop" onClick={() => setPlanModalOpen(false)}>
          <form className="sa-modal sa-modal--wide" onClick={(e) => e.stopPropagation()} onSubmit={handleSavePlan}>
            <h3>{planForm.id ? `ویرایش پلن «${planForm.name}»` : 'تعریف پلن اشتراک جدید'}</h3>
            <div className="sa-form-grid">
              <label className="sa-field">
                <span>کد یکتا (انگلیسی) *</span>
                <input
                  dir="ltr"
                  required
                  disabled={Boolean(planForm.id)}
                  placeholder="pro-monthly"
                  value={planForm.code}
                  onChange={(e) => setPlanForm((f) => ({ ...f, code: e.target.value.toLowerCase().replace(/[^a-z0-9-_]/g, '') }))}
                />
              </label>
              <label className="sa-field">
                <span>نام نمایشی پلن *</span>
                <input
                  required
                  placeholder="مثلاً پلن حرفه‌ای ماهانه"
                  value={planForm.name}
                  onChange={(e) => setPlanForm((f) => ({ ...f, name: e.target.value }))}
                />
              </label>
              <label className="sa-field">
                <span>مبلغ اشتراک (تومان — ۰ برای رایگان)</span>
                <NumericInput
                  min={0}
                  value={planForm.priceToman}
                  onChange={(val) => setPlanForm((f) => ({ ...f, priceToman: val }))}
                />
              </label>
              <label className="sa-field">
                <span>دوره پرداخت</span>
                <select
                  value={planForm.billingCycle}
                  onChange={(e) => setPlanForm((f) => ({ ...f, billingCycle: Number(e.target.value) }))}
                >
                  {BILLING_CYCLES.map((c) => (
                    <option key={c.value} value={c.value}>{c.label}</option>
                  ))}
                </select>
              </label>
              <label className="sa-field">
                <span>دوره شمارش سهمیه سفارش</span>
                <select
                  value={planForm.quotaPeriod}
                  onChange={(e) => setPlanForm((f) => ({ ...f, quotaPeriod: Number(e.target.value) }))}
                >
                  {QUOTA_PERIODS.map((q) => (
                    <option key={q.value} value={q.value}>{q.label}</option>
                  ))}
                </select>
              </label>
              <label className="sa-field">
                <span>حداکثر سفارش در هر دوره</span>
                <NumericInput
                  min={1}
                  disabled={planForm.unlimitedOrders}
                  value={planForm.maxOrdersPerPeriod}
                  onChange={(val) => setPlanForm((f) => ({ ...f, maxOrdersPerPeriod: val }))}
                />
                <label className="sa-check" style={{ marginTop: 6 }}>
                  <input
                    type="checkbox"
                    checked={planForm.unlimitedOrders}
                    onChange={(e) => setPlanForm((f) => ({ ...f, unlimitedOrders: e.target.checked }))}
                  />
                  <span>سفارش نامحدود</span>
                </label>
              </label>
              <label className="sa-field">
                <span>مهلت بلاک نرم POS (ساعت)</span>
                <NumericInput
                  min={0}
                  value={planForm.softBlockGraceHours}
                  onChange={(val) => setPlanForm((f) => ({ ...f, softBlockGraceHours: val }))}
                />
              </label>
              <label className="sa-field">
                <span>تعداد سفارش اضطراری POS در بلاک نرم</span>
                <NumericInput
                  min={0}
                  value={planForm.softBlockGraceOrders}
                  onChange={(val) => setPlanForm((f) => ({ ...f, softBlockGraceOrders: val }))}
                />
              </label>
            </div>

            <label className="sa-field" style={{ marginTop: 12 }}>
              <span>توضیحات پلن</span>
              <input
                value={planForm.description}
                onChange={(e) => setPlanForm((f) => ({ ...f, description: e.target.value }))}
              />
            </label>

            <div className="sa-features-box">
              <h4>ماژول‌های فعال در این پلن</h4>
              <div className="sa-features-grid">
                {featureCatalog.map((feat) => {
                  const checked = Boolean(planForm.enabledFeatures?.[feat.key])
                  return (
                    <label key={feat.key} className={`sa-feature-toggle ${checked ? 'is-on' : ''}`}>
                      <input
                        type="checkbox"
                        checked={checked}
                        onChange={(e) =>
                          setPlanForm((f) => ({
                            ...f,
                            enabledFeatures: { ...f.enabledFeatures, [feat.key]: e.target.checked },
                          }))
                        }
                      />
                      <div>
                        <strong>{feat.label}</strong>
                        <small>{feat.description}</small>
                      </div>
                    </label>
                  )
                })}
              </div>
            </div>

            <div className="sa-check-row">
              <label className="sa-check">
                <input
                  type="checkbox"
                  checked={planForm.isDefaultFree}
                  onChange={(e) => setPlanForm((f) => ({ ...f, isDefaultFree: e.target.checked }))}
                />
                <span>پلن رایگان پیش‌فرض برای کافه‌های جدید</span>
              </label>
              <label className="sa-check">
                <input
                  type="checkbox"
                  checked={planForm.isActive}
                  onChange={(e) => setPlanForm((f) => ({ ...f, isActive: e.target.checked }))}
                />
                <span>پلن فعال باشد</span>
              </label>
            </div>

            <div className="sa-modal-actions">
              <button type="button" className="sa-btn sa-btn--ghost" onClick={() => setPlanModalOpen(false)}>
                انصراف
              </button>
              <button type="submit" className="sa-btn sa-btn--primary" disabled={savingPlan}>
                {savingPlan ? 'در حال ذخیره...' : 'ذخیره پلن'}
              </button>
            </div>
          </form>
        </div>
      )}
    </div>
  )
}
