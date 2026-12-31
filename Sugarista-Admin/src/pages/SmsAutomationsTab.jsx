import { useCallback, useEffect, useMemo, useState } from 'react'
import { apiRequest, getReadableError } from '../utils/adminApi'
import { useAdmin } from '../context/AdminContext'
import { hasPermission, PERMISSIONS } from '../utils/adminPermissions'
import { ShamsiTimePicker } from '../components/ShamsiDatePicker.jsx'
import { toPersian, toPersianNumberString } from '../utils/smsHelpers'
import './sms.css'

const DEFAULT_POLICY = {
  masterEnabled: false,
  respectQuietHours: true,
  quietHoursStart: '22:00',
  quietHoursEnd: '09:00',
  respectOptOuts: true,
  customerWinBackEnabled: false,
  abandonedCartEnabled: false,
  contentCalendarRemindersEnabled: false,
  postOrderCashbackEnabled: false,
  equipmentMaintenanceEnabled: false,
  affiliateAccountApprovedEnabled: false,
  affiliateOrderPendingEnabled: false,
  affiliateCommissionApprovedEnabled: false,
  affiliatePayoutCompletedEnabled: false,
  incidentCriticalAlertEnabled: false,
  pickupRescheduleEnabled: false,
  baristaKpiAutoLateEnabled: false,
  baristaKpiManualLogEnabled: false,
  baristaKpiWasteEvaluationEnabled: false,
  baristaKpiWeeklySummaryEnabled: false,
}

