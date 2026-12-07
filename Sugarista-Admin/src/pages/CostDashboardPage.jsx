import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { createPortal } from 'react-dom'
import { useAdmin } from '../context/AdminContext'
import { apiRequest, getReadableError } from '../utils/adminApi'
import { PERMISSIONS, hasPermission } from '../utils/adminPermissions'
import './CostDashboardPage.css'

const SCOPE_OPTIONS = [
  { value: 'All', label: 'سالن و بیرون‌بر' },
  { value: 'DineInOnly', label: 'فقط سالن' },
  { value: 'TakeAwayOnly', label: 'فقط بیرون‌بر' },
]

function formatToman(value) {
  const num = Number(value || 0)
  return `${Math.round(num).toLocaleString('fa-IR')} تومان`
}

function formatNum(value) {
  return Math.round(Number(value || 0)).toLocaleString('fa-IR')
}

function marginTone(margin) {
  if (margin >= 55) return 'ok'
  if (margin >= 40) return 'warn'
  return 'bad'
}

function computeSuggestedPrice(cost, targetMarginPercent) {
  const c = Number(cost || 0)
  const m = Math.min(90, Math.max(10, Number(targetMarginPercent || 65)))
  if (c <= 0) return 0
  const raw = c / (1 - m / 100)
  return Math.ceil(raw / 1000) * 1000
}

function encodeVariantTarget(variantSizeKey, menuItemOptionId) {
  if (menuItemOptionId) return `option:${menuItemOptionId}`
  if (variantSizeKey) return `size:${String(variantSizeKey).toLowerCase()}`
  return ''
}

function decodeVariantTarget(target) {
  if (!target) return { variantSizeKey: null, menuItemOptionId: null }
  if (target.startsWith('size:')) return { variantSizeKey: target.slice(5), menuItemOptionId: null }
  if (target.startsWith('option:')) return { variantSizeKey: null, menuItemOptionId: target.slice(7) }
  return { variantSizeKey: null, menuItemOptionId: null }
}

