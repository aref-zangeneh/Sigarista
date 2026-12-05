import { useCallback, useEffect, useMemo, useState } from 'react'
import { ShamsiDatePicker } from '../components/ShamsiDatePicker.jsx'
import { useAdmin } from '../context/AdminContext'
import { apiRequest, getReadableError } from '../utils/adminApi'
import { toPersianNumber } from '../utils/adminFormatters'
import { hasPermission, PERMISSIONS } from '../utils/adminPermissions'
import { toEnglishDigits as normalizeAsciiDigits } from '../utils/persianDigits'
import { gregorianIsoToShamsiLabel } from '../utils/shamsiDate'
import {
  addDaysToIsoDate,
  computeExpiryMeta,
  computeMarginPercent,
  filterQuickStockItems,
  isoTimestampToDateInput,
  toIsoDateOnly,
} from '../utils/quickStockHelpers.js'
import './MenuQuickStockPage.css'
import './MenuSectionMinimal.css'

const EXPIRY_PRESETS = [
  { days: 0, label: 'امروز' },
  { days: 1, label: '+۱ روز' },
  { days: 2, label: '+۲ روز' },
  { days: 3, label: '+۳ روز' },
  { days: 7, label: '+۷ روز' },
]

function parseNumber(raw) {
  const clean = normalizeAsciiDigits(String(raw ?? '')).replace(/[,٬،\s]/g, '').trim()
  if (!clean) return null
  const num = Number(clean)
  return Number.isFinite(num) ? num : null
}

function parseOptionalMoney(raw) {
  const clean = normalizeAsciiDigits(String(raw ?? '')).replace(/[,٬\s]/g, '').trim()
  if (!clean) return null
  const num = Number(clean)
  return Number.isFinite(num) && num >= 0 ? num : null
}

function parseQty(raw) {
  const clean = normalizeAsciiDigits(String(raw ?? '')).replace(/[,٬\s]/g, '').trim()
  if (!clean) return 0
  const num = Number(clean)
  return Number.isFinite(num) && num >= 0 ? num : 0
}

function buildDraftForItem(item) {
  return {
    price: item.price > 0 ? String(Math.round(item.price)) : '',
    specialOfferPrice: item.specialOfferPrice != null ? String(Math.round(item.specialOfferPrice)) : '',
    purchasePrice: item.purchasePrice != null ? String(Math.round(item.purchasePrice)) : '',
    smallPrice: item.smallPrice != null ? String(Math.round(item.smallPrice)) : '',
    smallSpecialOfferPrice:
      item.smallSpecialOfferPrice != null ? String(Math.round(item.smallSpecialOfferPrice)) : '',
    mediumPrice: item.mediumPrice != null ? String(Math.round(item.mediumPrice)) : '',
    mediumSpecialOfferPrice:
      item.mediumSpecialOfferPrice != null ? String(Math.round(item.mediumSpecialOfferPrice)) : '',
    largePrice: item.largePrice != null ? String(Math.round(item.largePrice)) : '',
    largeSpecialOfferPrice:
      item.largeSpecialOfferPrice != null ? String(Math.round(item.largeSpecialOfferPrice)) : '',
    currentQuantity: item.hasStockRecord ? String(item.currentQuantity ?? 0) : '',
    minAlertQuantity: item.hasStockRecord ? String(item.minAlertQuantity ?? 0) : '0',
    isActive: Boolean(item.isActive),
    isOrderable: Boolean(item.isOrderable),
  }
}

function buildLotDraft(lot) {
  return {
    quantity: String(lot.remainingQuantity ?? 0),
    expiresAt: isoTimestampToDateInput(lot.expiresAt),
    receivedAt: isoTimestampToDateInput(lot.receivedAt),
    batchLabel: lot.batchLabel ?? '',
  }
}

function emptyNewLotForm() {
  return {
    quantity: '1',
    expiresAt: addDaysToIsoDate(2),
    receivedAt: toIsoDateOnly(new Date()),
    batchLabel: '',
  }
}