const AUTOMATION_ITEMS = [
  // ── زمان‌بندی‌شده (پس‌زمینه) ──
  {
    key: 'customerWinBackEnabled',
    source: 'auto:winback',
    group: 'scheduled',
    title: 'بازگردانی مشتریان غیرفعال (Win-Back)',
    description: 'برای مشتریانی که بیش از تعداد روز تعیین‌شده خرید جدید نداشته‌اند کد تخفیف WINBACK می‌فرستد.',
    schedule: 'هر ۱ ساعت',
    recipient: 'مشتری',
    obeysQuietHours: true,
    paramKind: 'winback',
  },
  {
    key: 'abandonedCartEnabled',
    source: 'auto:abandoned-cart',
    group: 'scheduled',
    title: 'یادآوری سبد خرید رهاشده',
    description: 'پس از گذشت بازهٔ رهاشدن سبد آنلاین بدون پرداخت، کد تخفیف یک‌بارمصرف CART ارسال می‌کند.',
    schedule: 'هر ۳۰ دقیقه',
    recipient: 'مشتری',
    obeysQuietHours: true,
    paramKind: 'abandonedCart',
  },
  {
    key: 'postOrderCashbackEnabled',
    source: 'auto:post-order-cashback',
    group: 'scheduled',
    title: 'پیامک کش‌بک پس از سفارش',
    description: 'چند ساعت پس از تکمیل سفارش دارای کش‌بک کیف پول، مبلغ شارژ و موجودی فعلی را اطلاع می‌دهد.',
    schedule: 'هر ۳۰ دقیقه',
    recipient: 'مشتری',
    obeysQuietHours: true,
    paramKind: 'cashback',
  },
  {
    key: 'contentCalendarRemindersEnabled',
    source: 'auto:content-reminder',
    group: 'scheduled',
    title: 'یادآورهای تقویم محتوایی و بازاریابی',
    description: 'یادآوری مناسبت‌ها، وظایف و کمپین‌های فعال طبق قوانین بخش تقویم محتوایی.',
    schedule: 'هر ۶۰ ثانیه',
    recipient: 'ادمین / تیم محتوا',
    obeysQuietHours: true,
  },
  {
    key: 'equipmentMaintenanceEnabled',
    source: 'auto:maintenance-reminder',
    group: 'scheduled',
    title: 'یادآوری سرویس دوره‌ای تجهیزات',
    description: 'در تاریخ سررسید سرویس تجهیزات، به گیرندگان پیامکی همان دستگاه یا پیش‌فرض اطلاع می‌دهد.',
    schedule: 'هر ۱ ساعت',
    recipient: 'مدیر / تکنسین',
    obeysQuietHours: true,
  },

  // ── رویدادمحور (لحظه‌ای) ──
  {
    key: 'affiliateAccountApprovedEnabled',
    source: 'auto:affiliate.account_approved',
    group: 'event',
    subgroup: 'همکاری در فروش',
    title: 'تایید و فعال‌سازی حساب همکار فروش',
    description: 'هنگام ثبت همکار جدید یا تغییر وضعیت حساب همکار به «فعال».',
    schedule: 'لحظه‌ای (رویداد)',
    recipient: 'همکار فروش',
    obeysQuietHours: true,
  },
  {
    key: 'affiliateOrderPendingEnabled',
    source: 'auto:affiliate.order_pending',
    group: 'event',
    subgroup: 'همکاری در فروش',
    title: 'ثبت سفارش جدید با کد یا لینک همکار',
    description: 'اطلاع‌رسانی ثبت پورسانت در انتظار تایید بلافاصله پس از خرید مشتری.',
    schedule: 'لحظه‌ای (رویداد)',
    recipient: 'همکار فروش',
    obeysQuietHours: true,
  },
  {
    key: 'affiliateCommissionApprovedEnabled',
    source: 'auto:affiliate.commission_approved',
    group: 'event',
    subgroup: 'همکاری در فروش',
    title: 'تایید و واریز پورسانت به اعتبار همکار',
    description: 'وقتی سفارش نهایی شد و مبلغ پورسانت به موجودی قابل برداشت همکار اضافه گردید.',
    schedule: 'لحظه‌ای (رویداد)',
    recipient: 'همکار فروش',
    obeysQuietHours: true,
  },
  {
    key: 'affiliatePayoutCompletedEnabled',
    source: 'auto:affiliate.payout_completed',
    group: 'event',
    subgroup: 'همکاری در فروش',
    title: 'تکمیل واریز تسویه نقدی همکار',
    description: 'ارسال کد پیگیری واریز به همکار پس از تکمیل تسویه توسط ادمین.',
    schedule: 'لحظه‌ای (رویداد)',
    recipient: 'همکار فروش',
    obeysQuietHours: true,
  },
  {
    key: 'incidentCriticalAlertEnabled',
    source: 'auto:incident-alert',
    group: 'event',
    subgroup: 'عملیات و سفارش',
    title: 'هشدار فوری حادثه مهم / بحرانی به مدیر',
    description: 'هنگام ثبت حادثهٔ باز با شدت مهم یا بحرانی در بخش حوادث، به شماره تماس مدیر ارسال می‌شود.',
    schedule: 'فوری (بدون سکوت)',
    recipient: 'مدیر کافه',
    obeysQuietHours: false,
    paramKind: 'managerPhone',
  },
  {
    key: 'pickupRescheduleEnabled',
    source: 'auto:pickup-reschedule',
    group: 'event',
    subgroup: 'عملیات و سفارش',
    title: 'تاییدیه تغییر زمان تحویل حضوری سفارش',
    description: 'وقتی مشتری زمان تحویل سفارش خود را جابه‌جا کند، زمان جدید برایش پیامک می‌شود.',
    schedule: 'فوری (بدون سکوت)',
    recipient: 'مشتری',
    obeysQuietHours: false,
  },
  {
    key: 'baristaKpiAutoLateEnabled',
    source: 'auto:barista-kpi-late',
    group: 'event',
    subgroup: 'KPI و پرسنل',
    title: 'تذکر تأخیر خودکار ورود شیفت پرسنل',
    description: 'در صورت ثبت ورود با تأخیر بیشتر از مهلت ارفاق، به پرسنل پیامک اطلاع‌رسانی می‌رود.',
    schedule: 'لحظه‌ای (ورود)',
    recipient: 'پرسنل',
    obeysQuietHours: true,
  },
  {
    key: 'baristaKpiManualLogEnabled',
    source: 'auto:barista-kpi-log',
    group: 'event',
    subgroup: 'KPI و پرسنل',
    title: 'اطلاع‌رسانی ثبت پاداش یا جریمه KPI',
    description: 'پس از ثبت دستی رکورد پاداش یا جریمه برای باریستا/پرسنل در بخش KPI.',
    schedule: 'لحظه‌ای (ثبت)',
    recipient: 'پرسنل',
    obeysQuietHours: true,
  },
  {
    key: 'baristaKpiWasteEvaluationEnabled',
    source: 'auto:barista-kpi-waste',
    group: 'event',
    subgroup: 'KPI و پرسنل',
    title: 'نتیجهٔ ارزیابی ماهانه ضایعات (KPI)',
    description: 'ارسال پیامک نتیجهٔ ارزیابی ضایعات ماهانه به پرسنل پس از اجرای ارزیابی.',
    schedule: 'هنگام ارزیابی',
    recipient: 'پرسنل',
    obeysQuietHours: true,
  },
  {
    key: 'baristaKpiWeeklySummaryEnabled',
    source: 'auto:barista-kpi-weekly',
    group: 'event',
    subgroup: 'KPI و پرسنل',
    title: 'ارسال خلاصه هفتگی عملکرد (KPI)',
    description: 'ارسال پیامک خلاصه امتیاز و برآورد پاداش به پرسنل فعال هنگام کلیک دکمهٔ خلاصه هفتگی.',
    schedule: 'درخواستی KPI',
    recipient: 'پرسنل',
    obeysQuietHours: true,
  },
]

