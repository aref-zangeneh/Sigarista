import { Fragment, useMemo, useState } from 'react'
import { toEnglishDigits } from '../utils/persianDigits'
import './MenuItemInlinePricingPanel.css'

function parseNum(value) {
  if (value === null || value === undefined || value === '') return null
  const cleaned = toEnglishDigits(String(value)).replace(/[,،\s]/g, '')
  const num = Number(cleaned)
  return Number.isFinite(num) ? num : null
}

function getEffectiveSalePrice(item, draft) {
  const hasSizes = item.smallPrice != null || item.mediumPrice != null || item.largePrice != null
  if (hasSizes) {
    const m = draft?.mediumPrice !== undefined ? parseNum(draft.mediumPrice) : item.mediumPrice
    const s = draft?.smallPrice !== undefined ? parseNum(draft.smallPrice) : item.smallPrice
    const l = draft?.largePrice !== undefined ? parseNum(draft.largePrice) : item.largePrice
    return m ?? s ?? l ?? item.price ?? 0
  }
  const p = draft?.price !== undefined ? parseNum(draft.price) : item.price
  return p ?? 0
}

export function MenuItemInlinePricingPanel({
  canUpdate = false,
  items = [],
  loading = false,
  saving = false,
  token,
  apiRequest,
  getReadableError,
  toPersianNumber,
  setMessage,
  setError,
  onReload,
  onApplyBulkMarkup,
  onOpenPriceHistory,
}) {
  const [search, setSearch] = useState('')
  const [selectedCategory, setSelectedCategory] = useState('all')
  const [statusFilter, setStatusFilter] = useState('all') // 'all' | 'active' | 'with-recipe' | 'no-recipe' | 'low-margin'
  const [groupByCategory, setGroupByCategory] = useState(true)
  const [bulkMarkup, setBulkMarkup] = useState('30')

  // Inline drafts keyed by item.id: { price?, smallPrice?, mediumPrice?, largePrice?, markupPercent? }
  const [drafts, setDrafts] = useState({})
  const [savingRowIds, setSavingRowIds] = useState({})
  const [savedRowIds, setSavedRowIds] = useState({})
  const [batchSaving, setBatchSaving] = useState(false)

  // Categories list with counts
  const categories = useMemo(() => {
    const map = new Map()
    items.forEach((item) => {
      const name = item.categoryName || 'بدون دسته‌بندی'
      map.set(name, (map.get(name) || 0) + 1)
    })
    return Array.from(map.entries()).map(([name, count]) => ({ name, count }))
  }, [items])

  const filteredItems = useMemo(() => {
    const q = search.trim().toLowerCase()
    return items.filter((item) => {
      const catName = item.categoryName || 'بدون دسته‌بندی'
      if (selectedCategory !== 'all' && catName !== selectedCategory) return false

      if (statusFilter === 'active' && !item.isActive) return false
      if (statusFilter === 'with-recipe' && !item.hasRecipe) return false
      if (statusFilter === 'no-recipe' && item.hasRecipe) return false
      if (statusFilter === 'low-margin') {
        const sale = getEffectiveSalePrice(item, drafts[item.id])
        const cost = Number(item.costPerServing || 0)
        const margin = sale > 0 ? ((sale - cost) / sale) * 100 : -100
        if (cost <= 0 || margin >= 35) return false
      }

      if (!q) return true
      return (
        (item.persianName || '').toLowerCase().includes(q) ||
        (item.englishName || '').toLowerCase().includes(q) ||
        catName.toLowerCase().includes(q)
      )
    })
  }, [items, search, selectedCategory, statusFilter, drafts])

  // Group filtered items by category when groupByCategory is enabled
  const groupedSections = useMemo(() => {
    if (!groupByCategory) {
      return [{ categoryName: null, rows: filteredItems }]
    }
    const groups = new Map()
    filteredItems.forEach((item) => {
      const key = item.categoryName || 'بدون دسته‌بندی'
      if (!groups.has(key)) groups.set(key, [])
      groups.get(key).push(item)
    })
    return Array.from(groups.entries()).map(([categoryName, rows]) => ({ categoryName, rows }))
  }, [filteredItems, groupByCategory])

  function isRowDirty(item) {
    const d = drafts[item.id]
    if (!d) return false
    const hasSizes = item.smallPrice != null || item.mediumPrice != null || item.largePrice != null
    if (hasSizes) {
      if (d.smallPrice !== undefined && parseNum(d.smallPrice) !== item.smallPrice) return true
      if (d.mediumPrice !== undefined && parseNum(d.mediumPrice) !== item.mediumPrice) return true
      if (d.largePrice !== undefined && parseNum(d.largePrice) !== item.largePrice) return true
      return false
    }
    return d.price !== undefined && parseNum(d.price) !== item.price
  }

  const dirtyItems = useMemo(
    () => items.filter((item) => isRowDirty(item)),
    [items, drafts],
  )

  function updateDraft(itemId, field, value) {
    setDrafts((prev) => ({
      ...prev,
      [itemId]: { ...(prev[itemId] || {}), [field]: value },
    }))
  }

  async function saveSingleRow(item) {
    if (!canUpdate) {
      setError('برای ذخیرهٔ قیمت به دسترسی ویرایش آیتم‌های منو نیاز دارید.')
      return
    }
    const d = drafts[item.id]
    if (!d || savingRowIds[item.id]) return
    const hasSizes = item.smallPrice != null || item.mediumPrice != null || item.largePrice != null
    const body = {}
    if (hasSizes) {
      if (d.smallPrice !== undefined) body.smallPrice = parseNum(d.smallPrice)
      if (d.mediumPrice !== undefined) body.mediumPrice = parseNum(d.mediumPrice)
      if (d.largePrice !== undefined) body.largePrice = parseNum(d.largePrice)
    } else if (d.price !== undefined) {
      body.price = parseNum(d.price)
    }

    setSavingRowIds((prev) => ({ ...prev, [item.id]: true }))
    setError('')
    try {
      await apiRequest(`/admin/menu-items/${item.id}/inline-price`, {
        method: 'PATCH',
        token,
        body,
      })
      setDrafts((prev) => {
        const next = { ...prev }
        delete next[item.id]
        return next
      })
      setSavedRowIds((prev) => ({ ...prev, [item.id]: true }))
      setTimeout(() => {
        setSavedRowIds((prev) => {
          const next = { ...prev }
          delete next[item.id]
          return next
        })
      }, 1500)
      await onReload()
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setSavingRowIds((prev) => {
        const next = { ...prev }
        delete next[item.id]
        return next
      })
    }
  }

  async function saveAllDirtyRows() {
    if (!canUpdate) {
      setError('برای ذخیرهٔ قیمت به دسترسی ویرایش آیتم‌های منو نیاز دارید.')
      return
    }
    if (dirtyItems.length === 0 || batchSaving) return
    setBatchSaving(true)
    setError('')
    setMessage('')
    let okCount = 0
    try {
      for (const item of dirtyItems) {
        const d = drafts[item.id]
        const hasSizes = item.smallPrice != null || item.mediumPrice != null || item.largePrice != null
        const body = {}
        if (hasSizes) {
          if (d.smallPrice !== undefined) body.smallPrice = parseNum(d.smallPrice)
          if (d.mediumPrice !== undefined) body.mediumPrice = parseNum(d.mediumPrice)
          if (d.largePrice !== undefined) body.largePrice = parseNum(d.largePrice)
        } else if (d.price !== undefined) {
          body.price = parseNum(d.price)
        }
        await apiRequest(`/admin/menu-items/${item.id}/inline-price`, {
          method: 'PATCH',
          token,
          body,
        })
        okCount += 1
      }
      setDrafts({})
      setMessage(`قیمت ${toPersianNumber(okCount)} آیتم با موفقیت ذخیره شد.`)
      await onReload()
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setBatchSaving(false)
    }
  }

  function handleKeyDown(e, item) {
    if (e.key === 'Enter') {
      e.preventDefault()
      if (isRowDirty(item)) {
        saveSingleRow(item)
      }
    } else if (e.key === 'Escape') {
      setDrafts((prev) => {
        const next = { ...prev }
        delete next[item.id]
        return next
      })
    }
  }

  return (
    <section className="mip-panel">
      {/* ── Top Compact Toolbar ─────────────────────────────────────────── */}
      {!canUpdate ? (
        <div style={{ padding: '0.6rem 0.9rem', fontSize: '0.78rem', opacity: 0.8 }}>
          فقط مشاهده — ویرایش قیمت نیازمند دسترسی «ویرایش آیتم‌های منو» است.
        </div>
      ) : null}
      <div className="mip-top-bar">
        <div className="mip-title-group">
          <h3 className="mip-title">💰 قیمت‌گذاری سریع و اینلاین منو</h3>
          <span className="mip-count-badge">
            {toPersianNumber(filteredItems.length)} از {toPersianNumber(items.length)} آیتم
          </span>
          {dirtyItems.length > 0 && (
            <button
              type="button"
              className="mip-btn mip-btn-save"
              disabled={batchSaving || !canUpdate}
              onClick={saveAllDirtyRows}
            >
              {batchSaving ? 'در حال ذخیره...' : `✓ ذخیره همه تغییرات (${toPersianNumber(dirtyItems.length)})`}
            </button>
          )}
        </div>

        <div className="mip-bulk-group">
          <span style={{ fontSize: '0.73rem', opacity: 0.8 }}>درصد سود گروهی:</span>
          <input
            type="number"
            min="0"
            step="1"
            className="mip-bulk-input"
            value={bulkMarkup}
            onChange={(e) => setBulkMarkup(e.target.value)}
            title="درصد سود روی بهای تمام‌شده"
          />
          <button
            type="button"
            className="mip-btn"
            disabled={saving || loading || filteredItems.length === 0 || !canUpdate}
            onClick={() =>
              onApplyBulkMarkup({
                itemIds: filteredItems.map((i) => i.id),
                markupPercent: bulkMarkup,
              })
            }
          >
            اعمال روی فیلترشده‌ها ({toPersianNumber(filteredItems.length)})
          </button>
        </div>
      </div>

      {/* ── Filters & Category Strip ────────────────────────────────────── */}
      <div className="mip-filters-box">
        <div className="mip-filter-row">
          <input
            type="text"
            className="mip-search"
            placeholder="جستجوی سریع آیتم یا دسته‌بندی..."
            value={search}
            onChange={(e) => setSearch(e.target.value)}
          />

          <div className="mip-chip-group">
            {[
              { id: 'all', label: 'همه' },
              { id: 'active', label: 'فقط فعال' },
              { id: 'with-recipe', label: 'دارای رسپی' },
              { id: 'no-recipe', label: 'بدون رسپی' },
              { id: 'low-margin', label: 'سود زیر ۳۵٪' },
            ].map((f) => (
              <button
                key={f.id}
                type="button"
                className={`mip-chip ${statusFilter === f.id ? 'is-active' : ''}`}
                onClick={() => setStatusFilter(f.id)}
              >
                {f.label}
              </button>
            ))}
          </div>

          <label style={{ display: 'inline-flex', alignItems: 'center', gap: 5, fontSize: '0.73rem', fontWeight: 700, marginRight: 'auto', cursor: 'pointer' }}>
            <input
              type="checkbox"
              checked={groupByCategory}
              onChange={(e) => setGroupByCategory(e.target.checked)}
            />
            گروه‌بندی دسته‌ای
          </label>
        </div>

        {/* Category Pills */}
        {categories.length > 0 && (
          <div className="mip-cat-strip">
            <button
              type="button"
              className={`mip-chip ${selectedCategory === 'all' ? 'is-active' : ''}`}
              onClick={() => setSelectedCategory('all')}
            >
              همه دسته‌ها ({toPersianNumber(items.length)})
            </button>
            {categories.map((cat) => (
              <button
                key={cat.name}
                type="button"
                className={`mip-chip ${selectedCategory === cat.name ? 'is-active' : ''}`}
                onClick={() => setSelectedCategory(cat.name)}
              >
                {cat.name} ({toPersianNumber(cat.count)})
              </button>
            ))}
          </div>
        )}
      </div>

      {/* ── High-Density Inline Editable Table ──────────────────────────── */}
      <div className="mip-table-wrap">
        {loading ? (
          <div className="mip-empty">در حال بارگذاری لیست قیمت‌گذاری...</div>
        ) : filteredItems.length === 0 ? (
          <div className="mip-empty">آیتمی با این فیلتر پیدا نشد.</div>
        ) : (
          <table className="mip-table">
            <thead>
              <tr>
                <th>آیتم</th>
                <th>دسته‌بندی</th>
                <th>بهای تمام‌شده</th>
                <th>قیمت فروش (ویرایش اینلاین — Enter برای ذخیره)</th>
                <th>سود / حاشیه زنده</th>
                <th>درصد سود (٪)</th>
                <th>ذخیره</th>
              </tr>
            </thead>
            <tbody>
              {groupedSections.map((group) => (
                <Fragment key={group.categoryName ?? '__flat__'}>
                  {group.categoryName && (
                    <tr className="mip-group-row">
                      <td colSpan={7}>
                        {group.categoryName} ({toPersianNumber(group.rows.length)} آیتم)
                      </td>
                    </tr>
                  )}
                  {group.rows.map((item) => {
                    const d = drafts[item.id] || {}
                    const hasSizes = item.smallPrice != null || item.mediumPrice != null || item.largePrice != null
                    const dirty = isRowDirty(item)
                    const isSavingRow = Boolean(savingRowIds[item.id])
                    const isSavedRow = Boolean(savedRowIds[item.id])

                    const cost = Number(item.costPerServing || 0)
                    const liveSale = getEffectiveSalePrice(item, d)
                    const liveProfit = liveSale - cost
                    const liveMargin = liveSale > 0 ? Math.round((liveProfit / liveSale) * 100) : 0
                    const marginClass =
                      cost <= 0 ? '' : liveMargin >= 50 ? 'is-good' : liveMargin >= 30 ? 'is-warn' : 'is-bad'

                    const markupVal = d.markupPercent !== undefined ? d.markupPercent : (item.markupPercent ?? '')

                    return (
                      <tr
                        key={item.id}
                        className={`${dirty ? 'is-dirty' : ''} ${isSavedRow ? 'is-saved' : ''} ${!item.isActive ? 'is-inactive' : ''}`}
                      >
                        <td>
                          <div className="mip-item-cell">
                            <span className="mip-item-name" title={item.persianName}>
                              {item.persianName}
                            </span>
                            {item.englishName && (
                              <span className="mip-item-en" title={item.englishName}>
                                {item.englishName}
                              </span>
                            )}
                          </div>
                        </td>

                        <td>
                          <span className="mip-cat-pill">{item.categoryName || 'بدون دسته'}</span>
                        </td>

                        <td>
                          {cost > 0 ? (
                            <span style={{ fontWeight: 700 }}>{toPersianNumber(Math.round(cost))}</span>
                          ) : (
                            <span style={{ opacity: 0.55 }}>—</span>
                          )}
                        </td>

                        <td>
                          {hasSizes ? (
                            <div className="mip-price-group">
                              {item.smallPrice != null && (
                                <span className="mip-size-box" title="سایز کوچک">
                                  <span className="mip-size-tag">S</span>
                                  <input
                                    type="text"
                                    inputMode="numeric"
                                    className={`mip-num-input is-size ${d.smallPrice !== undefined && parseNum(d.smallPrice) !== item.smallPrice ? 'is-changed' : ''}`}
                                    value={d.smallPrice !== undefined ? d.smallPrice : Math.round(item.smallPrice)}
                                    onChange={(e) => updateDraft(item.id, 'smallPrice', e.target.value)}
                                    onKeyDown={(e) => handleKeyDown(e, item)}
                                  />
                                </span>
                              )}
                              {item.mediumPrice != null && (
                                <span className="mip-size-box" title="سایز متوسط">
                                  <span className="mip-size-tag">M</span>
                                  <input
                                    type="text"
                                    inputMode="numeric"
                                    className={`mip-num-input is-size ${d.mediumPrice !== undefined && parseNum(d.mediumPrice) !== item.mediumPrice ? 'is-changed' : ''}`}
                                    value={d.mediumPrice !== undefined ? d.mediumPrice : Math.round(item.mediumPrice)}
                                    onChange={(e) => updateDraft(item.id, 'mediumPrice', e.target.value)}
                                    onKeyDown={(e) => handleKeyDown(e, item)}
                                  />
                                </span>
                              )}
                              {item.largePrice != null && (
                                <span className="mip-size-box" title="سایز بزرگ">
                                  <span className="mip-size-tag">L</span>
                                  <input
                                    type="text"
                                    inputMode="numeric"
                                    className={`mip-num-input is-size ${d.largePrice !== undefined && parseNum(d.largePrice) !== item.largePrice ? 'is-changed' : ''}`}
                                    value={d.largePrice !== undefined ? d.largePrice : Math.round(item.largePrice)}
                                    onChange={(e) => updateDraft(item.id, 'largePrice', e.target.value)}
                                    onKeyDown={(e) => handleKeyDown(e, item)}
                                  />
                                </span>
                              )}
                            </div>
                          ) : (
                            <input
                              type="text"
                              inputMode="numeric"
                              className={`mip-num-input ${dirty ? 'is-changed' : ''}`}
                              value={d.price !== undefined ? d.price : Math.round(item.price || 0)}
                              onChange={(e) => updateDraft(item.id, 'price', e.target.value)}
                              onKeyDown={(e) => handleKeyDown(e, item)}
                            />
                          )}
                        </td>

                        <td>
                          {cost > 0 ? (
                            <span className={`mip-margin-badge ${marginClass}`}>
                              {toPersianNumber(Math.round(liveProfit))} ({toPersianNumber(liveMargin)}٪)
                            </span>
                          ) : (
                            <span style={{ opacity: 0.5 }}>—</span>
                          )}
                        </td>

                        <td>
                          <div className="mip-price-group">
                            <input
                              type="number"
                              min="0"
                              step="1"
                              className="mip-num-input is-pct"
                              placeholder="٪"
                              value={markupVal}
                              onChange={(e) => updateDraft(item.id, 'markupPercent', e.target.value)}
                            />
                            <button
                              type="button"
                              className="mip-btn"
                              disabled={!item.hasRecipe || saving || markupVal === '' || !canUpdate}
                              title={item.hasRecipe ? 'محاسبه خودکار قیمت با این درصد سود' : 'این آیتم رسپی ندارد'}
                              onClick={() =>
                                onApplyBulkMarkup({
                                  itemIds: [item.id],
                                  markupPercent: markupVal,
                                })
                              }
                            >
                              محاسبه
                            </button>
                          </div>
                        </td>

                        <td>
                          <div className="mip-price-group">
                            <button
                              type="button"
                              className={`mip-btn ${isSavedRow ? 'mip-btn-ok' : dirty ? 'mip-btn-save' : ''}`}
                              disabled={!dirty || isSavingRow || !canUpdate}
                              onClick={() => saveSingleRow(item)}
                              title="ذخیره تغییر قیمت (Enter)"
                            >
                              {isSavingRow ? '...' : isSavedRow ? '✓ شد' : '✓ ثبت'}
                            </button>
                            {onOpenPriceHistory && (
                              <button
                                type="button"
                                className="mip-btn"
                                title="تاریخچه قیمت"
                                onClick={() => onOpenPriceHistory(item)}
                              >
                                ⏱
                              </button>
                            )}
                          </div>
                        </td>
                      </tr>
                    )
                  })}
                </Fragment>
              ))}
            </tbody>
          </table>
        )}
      </div>
    </section>
  )
}