export function CostDashboardPage() {
  const { session } = useAdmin()

  const canView = useMemo(
    () =>
      Boolean(
        session &&
          (hasPermission(session, PERMISSIONS['cost-dashboard'].view) ||
            hasPermission(session, PERMISSIONS['menu-items']?.view)),
      ),
    [session],
  )

  const canEdit = useMemo(
    () =>
      Boolean(
        session &&
          (hasPermission(session, PERMISSIONS['cost-dashboard'].update) ||
            hasPermission(session, PERMISSIONS['menu-items']?.update)),
      ),
    [session],
  )

  const [board, setBoard] = useState(null)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')

  // Filters
  const [search, setSearch] = useState('')
  const [categoryId, setCategoryId] = useState('all')
  const [statusFilter, setStatusFilter] = useState('all') // all | lowMargin | missing | hidden
  const [targetMargin, setTargetMargin] = useState(65)

  // BOM Modal state
  const [activeRow, setActiveRow] = useState(null)
  const [bomLoading, setBomLoading] = useState(false)
  const [bomSaving, setBomSaving] = useState(false)
  const [bomError, setBomError] = useState('')
  const [bomForm, setBomForm] = useState(null)
  const [previewVariantTarget, setPreviewVariantTarget] = useState('')
  const modalBodyRef = useRef(null)

  const scrollNewRowIntoView = useCallback((sectionAttr) => {
    requestAnimationFrame(() => {
      const container = modalBodyRef.current
      if (!container) return
      const rows = container.querySelectorAll(`[data-bom-section="${sectionAttr}"] .cc-bom-row`)
      const last = rows[rows.length - 1]
      if (last) {
        last.scrollIntoView({ behavior: 'smooth', block: 'nearest' })
      }
    })
  }, [])

  const loadBoard = useCallback(async () => {
    if (!session?.token || !canView) return
    setLoading(true)
    setError('')
    try {
      const data = await apiRequest('/admin/cost-control/board', { token: session.token })
      setBoard(data)
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setLoading(false)
    }
  }, [session?.token, canView])

  useEffect(() => {
    loadBoard()
  }, [loadBoard])

  // Lock background page scroll & allow Esc to close while BOM modal is open
  useEffect(() => {
    if (!activeRow) return undefined
    const prevOverflow = document.body.style.overflow
    document.body.style.overflow = 'hidden'
    const onKeyDown = (e) => {
      if (e.key === 'Escape' && !bomSaving) {
        setActiveRow(null)
        setBomForm(null)
        setBomError('')
      }
    }
    window.addEventListener('keydown', onKeyDown)
    return () => {
      document.body.style.overflow = prevOverflow
      window.removeEventListener('keydown', onKeyDown)
    }
  }, [activeRow, bomSaving])

  const categories = useMemo(() => {
    if (!board?.items) return []
    const map = new Map()
    for (const item of board.items) {
      if (!map.has(item.categoryId)) {
        map.set(item.categoryId, item.categoryName)
      }
    }
    return Array.from(map.entries()).map(([id, name]) => ({ id, name }))
  }, [board])

  const filteredItems = useMemo(() => {
    const items = board?.items ?? []
    const q = search.trim().toLowerCase()
    return items.filter((item) => {
      if (categoryId !== 'all' && item.categoryId !== categoryId) return false
      if (statusFilter === 'lowMargin') {
        if (!item.hasCostProfile || item.sellingPrice <= 0) return false
        if (item.takeAwayMarginPercent >= 40 && item.dineInMarginPercent >= 40) return false
      } else if (statusFilter === 'missing') {
        if (item.hasCostProfile) return false
      } else if (statusFilter === 'hidden') {
        if (item.showInPublicMenu) return false
      }
      if (q) {
        const hay = `${item.persianName || ''} ${item.englishName || ''} ${item.categoryName || ''}`.toLowerCase()
        if (!hay.includes(q)) return false
      }
      return true
    })
  }, [board, search, categoryId, statusFilter])

  // Lookup maps for instant live calculation in BOM modal
  const ingredientMap = useMemo(() => {
    const m = new Map()
    for (const opt of board?.ingredientOptions ?? []) m.set(opt.id, opt)
    return m
  }, [board])

  const packagingMap = useMemo(() => {
    const m = new Map()
    for (const opt of board?.packagingOptions ?? []) m.set(opt.id, opt)
    return m
  }, [board])

  const menuItemMap = useMemo(() => {
    const m = new Map()
    for (const opt of board?.menuItemOptions ?? []) m.set(opt.id, opt)
    return m
  }, [board])

  const openBomModal = async (row) => {
    setActiveRow(row)
    setBomError('')
    setBomLoading(true)
    setBomForm(null)
    setPreviewVariantTarget('')
    try {
      const detail = await apiRequest(`/admin/cost-control/items/${row.menuItemId}/bom`, {
        token: session.token,
      })
      const availableVariants = Array.isArray(detail.availableVariants) ? detail.availableVariants : []
      if (availableVariants.length > 0) {
        const firstVar = availableVariants[0]
        setPreviewVariantTarget(encodeVariantTarget(firstVar.variantSizeKey, firstVar.menuItemOptionId))
      }
      setBomForm({
        sellingPrice: detail.sellingPrice ?? row.sellingPrice ?? 0,
        purchasePrice: detail.purchasePrice ?? '',
        availableVariants,
        recipes: (detail.recipes ?? []).map((r, idx) => ({
          _key: `r-${idx}-${Date.now()}`,
          ingredientId: r.ingredientId,
          quantity: r.quantity,
          serviceScope: r.serviceScope || 'All',
          preparationNote: r.preparationNote || '',
          showToCustomer: r.showToCustomer ?? true,
        })),
        sides: (detail.sides ?? []).map((s, idx) => ({
          _key: `s-${idx}-${Date.now()}`,
          targetType: s.targetType || 'menuItem',
          targetId: s.targetId,
          quantity: s.quantity,
          serviceScope: s.serviceScope || 'All',
          note: s.note || '',
          isActive: s.isActive ?? true,
        })),
        packagings: (detail.packagings ?? []).map((p, idx) => ({
          _key: `p-${idx}-${Date.now()}`,
          ingredientId: p.ingredientId,
          variantTarget: encodeVariantTarget(p.variantSizeKey, p.menuItemOptionId),
          quantity: p.quantity,
          applyOnTakeAwayOnly: p.applyOnTakeAwayOnly ?? true,
          isChargeable: p.isChargeable ?? true,
          customerPriceOverride: p.customerPriceOverride ?? null,
          note: p.note || '',
          isActive: p.isActive ?? true,
          variantSizeKey: p.variantSizeKey ?? null,
          menuItemOptionId: p.menuItemOptionId ?? null,
        })),
      })
    } catch (err) {
      setBomError(getReadableError(err))
    } finally {
      setBomLoading(false)
    }
  }

  const closeBomModal = () => {
    if (bomSaving) return
    setActiveRow(null)
    setBomForm(null)
    setBomError('')
  }

  // Live BOM calculation preview (variant/option aware!)
  const liveSummary = useMemo(() => {
    if (!bomForm) return null
    const selectedVar = (bomForm.availableVariants ?? []).find(
      (v) => encodeVariantTarget(v.variantSizeKey, v.menuItemOptionId) === previewVariantTarget,
    )
    const baseSale = Number(bomForm.sellingPrice || 0)
    const sale = selectedVar
      ? selectedVar.sellingPrice != null
        ? Number(selectedVar.sellingPrice)
        : baseSale + Number(selectedVar.priceDelta || 0)
      : baseSale
    const purchase = bomForm.purchasePrice === '' || bomForm.purchasePrice === null
      ? 0
      : Number(bomForm.purchasePrice || 0)

    let dineInRecipe = 0
    let takeAwayRecipe = 0
    const validRecipes = bomForm.recipes.filter((r) => r.ingredientId && Number(r.quantity) > 0)
    for (const r of validRecipes) {
      const opt = ingredientMap.get(r.ingredientId)
      const line = (opt?.unitCost ?? 0) * Number(r.quantity || 0)
      if (r.serviceScope === 'All' || r.serviceScope === 'DineInOnly') dineInRecipe += line
      if (r.serviceScope === 'All' || r.serviceScope === 'TakeAwayOnly') takeAwayRecipe += line
    }
    if (validRecipes.length === 0 && purchase > 0) {
      dineInRecipe = purchase
      takeAwayRecipe = purchase
    }

    let dineInSide = 0
    let takeAwaySide = 0
    for (const s of bomForm.sides) {
      if (!s.targetId || Number(s.quantity) <= 0) continue
      const unitCost =
        s.targetType === 'menuItem'
          ? (menuItemMap.get(s.targetId)?.unitCost ?? 0)
          : (ingredientMap.get(s.targetId)?.unitCost ?? 0)
      const line = unitCost * Number(s.quantity || 0)
      if (s.serviceScope === 'All' || s.serviceScope === 'DineInOnly') dineInSide += line
      if (s.serviceScope === 'All' || s.serviceScope === 'TakeAwayOnly') takeAwaySide += line
    }

    let dineInPack = 0
    let takeAwayPack = 0
    for (const p of bomForm.packagings) {
      if (!p.ingredientId || Number(p.quantity) <= 0) continue
      const pTarget = p.variantTarget ?? encodeVariantTarget(p.variantSizeKey, p.menuItemOptionId)
      // Include general packagings (pTarget === '') + only packagings matching the currently previewed variant/option
      if (pTarget && previewVariantTarget && pTarget !== previewVariantTarget) continue
      const unitCost = packagingMap.get(p.ingredientId)?.unitCost ?? 0
      const line = unitCost * Number(p.quantity || 0)
      if (!p.applyOnTakeAwayOnly) dineInPack += line
      takeAwayPack += line
    }

    const dineInTotal = Math.round(dineInRecipe + dineInSide + dineInPack)
    const takeAwayTotal = Math.round(takeAwayRecipe + takeAwaySide + takeAwayPack)
    const dineInProfit = Math.round(sale - dineInTotal)
    const takeAwayProfit = Math.round(sale - takeAwayTotal)
    const dineInMargin = sale > 0 ? Math.round((dineInProfit * 1000) / sale) / 10 : 0
    const takeAwayMargin = sale > 0 ? Math.round((takeAwayProfit * 1000) / sale) / 10 : 0
    const suggestedPrice = computeSuggestedPrice(takeAwayTotal, targetMargin)

    return {
      effectiveSale: Math.round(sale),
      dineInRecipe: Math.round(dineInRecipe),
      dineInSide: Math.round(dineInSide),
      dineInPack: Math.round(dineInPack),
      dineInTotal,
      dineInProfit,
      dineInMargin,
      takeAwayRecipe: Math.round(takeAwayRecipe),
      takeAwaySide: Math.round(takeAwaySide),
      takeAwayPack: Math.round(takeAwayPack),
      takeAwayTotal,
      takeAwayProfit,
      takeAwayMargin,
      suggestedPrice,
    }
  }, [bomForm, ingredientMap, menuItemMap, packagingMap, targetMargin, previewVariantTarget])

  const handleSaveBom = async () => {
    if (!activeRow || !bomForm || !canEdit) return
    setBomSaving(true)
    setBomError('')
    try {
      const payload = {
        sellingPrice: Number(bomForm.sellingPrice || 0) > 0 ? Number(bomForm.sellingPrice) : null,
        purchasePrice:
          bomForm.purchasePrice === '' || bomForm.purchasePrice === null
            ? null
            : Number(bomForm.purchasePrice),
        recipes: bomForm.recipes
          .filter((r) => r.ingredientId && Number(r.quantity) > 0)
          .map((r) => ({
            ingredientId: r.ingredientId,
            quantity: Number(r.quantity),
            serviceScope: r.serviceScope || 'All',
            preparationNote: r.preparationNote || null,
            showToCustomer: r.showToCustomer ?? true,
          })),
        sides: bomForm.sides
          .filter((s) => s.targetId && Number(s.quantity) > 0)
          .map((s) => ({
            targetType: s.targetType || 'menuItem',
            targetId: s.targetId,
            quantity: Number(s.quantity),
            serviceScope: s.serviceScope || 'All',
            note: s.note || null,
            isActive: true,
          })),
        packagings: bomForm.packagings
          .filter((p) => p.ingredientId && Number(p.quantity) > 0)
          .map((p) => {
            const { variantSizeKey, menuItemOptionId } = decodeVariantTarget(
              p.variantTarget ?? encodeVariantTarget(p.variantSizeKey, p.menuItemOptionId),
            )
            return {
              ingredientId: p.ingredientId,
              quantity: Number(p.quantity),
              applyOnTakeAwayOnly: Boolean(p.applyOnTakeAwayOnly),
              isChargeable: Boolean(p.isChargeable),
              customerPriceOverride: p.customerPriceOverride ?? null,
              note: p.note || null,
              isActive: true,
              variantSizeKey,
              menuItemOptionId,
            }
          }),
      }

      await apiRequest(`/admin/cost-control/items/${activeRow.menuItemId}/bom`, {
        method: 'PUT',
        token: session.token,
        body: payload,
      })

      setNotice(`شناسنامه بهای تمام‌شده «${activeRow.persianName}» با موفقیت ذخیره شد.`)
      setActiveRow(null)
      setBomForm(null)
      await loadBoard()
    } catch (err) {
      setBomError(getReadableError(err))
    } finally {
      setBomSaving(false)
    }
  }

  // Row mutators
  const addRecipeRow = () => {
    const first = board?.ingredientOptions?.[0]
    setBomForm((prev) => ({
      ...prev,
      recipes: [
        ...prev.recipes,
        {
          _key: `r-new-${Date.now()}-${Math.random()}`,
          ingredientId: first?.id ?? '',
          quantity: 1,
          serviceScope: 'All',
          preparationNote: '',
          showToCustomer: true,
        },
      ],
    }))
    scrollNewRowIntoView('recipes')
  }

  const addSideRow = () => {
    // Prefer hidden menu items first for quick UX (e.g. side cookie / water)
    const hiddenFirst = (board?.menuItemOptions ?? []).find(
      (m) => m.isHiddenInPublicMenu && m.id !== activeRow?.menuItemId,
    )
    const fallbackMenu = (board?.menuItemOptions ?? []).find((m) => m.id !== activeRow?.menuItemId)
    const defaultTarget = hiddenFirst ?? fallbackMenu
    setBomForm((prev) => ({
      ...prev,
      sides: [
        ...prev.sides,
        {
          _key: `s-new-${Date.now()}-${Math.random()}`,
          targetType: defaultTarget ? 'menuItem' : 'ingredient',
          targetId: defaultTarget?.id ?? board?.ingredientOptions?.[0]?.id ?? '',
          quantity: 1,
          serviceScope: 'All',
          note: '',
          isActive: true,
        },
      ],
    }))
    scrollNewRowIntoView('sides')
  }

  const addPackagingRow = () => {
    const first = board?.packagingOptions?.[0]
    setBomForm((prev) => ({
      ...prev,
      packagings: [
        ...prev.packagings,
        {
          _key: `p-new-${Date.now()}-${Math.random()}`,
          ingredientId: first?.id ?? '',
          variantTarget: previewVariantTarget || '',
          quantity: 1,
          applyOnTakeAwayOnly: true,
          isChargeable: true,
          customerPriceOverride: null,
          note: '',
          isActive: true,
        },
      ],
    }))
    scrollNewRowIntoView('packagings')
  }

  if (!session || !canView) {
    return (
      <div className="panel" style={{ padding: '1.5rem' }}>
        <p style={{ margin: 0 }}>برای مشاهده‌ی کاست کنترل دسترسی ندارید.</p>
      </div>
    )
  }

  const coveragePct =
    board && board.totalItems > 0
      ? Math.round((board.profiledItemsCount * 100) / board.totalItems)
      : 0

  return (
    <div className="cc-page">
      {/* Header */}
      <div className="cc-header">
        <div className="cc-title-block">
          <h1>کاست کنترل و شناسنامه بهای تمام‌شده واقعی</h1>
          <p>
            محاسبه دقیق سود واقعی هر محصول در سالن و بیرون‌بر (مواد اولیه + اقلام همراه مانند کوکی و آب + بسته‌بندی) با تاثیر مستقیم در حسابداری
          </p>
        </div>
        <div className="cc-header-actions">
          <label className="cc-target-box" title="حاشیه سود هدف برای محاسبه قیمت فروش پیشنهادی">
            <span>حاشیه سود هدف:</span>
            <input
              type="number"
              min={15}
              max={90}
              value={targetMargin}
              onChange={(e) => setTargetMargin(Number(e.target.value || 65))}
            />
            <span>٪</span>
          </label>
          <button type="button" className="cc-btn" onClick={loadBoard} disabled={loading}>
            {loading ? 'در حال بروزرسانی...' : 'بروزرسانی'}
          </button>
        </div>
      </div>

      {error ? <div className="cc-banner cc-banner--error">{error}</div> : null}
      {notice ? (
        <div className="cc-banner cc-banner--ok" onClick={() => setNotice('')} role="status">
          {notice}
        </div>
      ) : null}

      {/* KPI Cards */}
      {board ? (
        <div className="cc-kpi-grid">
          <div className="cc-kpi-card">
            <span className="cc-kpi-label">میانگین حاشیه سود سالن</span>
            <span className={`cc-kpi-value cc-kpi-value--${marginTone(board.avgDineInMarginPercent)}`}>
              {board.avgDineInMarginPercent}٪
            </span>
            <span className="cc-kpi-sub">محصولات فعال منو با شناسنامه هزینه</span>
          </div>

          <div className="cc-kpi-card">
            <span className="cc-kpi-label">میانگین حاشیه سود بیرون‌بر</span>
            <span className={`cc-kpi-value cc-kpi-value--${marginTone(board.avgTakeAwayMarginPercent)}`}>
              {board.avgTakeAwayMarginPercent}٪
            </span>
            <span className="cc-kpi-sub">با احتساب بسته‌بندی و اقلام بیرون‌بر</span>
          </div>

          <div
            className={`cc-kpi-card cc-kpi-card--clickable ${statusFilter === 'lowMargin' ? 'cc-kpi-card--active' : ''}`}
            onClick={() => setStatusFilter((prev) => (prev === 'lowMargin' ? 'all' : 'lowMargin'))}
            role="button"
            tabIndex={0}
            onKeyDown={(e) => {
              if (e.key === 'Enter' || e.key === ' ') {
                setStatusFilter((prev) => (prev === 'lowMargin' ? 'all' : 'lowMargin'))
              }
            }}
          >
            <span className="cc-kpi-label">محصولات پرریسک (سود زیر ۴۰٪)</span>
            <span className={`cc-kpi-value ${board.lowMarginItemsCount > 0 ? 'cc-kpi-value--bad' : 'cc-kpi-value--ok'}`}>
              {formatNum(board.lowMarginItemsCount)} محصول
            </span>
            <span className="cc-kpi-sub">برای فیلتر کردن کلیک کنید</span>
          </div>

          <div className="cc-kpi-card">
            <span className="cc-kpi-label">پوشش شناسنامه هزینه</span>
            <span className="cc-kpi-value">
              {formatNum(board.profiledItemsCount)} / {formatNum(board.totalItems)}
            </span>
            <div className="cc-progress-bar">
              <div className="cc-progress-fill" style={{ width: `${coveragePct}%` }} />
            </div>
          </div>
        </div>
      ) : null}

      {/* Filters */}
      <div className="cc-filters">
        <div className="cc-filters-left">
          <input
            type="search"
            className="cc-search"
            placeholder="جستجوی محصول یا دسته‌بندی..."
            value={search}
            onChange={(e) => setSearch(e.target.value)}
          />
          <select
            className="cc-select"
            value={categoryId}
            onChange={(e) => setCategoryId(e.target.value)}
          >
            <option value="all">همه دسته‌بندی‌ها</option>
            {categories.map((cat) => (
              <option key={cat.id} value={cat.id}>
                {cat.name}
              </option>
            ))}
          </select>
        </div>

        <div className="cc-pills">
          {[
            { key: 'all', label: 'همه' },
            { key: 'lowMargin', label: 'سود زیر ۴۰٪' },
            { key: 'missing', label: 'بدون شناسنامه' },
            { key: 'hidden', label: 'آیتم‌های مخفی منو' },
          ].map((pill) => (
            <button
              key={pill.key}
              type="button"
              className={`cc-pill ${statusFilter === pill.key ? 'cc-pill--active' : ''}`}
              onClick={() => setStatusFilter(pill.key)}
            >
              {pill.label}
            </button>
          ))}
        </div>
      </div>

      {/* Products Cost Table */}
      <div className="cc-table-card">
        <div className="cc-table-scroll">
          {loading && !board ? (
            <div className="cc-empty">در حال محاسبه شناسنامه بهای تمام‌شده محصولات...</div>
          ) : filteredItems.length === 0 ? (
            <div className="cc-empty">محصولی با این فیلتر پیدا نشد.</div>
          ) : (
            <table className="cc-table">
              <thead>
                <tr>
                  <th>محصول و اجزا</th>
                  <th>قیمت فروش</th>
                  <th>بهای تمام‌شده سالن</th>
                  <th>سود واقعی سالن</th>
                  <th>بهای تمام‌شده بیرون‌بر</th>
                  <th>سود واقعی بیرون‌بر</th>
                  <th>قیمت پیشنهادی ({targetMargin}٪)</th>
                  <th>عملیات</th>
                </tr>
              </thead>
              <tbody>
                {filteredItems.map((row) => {
                  const suggested = computeSuggestedPrice(row.takeAwayTotalCost, targetMargin)
                  const isUnderPriced = suggested > 0 && row.sellingPrice > 0 && row.sellingPrice < suggested
                  return (
                    <tr key={row.menuItemId}>
                      <td>
                        <div className="cc-item-cell">
                          <div className="cc-item-title-row">
                            <span className="cc-item-name">{row.persianName}</span>
                            {!row.showInPublicMenu ? (
                              <span className="cc-chip cc-chip--hidden">مخفی در منو</span>
                            ) : null}
                            {!row.hasCostProfile ? (
                              <span className="cc-chip cc-chip--missing">بدون شناسنامه</span>
                            ) : null}
                          </div>
                          <div className="cc-item-meta">
                            <span>{row.categoryName}</span>
                            {row.recipeCount > 0 ? <span className="cc-chip">رسپی: {row.recipeCount}</span> : null}
                            {row.sideCount > 0 ? <span className="cc-chip">همراه: {row.sideCount}</span> : null}
                            {row.packagingCount > 0 ? <span className="cc-chip">بسته‌بندی: {row.packagingCount}</span> : null}
                          </div>
                        </div>
                      </td>

                      <td>
                        <span className="cc-num">{formatNum(row.sellingPrice)}</span>
                        <span className="cc-sub-num">تومان</span>
                      </td>

                      <td>
                        <span className="cc-num">{formatNum(row.dineInTotalCost)}</span>
                        <span className="cc-sub-num">
                          مواد {formatNum(row.dineInRecipeCost)}
                          {row.dineInSideCost > 0 ? ` + همراه ${formatNum(row.dineInSideCost)}` : ''}
                          {row.dineInPackagingCost > 0 ? ` + بسته ${formatNum(row.dineInPackagingCost)}` : ''}
                        </span>
                      </td>

                      <td>
                        <div className="cc-margin-cell">
                          <span className={`cc-margin-badge cc-margin-badge--${marginTone(row.dineInMarginPercent)}`}>
                            {row.dineInMarginPercent}٪
                          </span>
                          <span className="cc-sub-num">{formatToman(row.dineInProfit)}</span>
                        </div>
                      </td>

                      <td>
                        <span className="cc-num">{formatNum(row.takeAwayTotalCost)}</span>
                        <span className="cc-sub-num">
                          مواد {formatNum(row.takeAwayRecipeCost)}
                          {row.takeAwaySideCost > 0 ? ` + همراه ${formatNum(row.takeAwaySideCost)}` : ''}
                          {row.takeAwayPackagingCost > 0 ? ` + بسته ${formatNum(row.takeAwayPackagingCost)}` : ''}
                        </span>
                      </td>

                      <td>
                        <div className="cc-margin-cell">
                          <span className={`cc-margin-badge cc-margin-badge--${marginTone(row.takeAwayMarginPercent)}`}>
                            {row.takeAwayMarginPercent}٪
                          </span>
                          <span className="cc-sub-num">{formatToman(row.takeAwayProfit)}</span>
                        </div>
                      </td>

                      <td>
                        {suggested > 0 ? (
                          <div>
                            <span className="cc-num">{formatNum(suggested)}</span>
                            <span className="cc-sub-num">
                              {isUnderPriced ? (
                                <span className="cc-suggested-under">
                                  +{formatNum(suggested - row.sellingPrice)} کمبود قیمت
                                </span>
                              ) : (
                                'مناسب هدف'
                              )}
                            </span>
                          </div>
                        ) : (
                          <span className="cc-sub-num">—</span>
                        )}
                      </td>

                      <td>
                        <button
                          type="button"
                          className="cc-btn cc-btn-sm"
                          onClick={() => openBomModal(row)}
                        >
                          {canEdit ? 'ویرایش شناسنامه' : 'مشاهده'}
                        </button>
                      </td>
                    </tr>
                  )
                })}
              </tbody>
            </table>
          )}
        </div>
      </div>

      {/* Visual BOM Editor Modal (Portaled to document.body for 100% reliable viewport scrolling) */}
      {activeRow && typeof document !== 'undefined'
        ? createPortal(
            <div
              className="cc-modal-backdrop"
              onClick={(e) => {
                if (e.target === e.currentTarget) closeBomModal()
              }}
            >
              <div className="cc-modal" role="dialog" aria-modal="true" onClick={(e) => e.stopPropagation()}>
                <div className="cc-modal-header">
                  <h2>
                    <span>شناسنامه بهای تمام‌شده: {activeRow.persianName}</span>
                    {!activeRow.showInPublicMenu ? (
                      <span className="cc-chip cc-chip--hidden">آیتم مخفی منو</span>
                    ) : null}
                  </h2>
                  <button type="button" className="cc-btn cc-btn-sm" onClick={closeBomModal}>
                    بستن
                  </button>
                </div>

                <div className="cc-modal-body" ref={modalBodyRef}>
              {bomError ? <div className="cc-banner cc-banner--error">{bomError}</div> : null}

              {bomLoading || !bomForm ? (
                <div className="cc-empty">در حال بارگذاری اجزای محصول...</div>
              ) : (
                <>
                  {/* Variant / Option Preview Bar (when product has sizes or options like 180ml vs 220ml) */}
                  {(bomForm.availableVariants?.length ?? 0) > 0 ? (
                    <div className="cc-variant-preview-bar">
                      <strong>محاسبه زنده برای:</strong>
                      {bomForm.availableVariants.map((v) => {
                        const val = encodeVariantTarget(v.variantSizeKey, v.menuItemOptionId)
                        return (
                          <button
                            key={val}
                            type="button"
                            className={`cc-pill ${previewVariantTarget === val ? 'cc-pill--active' : ''}`}
                            onClick={() => setPreviewVariantTarget(val)}
                          >
                            {v.label}
                          </button>
                        )
                      })}
                      <button
                        type="button"
                        className={`cc-pill ${previewVariantTarget === '' ? 'cc-pill--active' : ''}`}
                        onClick={() => setPreviewVariantTarget('')}
                      >
                        همه اقلام
                      </button>
                    </div>
                  ) : null}

                  {/* Dual Live Cost & Profit Preview */}
                  {liveSummary ? (
                    <div className="cc-live-grid">
                      <div className="cc-live-card">
                        <div className="cc-live-card-top">
                          <span className="cc-live-card-title">فروش سالن (Dine-In)</span>
                          <span className={`cc-margin-badge cc-margin-badge--${marginTone(liveSummary.dineInMargin)}`}>
                            حاشیه سود: {liveSummary.dineInMargin}٪
                          </span>
                        </div>
                        <div className="cc-live-breakdown">
                          <span>مواد اولیه: {formatNum(liveSummary.dineInRecipe)}</span>
                          <span>• اقلام همراه: {formatNum(liveSummary.dineInSide)}</span>
                          <span>• بسته‌بندی: {formatNum(liveSummary.dineInPack)}</span>
                        </div>
                        <div className="cc-live-totals">
                          <span>بهای تمام‌شده: <strong>{formatToman(liveSummary.dineInTotal)}</strong></span>
                          <span>سود خالص: <strong>{formatToman(liveSummary.dineInProfit)}</strong></span>
                        </div>
                      </div>

                      <div className="cc-live-card">
                        <div className="cc-live-card-top">
                          <span className="cc-live-card-title">فروش بیرون‌بر (Take-Away)</span>
                          <span className={`cc-margin-badge cc-margin-badge--${marginTone(liveSummary.takeAwayMargin)}`}>
                            حاشیه سود: {liveSummary.takeAwayMargin}٪
                          </span>
                        </div>
                        <div className="cc-live-breakdown">
                          <span>مواد اولیه: {formatNum(liveSummary.takeAwayRecipe)}</span>
                          <span>• اقلام همراه: {formatNum(liveSummary.takeAwaySide)}</span>
                          <span>• بسته‌بندی: {formatNum(liveSummary.takeAwayPack)}</span>
                        </div>
                        <div className="cc-live-totals">
                          <span>بهای تمام‌شده: <strong>{formatToman(liveSummary.takeAwayTotal)}</strong></span>
                          <span>سود خالص: <strong>{formatToman(liveSummary.takeAwayProfit)}</strong></span>
                        </div>
                      </div>
                    </div>
                  ) : null}

                  {/* Price Inputs */}
                  <div className="cc-price-row">
                    <div className="cc-field">
                      <label>
                        <span>قیمت فروش فعلی (تومان)</span>
                        {canEdit && liveSummary?.suggestedPrice > 0 && liveSummary.suggestedPrice !== Number(bomForm.sellingPrice) ? (
                          <button
                            type="button"
                            className="cc-apply-hint"
                            onClick={() =>
                              setBomForm((prev) => ({ ...prev, sellingPrice: liveSummary.suggestedPrice }))
                            }
                          >
                            اعمال پیشنهادی ({formatNum(liveSummary.suggestedPrice)})
                          </button>
                        ) : null}
                      </label>
                      <input
                        type="number"
                        min={0}
                        step={1000}
                        disabled={!canEdit}
                        value={bomForm.sellingPrice}
                        onChange={(e) =>
                          setBomForm((prev) => ({ ...prev, sellingPrice: e.target.value }))
                        }
                      />
                    </div>

                    <div className="cc-field">
                      <label>
                        <span>قیمت خرید آماده (تومان — فقط برای محصولات بدون رسپی)</span>
                      </label>
                      <input
                        type="number"
                        min={0}
                        step={500}
                        disabled={!canEdit}
                        placeholder="مثلاً برای آب معدنی یا کیک خریداری‌شده"
                        value={bomForm.purchasePrice}
                        onChange={(e) =>
                          setBomForm((prev) => ({ ...prev, purchasePrice: e.target.value }))
                        }
                      />
                    </div>
                  </div>

                  {/* Section 1: Recipes */}
                  <div className="cc-bom-section" data-bom-section="recipes">
                    <div className="cc-bom-section-head">
                      <div className="cc-bom-section-title">
                        <strong>۱. مواد اولیه و رسپی</strong>
                        <span>دانه قهوه، شیر، سیروپ و سایر مواد اولیه مصرفی</span>
                      </div>
                      {canEdit ? (
                        <button type="button" className="cc-btn cc-btn-sm" onClick={addRecipeRow}>
                          + افزودن ماده اولیه
                        </button>
                      ) : null}
                    </div>
                    <div className="cc-bom-rows">
                      {bomForm.recipes.length === 0 ? (
                        <div className="cc-bom-empty">
                          ماده اولیه‌ای ثبت نشده است (در صورت ثبت «قیمت خرید آماده»، از آن استفاده می‌شود).
                        </div>
                      ) : (
                        bomForm.recipes.map((line) => {
                          const opt = ingredientMap.get(line.ingredientId)
                          const lineCost = (opt?.unitCost ?? 0) * Number(line.quantity || 0)
                          return (
                            <div key={line._key} className="cc-bom-row">
                              <select
                                disabled={!canEdit}
                                value={line.ingredientId}
                                onChange={(e) =>
                                  setBomForm((prev) => ({
                                    ...prev,
                                    recipes: prev.recipes.map((r) =>
                                      r._key === line._key ? { ...r, ingredientId: e.target.value } : r,
                                    ),
                                  }))
                                }
                              >
                                <option value="">انتخاب ماده اولیه...</option>
                                {(board?.ingredientOptions ?? []).map((ing) => (
                                  <option key={ing.id} value={ing.id}>
                                    {ing.name} ({ing.unit} — {formatNum(ing.unitCost)} ت)
                                  </option>
                                ))}
                              </select>

                              <input
                                type="number"
                                min={0}
                                step="any"
                                disabled={!canEdit}
                                value={line.quantity}
                                onChange={(e) =>
                                  setBomForm((prev) => ({
                                    ...prev,
                                    recipes: prev.recipes.map((r) =>
                                      r._key === line._key ? { ...r, quantity: e.target.value } : r,
                                    ),
                                  }))
                                }
                                title="مقدار مصرفی"
                              />

                              <select
                                disabled={!canEdit}
                                value={line.serviceScope}
                                onChange={(e) =>
                                  setBomForm((prev) => ({
                                    ...prev,
                                    recipes: prev.recipes.map((r) =>
                                      r._key === line._key ? { ...r, serviceScope: e.target.value } : r,
                                    ),
                                  }))
                                }
                              >
                                {SCOPE_OPTIONS.map((sc) => (
                                  <option key={sc.value} value={sc.value}>
                                    {sc.label}
                                  </option>
                                ))}
                              </select>

                              <span className="cc-line-cost">{formatToman(lineCost)}</span>

                              {canEdit ? (
                                <button
                                  type="button"
                                  className="cc-btn cc-btn-danger-ghost"
                                  title="حذف ردیف"
                                  onClick={() =>
                                    setBomForm((prev) => ({
                                      ...prev,
                                      recipes: prev.recipes.filter((r) => r._key !== line._key),
                                    }))
                                  }
                                >
                                  ✕
                                </button>
                              ) : <span />}
                            </div>
                          )
                        })
                      )}
                    </div>
                  </div>

                  {/* Section 2: Side / Accompanying Items */}
                  <div className="cc-bom-section" data-bom-section="sides">
                    <div className="cc-bom-section-head">
                      <div className="cc-bom-section-title">
                        <strong>۲. اقلام همراه و ساید (کوکی، آب معدنی، دستمال و ...)</strong>
                        <span>می‌توانید آیتم‌های مخفی منو (مثل کوکی ساید) یا مواد اولیه را به عنوان قلم همراه وصل کنید</span>
                      </div>
                      {canEdit ? (
                        <button type="button" className="cc-btn cc-btn-sm" onClick={addSideRow}>
                          + افزودن قلم همراه
                        </button>
                      ) : null}
                    </div>
                    <div className="cc-bom-rows">
                      {bomForm.sides.length === 0 ? (
                        <div className="cc-bom-empty">
                          قلم همراهی تعریف نشده است. مثلاً برای اسپرسو می‌توانید کوکی ساید و آب معدنی اضافه کنید.
                        </div>
                      ) : (
                        bomForm.sides.map((line) => {
                          const isMenu = line.targetType === 'menuItem'
                          const unitCost = isMenu
                            ? (menuItemMap.get(line.targetId)?.unitCost ?? 0)
                            : (ingredientMap.get(line.targetId)?.unitCost ?? 0)
                          const lineCost = unitCost * Number(line.quantity || 0)

                          return (
                            <div key={line._key} className="cc-bom-row cc-bom-row--side">
                              <select
                                disabled={!canEdit}
                                value={line.targetType}
                                onChange={(e) => {
                                  const nextType = e.target.value
                                  const nextFirst =
                                    nextType === 'menuItem'
                                      ? (board?.menuItemOptions ?? []).find((m) => m.id !== activeRow.menuItemId)?.id ?? ''
                                      : board?.ingredientOptions?.[0]?.id ?? ''
                                  setBomForm((prev) => ({
                                    ...prev,
                                    sides: prev.sides.map((s) =>
                                      s._key === line._key
                                        ? { ...s, targetType: nextType, targetId: nextFirst }
                                        : s,
                                    ),
                                  }))
                                }}
                              >
                                <option value="menuItem">آیتم منو / مخفی</option>
                                <option value="ingredient">ماده اولیه</option>
                              </select>

                              <select
                                disabled={!canEdit}
                                value={line.targetId}
                                onChange={(e) =>
                                  setBomForm((prev) => ({
                                    ...prev,
                                    sides: prev.sides.map((s) =>
                                      s._key === line._key ? { ...s, targetId: e.target.value } : s,
                                    ),
                                  }))
                                }
                              >
                                <option value="">انتخاب کنید...</option>
                                {isMenu
                                  ? (board?.menuItemOptions ?? [])
                                      .filter((m) => m.id !== activeRow.menuItemId)
                                      .map((m) => (
                                        <option key={m.id} value={m.id}>
                                          {m.name}
                                          {m.isHiddenInPublicMenu ? ' (مخفی در منو)' : ''} — {formatNum(m.unitCost)} ت
                                        </option>
                                      ))
                                  : (board?.ingredientOptions ?? []).map((ing) => (
                                      <option key={ing.id} value={ing.id}>
                                        {ing.name} ({ing.unit} — {formatNum(ing.unitCost)} ت)
                                      </option>
                                    ))}
                              </select>

                              <input
                                type="number"
                                min={0}
                                step="any"
                                disabled={!canEdit}
                                value={line.quantity}
                                onChange={(e) =>
                                  setBomForm((prev) => ({
                                    ...prev,
                                    sides: prev.sides.map((s) =>
                                      s._key === line._key ? { ...s, quantity: e.target.value } : s,
                                    ),
                                  }))
                                }
                              />

                              <select
                                disabled={!canEdit}
                                value={line.serviceScope}
                                onChange={(e) =>
                                  setBomForm((prev) => ({
                                    ...prev,
                                    sides: prev.sides.map((s) =>
                                      s._key === line._key ? { ...s, serviceScope: e.target.value } : s,
                                    ),
                                  }))
                                }
                              >
                                {SCOPE_OPTIONS.map((sc) => (
                                  <option key={sc.value} value={sc.value}>
                                    {sc.label}
                                  </option>
                                ))}
                              </select>

                              <span className="cc-line-cost">{formatToman(lineCost)}</span>

                              {canEdit ? (
                                <button
                                  type="button"
                                  className="cc-btn cc-btn-danger-ghost"
                                  title="حذف ردیف"
                                  onClick={() =>
                                    setBomForm((prev) => ({
                                      ...prev,
                                      sides: prev.sides.filter((s) => s._key !== line._key),
                                    }))
                                  }
                                >
                                  ✕
                                </button>
                              ) : <span />}
                            </div>
                          )
                        })
                      )}
                    </div>
                  </div>

                  {/* Section 3: Product-Level Packagings */}
                  <div className="cc-bom-section" data-bom-section="packagings">
                    <div className="cc-bom-section-head">
                      <div className="cc-bom-section-title">
                        <strong>۳. بسته‌بندی اختصاصی محصول (لیوان، درب، جعبه کیک و ...)</strong>
                        <span>به‌صورت خودکار با سیستم بسته‌بندی هوشمند و حسابداری همگام است</span>
                      </div>
                      {canEdit ? (
                        <button type="button" className="cc-btn cc-btn-sm" onClick={addPackagingRow}>
                          + افزودن بسته‌بندی
                        </button>
                      ) : null}
                    </div>
                    <div className="cc-bom-rows">
                      {bomForm.packagings.length === 0 ? (
                        <div className="cc-bom-empty">
                          بسته‌بندی اختصاصی برای این محصول تعریف نشده است.
                        </div>
                      ) : (
                        bomForm.packagings.map((line) => {
                          const opt = packagingMap.get(line.ingredientId)
                          const lineCost = (opt?.unitCost ?? 0) * Number(line.quantity || 0)
                          const hasVariants = (bomForm.availableVariants?.length ?? 0) > 0
                          return (
                            <div
                              key={line._key}
                              className={`cc-bom-row ${hasVariants ? 'cc-bom-row--pack-variant' : 'cc-bom-row--pack'}`}
                            >
                              <select
                                disabled={!canEdit}
                                value={line.ingredientId}
                                onChange={(e) =>
                                  setBomForm((prev) => ({
                                    ...prev,
                                    packagings: prev.packagings.map((p) =>
                                      p._key === line._key ? { ...p, ingredientId: e.target.value } : p,
                                    ),
                                  }))
                                }
                              >
                                <option value="">انتخاب قلم بسته‌بندی...</option>
                                {(board?.packagingOptions ?? []).map((pkg) => (
                                  <option key={pkg.id} value={pkg.id}>
                                    {pkg.name} ({pkg.unit} — {formatNum(pkg.unitCost)} ت)
                                  </option>
                                ))}
                              </select>

                              {hasVariants ? (
                                <select
                                  disabled={!canEdit}
                                  title="اعمال روی سایز یا آپشن خاص (مثلاً ۱۸۰ در برابر ۲۲۰ میلی‌لیتر)"
                                  value={line.variantTarget ?? ''}
                                  onChange={(e) =>
                                    setBomForm((prev) => ({
                                      ...prev,
                                      packagings: prev.packagings.map((p) =>
                                        p._key === line._key ? { ...p, variantTarget: e.target.value } : p,
                                      ),
                                    }))
                                  }
                                >
                                  <option value="">همه سایزها / حالت‌ها</option>
                                  {bomForm.availableVariants.map((v) => {
                                    const val = encodeVariantTarget(v.variantSizeKey, v.menuItemOptionId)
                                    return (
                                      <option key={val} value={val}>
                                        {v.label}
                                      </option>
                                    )
                                  })}
                                </select>
                              ) : null}

                              <input
                                type="number"
                                min={0}
                                step="any"
                                disabled={!canEdit}
                                value={line.quantity}
                                onChange={(e) =>
                                  setBomForm((prev) => ({
                                    ...prev,
                                    packagings: prev.packagings.map((p) =>
                                      p._key === line._key ? { ...p, quantity: e.target.value } : p,
                                    ),
                                  }))
                                }
                              />

                              <label className="cc-toggle-inline">
                                <input
                                  type="checkbox"
                                  disabled={!canEdit}
                                  checked={Boolean(line.applyOnTakeAwayOnly)}
                                  onChange={(e) =>
                                    setBomForm((prev) => ({
                                      ...prev,
                                      packagings: prev.packagings.map((p) =>
                                        p._key === line._key
                                          ? { ...p, applyOnTakeAwayOnly: e.target.checked }
                                          : p,
                                      ),
                                    }))
                                  }
                                />
                                <span>فقط بیرون‌بر</span>
                              </label>

                              <label className="cc-toggle-inline">
                                <input
                                  type="checkbox"
                                  disabled={!canEdit}
                                  checked={Boolean(line.isChargeable)}
                                  onChange={(e) =>
                                    setBomForm((prev) => ({
                                      ...prev,
                                      packagings: prev.packagings.map((p) =>
                                        p._key === line._key
                                          ? { ...p, isChargeable: e.target.checked }
                                          : p,
                                      ),
                                    }))
                                  }
                                />
                                <span>هزینه مشتری</span>
                              </label>

                              <span className="cc-line-cost">{formatToman(lineCost)}</span>

                              {canEdit ? (
                                <button
                                  type="button"
                                  className="cc-btn cc-btn-danger-ghost"
                                  title="حذف ردیف"
                                  onClick={() =>
                                    setBomForm((prev) => ({
                                      ...prev,
                                      packagings: prev.packagings.filter((p) => p._key !== line._key),
                                    }))
                                  }
                                >
                                  ✕
                                </button>
                              ) : <span />}
                            </div>
                          )
                        })
                      )}
                    </div>
                  </div>
                </>
              )}
            </div>

            <div className="cc-modal-footer">
              <button type="button" className="cc-btn" onClick={closeBomModal} disabled={bomSaving}>
                انصراف
              </button>
              {canEdit ? (
                <button
                  type="button"
                  className="cc-btn cc-btn-primary"
                  onClick={handleSaveBom}
                  disabled={bomSaving || bomLoading || !bomForm}
                >
                  {bomSaving ? 'در حال ذخیره...' : 'ذخیره شناسنامه و اعمال در حسابداری'}
                </button>
              ) : null}
            </div>
          </div>
        </div>,
            document.body,
          )
        : null}
    </div>
  )
}
