import { formatMoney } from './DataTable'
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

function StatCard({ label, value, unit, hint, accent, onClick }) {
  const Tag = onClick ? 'button' : 'article'
  return (
    <Tag
      type={onClick ? 'button' : undefined}
      onClick={onClick}
      className={`dashboard-stat ${accent ? `dashboard-stat--${accent}` : ''} ${onClick ? 'dashboard-stat--clickable' : ''}`}
    >
      <div className="dashboard-stat-top">
        <span className="dashboard-stat-label">{label}</span>
        {accent ? <span className={`dashboard-stat-dot dashboard-stat-dot--${accent}`} aria-hidden="true" /> : null}
      </div>
      <div className="dashboard-stat-value-row">
        <strong>{value}</strong>
        {unit ? <em className="dashboard-stat-unit">{unit}</em> : null}
      </div>
      {hint ? <small className="dashboard-stat-hint">{hint}</small> : null}
    </Tag>
  )
}

export function DashboardOverview({ dashboard, loading, error, onNavigate, onRefresh }) {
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

  const maxPeakOrders = peakTimes.reduce((max, p) => Math.max(max, Number(p.orderCount) || 0), 1)

  return (
    <section className="dashboard">
      <header className="dashboard-head">
        <div>
          <h3>داشبورد مدیریتی</h3>
          <p>نمای خلاصه فروش، وضعیت مالی، موجودی و عملکرد مشتریان</p>
        </div>
        <button type="button" className="dashboard-refresh-btn" onClick={onRefresh} disabled={loading}>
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
      </header>

      <section className="dashboard-section">
        <h4 className="dashboard-section-title">فروش</h4>
        <div className="dashboard-stat-grid dashboard-stat-grid--4">
          <StatCard
            label="فروش امروز"
            value={formatMoney(sales.dailySales)}
            unit="تومان"
            hint={`${toPersianNumber(sales.dailyOrderCount)} سفارش`}
            accent="sales"
          />
          <StatCard
            label="فروش هفتگی"
            value={formatMoney(sales.weeklySales)}
            unit="تومان"
            hint={`${toPersianNumber(sales.weeklyOrderCount)} سفارش`}
          />
          <StatCard
            label="فروش ماهانه"
            value={formatMoney(sales.monthlySales)}
            unit="تومان"
            hint={`${toPersianNumber(sales.monthlyOrderCount)} سفارش`}
          />
          <StatCard
            label="میانگین هر سفارش"
            value={formatMoney(orders.averageOrderValue)}
            unit="تومان"
            hint={`${toPersianNumber(orders.paidOrders)} سفارش پرداخت‌شده`}
          />
        </div>
      </section>

      <section className="dashboard-section">
        <h4 className="dashboard-section-title">مالی</h4>
        <div className="dashboard-stat-grid dashboard-stat-grid--3">
          <StatCard
            label="موجودی نقد"
            value={formatMoney(finance.cashBalance)}
            unit="تومان"
            accent="cash"
          />
          <StatCard
            label="بدهکاران (دریافتنی)"
            value={formatMoney(finance.totalReceivables)}
            unit="تومان"
            hint={`${toPersianNumber(debtors.length)} مورد فعال`}
            accent="debt"
            onClick={onNavigate ? () => onNavigate('orders') : undefined}
          />
          <StatCard
            label="بستانکاران (پرداختنی)"
            value={formatMoney(finance.totalPayables)}
            unit="تومان"
            hint="برآورد خرید مواد کم‌موجود"
            accent="credit"
          />
        </div>
      </section>

      <section className="dashboard-section">
        <h4 className="dashboard-section-title">سفارش‌ها و مشتریان</h4>
        <div className="dashboard-stat-grid dashboard-stat-grid--compact">
          <StatCard label="کل سفارش‌ها" value={toPersianNumber(orders.totalOrders)} />
          <StatCard label="در انتظار پرداخت" value={toPersianNumber(orders.pendingOrders)} />
          <StatCard label="پرداخت جزئی" value={toPersianNumber(orders.partiallyPaidOrders)} />
          <StatCard label="مشتریان جدید (ماه)" value={toPersianNumber(customers.newCustomers)} />
          <StatCard label="وفادار (۳+ سفارش)" value={toPersianNumber(customers.loyalCustomers)} />
          <StatCard label="کل مشتریان یکتا" value={toPersianNumber(customers.totalUniqueCustomers)} />
        </div>
      </section>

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
              <table className="dashboard-table">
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
                        <td className="dashboard-td-strong">{row.categoryName}</td>
                        <td className="dashboard-num">{formatMoney(row.revenue)}</td>
                        <td className="dashboard-num dashboard-muted">{formatMoney(row.cost)}</td>
                        <td className={`dashboard-num ${row.profit >= 0 ? 'dashboard-positive' : 'dashboard-negative'}`}>
                          {formatMoney(row.profit)}
                        </td>
                        <td>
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
                    <div className="dashboard-mini-bar dashboard-mini-bar--wide" aria-hidden="true">
                      <span className="is-accent" style={{ width: `${widthPct}%` }} />
                    </div>
                  </li>
                )
              })}
            </ul>
          )}
        </section>
      </div>

      <div className="dashboard-columns">
        <section className="panel dashboard-panel">
          <div className="panel-head">
            <h4>پرفروش‌ترین آیتم‌ها</h4>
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

        <section className="panel dashboard-panel">
          <div className="panel-head">
            <h4>کم‌فروش‌ترین آیتم‌ها</h4>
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

      <div className="dashboard-columns">
        <section className="panel dashboard-panel">
          <div className="panel-head">
            <h4>مواد اولیه کم‌موجود</h4>
            <button type="button" className="dashboard-text-link" onClick={() => onNavigate?.('inventory')}>
              مدیریت انبار ←
            </button>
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

        <section className="panel dashboard-panel">
          <div className="panel-head">
            <h4>موجودی انبار</h4>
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

      <div className="dashboard-columns">
        <section className="panel dashboard-panel">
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

        <section className="panel dashboard-panel">
          <div className="panel-head">
            <h4>بستانکاران (برآورد)</h4>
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

      {alerts.length > 0 ? (
        <section className="panel dashboard-panel">
          <div className="panel-head">
            <h4>هشدارهای مدیریتی</h4>
            <span className="dashboard-panel-badge">{toPersianNumber(alerts.length)}</span>
          </div>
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
        </section>
      ) : null}
    </section>
  )
}
