import { useCallback, useEffect, useMemo, useState } from 'react'
import DateObject from 'react-date-object'
import gregorian from 'react-date-object/calendars/gregorian'
import gregorianEn from 'react-date-object/locales/gregorian_en'
import {
  JALALI_WEEKDAYS,
  PRIORITY_LABELS,
  buildJalaliMonthCells,
  buildJalaliWeekCells,
  getTodayJalali,
} from './contentCalendarUtils.js'

const ENTITY_TYPE_LABELS = {
  Occasion: 'مناسبت',
  ContentPlan: 'محتوا',
  Campaign: 'کمپین',
  Task: 'وظیفه',
}

export function CalendarBoardTab({
  session,
  apiRequest,
  getReadableError,
  bootstrap,
  defaultView = 'month',
  onQuickCreateOccasion,
  onNavigateTab,
}) {
  const todayJ = useMemo(() => getTodayJalali(), [])
  const todayIso = useMemo(
    () => new DateObject(todayJ).convert(gregorian, gregorianEn).format('YYYY-MM-DD'),
    [todayJ],
  )

  const [view, setView] = useState(defaultView || 'month')
  const [cursor, setCursor] = useState(() => getTodayJalali())
  const [items, setItems] = useState([])
  const [loading, setLoading] = useState(false)
  const [error, setError] = useState('')
  const [search, setSearch] = useState('')
  const [categoryId, setCategoryId] = useState('')
  const [ownerId, setOwnerId] = useState('')
  const [campaignId, setCampaignId] = useState('')
  const [statusFilter, setStatusFilter] = useState('')
  const [selectedItem, setSelectedItem] = useState(null)
  const [dragOverIso, setDragOverIso] = useState('')

  const monthCells = useMemo(
    () => buildJalaliMonthCells(cursor.year, cursor.month.number),
    [cursor.year, cursor.month.number],
  )
  const weekCells = useMemo(() => buildJalaliWeekCells(cursor), [cursor])
  const cursorIso = useMemo(
    () => new DateObject(cursor).convert(gregorian, gregorianEn).format('YYYY-MM-DD'),
    [cursor],
  )

  const rangeBounds = useMemo(() => {
    if (view === 'month' || view === 'timeline') {
      return {
        from: `${monthCells[0].iso}T00:00:00Z`,
        to: `${monthCells[monthCells.length - 1].iso}T23:59:59Z`,
      }
    }
    if (view === 'week') {
      return {
        from: `${weekCells[0].iso}T00:00:00Z`,
        to: `${weekCells[6].iso}T23:59:59Z`,
      }
    }
    if (view === 'day') {
      return { from: `${cursorIso}T00:00:00Z`, to: `${cursorIso}T23:59:59Z` }
    }
    // agenda: 60 days from cursor
    const end = new DateObject(cursor).add(60, 'days').convert(gregorian, gregorianEn).format('YYYY-MM-DD')
    return { from: `${cursorIso}T00:00:00Z`, to: `${end}T23:59:59Z` }
  }, [view, monthCells, weekCells, cursor, cursorIso])

  const loadFeed = useCallback(async () => {
    if (!session?.token) return
    setLoading(true)
    setError('')
    try {
      const params = new URLSearchParams()
      params.set('from', rangeBounds.from)
      params.set('to', rangeBounds.to)
      if (categoryId) params.set('categoryId', categoryId)
      if (ownerId) params.set('ownerId', ownerId)
      if (campaignId) params.set('campaignId', campaignId)
      if (statusFilter) params.set('status', statusFilter)
      if (search.trim()) params.set('search', search.trim())

      const data = await apiRequest(`/admin/content-planning/calendar?${params.toString()}`, {
        token: session.token,
      })
      setItems(data?.items || [])
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setLoading(false)
    }
  }, [session?.token, apiRequest, getReadableError, rangeBounds, categoryId, ownerId, campaignId, statusFilter, search])

  useEffect(() => {
    loadFeed()
  }, [loadFeed])

  const itemsByIso = useMemo(() => {
    const map = new Map()
    for (const item of items) {
      const iso = String(item.startUtc || '').slice(0, 10)
      if (!iso) continue
      if (!map.has(iso)) map.set(iso, [])
      map.get(iso).push(item)
    }
    return map
  }, [items])

  const shiftCursor = (dir) => {
    const next = new DateObject(cursor)
    if (view === 'month' || view === 'timeline' || view === 'agenda') next.add(dir, 'months')
    else if (view === 'week') next.add(dir * 7, 'days')
    else next.add(dir, 'days')
    setCursor(next)
  }

  const handleDropOnDate = async (event, targetIso) => {
    event.preventDefault()
    setDragOverIso('')
    const raw = event.dataTransfer.getData('application/json')
    if (!raw) return
    try {
      const payload = JSON.parse(raw)
      if (!payload?.id || !payload?.entityType) return
      await apiRequest('/admin/content-planning/calendar/move', {
        method: 'PATCH',
        token: session.token,
        body: {
          entityType: payload.entityType,
          entityId: payload.id,
          newDateUtc: `${targetIso}T09:00:00Z`,
        },
      })
      await loadFeed()
    } catch (err) {
      setError(getReadableError(err))
    }
  }

  const renderEventChip = (ev) => (
    <div
      key={`${ev.entityType}-${ev.id}-${ev.startUtc}`}
      className="cc-cal-chip"
      style={{ '--chip-color': ev.color || '#8b5cf6' }}
      draggable
      onDragStart={(e) => {
        e.dataTransfer.setData('application/json', JSON.stringify({ id: ev.id, entityType: ev.entityType }))
      }}
      onClick={(e) => {
        e.stopPropagation()
        setSelectedItem(ev)
      }}
      title={`${ev.title} (${ENTITY_TYPE_LABELS[ev.entityType] || ev.entityType})`}
    >
      <span className="cc-dot" style={{ background: ev.color || '#8b5cf6' }} />
      <span style={{ overflow: 'hidden', textOverflow: 'ellipsis' }}>{ev.title}</span>
    </div>
  )

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: '0.85rem' }}>
      <div className="cc-card">
        <div className="cc-toolbar" style={{ marginBottom: '0.75rem' }}>
          <div style={{ display: 'flex', alignItems: 'center', gap: '0.45rem', flexWrap: 'wrap' }}>
            <button type="button" className="cc-btn cc-btn-sm" onClick={() => shiftCursor(-1)}>
              قبلی
            </button>
            <button type="button" className="cc-btn cc-btn-sm" onClick={() => setCursor(getTodayJalali())}>
              امروز
            </button>
            <button type="button" className="cc-btn cc-btn-sm" onClick={() => shiftCursor(1)}>
              بعدی
            </button>
            <strong style={{ fontSize: '0.95rem', marginRight: '0.35rem' }}>
              {view === 'day'
                ? cursor.format('dddd DD MMMM YYYY')
                : `${cursor.month.name} ${cursor.year}`}
            </strong>
          </div>

          <div className="cc-segmented">
            {[
              { id: 'month', label: 'ماهانه' },
              { id: 'week', label: 'هفتگی' },
              { id: 'day', label: 'روزانه' },
              { id: 'agenda', label: 'فهرست' },
              { id: 'timeline', label: 'خط زمانی' },
            ].map((v) => (
              <button
                key={v.id}
                type="button"
                className={view === v.id ? 'is-active' : ''}
                onClick={() => setView(v.id)}
              >
                {v.label}
              </button>
            ))}
          </div>
        </div>

        <div className="cc-filters" style={{ marginBottom: '0.85rem' }}>
          <input
            className="cc-input"
            style={{ minWidth: '170px' }}
            placeholder="جستجوی رویداد..."
            value={search}
            onChange={(e) => setSearch(e.target.value)}
          />
          <select className="cc-select" value={categoryId} onChange={(e) => setCategoryId(e.target.value)}>
            <option value="">همه دسته‌ها</option>
            {(bootstrap?.categories || []).map((c) => (
              <option key={c.id} value={c.id}>{c.name}</option>
            ))}
          </select>
          <select className="cc-select" value={ownerId} onChange={(e) => setOwnerId(e.target.value)}>
            <option value="">همه مسئولان</option>
            {(bootstrap?.users || []).map((u) => (
              <option key={u.id} value={u.id}>{u.displayName}</option>
            ))}
          </select>
          <select className="cc-select" value={campaignId} onChange={(e) => setCampaignId(e.target.value)}>
            <option value="">همه کمپین‌ها</option>
            {(bootstrap?.campaigns || []).map((c) => (
              <option key={c.id} value={c.id}>{c.name}</option>
            ))}
          </select>
          <select className="cc-select" value={statusFilter} onChange={(e) => setStatusFilter(e.target.value)}>
            <option value="">همه وضعیت‌ها</option>
            <option value="Planned">برنامه‌ریزی‌شده</option>
            <option value="InProgress">در حال انجام</option>
            <option value="PendingReview">در انتظار بررسی</option>
            <option value="Approved">تأییدشده</option>
            <option value="Scheduled">زمان‌بندی‌شده</option>
            <option value="Published">منتشرشده</option>
          </select>
        </div>

        {error ? <p className="feedback error">{error}</p> : null}
        {loading ? <p className="cc-empty">در حال بارگذاری تقویم...</p> : null}

        {!loading && view === 'month' ? (
          <>
            <div className="cc-cal-weekdays">
              {JALALI_WEEKDAYS.map((w) => (
                <div key={w} className="cc-cal-weekday">{w}</div>
              ))}
            </div>
            <div className="cc-cal-grid">
              {monthCells.map((cell) => {
                const dayEvents = itemsByIso.get(cell.iso) || []
                return (
                  <div
                    key={cell.iso}
                    className={`cc-cal-cell ${cell.isCurrentMonth ? '' : 'is-other-month'} ${cell.iso === todayIso ? 'is-today' : ''} ${dragOverIso === cell.iso ? 'is-drag-over' : ''}`}
                    onDragOver={(e) => {
                      e.preventDefault()
                      if (dragOverIso !== cell.iso) setDragOverIso(cell.iso)
                    }}
                    onDragLeave={() => setDragOverIso('')}
                    onDrop={(e) => handleDropOnDate(e, cell.iso)}
                    onClick={() => onQuickCreateOccasion?.(cell.iso)}
                  >
                    <div className="cc-cal-cell-head">
                      <span>{cell.dayNumber}</span>
                      <div style={{ display: 'flex', alignItems: 'center', gap: '4px' }}>
                        {dayEvents.length > 0 ? (
                          <span className="cc-badge" style={{ fontSize: '0.65rem', padding: '0.05rem 0.35rem' }}>
                            {dayEvents.length}
                          </span>
                        ) : null}
                        <button
                          type="button"
                          className="cc-cal-add-btn"
                          title="ثبت رویداد در این تاریخ"
                          onClick={(e) => {
                            e.stopPropagation()
                            onQuickCreateOccasion?.(cell.iso)
                          }}
                        >
                          +
                        </button>
                      </div>
                    </div>
                    {dayEvents.slice(0, 3).map(renderEventChip)}
                    {dayEvents.length > 3 ? (
                      <span style={{ fontSize: '0.68rem', color: 'var(--muted)' }}>
                        +{dayEvents.length - 3} مورد دیگر
                      </span>
                    ) : null}
                  </div>
                )
              })}
            </div>
          </>
        ) : null}

        {!loading && view === 'week' ? (
          <div className="cc-cal-grid">
            {weekCells.map((cell) => {
              const dayEvents = itemsByIso.get(cell.iso) || []
              return (
                <div
                  key={cell.iso}
                  className={`cc-cal-cell ${cell.iso === todayIso ? 'is-today' : ''}`}
                  style={{ minHeight: '220px' }}
                  onDragOver={(e) => e.preventDefault()}
                  onDrop={(e) => handleDropOnDate(e, cell.iso)}
                  onClick={() => onQuickCreateOccasion?.(cell.iso)}
                >
                  <div className="cc-cal-cell-head">
                    <span>{cell.weekdayName} {cell.dayNumber}</span>
                    <span className="cc-badge" style={{ fontSize: '0.65rem' }}>{dayEvents.length}</span>
                  </div>
                  {dayEvents.map(renderEventChip)}
                </div>
              )
            })}
          </div>
        ) : null}

        {!loading && view === 'day' ? (
          <div style={{ display: 'flex', flexDirection: 'column', gap: '0.5rem' }}>
            {(itemsByIso.get(cursorIso) || []).length === 0 ? (
              <div className="cc-empty">
                رویدادی برای این روز ثبت نشده است.
                <div style={{ marginTop: '0.6rem' }}>
                  <button type="button" className="cc-btn cc-btn-primary cc-btn-sm" onClick={() => onQuickCreateOccasion?.(cursorIso)}>
                    + ثبت مناسبت در این روز
                  </button>
                </div>
              </div>
            ) : (
              (itemsByIso.get(cursorIso) || []).map((ev) => (
                <div
                  key={`${ev.entityType}-${ev.id}`}
                  className="cc-card"
                  style={{ cursor: 'pointer', borderRight: `3px solid ${ev.color}` }}
                  onClick={() => setSelectedItem(ev)}
                >
                  <div className="cc-toolbar">
                    <strong>{ev.title}</strong>
                    <span className="cc-badge">{ENTITY_TYPE_LABELS[ev.entityType] || ev.entityType}</span>
                  </div>
                  {ev.description ? <p style={{ margin: '0.35rem 0 0', fontSize: '0.78rem', color: 'var(--muted)' }}>{ev.description}</p> : null}
                </div>
              ))
            )}
          </div>
        ) : null}

        {!loading && view === 'agenda' ? (
          items.length === 0 ? (
            <div className="cc-empty">هیچ رویدادی در ۶۰ روز آینده یافت نشد.</div>
          ) : (
            <div className="cc-table-wrap">
              <table className="cc-table">
                <thead>
                  <tr>
                    <th>تاریخ شمسی</th>
                    <th>عنوان</th>
                    <th>نوع</th>
                    <th>دسته</th>
                    <th>مسئول</th>
                    <th>اولویت</th>
                  </tr>
                </thead>
                <tbody>
                  {[...items]
                    .sort((a, b) => String(a.startUtc).localeCompare(String(b.startUtc)))
                    .map((ev) => (
                      <tr key={`${ev.entityType}-${ev.id}-${ev.startUtc}`} style={{ cursor: 'pointer' }} onClick={() => setSelectedItem(ev)}>
                        <td><strong>{ev.jalaliDate}</strong></td>
                        <td>
                          <span className="cc-dot" style={{ background: ev.color, display: 'inline-block', marginLeft: '6px' }} />
                          {ev.title}
                        </td>
                        <td><span className="cc-badge">{ENTITY_TYPE_LABELS[ev.entityType] || ev.entityType}</span></td>
                        <td>{ev.categoryName}</td>
                        <td>{ev.ownerName || '—'}</td>
                        <td>
                          <span className={`cc-badge ${PRIORITY_LABELS[ev.priority]?.tone || ''}`}>
                            {PRIORITY_LABELS[ev.priority]?.label || ev.priority}
                          </span>
                        </td>
                      </tr>
                    ))}
                </tbody>
              </table>
            </div>
          )
        ) : null}

        {!loading && view === 'timeline' ? (
          items.length === 0 ? (
            <div className="cc-empty">رویدادی در این بازه زمانی وجود ندارد.</div>
          ) : (
            <div>
              {(() => {
                const startMs = new Date(rangeBounds.from).getTime()
                const spanMs = Math.max(1, new Date(rangeBounds.to).getTime() - startMs)
                return [...items]
                  .sort((a, b) => String(a.startUtc).localeCompare(String(b.startUtc)))
                  .map((ev) => {
                    const sMs = new Date(ev.startUtc).getTime()
                    const eMs = ev.endUtc ? new Date(ev.endUtc).getTime() : sMs + 86400000
                    const rightPct = Math.max(0, Math.min(95, ((sMs - startMs) / spanMs) * 100))
                    const widthPct = Math.max(4, Math.min(100 - rightPct, ((eMs - sMs) / spanMs) * 100))
                    return (
                      <div key={`${ev.entityType}-${ev.id}-${ev.startUtc}`} className="cc-timeline-row" style={{ cursor: 'pointer' }} onClick={() => setSelectedItem(ev)}>
                        <div style={{ fontSize: '0.78rem', fontWeight: 600 }}>
                          {ev.title}
                          <div style={{ fontSize: '0.7rem', color: 'var(--muted)' }}>{ev.jalaliDate} • {ev.categoryName}</div>
                        </div>
                        <div className="cc-timeline-track">
                          <div
                            className="cc-timeline-bar"
                            style={{ right: `${rightPct}%`, width: `${widthPct}%`, background: ev.color || '#8b5cf6' }}
                          />
                        </div>
                      </div>
                    )
                  })
              })()}
            </div>
          )
        ) : null}
      </div>

      {selectedItem ? (
        <div className="cc-drawer-backdrop" onClick={() => setSelectedItem(null)}>
          <div className="cc-drawer" onClick={(e) => e.stopPropagation()}>
            <div className="cc-drawer-head">
              <h3>{selectedItem.title}</h3>
              <button type="button" className="cc-btn cc-btn-sm" onClick={() => setSelectedItem(null)}>بستن</button>
            </div>
            <div className="cc-drawer-body">
              <div style={{ display: 'flex', gap: '0.4rem', flexWrap: 'wrap' }}>
                <span className="cc-badge">{ENTITY_TYPE_LABELS[selectedItem.entityType] || selectedItem.entityType}</span>
                <span className="cc-badge" style={{ borderRight: `3px solid ${selectedItem.color}` }}>{selectedItem.categoryName}</span>
                {selectedItem.isRecurringYearly ? <span className="cc-badge is-info">تکرار سالانه</span> : null}
              </div>
              <div className="cc-field">
                <label>تاریخ شمسی</label>
                <div>{selectedItem.jalaliDate}</div>
              </div>
              <div className="cc-field">
                <label>مسئول</label>
                <div>{selectedItem.ownerName || 'تعیین‌نشده'}</div>
              </div>
              {selectedItem.description ? (
                <div className="cc-field">
                  <label>توضیحات</label>
                  <div style={{ fontSize: '0.82rem', lineHeight: 1.7 }}>{selectedItem.description}</div>
                </div>
              ) : null}
              <p style={{ fontSize: '0.74rem', color: 'var(--muted)', marginTop: '0.5rem' }}>
                نکته: برای تغییر تاریخ سریع، می‌توانید هر رویداد را در نمای ماهانه یا هفتگی بکشید و روی روز جدید رها کنید (Drag &amp; Drop).
              </p>
            </div>
            <div className="cc-drawer-foot">
              <button
                type="button"
                className="cc-btn cc-btn-primary"
                onClick={() => {
                  const target =
                    selectedItem.entityType === 'Occasion'
                      ? 'occasions'
                      : selectedItem.entityType === 'ContentPlan'
                        ? 'content'
                        : selectedItem.entityType === 'Campaign'
                          ? 'campaigns'
                          : 'tasks'
                  setSelectedItem(null)
                  onNavigateTab?.(target)
                }}
              >
                مدیریت در بخش مربوطه
              </button>
            </div>
          </div>
        </div>
      ) : null}
    </div>
  )
}
