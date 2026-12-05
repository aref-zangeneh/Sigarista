import { useCallback, useEffect, useMemo, useState } from 'react'
import { formatMoney } from './DataTable'
import { toEnglishDigits } from '../utils/persianDigits'

function parseQty(value) {
  const num = Number(toEnglishDigits(String(value ?? '')).replace(/[,،\s]/g, ''))
  return Number.isFinite(num) ? num : 0
}

export function MenuItemPackagingReportPanel({
  session,
  apiRequest,
  ingredientOptions,
  getReadableError,
  setMessage,
  setError,
  toPersianNumber,
  focusMenuItemId = '',
}) {
  const [report, setReport] = useState(null)
  const [loading, setLoading] = useState(true)
  const [search, setSearch] = useState('')
  const [filterMode, setFilterMode] = useState('all') // 'all' | 'assigned' | 'unassigned'
  const [editingItem, setEditingItem] = useState(null)
  const [draftLines, setDraftLines] = useState([])
  const [saving, setSaving] = useState(false)

  const packagingOptions = useMemo(
    () =>
      (ingredientOptions ?? []).filter(
        (opt) => opt.kind === 'packaging' && opt.isActive !== false,
      ),
    [ingredientOptions],
  )

  const packagingById = useMemo(
    () => new Map(packagingOptions.map((opt) => [opt.id, opt])),
    [packagingOptions],
  )

  const loadReport = useCallback(async () => {
    if (!session?.token) return
    setLoading(true)
    try {
      const data = await apiRequest('/admin/menu-items/packaging-report', {
        token: session.token,
      })
      setReport(data)
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setLoading(false)
    }
  }, [session?.token, apiRequest, getReadableError, setError])

  useEffect(() => {
    loadReport()
  }, [loadReport])

  const openEditor = useCallback((row) => {
    setEditingItem(row)
    setDraftLines(
      (row.lines ?? []).length > 0
        ? row.lines.map((l) => ({
            ingredientId: l.ingredientId,
            quantity: String(l.quantity),
            note: l.note ?? '',
          }))
        : [{ ingredientId: '', quantity: '1', note: '' }],
    )
  }, [])

  useEffect(() => {
    if (focusMenuItemId && report?.items?.length) {
      const match = report.items.find((r) => r.menuItemId === focusMenuItemId)
      if (match) {
        openEditor(match)
      }
    }
  }, [focusMenuItemId, report?.items, openEditor])

  const filteredItems = useMemo(() => {
    const items = report?.items ?? []
    const q = search.trim().toLowerCase()
    return items.filter((row) => {
      if (filterMode === 'assigned' && (row.lines?.length ?? 0) === 0) return false
      if (filterMode === 'unassigned' && (row.lines?.length ?? 0) > 0) return false
      if (!q) return true
      return (
        String(row.persianName || '').toLowerCase().includes(q) ||
        String(row.categoryName || '').toLowerCase().includes(q)
      )
    })
  }, [report?.items, search, filterMode])

  const draftSummary = useMemo(() => {
    if (!editingItem) return null
    let packagingCost = 0
    for (const line of draftLines) {
      const qty = parseQty(line.quantity)
      const opt = packagingById.get(line.ingredientId)
      const existingLine = (editingItem.lines ?? []).find((l) => l.ingredientId === line.ingredientId)
      const unitCost = Number(opt?.unitCost ?? existingLine?.unitCost ?? 0)
      if (qty > 0 && unitCost > 0) {
        packagingCost += qty * unitCost
      }
    }
    packagingCost = Math.round(packagingCost)
    const sellingPrice = Number(editingItem.sellingPrice || 0)
    const ingredientCost = Number(editingItem.ingredientCost || 0)
    const totalCost = Math.round(ingredientCost + packagingCost)
    const grossProfit = Math.round(sellingPrice - totalCost)
    const packSharePrice = sellingPrice > 0 ? Math.round((packagingCost / sellingPrice) * 1000) / 10 : 0
    const grossMargin = sellingPrice > 0 ? Math.round((grossProfit / sellingPrice) * 1000) / 10 : 0
    return { packagingCost, sellingPrice, ingredientCost, totalCost, grossProfit, packSharePrice, grossMargin }
  }, [editingItem, draftLines, packagingById])

  const handleSave = async (e) => {
    e.preventDefault()
    if (!editingItem || saving) return
    setSaving(true)
    setError('')
    setMessage('')
    try {
      const validLines = draftLines
        .filter((l) => l.ingredientId && parseQty(l.quantity) > 0)
        .map((l) => ({
          ingredientId: l.ingredientId,
          quantity: parseQty(l.quantity),
          note: l.note?.trim() || null,
        }))

      await apiRequest(`/admin/menu-items/${editingItem.menuItemId}/packaging`, {
        method: 'PUT',
        token: session.token,
        body: { lines: validLines },
      })

      setMessage(`بسته‌بندی اختصاصی «${editingItem.persianName}» با موفقیت ذخیره شد.`)
      setEditingItem(null)
      await loadReport()
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setSaving(false)
    }
  }

  return (
    <section className="panel" style={{ display: 'grid', gap: '1rem' }}>
      <div className="panel-head" style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: '0.75rem' }}>
        <div>
          <h3>📦 تحلیل مالی بسته‌بندی هر آیتم (ویژه حسابداری و مدیریت)</h3>
          <p style={{ margin: '0.25rem 0 0', fontSize: '0.84rem', color: 'var(--muted)' }}>
            بسته‌بندی هر محصول را اختصاصی تعریف کنید تا دقیقاً ببینید از قیمت فروش هر آیتم، چند تومان و چند درصد صرف بسته‌بندی و چند درصد سود واقعی است. (به مشتری نمایش داده نمی‌شود)
          </p>
        </div>
        <button type="button" className="ghost-button" onClick={loadReport} disabled={loading}>
          {loading ? 'در حال بارگذاری...' : 'بروزرسانی گزارش'}
        </button>
      </div>

      {report ? (
        <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(180px, 1fr))', gap: '0.65rem' }}>
          <div style={{ padding: '0.75rem', borderRadius: '10px', border: '1px solid var(--border)', background: 'var(--surface-soft, var(--surface))' }}>
            <div style={{ fontSize: '0.75rem', color: 'var(--muted)' }}>آیتم‌های دارای بسته‌بندی</div>
            <strong style={{ fontSize: '1.08rem' }}>
              {toPersianNumber(report.itemsWithPackagingCount)} از {toPersianNumber(report.totalMenuItems)}
            </strong>
          </div>
          <div style={{ padding: '0.75rem', borderRadius: '10px', border: '1px solid var(--border)', background: 'var(--surface-soft, var(--surface))' }}>
            <div style={{ fontSize: '0.75rem', color: 'var(--muted)' }}>میانگین سهم بسته‌بندی از قیمت فروش</div>
            <strong style={{ fontSize: '1.08rem' }}>{toPersianNumber(report.averagePackagingSharePercent)}٪</strong>
          </div>
          <div style={{ padding: '0.75rem', borderRadius: '10px', border: '1px solid var(--border)', background: 'var(--surface-soft, var(--surface))' }}>
            <div style={{ fontSize: '0.75rem', color: 'var(--muted)' }}>پرهزینه‌ترین بسته‌بندی</div>
            <strong style={{ fontSize: '0.96rem' }}>
              {report.highestPackagingItemName
                ? `${report.highestPackagingItemName} (${formatMoney(report.highestPackagingCost)} ت)`
                : '—'}
            </strong>
          </div>
        </div>
      ) : null}

      {editingItem ? (
        <form
          onSubmit={handleSave}
          style={{
            padding: '1rem',
            borderRadius: '12px',
            border: '1px solid var(--accent)',
            background: 'var(--surface-soft, var(--surface))',
            display: 'grid',
            gap: '0.85rem',
          }}
        >
          <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: '0.5rem' }}>
            <div>
              <strong>تنظیم بسته‌بندی اختصاصی: «{editingItem.persianName}»</strong>
              <span style={{ marginInlineStart: '0.6rem', fontSize: '0.8rem', color: 'var(--muted)' }}>
                قیمت فروش: {formatMoney(editingItem.sellingPrice)} تومان
              </span>
            </div>
            <button type="button" className="ghost-button" onClick={() => setEditingItem(null)}>
              بستن
            </button>
          </div>

          {packagingOptions.length === 0 ? (
            <p className="feedback feedback-error" style={{ margin: 0 }}>
              هیچ کالایی با نوع «بسته‌بندی» در بخش مواد اولیه تعریف نشده است. ابتدا اقلام بسته‌بندی و قیمت واحد آن‌ها را در «مواد اولیه» ثبت کنید.
            </p>
          ) : (
            <>
              <div style={{ display: 'grid', gap: '0.5rem' }}>
                {draftLines.map((line, idx) => {
                  const opt = packagingById.get(line.ingredientId)
                  const qty = parseQty(line.quantity)
                  const lineCost = opt && qty > 0
                    ? Math.round(qty * Number(opt.unitCost || 0))
                    : 0
                  return (
                    <div
                      key={idx}
                      style={{
                        display: 'grid',
                        gridTemplateColumns: 'minmax(180px, 1.8fr) 100px 130px auto',
                        gap: '0.5rem',
                        alignItems: 'center',
                      }}
                    >
                      <select
                        value={line.ingredientId}
                        onChange={(e) =>
                          setDraftLines((prev) =>
                            prev.map((row, i) => (i === idx ? { ...row, ingredientId: e.target.value } : row)),
                          )
                        }
                      >
                        <option value="">-- انتخاب قلم بسته‌بندی --</option>
                        {packagingOptions.map((p) => (
                          <option key={p.id} value={p.id}>
                            {p.persianName} ({formatMoney(p.unitCost ?? 0)} ت / {p.unit})
                          </option>
                        ))}
                      </select>
                      <input
                        type="number"
                        step="0.01"
                        min="0.01"
                        className="ltr-input"
                        placeholder="تعداد"
                        value={line.quantity}
                        onChange={(e) =>
                          setDraftLines((prev) =>
                            prev.map((row, i) => (i === idx ? { ...row, quantity: e.target.value } : row)),
                          )
                        }
                      />
                      <span style={{ fontSize: '0.82rem', fontWeight: 700, textAlign: 'left' }}>
                        {formatMoney(lineCost)} ت
                      </span>
                      <button
                        type="button"
                        className="ghost-button"
                        style={{ color: '#dc2626' }}
                        onClick={() => setDraftLines((prev) => prev.filter((_, i) => i !== idx))}
                      >
                        حذف
                      </button>
                    </div>
                  )
                })}
              </div>

              <div style={{ display: 'flex', gap: '0.5rem', flexWrap: 'wrap' }}>
                <button
                  type="button"
                  className="ghost-button"
                  onClick={() => setDraftLines((prev) => [...prev, { ingredientId: '', quantity: '1', note: '' }])}
                >
                  + افزودن قلم بسته‌بندی
                </button>
              </div>

              {draftSummary ? (
                <div
                  style={{
                    display: 'grid',
                    gridTemplateColumns: 'repeat(auto-fit, minmax(150px, 1fr))',
                    gap: '0.5rem',
                    padding: '0.7rem',
                    borderRadius: '10px',
                    border: '1px dashed var(--border)',
                    fontSize: '0.82rem',
                  }}
                >
                  <div>قیمت فروش: <strong>{formatMoney(draftSummary.sellingPrice)} ت</strong></div>
                  <div>هزینه مواد اولیه: <strong>{formatMoney(draftSummary.ingredientCost)} ت</strong></div>
                  <div>هزینه بسته‌بندی: <strong>{formatMoney(draftSummary.packagingCost)} ت ({toPersianNumber(draftSummary.packSharePrice)}٪)</strong></div>
                  <div>بهای کل: <strong>{formatMoney(draftSummary.totalCost)} ت</strong></div>
                  <div style={{ color: draftSummary.grossProfit >= 0 ? '#16a34a' : '#dc2626' }}>
                    سود ناخالص واقعی: <strong>{formatMoney(draftSummary.grossProfit)} ت ({toPersianNumber(draftSummary.grossMargin)}٪)</strong>
                  </div>
                </div>
              ) : null}

              <div style={{ display: 'flex', justifyContent: 'flex-end', gap: '0.5rem' }}>
                <button type="button" className="ghost-button" onClick={() => setEditingItem(null)} disabled={saving}>
                  انصراف
                </button>
                <button type="submit" className="primary-button" disabled={saving}>
                  {saving ? 'در حال ذخیره...' : 'ذخیره بسته‌بندی آیتم'}
                </button>
              </div>
            </>
          )}
        </form>
      ) : null}

      <div style={{ display: 'flex', gap: '0.6rem', flexWrap: 'wrap', alignItems: 'center' }}>
        <input
          type="search"
          placeholder="جستجو بر اساس نام آیتم یا دسته‌بندی..."
          value={search}
          onChange={(e) => setSearch(e.target.value)}
          style={{ flex: '1 1 240px', maxWidth: '360px' }}
        />
        <select value={filterMode} onChange={(e) => setFilterMode(e.target.value)} style={{ width: 'auto' }}>
          <option value="all">همه آیتم‌ها</option>
          <option value="assigned">فقط دارای بسته‌بندی</option>
          <option value="unassigned">بدون بسته‌بندی تعریف‌شده</option>
        </select>
      </div>

      {loading ? (
        <p className="feedback">در حال محاسبه گزارش مالی بسته‌بندی‌ها...</p>
      ) : (
        <div style={{ overflowX: 'auto' }}>
          <table className="admin-table">
            <thead>
              <tr>
                <th>آیتم منو</th>
                <th>قیمت فروش</th>
                <th>هزینه مواد اولیه</th>
                <th>هزینه دقیق بسته‌بندی</th>
                <th>سهم بسته‌بندی از فروش</th>
                <th>سود واقعی (پس از بسته‌بندی)</th>
                <th>اقلام بسته‌بندی</th>
                <th>عملیات</th>
              </tr>
            </thead>
            <tbody>
              {filteredItems.map((row) => (
                <tr key={row.menuItemId}>
                  <td>
                    <strong>{row.persianName}</strong>
                    <div className="table-subtext">{row.categoryName}</div>
                  </td>
                  <td>{formatMoney(row.sellingPrice)} ت</td>
                  <td>
                    {formatMoney(row.ingredientCost)} ت
                    <div className="table-subtext">{toPersianNumber(row.ingredientPercentOfPrice)}٪ فروش</div>
                  </td>
                  <td>
                    <strong>{formatMoney(row.packagingCost)} ت</strong>
                    {row.totalCost > 0 && row.packagingCost > 0 ? (
                      <div className="table-subtext">{toPersianNumber(row.packagingPercentOfCost)}٪ از بهای کل</div>
                    ) : null}
                  </td>
                  <td>
                    <strong style={{ color: row.packagingPercentOfPrice >= 15 ? '#dc2626' : row.packagingPercentOfPrice > 0 ? 'var(--accent)' : 'var(--muted)' }}>
                      {toPersianNumber(row.packagingPercentOfPrice)}٪
                    </strong>
                  </td>
                  <td>
                    <strong style={{ color: row.grossProfit >= 0 ? '#16a34a' : '#dc2626' }}>
                      {formatMoney(row.grossProfit)} ت
                    </strong>
                    <div className="table-subtext">حاشیه سود: {toPersianNumber(row.grossMarginPercent)}٪</div>
                  </td>
                  <td style={{ fontSize: '0.78rem', maxWidth: '220px' }}>
                    {row.lines?.length > 0
                      ? row.lines
                          .map((l) => `${toPersianNumber(l.quantity)}× ${l.persianName} (${formatMoney(l.lineCost)})`)
                          .join(' · ')
                      : '—'}
                  </td>
                  <td>
                    <button
                      type="button"
                      className="ghost-button"
                      onClick={() => openEditor(row)}
                    >
                      {row.lines?.length > 0 ? 'ویرایش بسته‌بندی' : '+ تعریف بسته‌بندی'}
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  )
}
