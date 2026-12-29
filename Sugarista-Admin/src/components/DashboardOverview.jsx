import { useState } from 'react'
import { formatMoney } from './DataTable'
import { OrderVolumeChart } from './OrderVolumeChart.jsx'
import { hasPermission, PERMISSIONS } from '../utils/adminPermissions.js'
import './DashboardOverview.css'

function toPersianNumber(value) {
  return new Intl.NumberFormat('fa-IR').format(value ?? 0)
}

function severityClass(severity) {
  if (severity === 'critical') return 'dashboard-alert dashboard-alert--critical'
  if (severity === 'warning') return 'dashboard-alert dashboard-alert--warning'
  if (severity === 'success') return 'dashboard-alert dashboard-alert--success'
  return 'dashboard-alert dashboard-alert--info'
}

const ICONS = {
  dashboard: (
    <svg viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round">
      <rect x="3" y="3" width="7" height="7" rx="1.5" />
      <rect x="14" y="3" width="7" height="7" rx="1.5" />
      <rect x="3" y="14" width="7" height="7" rx="1.5" />
      <rect x="14" y="14" width="7" height="7" rx="1.5" />
    </svg>
  ),
  sales: (
    <svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
      <path d="M3 17l6-6 4 4 8-8" />
      <path d="M15 7h6v6" />
    </svg>
  ),
  calendar: (
    <svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
      <rect x="3" y="4" width="18" height="18" rx="2" />
      <path d="M16 2v4M8 2v4M3 10h18" />
    </svg>
  ),
  receipt: (
    <svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
      <path d="M6 3h12v18l-3-2-3 2-3-2-3 2z" />
      <path d="M9 8h6M9 12h6" />
    </svg>
  ),
  cash: (
    <svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
      <rect x="3" y="6" width="18" height="13" rx="2" />
      <path d="M3 10h18M16 15h2" />
    </svg>
  ),
  debt: (
    <svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
      <path d="M10.29 3.86 1.82 18a2 2 0 0 0 1.71 3h16.94a2 2 0 0 0 1.71-3L13.71 3.86a2 2 0 0 0-3.42 0Z" />
      <path d="M12 9v4M12 17h.01" />
    </svg>
  ),
  credit: (
    <svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
      <path d="M3 4h2l2.5 11h10L20 7H6.5" />
      <circle cx="9" cy="19" r="1.5" />
      <circle cx="17" cy="19" r="1.5" />
    </svg>
  ),
  pos: (
    <svg viewBox="0 0 24 24" width="15" height="15" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
      <rect x="3" y="5" width="18" height="12" rx="2" />
      <path d="M7 21h10M8 9h8M8 13h5" />
    </svg>
  ),
  bolt: (
    <svg viewBox="0 0 24 24" width="15" height="15" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
      <path d="M13 3L4 14h7l-1 7 9-11h-7l1-7z" />
    </svg>
  ),
  chart: (
    <svg viewBox="0 0 24 24" width="15" height="15" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
      <path d="M4 20V10M10 20V4M16 20v-7M22 20H2" />
    </svg>
  ),
}

function StatCard({ label, value, unit, hint, accent, icon, hero = false, onClick }) {
  const Tag = onClick ? 'button' : 'article'
  return (
    <Tag
      type={onClick ? 'button' : undefined}
      onClick={onClick}
      className={[
        'dashboard-stat',
        accent ? `dashboard-stat--${accent}` : '',
        hero ? 'dashboard-stat--hero' : '',
        onClick ? 'dashboard-stat--clickable' : '',
      ]
        .filter(Boolean)
        .join(' ')}
    >
      <div className="dashboard-stat-top">
        <span className="dashboard-stat-label">{label}</span>
        {icon ? (
          <span className={`dashboard-stat-icon ${accent ? `dashboard-stat-icon--${accent}` : ''}`} aria-hidden="true">
            {icon}
          </span>
        ) : accent ? (
          <span className={`dashboard-stat-dot dashboard-stat-dot--${accent}`} aria-hidden="true" />
        ) : null}
      </div>
      <div className="dashboard-stat-value-row">
        <strong>{value}</strong>
        {unit ? <em className="dashboard-stat-unit">{unit}</em> : null}
      </div>
      {hint ? (
        <small className="dashboard-stat-hint">
          {hint}
          {onClick ? <span className="dashboard-stat-arrow" aria-hidden="true"> ←</span> : null}
        </small>
      ) : onClick ? (
        <small className="dashboard-stat-hint dashboard-stat-cta">مشاهده ←</small>
      ) : null}
    </Tag>
  )
}