export function MenuQuickStockPage() {
  const { session, setError, setMessage } = useAdmin()
  const [board, setBoard] = useState(null)
  const [loading, setLoading] = useState(true)
  const [search, setSearch] = useState('')
  const [categoryId, setCategoryId] = useState('')
  const [statusFilter, setStatusFilter] = useState('all')
  const [sortBy, setSortBy] = useState('default')

  const [drafts, setDrafts] = useState({})
  const [dirtyRows, setDirtyRows] = useState({})
  const [savingRows, setSavingRows] = useState({})
  const [savedFlash, setSavedFlash] = useState({})

  const [expandedLotsId, setExpandedLotsId] = useState(null)
  const [expandedSizesId, setExpandedSizesId] = useState(null)
  const [newLotForms, setNewLotForms] = useState({})
  const [lotEditDrafts, setLotEditDrafts] = useState({})
  const [lotBusyKey, setLotBusyKey] = useState('')
  const [orderListBusyId, setOrderListBusyId] = useState('')
  const [orderListFlashed, setOrderListFlashed] = useState({})
  const [wasteModalItem, setWasteModalItem] = useState(null)
  const [wasteForm, setWasteForm] = useState({
    quantity: '1',
    lotId: '',
    unitCost: '',
    reason: 'انقضای تاریخ مصرف / خرابی',
    saveUnitCostToItem: false,
  })
  const [wasteBusy, setWasteBusy] = useState(false)
  const [wasteModalError, setWasteModalError] = useState('')

  const canUpdate = hasPermission(session, PERMISSIONS['menu-items'].update)
  const canAddToOrderList = hasPermission(session, PERMISSIONS['order-list']?.create)

  const handleSendToOrderList = async (item) => {
    if (!session?.token || !canAddToOrderList) return
    setOrderListBusyId(item.id)
    setError('')
    try {
      const minAlert = Number(item.minAlertQuantity) || 0
      const currentQty = Number(item.currentQuantity) || 0
      const suggestedQty = minAlert > 0 ? Math.max(1, Math.ceil(minAlert - currentQty)) : 1
      await apiRequest('/admin/supplier-order-list', {
        method: 'POST',
        token: session.token,
        body: {
          menuItemId: item.id,
          itemName: item.persianName,
          categoryName: item.categoryName,
          quantity: suggestedQty,
          unit: 'عدد',
          mergeIfPending: true,
        },
      })
      setOrderListFlashed((prev) => ({ ...prev, [item.id]: true }))
      setMessage(`«${item.persianName}» به لیست سفارش تأمین‌کننده ارسال شد.`)
      setTimeout(() => {
        setOrderListFlashed((prev) => ({ ...prev, [item.id]: false }))
      }, 2500)
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setOrderListBusyId('')
    }
  }

  const syncItemIntoBoard = useCallback((updatedItem) => {
    setBoard((prev) => {
      if (!prev) return prev
      const nextItems = prev.items.map((it) => (it.id === updatedItem.id ? updatedItem : it))

      let tracked = 0
      let outCount = 0
      let lowCount = 0
      let expiredLots = 0
      let soonLots = 0
      let activeLots = 0

      for (const it of nextItems) {
        if (it.hasStockRecord) {
          tracked++
          if (it.currentQuantity <= 0) outCount++
          else if (it.minAlertQuantity > 0 && it.currentQuantity <= it.minAlertQuantity) lowCount++
        }
        const lots = Array.isArray(it.lots) ? it.lots : []
        activeLots += lots.length
        for (const l of lots) {
          if (l.status === 'expired') expiredLots++
          else if (l.status === 'expiring_soon') soonLots++
        }
      }

      return {
        ...prev,
        summary: {
          totalItems: nextItems.length,
          trackedItems: tracked,
          outOfStockCount: outCount,
          lowStockCount: lowCount,
          expiredLotsCount: expiredLots,
          expiringSoonLotsCount: soonLots,
          totalActiveLots: activeLots,
        },
        items: nextItems,
      }
    })

    setDrafts((prev) => ({ ...prev, [updatedItem.id]: buildDraftForItem(updatedItem) }))
    setDirtyRows((prev) => ({ ...prev, [updatedItem.id]: false }))
    setLotEditDrafts((prev) => {
      const next = { ...prev }
      for (const lot of updatedItem.lots ?? []) {
        next[lot.id] = buildLotDraft(lot)
      }
      return next
    })
  }, [])

  const loadBoard = useCallback(async () => {
    if (!session?.token) return
    setLoading(true)
    setError('')
    try {
      const data = await apiRequest('/admin/menu-quick-stock', { token: session.token })
      setBoard(data)
      const initialDrafts = {}
      const initialLotDrafts = {}
      for (const item of data?.items ?? []) {
        initialDrafts[item.id] = buildDraftForItem(item)
        for (const lot of item.lots ?? []) {
          initialLotDrafts[lot.id] = buildLotDraft(lot)
        }
      }
      setDrafts(initialDrafts)
      setDirtyRows({})
      setLotEditDrafts(initialLotDrafts)
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setLoading(false)
    }
  }, [session?.token, setError])

  useEffect(() => {
    loadBoard()
  }, [loadBoard])

  const filteredItems = useMemo(() => {
    const list = filterQuickStockItems(board?.items ?? [], {
      search,
      categoryId,
      statusFilter,
    })
    if (sortBy === 'default') return list

    const sorted = [...list]
    const effectiveQty = (it) => (it.hasStockRecord ? Number(it.currentQuantity ?? 0) : -Infinity)
    const effectivePrice = (it) => Number(it.price ?? it.mediumPrice ?? it.smallPrice ?? 0)
    const expiryTime = (it) => (it.earliestExpiresAt ? new Date(it.earliestExpiresAt).getTime() : Infinity)

    sorted.sort((a, b) => {
      switch (sortBy) {
        case 'stock_desc': {
          const diff = effectiveQty(b) - effectiveQty(a)
          return diff !== 0 ? diff : String(a.persianName || '').localeCompare(String(b.persianName || ''), 'fa')
        }
        case 'stock_asc': {
          const qa = a.hasStockRecord ? Number(a.currentQuantity ?? 0) : Infinity
          const qb = b.hasStockRecord ? Number(b.currentQuantity ?? 0) : Infinity
          const diff = qa - qb
          return diff !== 0 ? diff : String(a.persianName || '').localeCompare(String(b.persianName || ''), 'fa')
        }
        case 'price_desc':
          return effectivePrice(b) - effectivePrice(a)
        case 'price_asc':
          return effectivePrice(a) - effectivePrice(b)
        case 'expiry_asc':
          return expiryTime(a) - expiryTime(b)
        case 'name_asc':
          return String(a.persianName || '').localeCompare(String(b.persianName || ''), 'fa')
        default:
          return 0
      }
    })
    return sorted
  }, [board?.items, search, categoryId, statusFilter, sortBy])

  const toggleHeaderSort = (descKey, ascKey) => {
    setSortBy((current) => (current === descKey ? ascKey : descKey))
  }

  const updateRowDraft = (itemId, patch) => {
    setDrafts((prev) => ({
      ...prev,
      [itemId]: { ...(prev[itemId] ?? {}), ...patch },
    }))
    setDirtyRows((prev) => ({ ...prev, [itemId]: true }))
  }

  const triggerSavedFlash = (itemId) => {
    setSavedFlash((prev) => ({ ...prev, [itemId]: true }))
    setTimeout(() => {
      setSavedFlash((prev) => ({ ...prev, [itemId]: false }))
    }, 1700)
  }

  const saveRow = async (item, overrideDraft = null) => {
    if (!session?.token || !canUpdate) return
    const d = overrideDraft ?? drafts[item.id]
    if (!d) return

    setSavingRows((prev) => ({ ...prev, [item.id]: true }))
    setError('')
    try {
      const hasQtyInput = String(d.currentQuantity ?? '').trim() !== ''
      const payload = {
        price: parseOptionalMoney(d.price) ?? 0,
        specialOfferPrice: parseOptionalMoney(d.specialOfferPrice),
        updateSpecialOfferPrice: true,
        purchasePrice: parseOptionalMoney(d.purchasePrice),
        updatePurchasePrice: true,
        updateSizePrices: Boolean(item.hasSizes),
        smallPrice: item.hasSizes ? parseOptionalMoney(d.smallPrice) : null,
        smallSpecialOfferPrice: item.hasSizes ? parseOptionalMoney(d.smallSpecialOfferPrice) : null,
        mediumPrice: item.hasSizes ? parseOptionalMoney(d.mediumPrice) : null,
        mediumSpecialOfferPrice: item.hasSizes ? parseOptionalMoney(d.mediumSpecialOfferPrice) : null,
        largePrice: item.hasSizes ? parseOptionalMoney(d.largePrice) : null,
        largeSpecialOfferPrice: item.hasSizes ? parseOptionalMoney(d.largeSpecialOfferPrice) : null,
        isActive: Boolean(d.isActive),
        isOrderable: Boolean(d.isOrderable),
        trackStock: hasQtyInput ? true : null,
        currentQuantity: hasQtyInput ? parseQty(d.currentQuantity) : null,
        minAlertQuantity: hasQtyInput ? parseQty(d.minAlertQuantity) : null,
      }

      const updated = await apiRequest(`/admin/menu-quick-stock/${item.id}/quick-update`, {
        method: 'PATCH',
        body: payload,
        token: session.token,
      })

      syncItemIntoBoard(updated)
      triggerSavedFlash(item.id)
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setSavingRows((prev) => ({ ...prev, [item.id]: false }))
    }
  }

  const handleQuickStepQty = async (item, delta) => {
    if (!canUpdate) return
    const current = parseQty(drafts[item.id]?.currentQuantity ?? item.currentQuantity)
    const nextQty = Math.max(0, current + delta)
    const nextDraft = {
      ...(drafts[item.id] ?? buildDraftForItem(item)),
      currentQuantity: String(nextQty),
    }
    setDrafts((prev) => ({ ...prev, [item.id]: nextDraft }))
    await saveRow(item, nextDraft)
  }

  const handleToggleActive = async (item) => {
    if (!canUpdate) return
    const nextDraft = {
      ...(drafts[item.id] ?? buildDraftForItem(item)),
      isActive: !item.isActive,
    }
    setDrafts((prev) => ({ ...prev, [item.id]: nextDraft }))
    await saveRow(item, nextDraft)
  }

  const openLotsPanel = (itemId) => {
    setExpandedLotsId((cur) => {
      const next = cur === itemId ? null : itemId
      if (next && !newLotForms[itemId]) {
        setNewLotForms((prev) => ({ ...prev, [itemId]: emptyNewLotForm() }))
      }
      return next
    })
  }

  const handleAddLot = async (item, event) => {
    event.preventDefault()
    if (!session?.token || !canUpdate) return
    const form = newLotForms[item.id] ?? emptyNewLotForm()
    const qty = parseQty(form.quantity)
    if (qty <= 0) {
      setError('تعداد پارت جدید باید بزرگ‌تر از صفر باشد.')
      return
    }

    const busyKey = `add-${item.id}`
    setLotBusyKey(busyKey)
    setError('')
    setMessage('')
    try {
      const payload = {
        quantity: qty,
        receivedAt: form.receivedAt ? `${form.receivedAt}T08:00:00Z` : null,
        expiresAt: form.expiresAt ? `${form.expiresAt}T00:00:00Z` : null,
        batchLabel: form.batchLabel?.trim() || null,
        preserveExistingStock: true,
      }
      const updated = await apiRequest(`/admin/menu-quick-stock/${item.id}/lots`, {
        method: 'POST',
        body: payload,
        token: session.token,
      })
      syncItemIntoBoard(updated)
      setNewLotForms((prev) => ({ ...prev, [item.id]: emptyNewLotForm() }))
      setMessage(`پارت جدید برای «${item.persianName}» ثبت شد و موجودی کل به‌روزرسانی گردید.`)
      triggerSavedFlash(item.id)
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setLotBusyKey('')
    }
  }

  const handleUpdateLot = async (item, lot) => {
    if (!session?.token || !canUpdate) return
    const draft = lotEditDrafts[lot.id]
    if (!draft) return

    const busyKey = `save-${lot.id}`
    setLotBusyKey(busyKey)
    setError('')
    try {
      const payload = {
        quantity: parseQty(draft.quantity),
        receivedAt: draft.receivedAt ? `${draft.receivedAt}T08:00:00Z` : null,
        expiresAt: draft.expiresAt ? `${draft.expiresAt}T00:00:00Z` : null,
        clearExpiry: !draft.expiresAt,
        batchLabel: draft.batchLabel?.trim() || null,
      }
      const updated = await apiRequest(`/admin/menu-quick-stock/${item.id}/lots/${lot.id}`, {
        method: 'PUT',
        body: payload,
        token: session.token,
      })
      syncItemIntoBoard(updated)
      triggerSavedFlash(item.id)
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setLotBusyKey('')
    }
  }

  const handleDiscardLot = async (item, lot) => {
    if (!session?.token || !canUpdate) return
    const unitCost = Number(item.purchasePrice) || 0
    const lossHint = unitCost > 0
      ? `\nمبلغ ${toPersianNumber(Math.round(lot.remainingQuantity * unitCost))} تومان در حسابداری (۵۰۴۰ - ضایعات / Waste) سند می‌خورد.`
      : '\nتوجه: قیمت خرید برای این آیتم ثبت نشده است، بنابراین فقط از موجودی کسر می‌شود.'
    if (!window.confirm(`آیا پارت ${toPersianNumber(lot.remainingQuantity)} عددی «${item.persianName}» به عنوان ضایعات ثبت و از موجودی کسر شود؟${lossHint}`)) {
      return
    }

    const busyKey = `discard-${lot.id}`
    setLotBusyKey(busyKey)
    setError('')
    try {
      const updated = await apiRequest(
        `/admin/menu-quick-stock/${item.id}/lots/${lot.id}/discard`,
        {
          method: 'POST',
          body: {
            reason: lot.status === 'expired' ? 'انقضای تاریخ مصرف' : 'ضایعات یخچال',
            recordAccountingWaste: true,
          },
          token: session.token,
        },
      )
      syncItemIntoBoard(updated)
      setMessage(
        unitCost > 0
          ? `پارت از موجودی «${item.persianName}» کسر و مبلغ ${toPersianNumber(Math.round(lot.remainingQuantity * unitCost))} تومان در حسابداری (ضایعات / Waste) ثبت شد.`
          : `پارت از موجودی «${item.persianName}» کسر و به عنوان ضایعات ثبت شد.`,
      )
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setLotBusyKey('')
    }
  }

  const openWasteModal = (item) => {
    const draftCost = drafts[item.id]?.purchasePrice
    const parsedDraft = parseNumber(draftCost)
    const initialCost = parsedDraft && parsedDraft > 0
      ? String(Math.round(parsedDraft))
      : (item.purchasePrice && Number(item.purchasePrice) > 0 ? String(Math.round(Number(item.purchasePrice))) : '')
    setWasteModalError('')
    setWasteModalItem(item)
    setWasteForm({
      quantity: '1',
      lotId: '',
      unitCost: initialCost,
      reason: 'انقضای تاریخ مصرف / خرابی',
      saveUnitCostToItem: !item.purchasePrice,
    })
  }

  const handleSubmitWaste = async (e) => {
    e.preventDefault()
    if (!session?.token || !wasteModalItem || !canUpdate) return
    const qty = parseNumber(wasteForm.quantity)
    const unitCost = wasteForm.unitCost ? parseNumber(wasteForm.unitCost) : null
    if (!qty || qty <= 0) {
      setWasteModalError('تعداد ضایعات باید بزرگ‌تر از صفر باشد.')
      return
    }
    if (unitCost !== null && unitCost < 0) {
      setWasteModalError('قیمت خرید نمی‌تواند منفی باشد.')
      return
    }
    setWasteBusy(true)
    setWasteModalError('')
    setError('')
    setMessage('')
    try {
      const res = await apiRequest(`/admin/menu-quick-stock/${wasteModalItem.id}/waste`, {
        method: 'POST',
        token: session.token,
        body: {
          quantity: qty,
          lotId: wasteForm.lotId || null,
          unitCost: unitCost && unitCost > 0 ? unitCost : null,
          reason: wasteForm.reason?.trim() || 'ضایعات / خرابی',
          saveUnitCostToItem: Boolean(wasteForm.saveUnitCostToItem),
        },
      })
      if (res?.item) {
        syncItemIntoBoard(res.item)
      }
      setMessage(res?.message || 'ضایعات ثبت شد.')
      setWasteModalItem(null)
    } catch (err) {
      const readable = getReadableError(err)
      setWasteModalError(readable)
      setError(readable)
    } finally {
      setWasteBusy(false)
    }
  }

  const handleDeleteLot = async (item, lot) => {
    if (!session?.token || !canUpdate) return
    if (!window.confirm(`این پارت از «${item.persianName}» حذف شود؟`)) return

    const busyKey = `del-${lot.id}`
    setLotBusyKey(busyKey)
    setError('')
    try {
      const updated = await apiRequest(`/admin/menu-quick-stock/${item.id}/lots/${lot.id}`, {
        method: 'DELETE',
        token: session.token,
      })
      syncItemIntoBoard(updated)
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setLotBusyKey('')
    }
  }

  const summary = board?.summary

  return (
    <div className="qs-shell menu-minimal-scope">
      {/* ── Minimal Header & Clickable KPI Filter Strip ── */}
      <section className="panel qs-top-panel">
        <div className="qs-head-row">
          <div className="qs-head-title-wrap">
            <h2>موجودی و انقضای سریع</h2>
            <span className="qs-head-sub">FEFO · ویرایش آنی موجودی، پارت انقضا و قیمت</span>
          </div>
          <button
            type="button"
            className="qs-refresh-btn"
            disabled={loading}
            onClick={loadBoard}
          >
            {loading ? 'در حال بارگذاری...' : '↻ بروزرسانی'}
          </button>
        </div>

        {summary ? (
          <div className="qs-kpi-strip" role="tablist" aria-label="فیلترهای وضعیت سریع">
            <button
              type="button"
              className={`qs-kpi-pill ${statusFilter === 'all' ? 'is-active' : ''}`}
              onClick={() => setStatusFilter('all')}
            >
              <span>همه</span>
              <strong>{toPersianNumber(summary.totalItems)}</strong>
            </button>

            <button
              type="button"
              className={`qs-kpi-pill is-danger ${statusFilter === 'expired' ? 'is-active' : ''}`}
              onClick={() => setStatusFilter('expired')}
            >
              <span className="qs-kpi-dot" aria-hidden="true" />
              <span>منقضی</span>
              <strong>{toPersianNumber(summary.expiredLotsCount)}</strong>
            </button>

            <button
              type="button"
              className={`qs-kpi-pill is-warn ${statusFilter === 'expiring' ? 'is-active' : ''}`}
              onClick={() => setStatusFilter('expiring')}
            >
              <span className="qs-kpi-dot" aria-hidden="true" />
              <span>انقضا نزدیک (۴۸س)</span>
              <strong>{toPersianNumber(summary.expiringSoonLotsCount)}</strong>
            </button>

            <button
              type="button"
              className={`qs-kpi-pill ${statusFilter === 'out' ? 'is-active' : ''}`}
              onClick={() => setStatusFilter('out')}
            >
              <span className="qs-kpi-dot" aria-hidden="true" />
              <span>ناموجود</span>
              <strong>{toPersianNumber(summary.outOfStockCount)}</strong>
            </button>

            <button
              type="button"
              className={`qs-kpi-pill is-ok ${statusFilter === 'has-lots' ? 'is-active' : ''}`}
              onClick={() => setStatusFilter('has-lots')}
            >
              <span className="qs-kpi-dot" aria-hidden="true" />
              <span>پارت فعال</span>
              <strong>{toPersianNumber(summary.totalActiveLots)}</strong>
            </button>
          </div>
        ) : null}

        {/* ── Unified Single-Row Toolbar: Search + Categories + Sort ── */}
        <div className="qs-toolbar">
          <div className="qs-search-wrap">
            <input
              type="search"
              placeholder="جستجوی سریع آیتم..."
              value={search}
              onChange={(e) => setSearch(e.target.value)}
            />
          </div>

          <div className="qs-cat-pills" role="navigation" aria-label="فیلتر دسته‌بندی">
            <button
              type="button"
              className={`qs-cat-chip ${categoryId === '' ? 'is-active' : ''}`}
              onClick={() => setCategoryId('')}
            >
              همه دسته‌ها
            </button>
            {(board?.categories ?? [])
              .filter((c) => c.itemCount > 0)
              .map((cat) => (
                <button
                  key={cat.id}
                  type="button"
                  className={`qs-cat-chip ${categoryId === cat.id ? 'is-active' : ''}`}
                  onClick={() => setCategoryId(cat.id)}
                >
                  <span>{cat.name}</span>
                  <small>{toPersianNumber(cat.itemCount)}</small>
                </button>
              ))}
          </div>

          <select
            className="qs-sort-select"
            aria-label="مرتب‌سازی جدول موجودی"
            value={sortBy}
            onChange={(e) => setSortBy(e.target.value)}
          >
            <option value="default">مرتب‌سازی: پیش‌فرض</option>
            <option value="stock_desc">بیشترین موجودی</option>
            <option value="stock_asc">کمترین موجودی</option>
            <option value="expiry_asc">نزدیک‌ترین انقضا</option>
            <option value="price_desc">بیشترین قیمت</option>
            <option value="price_asc">کمترین قیمت</option>
            <option value="name_asc">الفبایی</option>
          </select>
        </div>
      </section>

      {/* ── Minimal Inline Quick-Edit Table ── */}
      <section className="panel qs-list-panel">
        <div className="qs-table-head">
          <button
            type="button"
            onClick={() => toggleHeaderSort('name_asc', 'expiry_asc')}
            style={{ background: 'none', border: 0, padding: 0, font: 'inherit', color: 'inherit', cursor: 'pointer', textAlign: 'right' }}
            title="کلیک برای مرتب‌سازی بر اساس نام یا انقضا"
          >
            آیتم و وضعیت انقضا {sortBy === 'name_asc' ? '▴' : sortBy === 'expiry_asc' ? '⏱' : ''}
          </button>
          <button
            type="button"
            onClick={() => toggleHeaderSort('stock_desc', 'stock_asc')}
            style={{ background: 'none', border: 0, padding: 0, font: 'inherit', color: 'inherit', cursor: 'pointer', textAlign: 'right' }}
            title="کلیک برای مرتب‌سازی بیشترین/کمترین موجودی"
          >
            موجودی و پارت‌ها {sortBy === 'stock_desc' ? '▾' : sortBy === 'stock_asc' ? '▴' : '⇅'}
          </button>
          <button
            type="button"
            onClick={() => toggleHeaderSort('price_desc', 'price_asc')}
            style={{ background: 'none', border: 0, padding: 0, font: 'inherit', color: 'inherit', cursor: 'pointer', textAlign: 'right' }}
            title="کلیک برای مرتب‌سازی بر اساس قیمت فروش"
          >
            قیمت فروش {sortBy === 'price_desc' ? '▾' : sortBy === 'price_asc' ? '▴' : ''}
          </button>
          <span>فروش ویژه</span>
          <span>قیمت خرید</span>
          <span>عملیات</span>
        </div>

        {loading && !board ? (
          <div className="qs-empty">در حال دریافت لیست آیتم‌ها و پارت‌های موجودی...</div>
        ) : filteredItems.length === 0 ? (
          <div className="qs-empty">آیتمی مطابق این فیلتر یافت نشد.</div>
        ) : (
          <div className="qs-rows">
            {filteredItems.map((item) => {
              const draft = drafts[item.id] ?? buildDraftForItem(item)
              const isDirty = Boolean(dirtyRows[item.id])
              const isSaving = Boolean(savingRows[item.id])
              const isFlashed = Boolean(savedFlash[item.id])
              const isLotsOpen = expandedLotsId === item.id
              const isSizesOpen = expandedSizesId === item.id
              const expiry = computeExpiryMeta(item.earliestExpiresAt)
              const margin = computeMarginPercent(
                parseOptionalMoney(draft.price),
                parseOptionalMoney(draft.purchasePrice),
              )
              const newLot = newLotForms[item.id] ?? emptyNewLotForm()

              const onRowKeyDown = (ev) => {
                if (ev.key === 'Enter' && canUpdate) {
                  ev.preventDefault()
                  saveRow(item)
                }
              }

              return (
                <div
                  key={item.id}
                  className={`qs-item-block ${!item.isActive ? 'is-inactive' : ''} ${
                    item.expiryStatus === 'expired'
                      ? 'has-expired'
                      : item.expiryStatus === 'expiring_soon'
                        ? 'has-expiring'
                        : ''
                  }`}
                >
                  <div className="qs-row">
                    {/* Col 1: Item Identity + Expiry Badge */}
                    <div className="qs-cell-item">
                      {item.imageUrl ? (
                        <img className="qs-thumb" src={item.imageUrl} alt={item.persianName} />
                      ) : (
                        <span className="qs-thumb qs-thumb--placeholder" aria-hidden="true">
                          {item.persianName?.[0] || '☕'}
                        </span>
                      )}
                      <div className="qs-item-meta">
                        <div className="qs-item-title-line">
                          <strong>{item.persianName}</strong>
                          <button
                            type="button"
                            className={`qs-active-dot ${item.isActive ? 'is-on' : 'is-off'}`}
                            title={item.isActive ? 'فعال در منو — کلیک برای مخفی کردن' : 'غیرفعال — کلیک برای فعال کردن'}
                            disabled={!canUpdate || isSaving}
                            onClick={() => handleToggleActive(item)}
                          >
                            {item.isActive ? 'فعال' : 'مخفی'}
                          </button>
                        </div>
                        <div className="qs-item-sub">
                          <span className="qs-cat-tag">{item.categoryName}</span>
                          {expiry.status !== 'none' ? (
                            <span className={`qs-exp-badge is-${expiry.status}`}>
                              {expiry.label}
                              {expiry.shamsiDate ? ` · ${expiry.shamsiDate}` : ''}
                            </span>
                          ) : null}
                        </div>
                      </div>
                    </div>

                    {/* Col 2: Stock Stepper + Lots Drawer Trigger */}
                    <div className="qs-cell-stock">
                      <div className="qs-stepper">
                        <button
                          type="button"
                          className="qs-step-btn"
                          aria-label="کاهش موجودی"
                          disabled={!canUpdate || isSaving || parseQty(draft.currentQuantity) <= 0}
                          onClick={() => handleQuickStepQty(item, -1)}
                        >
                          −
                        </button>
                        <input
                          type="text"
                          inputMode="decimal"
                          className="qs-qty-input"
                          placeholder="∞"
                          aria-label={`موجودی ${item.persianName}`}
                          value={draft.currentQuantity}
                          disabled={!canUpdate}
                          onChange={(e) => updateRowDraft(item.id, { currentQuantity: e.target.value })}
                          onKeyDown={onRowKeyDown}
                        />
                        <button
                          type="button"
                          className="qs-step-btn"
                          aria-label="افزایش موجودی"
                          disabled={!canUpdate || isSaving}
                          onClick={() => handleQuickStepQty(item, 1)}
                        >
                          +
                        </button>
                      </div>

                      <button
                        type="button"
                        className={`qs-lots-trigger ${item.lots.length > 0 ? 'has-lots' : ''} ${
                          isLotsOpen ? 'is-open' : ''
                        }`}
                        onClick={() => openLotsPanel(item.id)}
                        title="مدیریت پارت‌ها و تاریخ انقضا"
                      >
                        {item.lots.length > 0
                          ? `${toPersianNumber(item.lots.length)} پارت`
                          : '+ پارت'}
                        <span aria-hidden="true">{isLotsOpen ? '▴' : '▾'}</span>
                      </button>
                    </div>

                    {/* Col 3: Sale Price */}
                    <div className="qs-cell-money">
                      <span className="qs-mobile-label">قیمت فروش</span>
                      <input
                        type="text"
                        inputMode="numeric"
                        className="qs-money-input"
                        placeholder="۰"
                        aria-label={`قیمت فروش ${item.persianName}`}
                        value={draft.price}
                        disabled={!canUpdate}
                        onChange={(e) => updateRowDraft(item.id, { price: e.target.value })}
                        onKeyDown={onRowKeyDown}
                      />
                    </div>

                    {/* Col 4: Special Offer Price */}
                    <div className="qs-cell-money">
                      <span className="qs-mobile-label">فروش ویژه</span>
                      <input
                        type="text"
                        inputMode="numeric"
                        className="qs-money-input is-special"
                        placeholder="—"
                        aria-label={`قیمت فروش ویژه ${item.persianName}`}
                        value={draft.specialOfferPrice}
                        disabled={!canUpdate}
                        onChange={(e) =>
                          updateRowDraft(item.id, { specialOfferPrice: e.target.value })
                        }
                        onKeyDown={onRowKeyDown}
                      />
                    </div>

                    {/* Col 5: Purchase Price + Margin */}
                    <div className="qs-cell-money">
                      <span className="qs-mobile-label">قیمت خرید</span>
                      <div className="qs-cost-wrap">
                        <input
                          type="text"
                          inputMode="numeric"
                          className="qs-money-input"
                          placeholder="—"
                          aria-label={`قیمت خرید ${item.persianName}`}
                          value={draft.purchasePrice}
                          disabled={!canUpdate}
                          onChange={(e) =>
                            updateRowDraft(item.id, { purchasePrice: e.target.value })
                          }
                          onKeyDown={onRowKeyDown}
                        />
                        {margin !== null ? (
                          <small className={`qs-margin-tag ${margin < 25 ? 'is-low' : ''}`}>
                            سود {toPersianNumber(margin)}٪
                          </small>
                        ) : null}
                      </div>
                    </div>

                    {/* Col 6: Sleek Horizontal Action Cluster */}
                    <div className="qs-cell-actions">
                      {canUpdate ? (
                        <button
                          type="button"
                          className={`qs-save-btn ${isDirty ? 'is-dirty' : ''} ${
                            isFlashed ? 'is-saved' : ''
                          }`}
                          disabled={isSaving || (!isDirty && !isFlashed)}
                          onClick={() => saveRow(item)}
                          title="ذخیره تغییرات این ردیف (Enter)"
                        >
                          {isSaving ? '...' : isFlashed ? '✓ شد' : 'ثبت'}
                        </button>
                      ) : null}
                      {item.hasSizes ? (
                        <button
                          type="button"
                          className={`qs-icon-btn ${isSizesOpen ? 'is-active' : ''}`}
                          onClick={() => setExpandedSizesId((cur) => (cur === item.id ? null : item.id))}
                          title="ویرایش قیمت سایزها (کوچک / متوسط / بزرگ)"
                          aria-label="سایزها"
                        >
                          <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.1" strokeLinecap="round" strokeLinejoin="round">
                            <path d="M4 20h16M7 16h10M10 12h4M12 4v4" />
                          </svg>
                        </button>
                      ) : null}
                      {canAddToOrderList ? (
                        <button
                          type="button"
                          className={`qs-icon-btn ${orderListFlashed[item.id] ? 'is-ok' : ''}`}
                          disabled={orderListBusyId === item.id}
                          onClick={() => handleSendToOrderList(item)}
                          title={orderListFlashed[item.id] ? 'به لیست سفارش اضافه شد' : 'ارسال به لیست سفارش تأمین‌کننده'}
                          aria-label="ارسال به لیست سفارش"
                        >
                          {orderListFlashed[item.id] ? (
                            <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.4" strokeLinecap="round" strokeLinejoin="round">
                              <polyline points="20 6 9 17 4 12" />
                            </svg>
                          ) : (
                            <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.1" strokeLinecap="round" strokeLinejoin="round">
                              <circle cx="9" cy="21" r="1" />
                              <circle cx="20" cy="21" r="1" />
                              <path d="M1 1h4l2.68 13.39a2 2 0 0 0 2 1.61h9.72a2 2 0 0 0 2-1.61L23 6H6" />
                            </svg>
                          )}
                        </button>
                      ) : null}
                      {canUpdate ? (
                        <button
                          type="button"
                          className="qs-icon-btn is-danger"
                          onClick={() => openWasteModal(item)}
                          title="ثبت ضایعات / خرابی و کسر از موجودی با سند حسابداری"
                          aria-label="ثبت ضایعات"
                        >
                          <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.1" strokeLinecap="round" strokeLinejoin="round">
                            <polyline points="3 6 5 6 21 6" />
                            <path d="M19 6l-1 14a2 2 0 0 1-2 2H8a2 2 0 0 1-2-2L5 6" />
                            <path d="M10 11v6M14 11v6M9 6V4a1 1 0 0 1 1-1h4a1 1 0 0 1 1 1v2" />
                          </svg>
                        </button>
                      ) : null}
                    </div>
                  </div>

                  {/* ── Optional Inline Size Pricing Strip ── */}
                  {isSizesOpen && item.hasSizes ? (
                    <div className="qs-sizes-strip">
                      <div className="qs-size-box">
                        <span>{item.smallName || 'کوچک'}</span>
                        <input
                          type="text"
                          inputMode="numeric"
                          placeholder="قیمت"
                          value={draft.smallPrice}
                          onChange={(e) => updateRowDraft(item.id, { smallPrice: e.target.value })}
                          onKeyDown={onRowKeyDown}
                        />
                        <input
                          type="text"
                          inputMode="numeric"
                          placeholder="ویژه"
                          value={draft.smallSpecialOfferPrice}
                          onChange={(e) =>
                            updateRowDraft(item.id, { smallSpecialOfferPrice: e.target.value })
                          }
                          onKeyDown={onRowKeyDown}
                        />
                      </div>
                      <div className="qs-size-box">
                        <span>{item.mediumName || 'متوسط'}</span>
                        <input
                          type="text"
                          inputMode="numeric"
                          placeholder="قیمت"
                          value={draft.mediumPrice}
                          onChange={(e) => updateRowDraft(item.id, { mediumPrice: e.target.value })}
                          onKeyDown={onRowKeyDown}
                        />
                        <input
                          type="text"
                          inputMode="numeric"
                          placeholder="ویژه"
                          value={draft.mediumSpecialOfferPrice}
                          onChange={(e) =>
                            updateRowDraft(item.id, { mediumSpecialOfferPrice: e.target.value })
                          }
                          onKeyDown={onRowKeyDown}
                        />
                      </div>
                      <div className="qs-size-box">
                        <span>{item.largeName || 'بزرگ'}</span>
                        <input
                          type="text"
                          inputMode="numeric"
                          placeholder="قیمت"
                          value={draft.largePrice}
                          onChange={(e) => updateRowDraft(item.id, { largePrice: e.target.value })}
                          onKeyDown={onRowKeyDown}
                        />
                        <input
                          type="text"
                          inputMode="numeric"
                          placeholder="ویژه"
                          value={draft.largeSpecialOfferPrice}
                          onChange={(e) =>
                            updateRowDraft(item.id, { largeSpecialOfferPrice: e.target.value })
                          }
                          onKeyDown={onRowKeyDown}
                        />
                      </div>
                    </div>
                  ) : null}

                  {/* ── Inline FEFO Fridge Lots & Expiry Drawer ── */}
                  {isLotsOpen ? (
                    <div className="qs-lots-drawer">
                      <div className="qs-lots-header">
                        <div>
                          <strong>پارت‌های موجودی و تاریخ انقضا ({item.persianName})</strong>
                          <small>
                            هنگام ثبت فروش در صندوق یا سایت، سیستم به‌صورت خودکار ابتدا از پارت با نزدیک‌ترین تاریخ انقضا (FEFO) کسر می‌کند.
                          </small>
                        </div>
                        <span className="qs-lots-total">
                          جمع کل: {toPersianNumber(item.currentQuantity)} عدد
                        </span>
                      </div>

                      {/* Quick-Add New Lot Bar */}
                      {canUpdate ? (
                        <form className="qs-add-lot-bar" onSubmit={(ev) => handleAddLot(item, ev)}>
                          <label className="qs-lot-field qs-lot-field--qty">
                            <span>تعداد ورود</span>
                            <input
                              type="text"
                              inputMode="decimal"
                              value={newLot.quantity}
                              onChange={(e) =>
                                setNewLotForms((prev) => ({
                                  ...prev,
                                  [item.id]: { ...newLot, quantity: e.target.value },
                                }))
                              }
                            />
                          </label>

                          <div className="qs-lot-field qs-lot-field--date">
                            <span>تاریخ انقضا (شمسی)</span>
                            <ShamsiDatePicker
                              value={newLot.expiresAt}
                              onChange={(iso) =>
                                setNewLotForms((prev) => ({
                                  ...prev,
                                  [item.id]: { ...newLot, expiresAt: iso },
                                }))
                              }
                              placeholder="تاریخ انقضا"
                              showHint={false}
                            />
                            <div className="qs-expiry-presets">
                              {EXPIRY_PRESETS.map((p) => (
                                <button
                                  key={p.days}
                                  type="button"
                                  className="qs-preset-btn"
                                  onClick={() =>
                                    setNewLotForms((prev) => ({
                                      ...prev,
                                      [item.id]: {
                                        ...newLot,
                                        expiresAt: addDaysToIsoDate(p.days),
                                      },
                                    }))
                                  }
                                >
                                  {p.label}
                                </button>
                              ))}
                              <button
                                type="button"
                                className="qs-preset-btn"
                                onClick={() =>
                                  setNewLotForms((prev) => ({
                                    ...prev,
                                    [item.id]: { ...newLot, expiresAt: '' },
                                  }))
                                }
                              >
                                بدون انقضا
                              </button>
                            </div>
                          </div>

                          <label className="qs-lot-field qs-lot-field--note">
                            <span>برچسب / یادداشت پارت (اختیاری)</span>
                            <input
                              type="text"
                              maxLength={120}
                              placeholder="مثلاً: پخت امروز صبح / یخچال ۱"
                              value={newLot.batchLabel}
                              onChange={(e) =>
                                setNewLotForms((prev) => ({
                                  ...prev,
                                  [item.id]: { ...newLot, batchLabel: e.target.value },
                                }))
                              }
                            />
                          </label>

                          <button
                            type="submit"
                            className="qs-add-lot-btn"
                            disabled={lotBusyKey === `add-${item.id}`}
                          >
                            {lotBusyKey === `add-${item.id}` ? 'در حال ثبت...' : '+ ثبت پارت جدید'}
                          </button>
                        </form>
                      ) : null}

                      {/* Active Lots List (FEFO Ordered) */}
                      {item.lots.length === 0 ? (
                        <div className="qs-lots-empty">
                          هنوز پارتی با تاریخ انقضا برای این آیتم ثبت نشده است. از نوار بالا اولین پارت را اضافه کنید.
                        </div>
                      ) : (
                        <div className="qs-lots-list">
                          {item.lots.map((lot, idx) => {
                            const lDraft = lotEditDrafts[lot.id] ?? buildLotDraft(lot)
                            const lExpiry = computeExpiryMeta(lot.expiresAt)
                            const receivedShamsi = lot.receivedAt
                              ? gregorianIsoToShamsiLabel(isoTimestampToDateInput(lot.receivedAt))
                              : '—'

                            return (
                              <div key={lot.id} className={`qs-lot-row is-${lExpiry.status}`}>
                                <div className="qs-lot-rank">
                                  <span className="qs-rank-num">#{toPersianNumber(idx + 1)}</span>
                                  {idx === 0 ? (
                                    <span className="qs-fefo-pill">اولویت اول فروش</span>
                                  ) : null}
                                  <small>ورود: {receivedShamsi}</small>
                                </div>

                                <div className="qs-lot-edit-qty">
                                  <span>باقیمانده</span>
                                  <input
                                    type="text"
                                    inputMode="decimal"
                                    value={lDraft.quantity}
                                    disabled={!canUpdate}
                                    onChange={(e) =>
                                      setLotEditDrafts((prev) => ({
                                        ...prev,
                                        [lot.id]: { ...lDraft, quantity: e.target.value },
                                      }))
                                    }
                                  />
                                </div>

                                <div className="qs-lot-edit-date">
                                  <span>
                                    انقضا:{' '}
                                    <b className={`qs-exp-inline is-${lExpiry.status}`}>
                                      {lExpiry.label}
                                    </b>
                                  </span>
                                  <ShamsiDatePicker
                                    value={lDraft.expiresAt}
                                    onChange={(iso) =>
                                      setLotEditDrafts((prev) => ({
                                        ...prev,
                                        [lot.id]: { ...lDraft, expiresAt: iso },
                                      }))
                                    }
                                    placeholder="بدون تاریخ انقضا"
                                    showHint={false}
                                  />
                                </div>

                                <div className="qs-lot-edit-label">
                                  <span>توضیح پارت</span>
                                  <input
                                    type="text"
                                    maxLength={120}
                                    placeholder="توضیح کوتاه..."
                                    value={lDraft.batchLabel}
                                    disabled={!canUpdate}
                                    onChange={(e) =>
                                      setLotEditDrafts((prev) => ({
                                        ...prev,
                                        [lot.id]: { ...lDraft, batchLabel: e.target.value },
                                      }))
                                    }
                                  />
                                </div>

                                {canUpdate ? (
                                  <div className="qs-lot-actions">
                                    <button
                                      type="button"
                                      className="qs-lot-save-btn"
                                      disabled={lotBusyKey === `save-${lot.id}`}
                                      onClick={() => handleUpdateLot(item, lot)}
                                    >
                                      {lotBusyKey === `save-${lot.id}` ? '...' : 'ذخیره'}
                                    </button>
                                    <button
                                      type="button"
                                      className="qs-lot-discard-btn"
                                      disabled={lotBusyKey === `discard-${lot.id}`}
                                      onClick={() => handleDiscardLot(item, lot)}
                                    >
                                      ضایعات
                                    </button>
                                    <button
                                      type="button"
                                      className="qs-lot-del-btn"
                                      disabled={lotBusyKey === `del-${lot.id}`}
                                      onClick={() => handleDeleteLot(item, lot)}
                                    >
                                      حذف
                                    </button>
                                  </div>
                                ) : null}
                              </div>
                            )
                          })}
                        </div>
                      )}
                    </div>
                  ) : null}
                </div>
              )
            })}
          </div>
        )}
      </section>

      {wasteModalItem ? (
        <div
          style={{
            position: 'fixed',
            inset: 0,
            background: 'rgba(15, 23, 42, 0.36)',
            backdropFilter: 'blur(2px)',
            zIndex: 1200,
            display: 'flex',
            alignItems: 'center',
            justifyContent: 'center',
            padding: '1rem',
          }}
          onClick={() => !wasteBusy && setWasteModalItem(null)}
        >
          <form
            onClick={(e) => e.stopPropagation()}
            onSubmit={handleSubmitWaste}
            style={{
              width: 'min(440px, 100%)',
              background: 'var(--surface, #fff)',
              borderRadius: '16px',
              border: '1px solid var(--border, rgba(0,0,0,0.08))',
              padding: '1.2rem',
              display: 'flex',
              flexDirection: 'column',
              gap: '0.8rem',
              boxShadow: '0 20px 50px rgba(0,0,0,0.16)',
            }}
          >
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
              <div>
                <h3 style={{ margin: 0, fontSize: '0.98rem' }}>ثبت ضایعات / خرابی (Waste)</h3>
                <small style={{ color: 'var(--muted)' }}>
                  {wasteModalItem.persianName} • موجودی فعلی: {toPersianNumber(wasteModalItem.currentQuantity)}
                </small>
              </div>
              <button type="button" className="ghost-button" onClick={() => setWasteModalItem(null)} disabled={wasteBusy}>
                بستن
              </button>
            </div>

            <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '0.65rem' }}>
              <label style={{ display: 'flex', flexDirection: 'column', gap: '0.25rem', fontSize: '0.78rem' }}>
                <span>تعداد ضایعات *</span>
                <input
                  type="text"
                  inputMode="decimal"
                  dir="ltr"
                  required
                  value={wasteForm.quantity}
                  onChange={(e) => setWasteForm((f) => ({ ...f, quantity: e.target.value }))}
                />
              </label>
              <label style={{ display: 'flex', flexDirection: 'column', gap: '0.25rem', fontSize: '0.78rem' }}>
                <span>قیمت خرید هر واحد (تومان)</span>
                <input
                  type="text"
                  inputMode="numeric"
                  dir="ltr"
                  placeholder="مثلاً ۱۰۰۰۰۰"
                  value={wasteForm.unitCost}
                  onChange={(e) => setWasteForm((f) => ({ ...f, unitCost: e.target.value }))}
                />
              </label>
            </div>

            {wasteModalItem.lots?.length > 0 ? (
              <label style={{ display: 'flex', flexDirection: 'column', gap: '0.25rem', fontSize: '0.78rem' }}>
                <span>کسر از پارت مشخص (اختیاری)</span>
                <select
                  value={wasteForm.lotId}
                  onChange={(e) => setWasteForm((f) => ({ ...f, lotId: e.target.value }))}
                >
                  <option value="">خودکار (از نزدیک‌ترین تاریخ انقضا - FEFO)</option>
                  {wasteModalItem.lots.map((l) => (
                    <option key={l.id} value={l.id}>
                      {l.batchLabel || 'پارت'} — باقیمانده: {toPersianNumber(l.remainingQuantity)}
                    </option>
                  ))}
                </select>
              </label>
            ) : null}

            <label style={{ display: 'flex', flexDirection: 'column', gap: '0.25rem', fontSize: '0.78rem' }}>
              <span>علت ضایعات</span>
              <input
                type="text"
                maxLength={180}
                value={wasteForm.reason}
                onChange={(e) => setWasteForm((f) => ({ ...f, reason: e.target.value }))}
                placeholder="انقضای تاریخ، فساد، آسیب فیزیکی..."
              />
            </label>

            <label style={{ display: 'flex', alignItems: 'center', gap: '0.5rem', fontSize: '0.79rem', cursor: 'pointer' }}>
              <input
                type="checkbox"
                style={{ width: '16px', height: '16px', flex: '0 0 auto', padding: 0, margin: 0 }}
                checked={wasteForm.saveUnitCostToItem}
                onChange={(e) => setWasteForm((f) => ({ ...f, saveUnitCostToItem: e.target.checked }))}
              />
              <span>ذخیره این قیمت خرید روی آیتم برای دفعات بعد</span>
            </label>

            {wasteModalError ? (
              <div
                role="alert"
                style={{
                  padding: '0.6rem 0.8rem',
                  borderRadius: '10px',
                  background: 'rgba(220, 38, 38, 0.1)',
                  border: '1px solid rgba(220, 38, 38, 0.35)',
                  color: '#b91c1c',
                  fontSize: '0.8rem',
                  fontWeight: 600,
                }}
              >
                {wasteModalError}
              </div>
            ) : null}

            {(() => {
              const q = parseNumber(wasteForm.quantity) || 0
              const c = parseNumber(wasteForm.unitCost) || 0
              const totalLoss = Math.round(q * c)
              return (
                <div
                  style={{
                    padding: '0.65rem 0.8rem',
                    borderRadius: '10px',
                    background: totalLoss > 0 ? 'rgba(185, 28, 28, 0.07)' : 'var(--surface-soft, rgba(0,0,0,0.03))',
                    fontSize: '0.79rem',
                  }}
                >
                  {totalLoss > 0 ? (
                    <>
                      مبلغ <strong style={{ color: '#b91c1c' }}>{toPersianNumber(totalLoss)} تومان</strong> به‌صورت خودکار در حسابداری به سرفصل <strong>۵۰۴۰ (ضایعات / Waste)</strong> بدهکار و از موجودی کالا (۱۱۰۰) کسر می‌شود.
                    </>
                  ) : (
                    <span style={{ color: 'var(--muted)' }}>
                      اگر قیمت خرید وارد نشود، فقط از موجودی کسر می‌شود و سند خسارت در حسابداری ثبت نمی‌گردد.
                    </span>
                  )}
                </div>
              )
            })()}

            <div style={{ display: 'flex', justifyContent: 'flex-end', gap: '0.45rem' }}>
              <button type="button" className="ghost-button" onClick={() => setWasteModalItem(null)} disabled={wasteBusy}>
                انصراف
              </button>
              <button type="submit" className="primary-button" style={{ background: '#b91c1c' }} disabled={wasteBusy}>
                {wasteBusy ? 'در حال ثبت...' : 'تأیید و ثبت ضایعات'}
              </button>
            </div>
          </form>
        </div>
      ) : null}
    </div>
  )
}