const ALL_RULE_KEYS = AUTOMATION_ITEMS.map((item) => item.key)

function ToggleSwitch({ checked, onChange, disabled, ariaLabel }) {
  return (
    <label className={`sms-switch ${checked ? 'is-on' : ''} ${disabled ? 'is-disabled' : ''}`}>
      <input
        type="checkbox"
        checked={Boolean(checked)}
        disabled={disabled}
        aria-label={ariaLabel}
        onChange={(event) => onChange(event.target.checked)}
      />
      <span className="sms-switch-track" aria-hidden="true">
        <span className="sms-switch-thumb" />
      </span>
    </label>
  )
}

export function SmsAutomationsTab({ onPolicySummaryChange }) {
  const { session } = useAdmin()
  const canManage = hasPermission(session, PERMISSIONS['sms-settings'].view)

  const [policy, setPolicy] = useState(DEFAULT_POLICY)
  const [params, setParams] = useState({
    winBackDays: 30,
    abandonedCartHours: 4,
    abandonedCartDiscountPercent: 10,
    walletCashbackSmsDelayHours: 24,
    walletCashbackSmsMinOrderAmount: 0,
    walletEnabled: true,
    managerPhone: '',
    activeProviderName: '',
    hasActiveProvider: false,
    inQuietHoursNow: false,
  })
  const [stats, setStats] = useState({})
  const [totalAuto30d, setTotalAuto30d] = useState(0)
  const [loading, setLoading] = useState(true)
  const [saving, setSaving] = useState(false)
  const [dirty, setDirty] = useState(false)
  const [flash, setFlash] = useState('')
  const [error, setError] = useState('')

  // Fine-grained filter controls for the automation rules list
  const [search, setSearch] = useState('')
  const [groupFilter, setGroupFilter] = useState('all')
  const [stateFilter, setStateFilter] = useState('all')

  const applyResponse = useCallback((data) => {
    const nextPolicy = { ...DEFAULT_POLICY, ...(data?.policy ?? {}) }
    setPolicy(nextPolicy)
    if (data?.parameters) {
      setParams((prev) => ({ ...prev, ...data.parameters }))
    }
    setStats(data?.sentLast30DaysBySource ?? {})
    setTotalAuto30d(data?.totalAutomaticSentLast30Days ?? 0)
    setDirty(false)

    const enabledCount = ALL_RULE_KEYS.filter((k) => nextPolicy[k]).length
    onPolicySummaryChange?.({
      masterEnabled: Boolean(nextPolicy.masterEnabled),
      enabledCount,
      totalCount: ALL_RULE_KEYS.length,
    })
  }, [onPolicySummaryChange])

  const load = useCallback(async () => {
    if (!session?.token || !canManage) {
      setLoading(false)
      return
    }
    setLoading(true)
    setError('')
    try {
      const data = await apiRequest('/admin/sms/automations', { token: session.token })
      applyResponse(data)
    } catch (requestError) {
      setError(getReadableError(requestError))
    } finally {
      setLoading(false)
    }
  }, [session?.token, canManage, applyResponse])

  useEffect(() => {
    load()
  }, [load])

  const updatePolicy = (key, value) => {
    setPolicy((prev) => ({ ...prev, [key]: value }))
    setDirty(true)
  }

  const updateParam = (key, value) => {
    setParams((prev) => ({ ...prev, [key]: value }))
    setDirty(true)
  }

  const saveChanges = async (overridePolicy = null) => {
    if (!canManage) return
    setSaving(true)
    setError('')
    setFlash('')
    try {
      const targetPolicy = overridePolicy ?? policy
      const data = await apiRequest('/admin/sms/automations', {
        method: 'PUT',
        token: session.token,
        body: {
          policy: targetPolicy,
          winBackDays: Number(params.winBackDays) || 30,
          abandonedCartHours: Number(params.abandonedCartHours) || 4,
          walletCashbackSmsDelayHours: Number(params.walletCashbackSmsDelayHours) || 24,
          walletCashbackSmsMinOrderAmount: Number(params.walletCashbackSmsMinOrderAmount) || 0,
        },
      })
      applyResponse(data)
      setFlash('تنظیمات ارسال خودکار پیامک با موفقیت ذخیره و فوراً اعمال شد.')
    } catch (requestError) {
      setError(getReadableError(requestError))
    } finally {
      setSaving(false)
      setTimeout(() => setFlash(''), 6000)
    }
  }

  const disableAllNow = async () => {
    if (!canManage) return
    setSaving(true)
    setError('')
    setFlash('')
    try {
      const data = await apiRequest('/admin/sms/automations/disable-all', {
        method: 'POST',
        token: session.token,
      })
      applyResponse(data)
      setFlash('تمامی ارسال‌های خودکار پیامک به‌صورت کامل متوقف و خاموش شدند.')
    } catch (requestError) {
      setError(getReadableError(requestError))
    } finally {
      setSaving(false)
      setTimeout(() => setFlash(''), 6000)
    }
  }

  const enabledCount = useMemo(
    () => ALL_RULE_KEYS.filter((k) => Boolean(policy[k])).length,
    [policy],
  )

  const filteredItems = useMemo(() => {
    const q = search.trim().toLowerCase()
    return AUTOMATION_ITEMS.filter((item) => {
      if (groupFilter !== 'all' && item.group !== groupFilter) return false
      const isOn = Boolean(policy[item.key])
      if (stateFilter === 'on' && !isOn) return false
      if (stateFilter === 'off' && isOn) return false
      if (q) {
        const hay = `${item.title} ${item.description} ${item.recipient} ${item.subgroup ?? ''}`.toLowerCase()
        if (!hay.includes(q)) return false
      }
      return true
    })
  }, [search, groupFilter, stateFilter, policy])

  const scheduledItems = filteredItems.filter((item) => item.group === 'scheduled')
  const eventItems = filteredItems.filter((item) => item.group === 'event')

  const getCountFor = (item) => {
    const base = stats[item.source] ?? 0
    if (item.source === 'auto:content-reminder') {
      return base + (stats['content-calendar-worker'] ?? 0)
    }
    return base
  }

  if (!canManage) {
    return (
      <div className="sms-card">
        <p style={{ margin: 0, color: 'var(--muted)' }}>
          برای مشاهده و کنترل ارسال‌های خودکار پیامک، به دسترسی «مدیریت تنظیمات پیامک» نیاز دارید.
        </p>
      </div>
    )
  }

  const renderCard = (item) => {
    const ruleOn = Boolean(policy[item.key])
    const effectiveActive = Boolean(policy.masterEnabled && ruleOn)
    const sent30d = getCountFor(item)

    return (
      <article
        key={item.key}
        className={`sms-auto-card ${effectiveActive ? 'is-live' : ruleOn ? 'is-armed' : ''}`}
      >
        <div className="sms-auto-card-top">
          <div className="sms-auto-card-head">
            <div className="sms-auto-title-row">
              <h3>{item.title}</h3>
              {item.subgroup ? <span className="sms-auto-chip">{item.subgroup}</span> : null}
            </div>
            <p className="sms-auto-desc">{item.description}</p>
          </div>
          <div className="sms-auto-toggle-col">
            <ToggleSwitch
              checked={ruleOn}
              disabled={saving}
              ariaLabel={item.title}
              onChange={(checked) => updatePolicy(item.key, checked)}
            />
            <span className={`sms-auto-state-label ${effectiveActive ? 'is-live' : ruleOn ? 'is-armed' : ''}`}>
              {effectiveActive ? 'فعال' : ruleOn ? 'آماده (کلید اصلی خاموش)' : 'خاموش'}
            </span>
          </div>
        </div>

        <div className="sms-auto-meta">
          <span className="sms-auto-pill">{item.schedule}</span>
          <span className="sms-auto-pill">گیرنده: {item.recipient}</span>
          <span className="sms-auto-pill">۳۰ روز اخیر: {toPersian(sent30d)} پیامک</span>
          {!item.obeysQuietHours ? (
            <span className="sms-auto-pill sms-auto-pill--warn">معاف از سکوت شبانه</span>
          ) : null}
        </div>

        {item.paramKind === 'winback' ? (
          <div className="sms-auto-inline-params">
            <label>
              <span>بازهٔ عدم خرید (روز):</span>
              <input
                type="number"
                min={1}
                max={365}
                value={params.winBackDays}
                onChange={(e) => updateParam('winBackDays', e.target.value)}
              />
            </label>
          </div>
        ) : null}

        {item.paramKind === 'abandonedCart' ? (
          <div className="sms-auto-inline-params">
            <label>
              <span>زمان رهاشدن سبد (ساعت):</span>
              <input
                type="number"
                min={1}
                max={168}
                value={params.abandonedCartHours}
                onChange={(e) => updateParam('abandonedCartHours', e.target.value)}
              />
            </label>
            <span className="sms-auto-inline-hint">
              تخفیف سبد رهاشده: {toPersian(params.abandonedCartDiscountPercent)}٪
            </span>
          </div>
        ) : null}

        {item.paramKind === 'cashback' ? (
          <div className="sms-auto-inline-params">
            <label>
              <span>تأخیر پس از سفارش (ساعت):</span>
              <input
                type="number"
                min={1}
                max={720}
                value={params.walletCashbackSmsDelayHours}
                onChange={(e) => updateParam('walletCashbackSmsDelayHours', e.target.value)}
              />
            </label>
            <label>
              <span>حداقل مبلغ سفارش (تومان):</span>
              <input
                type="number"
                min={0}
                step={10000}
                value={params.walletCashbackSmsMinOrderAmount}
                onChange={(e) => updateParam('walletCashbackSmsMinOrderAmount', e.target.value)}
              />
            </label>
            {!params.walletEnabled ? (
              <span className="sms-auto-inline-hint sms-auto-inline-hint--warn">
                کیف پول در تنظیمات سایت غیرفعال است.
              </span>
            ) : null}
          </div>
        ) : null}

        {item.paramKind === 'managerPhone' ? (
          <div className="sms-auto-inline-params">
            <span className="sms-auto-inline-hint">
              شماره مقصد (از تنظیمات سایت):{' '}
              <strong dir="ltr">{params.managerPhone ? toPersianNumberString(params.managerPhone) : 'تنظیم نشده'}</strong>
            </span>
          </div>
        ) : null}
      </article>
    )
  }

  return (
    <div className="sms-page sms-automations-page" dir="rtl">
      {error ? <div className="sms-error">{error}</div> : null}
      {flash ? <div className="sms-flash">{flash}</div> : null}

      {/* ── Master Control Hero ── */}
      <section className={`sms-auto-hero ${policy.masterEnabled ? 'is-active' : 'is-paused'}`}>
        <div className="sms-auto-hero-main">
          <div className="sms-auto-hero-copy">
            <div className="sms-auto-hero-badges">
              <span className={`sms-badge ${policy.masterEnabled ? 'tone-ok' : 'tone-neutral'}`}>
                {policy.masterEnabled
                  ? `ارسال خودکار فعال (${toPersian(enabledCount)} از ${toPersian(ALL_RULE_KEYS.length)} سناریو)`
                  : 'تمامی ارسال‌های خودکار خاموش است'}
              </span>
              <span className={`sms-badge ${params.hasActiveProvider ? 'tone-info' : 'tone-warn'}`}>
                {params.hasActiveProvider
                  ? `درگاه فعال: ${params.activeProviderName}`
                  : 'درگاه پیامک فعالی تنظیم نشده'}
              </span>
              <span className="sms-badge tone-neutral">
                ارسال خودکار ۳۰ روز اخیر: {toPersian(totalAuto30d)}
              </span>
              {params.inQuietHoursNow && policy.respectQuietHours ? (
                <span className="sms-badge tone-warn">هم‌اکنون در بازهٔ سکوت شبانه</span>
              ) : null}
            </div>
            <h2>کلید اصلی کنترل پیامک‌های خودکار</h2>
            <p>
              تا زمانی که این کلید روشن نباشد، هیچ سرویس پس‌زمینه یا رویداد خودکاری پیامک ارسال نمی‌کند.
              کد ورود مشتریان (OTP) و ارسال‌های دستی ادمین همچنان بدون اختلال کار می‌کنند.
            </p>
          </div>

          <div className="sms-auto-hero-controls">
            <div className="sms-auto-master-box">
              <span>{policy.masterEnabled ? 'روشن' : 'خاموش'}</span>
              <ToggleSwitch
                checked={policy.masterEnabled}
                disabled={saving || loading}
                ariaLabel="کلید اصلی ارسال‌های خودکار"
                onChange={(checked) => updatePolicy('masterEnabled', checked)}
              />
            </div>
          </div>
        </div>

        <div className="sms-auto-hero-actions">
          <button
            type="button"
            className="sms-btn"
            disabled={saving || loading || !dirty}
            onClick={() => saveChanges()}
          >
            {saving ? 'در حال ذخیره…' : dirty ? 'ذخیرهٔ تغییرات' : 'ذخیره‌شده'}
          </button>
          <button
            type="button"
            className="sms-btn sms-btn--danger-ghost"
            disabled={saving || loading || (!policy.masterEnabled && enabledCount === 0)}
            onClick={disableAllNow}
          >
            خاموش کردن همهٔ خودکارها
          </button>
          {dirty ? (
            <button
              type="button"
              className="sms-btn sms-btn--secondary"
              disabled={saving}
              onClick={load}
            >
              بازگردانی تغییرات
            </button>
          ) : null}
        </div>
      </section>

      {/* ── Global Guardrails (Quiet Hours & Opt-Outs) ── */}
      <section className="sms-card sms-auto-guardrails">
        <div className="sms-auto-guard-item">
          <div className="sms-auto-guard-head">
            <ToggleSwitch
              checked={policy.respectQuietHours}
              disabled={saving}
              ariaLabel="رعایت ساعات سکوت شبانه"
              onChange={(checked) => updatePolicy('respectQuietHours', checked)}
            />
            <div>
              <strong>ساعات سکوت شبانه (به وقت تهران)</strong>
              <p>جلوگیری از ارسال پیامک‌های یادآوری و بازاریابی در ساعات استراحت مشتریان.</p>
            </div>
          </div>
          {policy.respectQuietHours ? (
            <div className="sms-auto-quiet-times">
              <label>
                <span>شروع سکوت</span>
                <ShamsiTimePicker
                  value={policy.quietHoursStart}
                  placeholder="۲۲:۰۰"
                  onChange={(val) => updatePolicy('quietHoursStart', val || '22:00')}
                />
              </label>
              <label>
                <span>پایان سکوت</span>
                <ShamsiTimePicker
                  value={policy.quietHoursEnd}
                  placeholder="۰۹:۰۰"
                  onChange={(val) => updatePolicy('quietHoursEnd', val || '09:00')}
                />
              </label>
            </div>
          ) : null}
        </div>

        <div className="sms-auto-guard-item">
          <div className="sms-auto-guard-head">
            <ToggleSwitch
              checked={policy.respectOptOuts}
              disabled={saving}
              ariaLabel="رعایت لیست لغو اشتراک"
              onChange={(checked) => updatePolicy('respectOptOuts', checked)}
            />
            <div>
              <strong>رعایت لیست لغو اشتراک (Opt-Out)</strong>
              <p>شماره‌های موجود در لیست لغو اشتراک هیچ پیامک خودکاری دریافت نمی‌کنند (کد ورود OTP مستثنا است).</p>
            </div>
          </div>
        </div>
      </section>

      {/* ── Filter Bar for Automations ── */}
      <div className="sms-filter-strip">
        <input
          type="search"
          className="sms-search-input"
          placeholder="جستجو در سناریوهای خودکار (مثلاً: سبد، همکار، کش‌بک، حادثه…)"
          value={search}
          onChange={(e) => setSearch(e.target.value)}
        />
        <div className="sms-chip-group" role="group" aria-label="فیلتر نوع اجرا">
          {[
            { id: 'all', label: `همه (${toPersian(AUTOMATION_ITEMS.length)})` },
            { id: 'scheduled', label: 'زمان‌بندی‌شده (۵)' },
            { id: 'event', label: 'رویدادمحور (۱۰)' },
          ].map((tab) => (
            <button
              key={tab.id}
              type="button"
              className={`sms-filter-chip ${groupFilter === tab.id ? 'is-active' : ''}`}
              onClick={() => setGroupFilter(tab.id)}
            >
              {tab.label}
            </button>
          ))}
        </div>
        <div className="sms-chip-group" role="group" aria-label="فیلتر وضعیت کلید">
          {[
            { id: 'all', label: 'همه وضعیت‌ها' },
            { id: 'on', label: `روشن (${toPersian(enabledCount)})` },
            { id: 'off', label: `خاموش (${toPersian(ALL_RULE_KEYS.length - enabledCount)})` },
          ].map((tab) => (
            <button
              key={tab.id}
              type="button"
              className={`sms-filter-chip ${stateFilter === tab.id ? 'is-active' : ''}`}
              onClick={() => setStateFilter(tab.id)}
            >
              {tab.label}
            </button>
          ))}
        </div>
      </div>

      {loading ? (
        <div className="sms-card">در حال بارگذاری وضعیت ارسال‌های خودکار…</div>
      ) : (
        <>
          {scheduledItems.length > 0 ? (
            <section className="sms-auto-section">
              <div className="sms-auto-section-head">
                <h3>۱. سرویس‌های پس‌زمینه (زمان‌بندی‌شده)</h3>
                <span>اجرای دوره‌ای خودکار توسط سرور</span>
              </div>
              <div className="sms-auto-grid">
                {scheduledItems.map(renderCard)}
              </div>
            </section>
          ) : null}

          {eventItems.length > 0 ? (
            <section className="sms-auto-section">
              <div className="sms-auto-section-head">
                <h3>۲. ارسال‌های خودکار رویدادمحور (لحظه‌ای)</h3>
                <span>ارسال خودکار هم‌زمان با وقوع رویداد در سیستم</span>
              </div>
              <div className="sms-auto-grid">
                {eventItems.map(renderCard)}
              </div>
            </section>
          ) : null}

          {scheduledItems.length === 0 && eventItems.length === 0 ? (
            <div className="sms-card" style={{ textAlign: 'center', color: 'var(--muted)' }}>
              هیچ سناریویی با فیلتر انتخاب‌شده مطابقت نداشت.
            </div>
          ) : null}
        </>
      )}

      {dirty ? (
        <div className="sms-sticky-save-bar">
          <span>تغییرات ذخیره‌نشده در تنظیمات ارسال خودکار دارید.</span>
          <div className="sms-actions">
            <button type="button" className="sms-btn sms-btn--secondary" disabled={saving} onClick={load}>
              انصراف
            </button>
            <button type="button" className="sms-btn" disabled={saving} onClick={() => saveChanges()}>
              {saving ? 'در حال ذخیره…' : 'ذخیرهٔ تنظیمات'}
            </button>
          </div>
        </div>
      ) : null}
    </div>
  )
}