export function DashboardOverview({
  session,
  dashboard,
  loading,
  error,
  reloadToken = 0,
  onNavigate,
  onRefresh,
}) {
  const [chartCollapsed, setChartCollapsed] = useState(false)
  const [alertsExpanded, setAlertsExpanded] = useState(true)
  const [salesPairTab, setSalesPairTab] = useState('top') // 'top' | 'least'
  const [stockPairTab, setStockPairTab] = useState('low') // 'low' | 'warehouse'
  const [financePairTab, setFinancePairTab] = useState('debtors') // 'debtors' | 'creditors'

  if (loading && !dashboard) {
    return (
      <section className="dashboard dashboard--loading">
        <div className="dashboard-skeleton-grid">
          {Array.from({ length: 4 }).map((_, i) => (
            <div key={i} className="dashboard-skeleton-card" />
          ))}
        </div>
        <p className="dashboard-empty">در حال بارگذاری داشبورد...</p>
      </section>
    )
  }

  if (error) {
    return (
      <section className="panel dashboard-error-state">
        <p className="feedback feedback-error">{error}</p>
        <button type="button" className="ghost-button" onClick={onRefresh}>تلاش مجدد</button>
      </section>
    )
  }

  if (!dashboard) {
    return (
      <section className="panel dashboard-error-state">
        <p className="dashboard-empty">داده‌ای برای نمایش داشبورد موجود نیست.</p>
        <button type="button" className="ghost-button" onClick={onRefresh}>تلاش مجدد</button>
      </section>
    )
  }

  const {
    sales,
    finance,
    orders,
    customers,
    profitByCategory,
    topSoldItems,
    leastSoldItems,
    lowStockItems,
    warehouseInventory,
    peakTimes,
    debtors,
    creditors,
    alerts,
  } = dashboard

  const canPos = !session || hasPermission(session, PERMISSIONS.pos?.view)
  const canOrders = !session || hasPermission(session, PERMISSIONS.orders?.view)
  const canQuickStock = !session || hasPermission(session, PERMISSIONS['quick-stock']?.view)
  const canAccounting = !session || hasPermission(session, PERMISSIONS.accounting?.view)
  const canInventory = !session || hasPermission(session, PERMISSIONS.inventory?.view)
  const canCustomers = !session || hasPermission(session, PERMISSIONS.customers?.view)

  const maxPeakOrders = peakTimes.reduce((max, p) => Math.max(max, Number(p.orderCount) || 0), 1)
  const criticalAlertsCount = alerts.filter((a) => a.severity === 'critical').length
  const warningAlertsCount = alerts.filter((a) => a.severity === 'warning').length
  const todayLabel = new Date().toLocaleDateString('fa-IR', {
    weekday: 'long',
    day: 'numeric',
    month: 'long',
    calendar: 'persian',
    numberingSystem: 'arabext',
    timeZone: 'Asia/Tehran',
  })

  const quickActions = [
    canPos ? { id: 'pos', label: 'صندوق فروش', icon: ICONS.pos, tone: 'green' } : null,
    canOrders ? { id: 'orders', label: 'سفارش‌ها', icon: ICONS.receipt, tone: 'amber' } : null,
    canQuickStock ? { id: 'quick-stock', label: 'موجودی سریع', icon: ICONS.bolt, tone: 'sky' } : null,
    canAccounting ? { id: 'accounting', label: 'حسابداری', icon: ICONS.cash, tone: 'indigo' } : null,
  ].filter(Boolean)

  return (
    <section className="dashboard">
      {/* ── هدر یکپارچه + دسترسی سریع ────────────────────────── */}
      <header className="dashboard-head">
        <div className="dashboard-title-group">
          <span className="dashboard-title-icon" aria-hidden="true">{ICONS.dashboard}</span>
          <div>
            <h3>داشبورد مدیریتی</h3>
            <p>{todayLabel} · نمای زنده فروش، مالی، موجودی و مشتریان</p>
          </div>
        </div>

        <div className="dashboard-head-actions">
          {canOrders && session?.token ? (
            <button
              type="button"
              className={`dashboard-action-btn ${!chartCollapsed ? 'is-active' : ''}`}
              onClick={() => setChartCollapsed((c) => !c)}
            >
              {ICONS.chart}
              <span>{chartCollapsed ? 'نمایش نمودار' : 'بستن نمودار'}</span>
            </button>
          ) : null}
          <button
            type="button"
            className="dashboard-refresh-btn"
            onClick={onRefresh}
            disabled={loading}
          >
            <svg
              viewBox="0 0 24 24"
              width="15"
              height="15"
              fill="none"
              stroke="currentColor"
              strokeWidth="2"
              strokeLinecap="round"
              strokeLinejoin="round"
              aria-hidden="true"
              className={loading ? 'is-spinning' : ''}
            >
              <path d="M21 12a9 9 0 1 1-2.64-6.36" />
              <polyline points="21 3 21 9 15 9" />
            </svg>
            <span>{loading ? 'در حال بروزرسانی...' : 'بروزرسانی'}</span>
          </button>
        </div>
      </header>

      {/* ── نوار دسترسی سریع ─────────────────────────────────── */}
      {quickActions.length > 0 && onNavigate ? (
        <nav className="dashboard-quick-nav" aria-label="دسترسی سریع">
          {quickActions.map((act) => (
            <button
              key={act.id}
              type="button"
              className={`dashboard-quick-pill dashboard-quick-pill--${act.tone}`}
              onClick={() => onNavigate(act.id)}
            >
              <span className="dashboard-quick-pill-icon" aria-hidden="true">{act.icon}</span>
              <span>{act.label}</span>
            </button>
          ))}
        </nav>
      ) : null}

      {/* ── نوار جمع‌شونده هشدارهای مدیریتی (در بالای صفحه) ──── */}
      {alerts.length > 0 ? (
        <section
          className={`dashboard-alerts-banner ${criticalAlertsCount > 0 ? 'has-critical' : ''}`}
          aria-label="هشدارهای مدیریتی"
        >
          <button
            type="button"
            className="dashboard-alerts-toggle"
            aria-expanded={alertsExpanded}
            onClick={() => setAlertsExpanded((v) => !v)}
          >
            <div className="dashboard-alerts-summary">
              <span className="dashboard-alerts-icon" aria-hidden="true">{ICONS.debt}</span>
              <strong>هشدارهای مدیریتی</strong>
              <span className="dashboard-panel-badge">{toPersianNumber(alerts.length)}</span>
              {criticalAlertsCount > 0 ? (
                <span className="dashboard-alert-count dashboard-alert-count--critical">
                  {toPersianNumber(criticalAlertsCount)} فوری
                </span>
              ) : null}
              {warningAlertsCount > 0 ? (
                <span className="dashboard-alert-count dashboard-alert-count--warn">
                  {toPersianNumber(warningAlertsCount)} هشدار
                </span>
              ) : null}
            </div>
            <span className="dashboard-alerts-chevron">
              {alertsExpanded ? 'بستن ▴' : 'مشاهده ▾'}
            </span>
          </button>

          {alertsExpanded ? (
            <div className="dashboard-alerts">
              {alerts.map((alert, index) => (
                <article key={`${alert.title}-${index}`} className={severityClass(alert.severity)}>
                  <div className="dashboard-alert-body">
                    <strong>{alert.title}</strong>
                    <p>{alert.message}</p>
                  </div>
                  {alert.actionTab ? (
                    <button
                      type="button"
                      className="dashboard-text-link"
                      onClick={() =>
                        onNavigate?.(
                          alert.actionTab,
                          alert.actionTab === 'inventory-purchases' ? { expiringOnly: true } : undefined,
                        )
                      }
                    >
                      مشاهده ←
                    </button>
                  ) : null}
                </article>
              ))}
            </div>
          ) : null}
        </section>
      ) : null}

      {/* ── شاخص‌های فروش ────────────────────────────────────── */}
      <section className="dashboard-section">
        <h4 className="dashboard-section-title">فروش</h4>
        <div className="dashboard-stat-grid dashboard-stat-grid--4">
          <StatCard
            hero
            label="فروش امروز"
            value={formatMoney(sales.dailySales)}
            unit="تومان"
            hint={`${toPersianNumber(sales.dailyOrderCount)} سفارش`}
            accent="sales"
            icon={ICONS.sales}
            onClick={canOrders && onNavigate ? () => onNavigate('orders') : undefined}
          />
          <StatCard
            label="فروش هفتگی"
            value={formatMoney(sales.weeklySales)}
            unit="تومان"
            hint={`${toPersianNumber(sales.weeklyOrderCount)} سفارش`}
            accent="indigo"
            icon={ICONS.calendar}
          />
          <StatCard
            label="فروش ماهانه"
            value={formatMoney(sales.monthlySales)}
            unit="تومان"
            hint={`${toPersianNumber(sales.monthlyOrderCount)} سفارش`}
            accent="violet"
            icon={ICONS.chart}
          />
          <StatCard
            label="میانگین هر سفارش"
            value={formatMoney(orders.averageOrderValue)}
            unit="تومان"
            hint={`${toPersianNumber(orders.paidOrders)} سفارش پرداخت‌شده`}
            accent="teal"
            icon={ICONS.receipt}
          />
        </div>
      </section>

      {/* ── شاخص‌های مالی ────────────────────────────────────── */}
      <section className="dashboard-section">
        <h4 className="dashboard-section-title">مالی</h4>
        <div className="dashboard-stat-grid dashboard-stat-grid--3">
          <StatCard
            label="موجودی نقد"
            value={formatMoney(finance.cashBalance)}
            unit="تومان"
            accent="cash"
            icon={ICONS.cash}
            onClick={canAccounting && onNavigate ? () => onNavigate('accounting') : undefined}
          />
          <StatCard
            label="بدهکاران (دریافتنی)"
            value={formatMoney(finance.totalReceivables)}
            unit="تومان"
            hint={`${toPersianNumber(debtors.length)} مورد فعال`}
            accent="debt"
            icon={ICONS.debt}
            onClick={canOrders && onNavigate ? () => onNavigate('orders') : undefined}
          />
          <StatCard
            label="بستانکاران (پرداختنی)"
            value={formatMoney(finance.totalPayables)}
            unit="تومان"
            hint="برآورد خرید مواد کم‌موجود"
            accent="credit"
            icon={ICONS.credit}
            onClick={canInventory && onNavigate ? () => onNavigate('inventory') : undefined}
          />
        </div>
      </section>

      {/* ── نمودار مقایسه تعداد سفارشات (آفلاین SVG + باز/بسته) ─── */}
      {canOrders && session?.token ? (
        <OrderVolumeChart
          token={session.token}
          reloadToken={reloadToken}
          collapsed={chartCollapsed}
          onToggleCollapse={() => setChartCollapsed((c) => !c)}
        />
      ) : null}

      {/* ── ۶ شاخص فشرده سفارش‌ها و مشتریان ────────────────── */}
      <section className="dashboard-section">
        <h4 className="dashboard-section-title">سفارش‌ها و مشتریان</h4>
        <div className="dashboard-stat-grid dashboard-stat-grid--compact">
          <StatCard
            label="کل سفارش‌ها"
            value={toPersianNumber(orders.totalOrders)}
            onClick={canOrders && onNavigate ? () => onNavigate('orders') : undefined}
          />
          <StatCard
            label="در انتظار پرداخت"
            value={toPersianNumber(orders.pendingOrders)}
            accent={orders.pendingOrders > 0 ? 'debt' : undefined}
            onClick={canOrders && onNavigate ? () => onNavigate('orders') : undefined}
          />
          <StatCard
            label="پرداخت جزئی"
            value={toPersianNumber(orders.partiallyPaidOrders)}
            accent={orders.partiallyPaidOrders > 0 ? 'debt' : undefined}
            onClick={canOrders && onNavigate ? () => onNavigate('orders') : undefined}
          />
          <StatCard
            label="مشتریان جدید (ماه)"
            value={toPersianNumber(customers.newCustomers)}
            onClick={canCustomers && onNavigate ? () => onNavigate('customers') : undefined}
          />
          <StatCard
            label="وفادار (۳+ سفارش)"
            value={toPersianNumber(customers.loyalCustomers)}
            onClick={canCustomers && onNavigate ? () => onNavigate('customers') : undefined}
          />
          <StatCard
            label="کل مشتریان یکتا"
            value={toPersianNumber(customers.totalUniqueCustomers)}
            onClick={canCustomers && onNavigate ? () => onNavigate('customers') : undefined}
          />
        </div>
      </section>

      {/* ── سود دسته‌بندی (با رفع باگ موبایل) + ساعات اوج فروش ── */}
      <div className="dashboard-columns">
        <section className="panel dashboard-panel">
          <div className="panel-head">
            <h4>سود به تفکیک دسته‌بندی</h4>
            <span className="dashboard-panel-badge">{toPersianNumber(profitByCategory.length)} دسته</span>
          </div>
          {profitByCategory.length === 0 ? (
            <p className="dashboard-empty">داده فروش پرداخت‌شده‌ای وجود ندارد.</p>
          ) : (
            <div className="dashboard-table-scroll">
              <table className="dashboard-table dashboard-profit-table">
                <thead>
                  <tr>
                    <th>دسته</th>
                    <th>فروش</th>
                    <th>هزینه</th>
                    <th>سود</th>
                    <th>حاشیه</th>
                  </tr>
                </thead>
                <tbody>
                  {profitByCategory.map((row) => {
                    const marginClamped = Math.max(0, Math.min(100, Number(row.marginPercent) || 0))
                    return (
                      <tr key={row.categoryId}>
                        <td className="dashboard-td-strong" data-label="دسته">{row.categoryName}</td>
                        <td className="dashboard-num" data-label="فروش">{formatMoney(row.revenue)}</td>
                        <td className="dashboard-num dashboard-muted" data-label="هزینه">{formatMoney(row.cost)}</td>
                        <td
                          className={`dashboard-num ${row.profit >= 0 ? 'dashboard-positive' : 'dashboard-negative'}`}
                          data-label="سود"
                        >
                          {formatMoney(row.profit)}
                        </td>
                        <td data-label="حاشیه">
                          <div className="dashboard-margin-cell">
                            <span className="dashboard-num">{toPersianNumber(row.marginPercent)}٪</span>
                            <div className="dashboard-mini-bar" aria-hidden="true">
                              <span
                                className={row.profit >= 0 ? 'is-positive' : 'is-negative'}
                                style={{ width: `${marginClamped}%` }}
                              />
                            </div>
                          </div>
                        </td>
                      </tr>
                    )
                  })}
                </tbody>
              </table>
            </div>
          )}
          <p className="dashboard-note">سود بر اساس بهای واحد مواد اولیه در دستور پخت محاسبه می‌شود.</p>
        </section>

        <section className="panel dashboard-panel">
          <div className="panel-head">
            <h4>ساعات اوج فروش</h4>
            {peakTimes.length > 0 ? (
              <span className="dashboard-panel-badge">{toPersianNumber(peakTimes.length)} بازه</span>
            ) : null}
          </div>
          {peakTimes.length === 0 ? (
            <p className="dashboard-empty">داده‌ای ثبت نشده.</p>
          ) : (
            <ul className="dashboard-peak-list">
              {peakTimes.map((peak) => {
                const widthPct = Math.max(6, Math.round(((Number(peak.orderCount) || 0) / maxPeakOrders) * 100))
                return (
                  <li key={peak.hour} className="dashboard-peak-item">
                    <div className="dashboard-peak-row">
                      <span className="dashboard-peak-label">{peak.label}</span>
                      <div className="dashboard-peak-meta">
                        <strong>{toPersianNumber(peak.orderCount)} سفارش</strong>
                        <small>{formatMoney(peak.revenue)} تومان</small>
                      </div>
                    </div>
                    <div className="dashboard-mini-bar dashboard-mini-bar--wide dashboard-mini-bar--peak" aria-hidden="true">
                      <span className="is-accent" style={{ width: `${widthPct}%` }} />
                    </div>
                  </li>
                )
              })}
            </ul>
          )}
        </section>
      </div>

      {/* ── جفت ۱: پرفروش‌ترین / کم‌فروش‌ترین (تب در موبایل) ── */}
      <div className="dashboard-pair-wrap">
        <div className="dashboard-mobile-tabs" role="tablist" aria-label="عملکرد آیتم‌ها">
          <button
            type="button"
            role="tab"
            aria-selected={salesPairTab === 'top'}
            className={salesPairTab === 'top' ? 'is-active' : ''}
            onClick={() => setSalesPairTab('top')}
          >
            پرفروش‌ترین‌ها
          </button>
          <button
            type="button"
            role="tab"
            aria-selected={salesPairTab === 'least'}
            className={salesPairTab === 'least' ? 'is-active' : ''}
            onClick={() => setSalesPairTab('least')}
          >
            کم‌فروش‌ترین‌ها
          </button>
        </div>

        <div className="dashboard-columns dashboard-pair-grid">
          <section className={`panel dashboard-panel ${salesPairTab !== 'top' ? 'dashboard-mobile-hidden' : ''}`}>
            <div className="panel-head">
              <h4>پرفروش‌ترین آیتم‌ها</h4>
              <span className="dashboard-panel-badge">{toPersianNumber(topSoldItems.length)}</span>
            </div>
            {topSoldItems.length === 0 ? (
              <p className="dashboard-empty">داده‌ای ثبت نشده.</p>
            ) : (
              <ul className="dashboard-clean-list">
                {topSoldItems.map((item, index) => (
                  <li key={item.menuItemId}>
                    <div className="dashboard-list-main">
                      <span className={`dashboard-rank ${index < 3 ? 'dashboard-rank--top' : ''}`}>
                        {toPersianNumber(index + 1)}
                      </span>
                      <div className="dashboard-list-text">
                        <strong>{item.persianName}</strong>
                        {item.englishName ? <small className="ltr-text">{item.englishName}</small> : null}
                      </div>
                    </div>
                    <div className="dashboard-rank-meta">
                      <span className="dashboard-num">{toPersianNumber(item.quantitySold)} عدد</span>
                      <small className="dashboard-num">{formatMoney(item.revenue)}</small>
                    </div>
                  </li>
                ))}
              </ul>
            )}
          </section>

          <section className={`panel dashboard-panel ${salesPairTab !== 'least' ? 'dashboard-mobile-hidden' : ''}`}>
            <div className="panel-head">
              <h4>کم‌فروش‌ترین آیتم‌ها</h4>
              <span className="dashboard-panel-badge">{toPersianNumber(leastSoldItems.length)}</span>
            </div>
            {leastSoldItems.length === 0 ? (
              <p className="dashboard-empty">داده‌ای ثبت نشده.</p>
            ) : (
              <ul className="dashboard-clean-list">
                {leastSoldItems.map((item, index) => (
                  <li key={item.menuItemId}>
                    <div className="dashboard-list-main">
                      <span className="dashboard-rank">{toPersianNumber(index + 1)}</span>
                      <div className="dashboard-list-text">
                        <strong>{item.persianName}</strong>
                        {item.englishName ? <small className="ltr-text">{item.englishName}</small> : null}
                      </div>
                    </div>
                    <div className="dashboard-rank-meta">
                      <span className="dashboard-num">{toPersianNumber(item.quantitySold)} عدد</span>
                      <small className="dashboard-num">{formatMoney(item.revenue)}</small>
                    </div>
                  </li>
                ))}
              </ul>
            )}
          </section>
        </div>
      </div>

      {/* ── جفت ۲: مواد کم‌موجود / موجودی انبار (تب در موبایل) ── */}
      <div className="dashboard-pair-wrap">
        <div className="dashboard-mobile-tabs" role="tablist" aria-label="وضعیت انبار">
          <button
            type="button"
            role="tab"
            aria-selected={stockPairTab === 'low'}
            className={stockPairTab === 'low' ? 'is-active' : ''}
            onClick={() => setStockPairTab('low')}
          >
            مواد کم‌موجود ({toPersianNumber(lowStockItems.length)})
          </button>
          <button
            type="button"
            role="tab"
            aria-selected={stockPairTab === 'warehouse'}
            className={stockPairTab === 'warehouse' ? 'is-active' : ''}
            onClick={() => setStockPairTab('warehouse')}
          >
            موجودی انبار ({toPersianNumber(warehouseInventory.length)})
          </button>
        </div>

        <div className="dashboard-columns dashboard-pair-grid">
          <section className={`panel dashboard-panel ${stockPairTab !== 'low' ? 'dashboard-mobile-hidden' : ''}`}>
            <div className="panel-head">
              <h4>مواد اولیه کم‌موجود</h4>
              {canInventory ? (
                <button type="button" className="dashboard-text-link" onClick={() => onNavigate?.('inventory')}>
                  مدیریت انبار ←
                </button>
              ) : null}
            </div>
            {lowStockItems.length === 0 ? (
              <p className="dashboard-empty">همه مواد در سطح مناسب هستند.</p>
            ) : (
              <ul className="dashboard-clean-list">
                {lowStockItems.slice(0, 8).map((item) => (
                  <li key={item.ingredientId}>
                    <div className="dashboard-list-text">
                      <strong>{item.persianName}</strong>
                      <small>{item.inventoryLocation}</small>
                    </div>
                    <span className="dashboard-pill dashboard-pill--warn dashboard-num">
                      {toPersianNumber(item.currentQuantity)} / {toPersianNumber(item.minAlertQuantity)} {item.unit}
                    </span>
                  </li>
                ))}
              </ul>
            )}
          </section>

          <section className={`panel dashboard-panel ${stockPairTab !== 'warehouse' ? 'dashboard-mobile-hidden' : ''}`}>
            <div className="panel-head">
              <h4>موجودی انبار</h4>
              <span className="dashboard-panel-badge">{toPersianNumber(warehouseInventory.length)} بخش</span>
            </div>
            {warehouseInventory.length === 0 ? (
              <p className="dashboard-empty">انبار خالی است.</p>
            ) : (
              <ul className="dashboard-clean-list">
                {warehouseInventory.map((warehouse) => (
                  <li key={warehouse.location}>
                    <div className="dashboard-list-text">
                      <strong>{warehouse.locationLabel}</strong>
                      <small>{toPersianNumber(warehouse.itemCount)} قلم کالا</small>
                    </div>
                    <span
                      className={`dashboard-pill dashboard-num ${
                        warehouse.lowStockCount > 0 ? 'dashboard-pill--warn' : 'dashboard-pill--ok'
                      }`}
                    >
                      {warehouse.lowStockCount > 0
                        ? `${toPersianNumber(warehouse.lowStockCount)} کم‌موجود`
                        : 'مناسب'}
                    </span>
                  </li>
                ))}
              </ul>
            )}
          </section>
        </div>
      </div>

      {/* ── جفت ۳: بدهکاران / بستانکاران (تب در موبایل) ──────── */}
      <div className="dashboard-pair-wrap">
        <div className="dashboard-mobile-tabs" role="tablist" aria-label="بدهکاران و بستانکاران">
          <button
            type="button"
            role="tab"
            aria-selected={financePairTab === 'debtors'}
            className={financePairTab === 'debtors' ? 'is-active' : ''}
            onClick={() => setFinancePairTab('debtors')}
          >
            بدهکاران ({toPersianNumber(debtors.length)})
          </button>
          <button
            type="button"
            role="tab"
            aria-selected={financePairTab === 'creditors'}
            className={financePairTab === 'creditors' ? 'is-active' : ''}
            onClick={() => setFinancePairTab('creditors')}
          >
            بستانکاران ({toPersianNumber(creditors.length)})
          </button>
        </div>

        <div className="dashboard-columns dashboard-pair-grid">
          <section className={`panel dashboard-panel ${financePairTab !== 'debtors' ? 'dashboard-mobile-hidden' : ''}`}>
            <div className="panel-head">
              <h4>بدهکاران</h4>
              {debtors.length > 0 ? (
                <span className="dashboard-panel-badge dashboard-panel-badge--warn">
                  {toPersianNumber(debtors.length)} مورد
                </span>
              ) : null}
            </div>
            {debtors.length === 0 ? (
              <p className="dashboard-empty">بدهی فعالی وجود ندارد.</p>
            ) : (
              <ul className="dashboard-clean-list">
                {debtors.map((debtor) => (
                  <li key={`${debtor.trackingCode}-${debtor.customerPhone}`}>
                    <div className="dashboard-list-text">
                      <strong>{debtor.customerName}</strong>
                      <small className="ltr-text">{debtor.trackingCode} · {debtor.customerPhone}</small>
                    </div>
                    <span className="dashboard-amount dashboard-amount--debt dashboard-num">
                      {formatMoney(debtor.outstandingAmount)} ت
                    </span>
                  </li>
                ))}
              </ul>
            )}
          </section>

          <section className={`panel dashboard-panel ${financePairTab !== 'creditors' ? 'dashboard-mobile-hidden' : ''}`}>
            <div className="panel-head">
              <h4>بستانکاران (برآورد)</h4>
              {creditors.length > 0 ? (
                <span className="dashboard-panel-badge">{toPersianNumber(creditors.length)}</span>
              ) : null}
            </div>
            {creditors.length === 0 ? (
              <p className="dashboard-empty">بدهی تأمین‌کننده‌ای ثبت نشده.</p>
            ) : (
              <ul className="dashboard-clean-list">
                {creditors.map((creditor, index) => (
                  <li key={`${creditor.description}-${index}`}>
                    <div className="dashboard-list-text">
                      <strong>{creditor.supplierName}</strong>
                      <small>{creditor.description}</small>
                    </div>
                    <span className="dashboard-amount dashboard-num">
                      {formatMoney(creditor.amount)} ت
                    </span>
                  </li>
                ))}
              </ul>
            )}
          </section>
        </div>
      </div>
    </section>
  )
}
