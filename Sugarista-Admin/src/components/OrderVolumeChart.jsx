import { useCallback, useEffect, useState } from 'react'
import { apiRequest } from '../utils/adminApi'
import { toPersianNumber } from '../utils/adminFormatters'
import './OrderVolumeChart.css'

const GRANULARITIES = [
  { id: 'day', label: 'روزانه' },
  { id: 'week', label: 'هفتگی' },
  { id: 'month', label: 'ماهانه' },
  { id: 'year', label: 'سالانه' },
]

function formatTomanShort(value) {
  const rounded = Math.round(Number(value) || 0)
  return `${toPersianNumber(rounded)} تومان`
}

export function OrderVolumeChart({ token, reloadToken, collapsed: controlledCollapsed, onToggleCollapse }) {
  const [granularity, setGranularity] = useState('day')
  const [data, setData] = useState(null)
  const [loading, setLoading] = useState(true)
  const [internalCollapsed, setInternalCollapsed] = useState(false)
  const [activeIndex, setActiveIndex] = useState(null)
  const collapsed = typeof controlledCollapsed === 'boolean' ? controlledCollapsed : internalCollapsed
  const toggleCollapsed = () => {
    if (typeof onToggleCollapse === 'function') {
      onToggleCollapse()
    } else {
      setInternalCollapsed((c) => !c)
    }
  }

  const loadTrends = useCallback(async () => {
    if (!token) return
    setLoading(true)
    try {
      const res = await apiRequest(`/admin/orders/volume-trends?granularity=${granularity}`, { token })
      setData(res)
      setActiveIndex(null)
    } catch {
      // keep previous data silently
    } finally {
      setLoading(false)
    }
  }, [token, granularity])

  useEffect(() => {
    loadTrends()
  }, [loadTrends, reloadToken])

  const points = data?.points ?? []
  const maxVal = Math.max(1, ...points.map((p) => p.orderCount))
  const changePct = data?.changePercent ?? 0
  const isUp = changePct > 0
  const isDown = changePct < 0

  // SVG coordinate system
  const svgW = 760
  const svgH = 205
  const padL = 34
  const padR = 14
  const padT = 18
  const padB = 34
  const chartW = svgW - padL - padR
  const chartH = svgH - padT - padB
  const stepX = points.length > 0 ? chartW / points.length : chartW
  const barW = Math.min(34, Math.max(12, stepX * 0.56))

  const barCoords = points.map((pt, idx) => {
    const cx = padL + stepX * idx + stepX / 2
    const ratio = pt.orderCount / maxVal
    const h = Math.max(pt.orderCount > 0 ? 4 : 0, ratio * chartH)
    const y = padT + chartH - h
    return { pt, idx, cx, x: cx - barW / 2, y, h }
  })

  const linePath = barCoords
    .map((b, i) => `${i === 0 ? 'M' : 'L'} ${b.cx.toFixed(1)} ${b.y.toFixed(1)}`)
    .join(' ')

  const activePoint = activeIndex !== null ? points[activeIndex] : null

  return (
    <section className="ovc-card" aria-label="نمودار مقایسه تعداد سفارشات">
      <div className="ovc-head">
        <div className="ovc-title-wrap">
          <h3 className="ovc-title">مقایسه تعداد سفارشات</h3>
          {data && (
            <span className={`ovc-delta ${isUp ? 'is-up' : isDown ? 'is-down' : 'is-flat'}`}>
              {isUp ? '▲' : isDown ? '▼' : '•'}{' '}
              {toPersianNumber(Math.abs(changePct))}٪ نسبت به {data.previousPeriodLabel}
            </span>
          )}
        </div>

        <div className="ovc-controls">
          <div className="ovc-tabs" role="tablist" aria-label="بازه مقایسه">
            {GRANULARITIES.map((g) => (
              <button
                key={g.id}
                type="button"
                role="tab"
                aria-selected={granularity === g.id}
                className={`ovc-tab${granularity === g.id ? ' is-active' : ''}`}
                onClick={() => setGranularity(g.id)}
              >
                {g.label}
              </button>
            ))}
          </div>
          <button
            type="button"
            className="ovc-collapse-btn"
            onClick={toggleCollapsed}
            title={collapsed ? 'نمایش نمودار' : 'بستن نمودار'}
          >
            {collapsed ? 'نمایش نمودار ▾' : 'بستن ▴'}
          </button>
        </div>
      </div>

      {!collapsed && (
        <>
          <div className="ovc-kpis">
            <div className="ovc-kpi is-highlight">
              <span>{data?.currentPeriodLabel || 'دوره جاری'}</span>
              <strong>{toPersianNumber(data?.currentPeriodCount ?? 0)} سفارش</strong>
            </div>
            <div className="ovc-kpi">
              <span>{data?.previousPeriodLabel || 'دوره قبل'}</span>
              <strong>{toPersianNumber(data?.previousPeriodCount ?? 0)} سفارش</strong>
            </div>
            <div className="ovc-kpi">
              <span>میانگین هر بازه</span>
              <strong>{toPersianNumber(data?.averagePerBucket ?? 0)} سفارش</strong>
            </div>
            <div className="ovc-kpi">
              <span>بیشترین ثبت ({data?.peakLabel || '—'})</span>
              <strong>{toPersianNumber(data?.peakCount ?? 0)} سفارش</strong>
            </div>
          </div>

          <div className="ovc-chart-shell">
            {loading && points.length === 0 ? (
              <div className="ovc-loading">در حال بارگذاری نمودار...</div>
            ) : points.length === 0 ? (
              <div className="ovc-loading">سفارشی در این بازه ثبت نشده است.</div>
            ) : (
              <>
                <div className="ovc-tooltip-bar">
                  {activePoint ? (
                    <>
                      <strong>{activePoint.fullLabel}</strong>
                      <span>کل سفارش‌ها: <b>{toPersianNumber(activePoint.orderCount)}</b></span>
                      <span>پرداخت‌شده: <b>{toPersianNumber(activePoint.paidCount)}</b></span>
                      <span>فروش: <b>{formatTomanShort(activePoint.revenue)}</b></span>
                    </>
                  ) : (
                    <span className="ovc-tooltip-hint">
                      روی هر ستون بروید یا لمس کنید تا جزئیات دقیق سفارش و فروش آن بازه نمایش داده شود · مجموع بازه: <b>{toPersianNumber(data?.totalOrdersInRange ?? 0)} سفارش</b>
                    </span>
                  )}
                </div>

                <div className="ovc-svg-wrap">
                  <svg
                    viewBox={`0 0 ${svgW} ${svgH}`}
                    className="ovc-svg"
                    role="img"
                    aria-label="گراف تعداد سفارشات"
                  >
                    <defs>
                      <linearGradient id="ovcBarGrad" x1="0" y1="0" x2="0" y2="1">
                        <stop offset="0%" stopColor="var(--accent, #aa3171)" stopOpacity="0.92" />
                        <stop offset="100%" stopColor="var(--accent, #aa3171)" stopOpacity="0.28" />
                      </linearGradient>
                      <linearGradient id="ovcBarCurrentGrad" x1="0" y1="0" x2="0" y2="1">
                        <stop offset="0%" stopColor="#10b981" stopOpacity="0.96" />
                        <stop offset="100%" stopColor="#10b981" stopOpacity="0.34" />
                      </linearGradient>
                    </defs>

                    {/* Horizontal gridlines */}
                    {[0, 0.25, 0.5, 0.75, 1].map((tick) => {
                      const y = padT + chartH * (1 - tick)
                      const tickVal = Math.round(maxVal * tick)
                      return (
                        <g key={tick}>
                          <line
                            x1={padL}
                            y1={y}
                            x2={svgW - padR}
                            y2={y}
                            className="ovc-grid-line"
                          />
                          <text x={padL - 6} y={y + 3.5} className="ovc-axis-y">
                            {toPersianNumber(tickVal)}
                          </text>
                        </g>
                      )
                    })}

                    {/* Bars */}
                    {barCoords.map((b) => {
                      const isHovered = activeIndex === b.idx
                      return (
                        <g
                          key={b.pt.key}
                          className={`ovc-bar-group${isHovered ? ' is-hovered' : ''}`}
                          onMouseEnter={() => setActiveIndex(b.idx)}
                          onMouseLeave={() => setActiveIndex(null)}
                          onClick={() => setActiveIndex(isHovered ? null : b.idx)}
                        >
                          {/* Full-height invisible hit target */}
                          <rect
                            x={padL + stepX * b.idx}
                            y={padT}
                            width={stepX}
                            height={chartH + padB}
                            fill="transparent"
                          />
                          <rect
                            x={b.x}
                            y={b.y}
                            width={barW}
                            height={b.h}
                            rx={Math.min(7, barW / 2)}
                            fill={b.pt.isCurrent ? 'url(#ovcBarCurrentGrad)' : 'url(#ovcBarGrad)'}
                            className="ovc-bar"
                          />
                          {b.pt.orderCount > 0 && (
                            <text x={b.cx} y={Math.max(12, b.y - 5)} className="ovc-bar-val">
                              {toPersianNumber(b.pt.orderCount)}
                            </text>
                          )}
                          <text x={b.cx} y={svgH - 10} className="ovc-axis-x">
                            {toPersianNumber(b.pt.label)}
                          </text>
                        </g>
                      )
                    })}

                    {/* Subtle trend polyline */}
                    {barCoords.length > 1 && (
                      <path d={linePath} className="ovc-trend-line" fill="none" />
                    )}
                  </svg>
                </div>
              </>
            )}
          </div>
        </>
      )}
    </section>
  )
}
