import { useCallback, useEffect, useMemo, useState } from 'react'
import { useAdmin } from '../context/AdminContext'
import { apiRequest, getReadableError } from '../utils/adminApi'
import { formatDateTime, formatPhoneNumber, toPersianNumber } from '../utils/adminFormatters'
import { toEnglishDigits } from '../utils/persianDigits'
import { ShamsiDatePicker } from '../components/ShamsiDatePicker'
import { hasAnyPermission, PERMISSIONS } from '../utils/adminPermissions'
import { getReceiptFontFaceCss, renderThermalInvoicePng } from '../utils/thermalInvoiceCanvas.js'
import './ExternalOrderSourcesPage.css'

const BRAND_PRESETS = [
  { label: 'اسنپ‌فود', color: '#FF00A6' },
  { label: 'تپسی‌فود', color: '#FF5A1F' },
  { label: 'دیجی‌فود', color: '#EF394E' },
  { label: 'زمردی', color: '#059669' },
  { label: 'آبی رویال', color: '#2563EB' },
  { label: 'بنفش', color: '#7C3AED' },
  { label: 'کهربایی', color: '#D97706' },
  { label: 'فیروزه‌ای', color: '#0D9488' },
]

const EMPTY_SOURCE_FORM = {
  id: null,
  name: '',
  slug: '',
  description: '',
  themeColor: '#FF00A6',
  commissionPercent: '15',
  fixedFeePerOrder: '0',
  taxPercent: '0',
  defaultPackagingFee: '0',
  settlementDays: '7',
  deductInventory: false,
  syncPricesWithStore: true,
  displayOrder: '0',
  isActive: true,
}

function parseNum(value, fallback = 0) {
  if (value === null || value === undefined || value === '') return fallback
  const cleaned = toEnglishDigits(String(value)).replace(/[,،\s]/g, '')
  const num = Number(cleaned)
  return Number.isFinite(num) ? num : fallback
}

function formatToman(value) {
  const rounded = Math.round(Number(value) || 0)
  return `${toPersianNumber(rounded)} تومان`
}

function escapeHtml(value) {
  return String(value ?? '')
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;')
}

async function openPrintableSalesInvoice(invoice, { mode = 'a5', includeInternal = false } = {}) {
  const isThermal = mode === 'thermal'

  const win = window.open('', '_blank', 'width=640,height=820')
  if (!win) {
    window.alert('پنجره چاپ توسط مرورگر مسدود شد. لطفاً Pop-up را برای این سایت مجاز کنید.')
    return
  }

  if (isThermal) {
    win.document.open()
    win.document.write(`<!doctype html>
<html lang="fa" dir="rtl">
<head><meta charset="utf-8" /><title>چاپ فیش حرارتی — ${escapeHtml(invoice.sourceName)}</title></head>
<body style="margin:0;padding:24px;text-align:center;font-family:Tahoma,sans-serif;color:#111;">در حال آماده‌سازی فیش...</body>
</html>`)
    win.document.close()

    try {
      const pngDataUrl = await renderThermalInvoicePng(invoice, { includeInternal })
      const thermalHtml = `<!doctype html>
<html lang="fa" dir="rtl">
<head>
  <meta charset="utf-8" />
  <title>فیش فروش — ${escapeHtml(invoice.sourceName)}</title>
  <style>
    @page { size: 80mm auto; margin: 0; }
    * { box-sizing: border-box; }
    html, body {
      margin: 0;
      padding: 0;
      background: #ffffff;
      width: 100%;
    }
    .sheet {
      width: 72mm;
      max-width: 100%;
      margin: 0 auto;
      padding: 2mm 0;
    }
    #rcpt {
      display: block;
      width: 100%;
      height: auto;
      image-rendering: -webkit-optimize-contrast;
    }
    @media print {
      html, body { width: 80mm; margin: 0; padding: 0; }
      .sheet { width: 72mm; margin: 0 auto; padding: 1mm 0; }
    }
  </style>
</head>
<body>
  <div class="sheet">
    <img id="rcpt" src="${pngDataUrl}" alt="فیش فروش" />
  </div>
  <script>
    (function () {
      var img = document.getElementById('rcpt');
      var printed = false;
      function doPrint() {
        if (printed) return;
        printed = true;
        setTimeout(function () { window.print(); }, 100);
      }
      if (img && img.complete && img.naturalWidth > 0) {
        doPrint();
      } else if (img) {
        img.onload = doPrint;
        img.onerror = doPrint;
        setTimeout(doPrint, 1500);
      }
    })();
  </script>
</body>
</html>`
      win.document.open()
      win.document.write(thermalHtml)
      win.document.close()
    } catch {
      win.close()
      window.alert('خطا در ساخت تصویر فیش حرارتی. لطفاً دوباره تلاش کنید.')
    }
    return
  }

  const linesHtml = (invoice.lines || [])
    .map(
      (l, idx) => `
      <tr>
        <td style="text-align:center;">${toPersianNumber(idx + 1)}</td>
        <td>${escapeHtml(l.itemName)}</td>
        <td style="text-align:center;">${toPersianNumber(l.quantity)}</td>
        <td style="text-align:left;white-space:nowrap;">${formatToman(l.unitPrice)}</td>
        <td style="text-align:left;white-space:nowrap;font-weight:700;">${formatToman(l.lineTotal ?? l.unitPrice * l.quantity)}</td>
      </tr>`,
    )
    .join('')

  const internalBlock = includeInternal
    ? `
      <div class="internal-box">
        <div class="internal-title">اطلاعات داخلی مدیریت (غیرقابل ارائه به مشتری)</div>
        <div class="sum-row"><span>کمیسیون و کارمزدها:</span><strong>− ${formatToman(invoice.feesTotal || 0)}</strong></div>
        <div class="sum-row"><span>دریافتی خالص از ${escapeHtml(invoice.sourceName)}:</span><strong>${formatToman(invoice.netReceivable || 0)}</strong></div>
        <div class="sum-row"><span>بهای تمام‌شده (COGS):</span><strong>− ${formatToman(invoice.totalCogs || 0)}</strong></div>
        <div class="sum-row"><span>سود خالص واقعی:</span><strong>${formatToman(invoice.netProfit || 0)}</strong></div>
      </div>`
    : ''

  const html = `<!doctype html>
<html lang="fa" dir="rtl">
<head>
  <meta charset="utf-8" />
  <title>فاکتور فروش — ${escapeHtml(invoice.sourceName)}</title>
  <style>
    ${getReceiptFontFaceCss()}
    @page { size: A5 portrait; margin: 10mm; }
    * { box-sizing: border-box; }
    body {
      margin: 0;
      padding: 16px;
      font-family: 'SugaristaReceipt', Vazirmatn, Tahoma, sans-serif;
      color: #111827;
      background: #ffffff;
      font-size: 12.5px;
      line-height: 1.6;
    }
    .sheet { max-width: 100%; margin: 0 auto; }
    .head { text-align: center; border-bottom: 1.5px dashed #9ca3af; padding-bottom: 10px; margin-bottom: 10px; }
    .head h1 { margin: 0; font-size: 18px; font-weight: 800; }
    .head .badge { display: inline-block; margin-top: 4px; padding: 2px 10px; border-radius: 999px; border: 1px solid #111827; font-size: 11px; font-weight: 700; }
    .meta { display: grid; grid-template-columns: 1fr 1fr; gap: 4px 12px; margin-bottom: 10px; font-size: 11.5px; }
    table { width: 100%; border-collapse: collapse; margin: 8px 0 12px; }
    th, td { border-bottom: 1px solid #e5e7eb; padding: 6px 5px; text-align: right; }
    th { background: #f3f4f6; font-weight: 800; font-size: 11.5px; }
    .summary { display: flex; flex-direction: column; gap: 4px; margin-top: 8px; }
    .sum-row { display: flex; justify-content: space-between; gap: 8px; }
    .sum-total { border-top: 1.5px solid #111827; padding-top: 6px; margin-top: 4px; font-size: 14.5px; font-weight: 800; }
    .note { margin-top: 10px; padding: 6px 8px; border: 1px dashed #9ca3af; border-radius: 6px; font-size: 11px; }
    .internal-box { margin-top: 12px; padding: 8px; border: 1.5px dashed #6b7280; border-radius: 8px; background: #f9fafb; font-size: 11px; }
    .internal-title { font-weight: 800; margin-bottom: 4px; border-bottom: 1px solid #d1d5db; padding-bottom: 3px; }
    .foot { text-align: center; margin-top: 14px; font-size: 10.5px; color: #4b5563; }
  </style>
</head>
<body>
  <div class="sheet">
    <div class="head">
      <h1>فاکتور فروش — شوگریستا</h1>
      <div class="badge">کانال فروش: ${escapeHtml(invoice.sourceName)}</div>
    </div>
    <div class="meta">
      <div><strong>تاریخ:</strong> ${escapeHtml(invoice.orderedAtLabel)}</div>
      <div><strong>کد سفارش:</strong> <span dir="ltr">${escapeHtml(invoice.referenceCode || '—')}</span></div>
      <div><strong>مشتری:</strong> ${escapeHtml(invoice.customerName || 'مهمان')}</div>
      ${invoice.customerPhone ? `<div><strong>تلفن:</strong> <span dir="ltr">${escapeHtml(invoice.customerPhone)}</span></div>` : ''}
    </div>
    <table>
      <thead>
        <tr>
          <th style="width:28px;text-align:center;">#</th>
          <th>شرح کالا</th>
          <th style="width:48px;text-align:center;">تعداد</th>
          <th style="text-align:left;">فی واحد</th>
          <th style="text-align:left;">مبلغ کل</th>
        </tr>
      </thead>
      <tbody>${linesHtml}</tbody>
    </table>
    <div class="summary">
      <div class="sum-row"><span>جمع اقلام:</span><span>${formatToman(invoice.subtotal)}</span></div>
      ${invoice.packagingFee > 0 ? `<div class="sum-row"><span>هزینه بسته‌بندی:</span><span>+ ${formatToman(invoice.packagingFee)}</span></div>` : ''}
      ${invoice.discountAmount > 0 ? `<div class="sum-row"><span>تخفیف:</span><span>− ${formatToman(invoice.discountAmount)}</span></div>` : ''}
      <div class="sum-row sum-total"><span>جمع کل فاکتور:</span><span>${formatToman(invoice.grossAmount)}</span></div>
    </div>
    ${invoice.note ? `<div class="note"><strong>یادداشت:</strong> ${escapeHtml(invoice.note)}</div>` : ''}
    ${internalBlock}
    <div class="foot">از انتخاب شما سپاسگزاریم</div>
  </div>
  <script>
    (function () {
      var printed = false;
      function doPrint() {
        if (printed) return;
        printed = true;
        setTimeout(function () { window.print(); }, 120);
      }
      if (document.fonts && document.fonts.ready) {
        document.fonts.ready.then(doPrint, doPrint);
        setTimeout(doPrint, 1500);
      } else {
        window.onload = doPrint;
      }
    })();
  </script>
</body>
</html>`

  win.document.open()
  win.document.write(html)
  win.document.close()
}

function toIsoDate(date) {
  const y = date.getFullYear()
  const m = String(date.getMonth() + 1).padStart(2, '0')
  const d = String(date.getDate()).padStart(2, '0')
  return `${y}-${m}-${d}`
}

function getDateRangeParams(fromIso, toIso) {
  const params = new URLSearchParams()
  if (fromIso) params.set('from', `${fromIso}T00:00:00+03:30`)
  if (toIso) params.set('to', `${toIso}T23:59:59+03:30`)
  const qs = params.toString()
  return qs ? `?${qs}` : ''
}

export function ExternalOrderSourcesPage() {
  const { session } = useAdmin()
  const token = session?.token
  const canCreate = hasAnyPermission(session, [PERMISSIONS.pos.create, PERMISSIONS.orders.update])
  const canUpdate = hasAnyPermission(session, [PERMISSIONS.pos.update, PERMISSIONS.orders.update])
  const canDelete = hasAnyPermission(session, [PERMISSIONS.pos.delete, PERMISSIONS.orders.delete])

  const [activeTab, setActiveTab] = useState('pos') // 'pos' | 'report' | 'items' | 'settings'
  const [sources, setSources] = useState([])
  const [selectedSourceId, setSelectedSourceId] = useState(null)
  const [loadingSources, setLoadingSources] = useState(true)
  const [banner, setBanner] = useState(null) // { type: 'success' | 'error', text: string }

  // Source items state (shared by POS & Items Manager)
  const [sourceItems, setSourceItems] = useState([])
  const [catalogItems, setCatalogItems] = useState([])
  const [loadingItems, setLoadingItems] = useState(false)

  // POS state
  const [posSearch, setPosSearch] = useState('')
  const [posCategory, setPosCategory] = useState('all')
  const [cart, setCart] = useState([]) // [{ menuItemId, displayName, unitPrice, unitCogs, quantity }]
  const [posRefCode, setPosRefCode] = useState('')
  const [posCustomerName, setPosCustomerName] = useState('')
  const [posCustomerPhone, setPosCustomerPhone] = useState('')
  const [posPackagingFee, setPosPackagingFee] = useState('0')
  const [posFixedFee, setPosFixedFee] = useState('0')
  const [posDiscount, setPosDiscount] = useState('0')
  const [posNote, setPosNote] = useState('')
  const [submittingOrder, setSubmittingOrder] = useState(false)

  // Consolidated report & ledger state
  const [reportPreset, setReportPreset] = useState('30d')
  const [fromDate, setFromDate] = useState(() => {
    const d = new Date()
    d.setDate(d.getDate() - 29)
    return toIsoDate(d)
  })
  const [toDate, setToDate] = useState(() => toIsoDate(new Date()))
  const [report, setReport] = useState(null)
  const [loadingReport, setLoadingReport] = useState(false)
  const [ledgerSubTab, setLedgerSubTab] = useState('orders') // 'orders' | 'settlements'
  const [sourceOrders, setSourceOrders] = useState(null)
  const [orderSearch, setOrderSearch] = useState('')
  const [expandedOrderId, setExpandedOrderId] = useState(null)
  const [settlementsData, setSettlementsData] = useState(null)
  const [settlementAmount, setSettlementAmount] = useState('')
  const [settlementRef, setSettlementRef] = useState('')
  const [settlementNote, setSettlementNote] = useState('')
  const [savingSettlement, setSavingSettlement] = useState(false)

  // Items Manager state
  const [draftItems, setDraftItems] = useState([])
  const [bulkCategoryId, setBulkCategoryId] = useState('')
  const [bulkMarkupPercent, setBulkMarkupPercent] = useState('0')
  const [addSingleMenuId, setAddSingleMenuId] = useState('')
  const [savingItems, setSavingItems] = useState(false)

  // Settings / Source Editor state
  const [sourceForm, setSourceForm] = useState(EMPTY_SOURCE_FORM)
  const [editorOpen, setEditorOpen] = useState(false)
  const [savingSource, setSavingSource] = useState(false)

  // Dedicated Sales Invoice Modal state
  const [invoiceModal, setInvoiceModal] = useState(null)
  const [invoiceIncludeInternal, setInvoiceIncludeInternal] = useState(false)
  const [lastSubmittedInvoice, setLastSubmittedInvoice] = useState(null)

  const activeSource = useMemo(
    () => sources.find((s) => s.id === selectedSourceId) ?? sources[0] ?? null,
    [sources, selectedSourceId],
  )

  const activeBrandColor = activeSource?.themeColor || '#FF00A6'

  const showNotice = useCallback((type, text) => {
    setBanner({ type, text })
  }, [])

  const fetchSources = useCallback(async () => {
    if (!token) return
    setLoadingSources(true)
    try {
      const data = await apiRequest('/admin/external-sources', { token })
      const list = Array.isArray(data) ? data : []
      setSources(list)
      setSelectedSourceId((prev) => {
        if (prev && list.some((s) => s.id === prev)) return prev
        return list[0]?.id ?? null
      })
    } catch (err) {
      showNotice('error', getReadableError(err))
    } finally {
      setLoadingSources(false)
    }
  }, [token, showNotice])

  const fetchSourceItems = useCallback(async (sourceId) => {
    if (!token || !sourceId) {
      setSourceItems([])
      setCatalogItems([])
      setDraftItems([])
      return
    }
    setLoadingItems(true)
    try {
      const data = await apiRequest(`/admin/external-sources/${sourceId}/items`, { token })
      const assigned = data?.assignedItems ?? []
      const catalog = data?.catalogItems ?? []
      setSourceItems(assigned)
      setCatalogItems(catalog)
      setDraftItems(
        assigned.map((item, idx) => ({
          menuItemId: item.menuItemId,
          persianName: item.persianName,
          categoryName: item.categoryName,
          basePrice: item.basePrice,
          unitCogs: item.unitCogs,
          sourcePrice: String(Math.round(item.sourcePrice)),
          customName: item.customName ?? '',
          isAvailable: item.isAvailable,
          displayOrder: idx,
        })),
      )
    } catch (err) {
      showNotice('error', getReadableError(err))
    } finally {
      setLoadingItems(false)
    }
  }, [token, showNotice])

  const fetchConsolidatedReport = useCallback(async () => {
    if (!token) return
    setLoadingReport(true)
    try {
      const qs = getDateRangeParams(fromDate, toDate)
      const data = await apiRequest(`/admin/external-sources/consolidated-report${qs}`, { token })
      setReport(data)
    } catch (err) {
      showNotice('error', getReadableError(err))
    } finally {
      setLoadingReport(false)
    }
  }, [token, fromDate, toDate, showNotice])

  const fetchSourceLedger = useCallback(async (sourceId) => {
    if (!token || !sourceId) return
    try {
      const params = new URLSearchParams()
      if (fromDate) params.set('from', `${fromDate}T00:00:00+03:30`)
      if (toDate) params.set('to', `${toDate}T23:59:59+03:30`)
      if (orderSearch.trim()) params.set('search', orderSearch.trim())
      const qs = params.toString() ? `?${params.toString()}` : ''
      const [ordersRes, settlementsRes] = await Promise.all([
        apiRequest(`/admin/external-sources/${sourceId}/orders${qs}`, { token }),
        apiRequest(`/admin/external-sources/${sourceId}/settlements`, { token }),
      ])
      setSourceOrders(ordersRes)
      setSettlementsData(settlementsRes)
    } catch (err) {
      showNotice('error', getReadableError(err))
    }
  }, [token, fromDate, toDate, orderSearch, showNotice])

  useEffect(() => {
    fetchSources()
  }, [fetchSources])

  useEffect(() => {
    if (activeSource?.id) {
      fetchSourceItems(activeSource.id)
      setCart([])
      setPosPackagingFee(String(Math.round(activeSource.defaultPackagingFee || 0)))
      setPosFixedFee(String(Math.round(activeSource.fixedFeePerOrder || 0)))
      setPosDiscount('0')
      setPosRefCode('')
      setPosCustomerName('')
      setPosCustomerPhone('')
      setPosNote('')
    }
  }, [activeSource?.id, activeSource?.defaultPackagingFee, activeSource?.fixedFeePerOrder, fetchSourceItems])

  useEffect(() => {
    if (activeTab === 'report') {
      fetchConsolidatedReport()
      if (activeSource?.id) {
        fetchSourceLedger(activeSource.id)
      }
    }
  }, [activeTab, activeSource?.id, fetchConsolidatedReport, fetchSourceLedger])

  // ── Date Presets ────────────────────────────────────────────────────────
  function applyPreset(preset) {
    setReportPreset(preset)
    const today = new Date()
    if (preset === 'today') {
      const iso = toIsoDate(today)
      setFromDate(iso)
      setToDate(iso)
    } else if (preset === '7d') {
      const from = new Date(today)
      from.setDate(today.getDate() - 6)
      setFromDate(toIsoDate(from))
      setToDate(toIsoDate(today))
    } else if (preset === '30d') {
      const from = new Date(today)
      from.setDate(today.getDate() - 29)
      setFromDate(toIsoDate(from))
      setToDate(toIsoDate(today))
    } else if (preset === 'all') {
      setFromDate('')
      setToDate('')
    }
  }

  // ── POS Logic ───────────────────────────────────────────────────────────
  const posCategories = useMemo(() => {
    const map = new Map()
    sourceItems
      .filter((i) => i.isAvailable)
      .forEach((i) => {
        if (!map.has(i.categoryId)) {
          map.set(i.categoryId, i.categoryName)
        }
      })
    return Array.from(map.entries()).map(([id, name]) => ({ id, name }))
  }, [sourceItems])

  const filteredPosItems = useMemo(() => {
    const q = posSearch.trim().toLowerCase()
    return sourceItems.filter((item) => {
      if (!item.isAvailable) return false
      if (posCategory !== 'all' && item.categoryId !== posCategory) return false
      if (!q) return true
      return (
        item.displayName.toLowerCase().includes(q) ||
        item.persianName.toLowerCase().includes(q) ||
        (item.englishName || '').toLowerCase().includes(q) ||
        item.categoryName.toLowerCase().includes(q)
      )
    })
  }, [sourceItems, posCategory, posSearch])

  const cartQtyMap = useMemo(() => {
    const map = new Map()
    cart.forEach((c) => map.set(c.menuItemId, c.quantity))
    return map
  }, [cart])

  function addToCart(item) {
    setCart((prev) => {
      const idx = prev.findIndex((c) => c.menuItemId === item.menuItemId)
      if (idx >= 0) {
        const next = [...prev]
        next[idx] = { ...next[idx], quantity: next[idx].quantity + 1 }
        return next
      }
      return [
        ...prev,
        {
          menuItemId: item.menuItemId,
          displayName: item.displayName,
          unitPrice: item.sourcePrice,
          unitCogs: item.unitCogs,
          quantity: 1,
        },
      ]
    })
  }

  function updateCartQty(menuItemId, delta) {
    setCart((prev) =>
      prev
        .map((c) => (c.menuItemId === menuItemId ? { ...c, quantity: c.quantity + delta } : c))
        .filter((c) => c.quantity > 0),
    )
  }

  const posTotals = useMemo(() => {
    const subtotal = cart.reduce((sum, l) => sum + l.unitPrice * l.quantity, 0)
    const totalCogs = cart.reduce((sum, l) => sum + l.unitCogs * l.quantity, 0)
    const packaging = Math.max(0, parseNum(posPackagingFee, 0))
    const discount = Math.max(0, parseNum(posDiscount, 0))
    const gross = Math.max(0, subtotal + packaging - discount)
    const commPct = activeSource?.commissionPercent ?? 0
    const commission = Math.round((gross * commPct) / 100)
    const fixedFee = cart.length > 0 ? Math.max(0, parseNum(posFixedFee, 0)) : 0
    const taxPct = activeSource?.taxPercent ?? 0
    const tax = Math.round((gross * taxPct) / 100)
    const totalFees = commission + fixedFee + tax
    const netReceivable = gross - totalFees
    const netProfit = netReceivable - totalCogs
    return {
      subtotal,
      packaging,
      discount,
      gross,
      commPct,
      commission,
      fixedFee,
      taxPct,
      tax,
      totalFees,
      netReceivable,
      totalCogs,
      netProfit,
    }
  }, [cart, posPackagingFee, posFixedFee, posDiscount, activeSource])

  function buildInvoiceFromCart(createdOrder = null) {
    const subtotal = posTotals.subtotal
    const packagingFee = Math.max(0, parseNum(posPackagingFee, 0))
    const discountAmount = Math.max(0, parseNum(posDiscount, 0))
    const grossAmount = posTotals.gross
    return {
      sourceName: activeSource?.name || 'منبع فروش',
      referenceCode: createdOrder?.externalReferenceCode || posRefCode.trim() || '—',
      orderedAtLabel: formatDateTime(createdOrder?.orderedAt || new Date().toISOString()),
      customerName: posCustomerName.trim() || 'مهمان',
      customerPhone: posCustomerPhone.trim() ? formatPhoneNumber(posCustomerPhone.trim()) : '',
      subtotal,
      packagingFee,
      discountAmount,
      grossAmount,
      feesTotal: posTotals.commission + posTotals.fixedFee + posTotals.tax,
      netReceivable: posTotals.netReceivable,
      totalCogs: posTotals.totalCogs,
      netProfit: posTotals.netProfit,
      note: posNote.trim() || '',
      lines: cart.map((c) => ({
        itemName: c.displayName,
        quantity: c.quantity,
        unitPrice: c.unitPrice,
        lineTotal: c.unitPrice * c.quantity,
      })),
    }
  }

  function buildInvoiceFromOrder(ord) {
    const lines = Array.isArray(ord.lines) ? ord.lines : []
    const subtotal = lines.reduce((sum, l) => sum + Number(l.lineTotal || 0), 0)
    const feesTotal = Number(ord.commissionAmount || 0) + Number(ord.fixedFeeAmount || 0) + Number(ord.taxAmount || 0)
    return {
      sourceName: activeSource?.name || 'منبع فروش',
      referenceCode: ord.externalReferenceCode || '—',
      orderedAtLabel: formatDateTime(ord.orderedAt),
      customerName: ord.customerName || 'مهمان',
      customerPhone: ord.customerPhone ? formatPhoneNumber(ord.customerPhone) : '',
      subtotal,
      packagingFee: Number(ord.packagingFee || 0),
      discountAmount: Number(ord.discountAmount || 0),
      grossAmount: Number(ord.grossAmount || subtotal),
      feesTotal,
      netReceivable: Number(ord.netReceivableAmount || 0),
      totalCogs: Number(ord.totalCogs || 0),
      netProfit: Number(ord.netProfitAmount || 0),
      note: ord.note || '',
      lines: lines.map((l) => ({
        itemName: l.itemName,
        quantity: l.quantity,
        unitPrice: l.unitPrice ?? (l.quantity ? Number(l.lineTotal || 0) / l.quantity : 0),
        lineTotal: Number(l.lineTotal || 0),
      })),
    }
  }

  async function handleSubmitPosOrder({ openInvoice = false } = {}) {
    if (!canCreate) {
      showNotice('error', 'برای ثبت سفارش منبع خارجی دسترسی ایجاد صندوق یا ویرایش سفارش‌ها لازم است.')
      return
    }
    if (!activeSource || cart.length === 0 || submittingOrder) return
    setSubmittingOrder(true)
    setBanner(null)
    const invoiceSnapshot = buildInvoiceFromCart()
    try {
      const created = await apiRequest(`/admin/external-sources/${activeSource.id}/orders`, {
        method: 'POST',
        token,
        body: {
          externalReferenceCode: posRefCode.trim() || null,
          customerName: posCustomerName.trim() || null,
          customerPhone: posCustomerPhone.trim() || null,
          packagingFee: Math.max(0, parseNum(posPackagingFee, 0)),
          fixedFeeOverride: Math.max(0, parseNum(posFixedFee, 0)),
          discountAmount: Math.max(0, parseNum(posDiscount, 0)),
          note: posNote.trim() || null,
          lines: cart.map((c) => ({
            menuItemId: c.menuItemId,
            itemName: c.displayName,
            quantity: c.quantity,
            unitPrice: c.unitPrice,
          })),
        },
      })
      const finalInvoice = {
        ...invoiceSnapshot,
        referenceCode: created?.externalReferenceCode || invoiceSnapshot.referenceCode,
        orderedAtLabel: formatDateTime(created?.orderedAt || new Date().toISOString()),
      }
      setLastSubmittedInvoice(finalInvoice)
      if (openInvoice) {
        setInvoiceIncludeInternal(false)
        setInvoiceModal(finalInvoice)
      }
      setCart([])
      setPosRefCode('')
      setPosCustomerName('')
      setPosCustomerPhone('')
      setPosDiscount('0')
      setPosNote('')
      setPosPackagingFee(String(Math.round(activeSource.defaultPackagingFee || 0)))
      setPosFixedFee(String(Math.round(activeSource.fixedFeePerOrder || 0)))
      showNotice(
        'success',
        `سفارش در صندوق «${activeSource.name}» با موفقیت ثبت شد (دریافتی خالص: ${formatToman(posTotals.netReceivable)} | سود واقعی: ${formatToman(posTotals.netProfit)}).`,
      )
      fetchSources()
    } catch (err) {
      showNotice('error', getReadableError(err))
    } finally {
      setSubmittingOrder(false)
    }
  }

  // ── Items Manager Logic ─────────────────────────────────────────────────
  const catalogCategories = useMemo(() => {
    const map = new Map()
    catalogItems.forEach((c) => {
      if (!map.has(c.categoryId)) map.set(c.categoryId, c.categoryName)
    })
    return Array.from(map.entries()).map(([id, name]) => ({ id, name }))
  }, [catalogItems])

  const unassignedCatalogItems = useMemo(() => {
    const assignedSet = new Set(draftItems.map((d) => d.menuItemId))
    return catalogItems.filter((c) => !assignedSet.has(c.menuItemId))
  }, [catalogItems, draftItems])

  function handleBulkAddCategory() {
    if (!bulkCategoryId) return
    const markup = activeSource?.syncPricesWithStore ? 0 : parseNum(bulkMarkupPercent, 0)
    const assignedSet = new Set(draftItems.map((d) => d.menuItemId))
    const toAdd = catalogItems.filter(
      (c) => (bulkCategoryId === '__all__' || c.categoryId === bulkCategoryId) && !assignedSet.has(c.menuItemId),
    )
    if (toAdd.length === 0) {
      showNotice('error', 'همه آیتم‌های این دسته قبلاً به این منبع اضافه شده‌اند.')
      return
    }
    const nextRows = toAdd.map((item, idx) => {
      const rawPrice = item.basePrice * (1 + markup / 100)
      const roundedPrice = markup === 0 ? Math.round(item.basePrice) : Math.round(rawPrice / 1000) * 1000
      return {
        menuItemId: item.menuItemId,
        persianName: item.persianName,
        categoryName: item.categoryName,
        basePrice: item.basePrice,
        unitCogs: item.unitCogs,
        sourcePrice: String(Math.max(0, roundedPrice)),
        customName: '',
        isAvailable: true,
        displayOrder: draftItems.length + idx,
      }
    })
    setDraftItems((prev) => [...prev, ...nextRows])
    showNotice(
      'success',
      activeSource?.syncPricesWithStore || markup === 0
        ? `${toPersianNumber(nextRows.length)} آیتم دقیقاً با قیمت فروشگاه به لیست اضافه شد. برای نهایی‌شدن روی «ذخیره آیتم‌ها» بزنید.`
        : `${toPersianNumber(nextRows.length)} آیتم با ضریب ${toPersianNumber(markup)}٪ به لیست اضافه شد. برای نهایی‌شدن روی «ذخیره آیتم‌ها» بزنید.`,
    )
  }

  function handleSyncAllPricesToStore() {
    if (draftItems.length === 0) return
    setDraftItems((prev) =>
      prev.map((row) => ({
        ...row,
        sourcePrice: String(Math.round(row.basePrice || 0)),
      })),
    )
    showNotice('success', 'قیمت همه آیتم‌های لیست با قیمت فروشگاه (منوی کافه) همسان شد. برای نهایی‌شدن «ذخیره آیتم‌ها» را بزنید.')
  }

  function handleAddSingleItem() {
    if (!addSingleMenuId) return
    const found = catalogItems.find((c) => c.menuItemId === addSingleMenuId)
    if (!found) return
    const markup = activeSource?.syncPricesWithStore ? 0 : parseNum(bulkMarkupPercent, 0)
    const roundedPrice = markup === 0 ? Math.round(found.basePrice) : Math.round((found.basePrice * (1 + markup / 100)) / 1000) * 1000
    setDraftItems((prev) => [
      ...prev,
      {
        menuItemId: found.menuItemId,
        persianName: found.persianName,
        categoryName: found.categoryName,
        basePrice: found.basePrice,
        unitCogs: found.unitCogs,
        sourcePrice: String(Math.max(0, roundedPrice)),
        customName: '',
        isAvailable: true,
        displayOrder: prev.length,
      },
    ])
    setAddSingleMenuId('')
  }

  async function handleSaveSourceItems() {
    if (!canUpdate) {
      showNotice('error', 'برای ذخیرهٔ آیتم‌های منبع به دسترسی ویرایش صندوق یا سفارش‌ها نیاز دارید.')
      return
    }
    if (!activeSource || savingItems) return
    setSavingItems(true)
    setBanner(null)
    try {
      await apiRequest(`/admin/external-sources/${activeSource.id}/items`, {
        method: 'PUT',
        token,
        body: {
          items: draftItems.map((row, idx) => ({
            menuItemId: row.menuItemId,
            sourcePrice: Math.max(0, parseNum(row.sourcePrice, row.basePrice)),
            customName: row.customName.trim() || null,
            isAvailable: row.isAvailable,
            displayOrder: idx,
          })),
        },
      })
      showNotice('success', `لیست آیتم‌ها و قیمت‌های «${activeSource.name}» ذخیره شد.`)
      await Promise.all([fetchSourceItems(activeSource.id), fetchSources()])
    } catch (err) {
      showNotice('error', getReadableError(err))
    } finally {
      setSavingItems(false)
    }
  }

  // ── Source CRUD Logic ───────────────────────────────────────────────────
  function openCreateSource() {
    if (!canCreate) {
      showNotice('error', 'برای ایجاد منبع سفارش دسترسی کافی ندارید.')
      return
    }
    setSourceForm({ ...EMPTY_SOURCE_FORM, displayOrder: String(sources.length) })
    setEditorOpen(true)
    setActiveTab('settings')
  }

  function openEditSource(src) {
    if (!canUpdate) {
      showNotice('error', 'برای ویرایش منبع سفارش دسترسی کافی ندارید.')
      return
    }
    setSourceForm({
      id: src.id,
      name: src.name,
      slug: src.slug,
      description: src.description ?? '',
      themeColor: src.themeColor || '#FF00A6',
      commissionPercent: String(src.commissionPercent ?? 0),
      fixedFeePerOrder: String(Math.round(src.fixedFeePerOrder ?? 0)),
      taxPercent: String(src.taxPercent ?? 0),
      defaultPackagingFee: String(Math.round(src.defaultPackagingFee ?? 0)),
      settlementDays: String(src.settlementDays ?? 7),
      deductInventory: Boolean(src.deductInventory),
      syncPricesWithStore: Boolean(src.syncPricesWithStore),
      displayOrder: String(src.displayOrder ?? 0),
      isActive: Boolean(src.isActive),
    })
    setEditorOpen(true)
    setActiveTab('settings')
  }

  async function handleSaveSource(e) {
    e.preventDefault()
    if (sourceForm.id ? !canUpdate : !canCreate) {
      showNotice('error', 'برای ذخیرهٔ منبع سفارش دسترسی کافی ندارید.')
      return
    }
    if (!sourceForm.name.trim() || savingSource) return
    setSavingSource(true)
    setBanner(null)
    const payload = {
      name: sourceForm.name.trim(),
      slug: sourceForm.slug.trim() || null,
      description: sourceForm.description.trim() || null,
      themeColor: sourceForm.themeColor || '#FF00A6',
      commissionPercent: Math.max(0, Math.min(100, parseNum(sourceForm.commissionPercent, 0))),
      fixedFeePerOrder: Math.max(0, parseNum(sourceForm.fixedFeePerOrder, 0)),
      taxPercent: Math.max(0, Math.min(100, parseNum(sourceForm.taxPercent, 0))),
      defaultPackagingFee: Math.max(0, parseNum(sourceForm.defaultPackagingFee, 0)),
      settlementDays: Math.max(0, Math.round(parseNum(sourceForm.settlementDays, 7))),
      deductInventory: Boolean(sourceForm.deductInventory),
      syncPricesWithStore: Boolean(sourceForm.syncPricesWithStore),
      displayOrder: Math.max(0, Math.round(parseNum(sourceForm.displayOrder, 0))),
      isActive: Boolean(sourceForm.isActive),
    }

    try {
      if (sourceForm.id) {
        await apiRequest(`/admin/external-sources/${sourceForm.id}`, {
          method: 'PUT',
          token,
          body: payload,
        })
        showNotice('success', `تنظیمات منبع «${payload.name}» بروزرسانی شد.`)
      } else {
        const created = await apiRequest('/admin/external-sources', {
          method: 'POST',
          token,
          body: payload,
        })
        if (created?.id) setSelectedSourceId(created.id)
        showNotice('success', `منبع سفارش «${payload.name}» با موفقیت ایجاد شد. اکنون می‌توانید آیتم‌های آن را اضافه کنید.`)
      }
      setEditorOpen(false)
      await fetchSources()
    } catch (err) {
      showNotice('error', getReadableError(err))
    } finally {
      setSavingSource(false)
    }
  }

  async function handleDeleteSource(src) {
    if (!canDelete) {
      showNotice('error', 'برای حذف منبع سفارش به دسترسی حذف صندوق یا سفارش‌ها نیاز دارید.')
      return
    }
    if (!window.confirm(`آیا از حذف منبع «${src.name}» مطمئن هستید؟`)) return
    setBanner(null)
    try {
      await apiRequest(`/admin/external-sources/${src.id}`, { method: 'DELETE', token })
      showNotice('success', `منبع «${src.name}» حذف شد.`)
      await fetchSources()
    } catch (err) {
      if (err?.status === 409) {
        const confirmForce = window.confirm(
          `${getReadableError(err)}\n\nآیا مطمئن هستید که می‌خواهید این منبع و تمام سفارش‌های آن را برای همیشه حذف کنید؟`,
        )
        if (confirmForce) {
          try {
            await apiRequest(`/admin/external-sources/${src.id}?force=true`, { method: 'DELETE', token })
            showNotice('success', `منبع «${src.name}» و تاریخچه آن حذف شد.`)
            await fetchSources()
          } catch (forceErr) {
            showNotice('error', getReadableError(forceErr))
          }
        }
      } else {
        showNotice('error', getReadableError(err))
      }
    }
  }

  // ── Ledger & Settlements Actions ────────────────────────────────────────
  async function handleDeleteExternalOrder(orderId) {
    if (!canDelete) {
      showNotice('error', 'برای حذف سفارش منبع به دسترسی حذف صندوق یا سفارش‌ها نیاز دارید.')
      return
    }
    if (!activeSource || !window.confirm('این سفارش از دفتر منبع حذف شود؟')) return
    try {
      await apiRequest(`/admin/external-sources/${activeSource.id}/orders/${orderId}`, {
        method: 'DELETE',
        token,
      })
      showNotice('success', 'سفارش حذف شد.')
      await Promise.all([fetchSourceLedger(activeSource.id), fetchConsolidatedReport(), fetchSources()])
    } catch (err) {
      showNotice('error', getReadableError(err))
    }
  }

  async function handleCreateSettlement(e) {
    e.preventDefault()
    if (!canUpdate) {
      showNotice('error', 'برای ثبت واریزی تسویه به دسترسی ویرایش صندوق یا سفارش‌ها نیاز دارید.')
      return
    }
    if (!activeSource || savingSettlement) return
    const amount = parseNum(settlementAmount, 0)
    if (amount <= 0) {
      showNotice('error', 'مبلغ تسویه باید بزرگ‌تر از صفر باشد.')
      return
    }
    setSavingSettlement(true)
    try {
      await apiRequest(`/admin/external-sources/${activeSource.id}/settlements`, {
        method: 'POST',
        token,
        body: {
          amount,
          referenceCode: settlementRef.trim() || null,
          note: settlementNote.trim() || null,
        },
      })
      setSettlementAmount('')
      setSettlementRef('')
      setSettlementNote('')
      showNotice('success', `واریزی ${formatToman(amount)} از «${activeSource.name}» ثبت شد.`)
      await Promise.all([fetchSourceLedger(activeSource.id), fetchConsolidatedReport(), fetchSources()])
    } catch (err) {
      showNotice('error', getReadableError(err))
    } finally {
      setSavingSettlement(false)
    }
  }

  async function handleDeleteSettlement(settlementId) {
    if (!canDelete) {
      showNotice('error', 'برای حذف واریزی تسویه به دسترسی حذف صندوق یا سفارش‌ها نیاز دارید.')
      return
    }
    if (!activeSource || !window.confirm('این رکورد تسویه حذف شود؟')) return
    try {
      await apiRequest(`/admin/external-sources/${activeSource.id}/settlements/${settlementId}`, {
        method: 'DELETE',
        token,
      })
      showNotice('success', 'رکورد تسویه حذف شد.')
      await Promise.all([fetchSourceLedger(activeSource.id), fetchConsolidatedReport(), fetchSources()])
    } catch (err) {
      showNotice('error', getReadableError(err))
    }
  }

  return (
    <div className="ext-hub" style={{ '--ext-brand': activeBrandColor }}>
      {/* ── Distinct Command Header ───────────────────────────────────────── */}
      <section className="ext-hero">
        <div className="ext-hero-top">
          <div className="ext-hero-title-wrap">
            <div className="ext-hero-emblem" aria-hidden="true">
              <svg width="24" height="24" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.1" strokeLinecap="round" strokeLinejoin="round">
                <path d="M12 2 2 7l10 5 10-5-10-5Z" />
                <path d="m2 17 10 5 10-5" />
                <path d="m2 12 10 5 10-5" />
              </svg>
            </div>
            <div>
              <span className="ext-hero-eyebrow">کانال‌های فروش خارجی • حسابداری مجزا + گزارش یکپارچه</span>
              <h1 className="ext-hero-title">
                مرکز منابع سفارش {activeSource ? `— ${activeSource.name}` : '(اسنپ‌فود، تپسی‌فود و ...)'}
              </h1>
              <p className="ext-hero-sub">
                ثبت سفارش با رنگ‌بندی اختصاصی هر پلتفرم، محاسبه دقیق کارمزد و سود واقعی، و جمع‌بندی یکپارچه با فروش سالن و سایت کافه
              </p>
            </div>
          </div>

          <div className="ext-hero-actions">
            {canCreate ? (
              <button type="button" className="ext-btn ext-btn-brand" onClick={openCreateSource}>
                + افزودن منبع جدید
              </button>
            ) : null}
          </div>
        </div>

        {/* ── Source Switcher Pills ──────────────────────────────────────── */}
        {sources.length > 0 && (
          <div className="ext-source-strip" role="tablist" aria-label="انتخاب منبع سفارش">
            {sources.map((src) => {
              const isSelected = activeSource?.id === src.id
              return (
                <button
                  key={src.id}
                  type="button"
                  className={`ext-source-pill ${isSelected ? 'is-active' : ''} ${!src.isActive ? 'is-inactive' : ''}`}
                  style={{ '--pill-color': src.themeColor }}
                  onClick={() => setSelectedSourceId(src.id)}
                >
                  <span className="ext-source-dot" />
                  <span>{src.name}</span>
                  <span className="ext-source-comm">کارمزد {toPersianNumber(src.commissionPercent)}٪</span>
                  {src.orderCount > 0 && (
                    <span className="ext-source-comm">{toPersianNumber(src.orderCount)} سفارش</span>
                  )}
                </button>
              )
            })}
          </div>
        )}

        {/* ── Navigation Tabs ────────────────────────────────────────────── */}
        <div className="ext-tabs">
          <button
            type="button"
            className={`ext-tab ${activeTab === 'pos' ? 'is-active' : ''}`}
            onClick={() => setActiveTab('pos')}
          >
            صندوق اختصاصی منبع (POS)
          </button>
          <button
            type="button"
            className={`ext-tab ${activeTab === 'report' ? 'is-active' : ''}`}
            onClick={() => setActiveTab('report')}
          >
            گزارش یکپارچه و حسابداری
          </button>
          <button
            type="button"
            className={`ext-tab ${activeTab === 'items' ? 'is-active' : ''}`}
            onClick={() => setActiveTab('items')}
          >
            آیتم‌ها و قیمت‌گذاری منبع
          </button>
          <button
            type="button"
            className={`ext-tab ${activeTab === 'settings' ? 'is-active' : ''}`}
            onClick={() => setActiveTab('settings')}
          >
            تنظیمات منابع و رنگ تم
          </button>
        </div>
      </section>

      {/* ── Feedback Banner ──────────────────────────────────────────────── */}
      {banner && (
        <div className={`ext-banner is-${banner.type}`}>
          <span>{banner.text}</span>
          <button type="button" className="ext-btn ext-btn-sm" onClick={() => setBanner(null)}>
            بستن
          </button>
        </div>
      )}

      {/* ── Empty State when no sources exist yet ────────────────────────── */}
      {!loadingSources && sources.length === 0 && activeTab !== 'settings' && activeTab !== 'report' && (
        <div className="ext-card ext-empty">
          <h3 style={{ margin: 0 }}>هنوز منبع سفارش خارجی تعریف نشده است</h3>
          <p style={{ margin: 0, maxWidth: 460 }}>
            ابتدا یک منبع مثل «اسنپ‌فود» یا «تپسی‌فود» بسازید، رنگ تم صندوق و درصد کارمزد آن را مشخص کنید و آیتم‌های منو را به آن اضافه کنید.
          </p>
          {canCreate ? (
            <button type="button" className="ext-btn ext-btn-brand" onClick={openCreateSource}>
              + ساخت اولین منبع سفارش
            </button>
          ) : null}
        </div>
      )}

      {/* ══════════════════════════════════════════════════════════════════ */}
      {/* TAB 1: BRAND-THEMED SOURCE POS                                    */}
      {/* ══════════════════════════════════════════════════════════════════ */}
      {activeTab === 'pos' && activeSource && (
        <section className="ext-pos-shell">
          <div className="ext-pos-ribbon">
            <div className="ext-pos-ribbon-title">
              <span>صندوق اختصاصی {activeSource.name}</span>
              {!activeSource.isActive && <span className="ext-pos-ribbon-chip">غیرفعال</span>}
            </div>
            <div className="ext-pos-ribbon-meta">
              {activeSource.syncPricesWithStore && (
                <span className="ext-pos-ribbon-chip">قیمت همسان با فروشگاه</span>
              )}
              <span className="ext-pos-ribbon-chip">کارمزد پلتفرم: {toPersianNumber(activeSource.commissionPercent)}٪</span>
              {activeSource.fixedFeePerOrder > 0 && (
                <span className="ext-pos-ribbon-chip">سهم پیک/ثابت: {formatToman(activeSource.fixedFeePerOrder)}</span>
              )}
              {activeSource.taxPercent > 0 && (
                <span className="ext-pos-ribbon-chip">مالیات: {toPersianNumber(activeSource.taxPercent)}٪</span>
              )}
              <span className="ext-pos-ribbon-chip">حسابداری مجزا از سالن</span>
            </div>
          </div>

          <div className="ext-pos-grid">
            {/* Catalog Column */}
            <div>
              <div className="ext-pos-toolbar">
                <input
                  type="text"
                  className="ext-input"
                  style={{ flex: '1 1 220px' }}
                  placeholder={`جستجوی آیتم در ${activeSource.name}...`}
                  value={posSearch}
                  onChange={(e) => setPosSearch(e.target.value)}
                />
                <button
                  type="button"
                  className="ext-btn"
                  onClick={() => setActiveTab('items')}
                >
                  مدیریت آیتم‌ها ({toPersianNumber(sourceItems.length)})
                </button>
              </div>

              {posCategories.length > 0 && (
                <div className="ext-cat-bar">
                  <button
                    type="button"
                    className={`ext-cat-chip ${posCategory === 'all' ? 'is-active' : ''}`}
                    onClick={() => setPosCategory('all')}
                  >
                    همه دسته‌ها
                  </button>
                  {posCategories.map((cat) => (
                    <button
                      key={cat.id}
                      type="button"
                      className={`ext-cat-chip ${posCategory === cat.id ? 'is-active' : ''}`}
                      onClick={() => setPosCategory(cat.id)}
                    >
                      {cat.name}
                    </button>
                  ))}
                </div>
              )}

              {loadingItems ? (
                <div className="ext-empty">در حال بارگذاری آیتم‌ها...</div>
              ) : filteredPosItems.length === 0 ? (
                <div className="ext-card ext-empty">
                  <p style={{ margin: 0 }}>
                    {sourceItems.length === 0
                      ? `هنوز هیچ آیتمی به «${activeSource.name}» اضافه نشده است.`
                      : 'آیتمی با این فیلتر پیدا نشد.'}
                  </p>
                  {sourceItems.length === 0 && (
                    <button type="button" className="ext-btn ext-btn-brand" onClick={() => setActiveTab('items')}>
                      افزودن آیتم‌ها به {activeSource.name}
                    </button>
                  )}
                </div>
              ) : (
                <div className="ext-items-grid">
                  {filteredPosItems.map((item) => {
                    const qtyInCart = cartQtyMap.get(item.menuItemId) || 0
                    return (
                      <button
                        key={item.menuItemId}
                        type="button"
                        className={`ext-item-card ${qtyInCart > 0 ? 'in-cart' : ''}`}
                        onClick={() => addToCart(item)}
                      >
                        {qtyInCart > 0 && <span className="ext-item-qty-badge">{toPersianNumber(qtyInCart)}</span>}
                        <span className="ext-item-cat">{item.categoryName}</span>
                        <span className="ext-item-name">{item.displayName}</span>
                        <span className="ext-item-price">{formatToman(item.sourcePrice)}</span>
                        <span className={`ext-item-profit ${item.estimatedNetProfit < 0 ? 'is-loss' : ''}`}>
                          سود خالص: {formatToman(item.estimatedNetProfit)}
                        </span>
                      </button>
                    )
                  })}
                </div>
              )}
            </div>

            {/* Cart & Live Accounting Panel */}
            <aside className="ext-cart-panel">
              <div className="ext-card-title" style={{ marginBottom: 4 }}>
                <span>سبد سفارش {activeSource.name}</span>
                {cart.length > 0 && (
                  <button type="button" className="ext-btn ext-btn-sm ext-btn-danger" onClick={() => setCart([])}>
                    پاک‌کردن
                  </button>
                )}
              </div>

              {cart.length === 0 ? (
                <div className="ext-empty" style={{ padding: '20px 10px' }}>
                  روی آیتم‌ها کلیک کنید تا به سفارش اضافه شوند
                </div>
              ) : (
                <div className="ext-cart-lines">
                  {cart.map((line) => (
                    <div key={line.menuItemId} className="ext-cart-line">
                      <div style={{ minWidth: 0 }}>
                        <div style={{ fontWeight: 800, fontSize: '0.86rem' }}>{line.displayName}</div>
                        <div style={{ fontSize: '0.75rem', opacity: 0.78 }}>
                          {formatToman(line.unitPrice)} × {toPersianNumber(line.quantity)} = {formatToman(line.unitPrice * line.quantity)}
                        </div>
                      </div>
                      <div className="ext-qty-ctrl">
                        <button type="button" className="ext-qty-btn" onClick={() => updateCartQty(line.menuItemId, 1)}>+</button>
                        <strong style={{ minWidth: 18, textAlign: 'center' }}>{toPersianNumber(line.quantity)}</strong>
                        <button type="button" className="ext-qty-btn" onClick={() => updateCartQty(line.menuItemId, -1)}>−</button>
                      </div>
                    </div>
                  ))}
                </div>
              )}

              <div className="ext-cart-meta-grid">
                <div>
                  <label className="ext-field-label">کد سفارش در پلتفرم</label>
                  <input
                    className="ext-input"
                    placeholder="مثلاً SNP-4821"
                    value={posRefCode}
                    onChange={(e) => setPosRefCode(e.target.value)}
                  />
                </div>
                <div>
                  <label className="ext-field-label">نام مشتری (اختیاری)</label>
                  <input
                    className="ext-input"
                    placeholder="مهمان"
                    value={posCustomerName}
                    onChange={(e) => setPosCustomerName(e.target.value)}
                  />
                </div>
                <div>
                  <label className="ext-field-label">هزینه بسته‌بندی (تومان)</label>
                  <input
                    className="ext-input"
                    inputMode="numeric"
                    value={posPackagingFee}
                    onChange={(e) => setPosPackagingFee(e.target.value)}
                  />
                </div>
                <div>
                  <label className="ext-field-label">سهم پیک / کارمزد ثابت (تومان)</label>
                  <input
                    className="ext-input"
                    inputMode="numeric"
                    value={posFixedFee}
                    onChange={(e) => setPosFixedFee(e.target.value)}
                  />
                </div>
                <div>
                  <label className="ext-field-label">تخفیف سفارش (تومان)</label>
                  <input
                    className="ext-input"
                    inputMode="numeric"
                    value={posDiscount}
                    onChange={(e) => setPosDiscount(e.target.value)}
                  />
                </div>
                <div>
                  <label className="ext-field-label">یادداشت سفارش (اختیاری)</label>
                  <input
                    className="ext-input"
                    placeholder="توضیحات پیک یا سفارش..."
                    value={posNote}
                    onChange={(e) => setPosNote(e.target.value)}
                  />
                </div>
              </div>

              {/* Live Financial Breakdown */}
              <div className="ext-breakdown">
                <div className="ext-breakdown-row">
                  <span>جمع آیتم‌ها</span>
                  <strong>{formatToman(posTotals.subtotal)}</strong>
                </div>
                {posTotals.packaging > 0 && (
                  <div className="ext-breakdown-row">
                    <span>هزینه بسته‌بندی</span>
                    <span>+ {formatToman(posTotals.packaging)}</span>
                  </div>
                )}
                {posTotals.discount > 0 && (
                  <div className="ext-breakdown-row is-fee">
                    <span>تخفیف</span>
                    <span>− {formatToman(posTotals.discount)}</span>
                  </div>
                )}
                <div className="ext-breakdown-row is-strong">
                  <span>فروش ناخالص (مبلغ مشتری)</span>
                  <span>{formatToman(posTotals.gross)}</span>
                </div>
                <div className="ext-breakdown-row is-fee">
                  <span>کارمزد پلتفرم ({toPersianNumber(posTotals.commPct)}٪)</span>
                  <span>− {formatToman(posTotals.commission)}</span>
                </div>
                {posTotals.fixedFee > 0 && (
                  <div className="ext-breakdown-row is-fee">
                    <span>سهم پیک / کارمزد ثابت سفارش</span>
                    <span>− {formatToman(posTotals.fixedFee)}</span>
                  </div>
                )}
                {posTotals.tax > 0 && (
                  <div className="ext-breakdown-row is-fee">
                    <span>مالیات ({toPersianNumber(posTotals.taxPct)}٪)</span>
                    <span>− {formatToman(posTotals.tax)}</span>
                  </div>
                )}
                <div className="ext-breakdown-row is-strong">
                  <span>دریافتی خالص از {activeSource.name}</span>
                  <span>{formatToman(posTotals.netReceivable)}</span>
                </div>
                <div className="ext-breakdown-row">
                  <span>بهای تمام‌شده مواد و بسته‌بندی (COGS)</span>
                  <span>− {formatToman(posTotals.totalCogs)}</span>
                </div>
                <div className={`ext-breakdown-row is-profit ${posTotals.netProfit < 0 ? 'is-loss' : ''}`}>
                  <span>سود خالص واقعی کافه</span>
                  <span>{formatToman(posTotals.netProfit)}</span>
                </div>
              </div>

              <div className="ext-pos-submit-row">
                {canCreate ? (
                  <>
                    <button
                      type="button"
                      className="ext-btn ext-btn-brand"
                      style={{ flex: '1 1 180px', padding: '12px 14px', fontSize: '0.9rem' }}
                      disabled={cart.length === 0 || submittingOrder}
                      onClick={() => handleSubmitPosOrder({ openInvoice: true })}
                    >
                      {submittingOrder ? 'در حال ثبت...' : 'ثبت + صدور فاکتور فروش'}
                    </button>
                    <button
                      type="button"
                      className="ext-btn"
                      style={{ padding: '12px 14px', fontSize: '0.86rem' }}
                      disabled={cart.length === 0 || submittingOrder}
                      onClick={() => handleSubmitPosOrder({ openInvoice: false })}
                    >
                      ثبت بدون چاپ
                    </button>
                  </>
                ) : (
                  <span style={{ fontSize: 12, opacity: 0.8 }}>
                    فقط مشاهده — ثبت سفارش نیازمند دسترسی ایجاد صندوق یا ویرایش سفارش‌ها است.
                  </span>
                )}
              </div>
              {lastSubmittedInvoice && (
                <button
                  type="button"
                  className="ext-btn ext-btn-sm"
                  style={{ width: '100%', marginTop: 8 }}
                  onClick={() => {
                    setInvoiceIncludeInternal(false)
                    setInvoiceModal(lastSubmittedInvoice)
                  }}
                >
                  مشاهده و چاپ آخرین فاکتور ثبت‌شده ({lastSubmittedInvoice.sourceName})
                </button>
              )}
            </aside>
          </div>
        </section>
      )}

      {/* ══════════════════════════════════════════════════════════════════ */}
      {/* TAB 2: CONSOLIDATED REPORT & ISOLATED LEDGER / SETTLEMENTS        */}
      {/* ══════════════════════════════════════════════════════════════════ */}
      {activeTab === 'report' && (
        <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
          {/* Date Filter Bar */}
          <div className="ext-card ext-filter-bar">
            <div className="ext-presets">
              {[
                { id: 'today', label: 'امروز' },
                { id: '7d', label: '۷ روز اخیر' },
                { id: '30d', label: '۳۰ روز اخیر' },
                { id: 'all', label: 'کل دوره' },
              ].map((p) => (
                <button
                  key={p.id}
                  type="button"
                  className={`ext-btn ext-btn-sm ${reportPreset === p.id ? 'ext-btn-brand' : ''}`}
                  onClick={() => applyPreset(p.id)}
                >
                  {p.label}
                </button>
              ))}
            </div>

            <div className="ext-date-inputs">
              <div style={{ width: 170 }}>
                <label className="ext-field-label">از تاریخ</label>
                <ShamsiDatePicker value={fromDate} onChange={(v) => { setReportPreset('custom'); setFromDate(v) }} showHint={false} />
              </div>
              <div style={{ width: 170 }}>
                <label className="ext-field-label">تا تاریخ</label>
                <ShamsiDatePicker value={toDate} onChange={(v) => { setReportPreset('custom'); setToDate(v) }} showHint={false} />
              </div>
              <button type="button" className="ext-btn ext-btn-brand" onClick={() => { fetchConsolidatedReport(); if (activeSource?.id) fetchSourceLedger(activeSource.id) }}>
                بروزرسانی گزارش
              </button>
            </div>
          </div>

          {/* Grand Consolidated KPIs */}
          {loadingReport && !report ? (
            <div className="ext-card ext-empty">در حال محاسبه گزارش یکپارچه...</div>
          ) : report ? (
            <>
              <div className="ext-kpi-grid">
                <div className="ext-kpi is-hero">
                  <span className="ext-kpi-label">ورودی کل یکپارچه (کافه + همه منابع)</span>
                  <span className="ext-kpi-value">{formatToman(report.grandGrossRevenue)}</span>
                  <span className="ext-kpi-sub">
                    مجموع {toPersianNumber(report.grandOrderCount)} سفارش • خالص دریافتی: {formatToman(report.grandNetRevenue)}
                  </span>
                </div>
                <div className="ext-kpi">
                  <span className="ext-kpi-label">سود خالص واقعی کل</span>
                  <span className={`ext-kpi-value ${report.grandNetProfit >= 0 ? 'ext-text-profit' : 'ext-text-loss'}`}>
                    {formatToman(report.grandNetProfit)}
                  </span>
                  <span className="ext-kpi-sub">
                    حاشیه سود خالص: {toPersianNumber(report.grandProfitMarginPercent)}٪ • بهای تمام‌شده: {formatToman(report.grandTotalCogs)}
                  </span>
                </div>
                <div className="ext-kpi">
                  <span className="ext-kpi-label">جمع کارمزد و کسورات پلتفرم‌ها</span>
                  <span className="ext-kpi-value ext-text-loss">{formatToman(report.grandTotalFees)}</span>
                  <span className="ext-kpi-sub">کارمزد درصدی + ثابت + مالیات منابع خارجی</span>
                </div>
                <div className="ext-kpi">
                  <span className="ext-kpi-label">مانده طلب از پلتفرم‌ها (کل دوره)</span>
                  <span className="ext-kpi-value">{formatToman(report.totalRemainingReceivables)}</span>
                  <span className="ext-kpi-sub">مبلغ تسویه‌نشده نزد پلتفرم‌های خارجی</span>
                </div>
              </div>

              {/* Channel Share Bar */}
              <div className="ext-card">
                <div className="ext-card-title">
                  <span>سهم هر کانال از کل فروش یکپارچه</span>
                  <span style={{ fontSize: '0.8rem', fontWeight: 600, opacity: 0.75 }}>
                    سالن (پوز): {formatToman(report.cafePosRevenue)} | سایت کافه: {formatToman(report.cafeOnlineRevenue)}
                  </span>
                </div>
                <div className="ext-share-bar">
                  {report.channels.map((ch, i) =>
                    ch.revenueSharePercent > 0 ? (
                      <div
                        key={ch.id ?? `cafe-${i}`}
                        className="ext-share-seg"
                        style={{ width: `${ch.revenueSharePercent}%`, background: ch.themeColor }}
                        title={`${ch.name}: ${toPersianNumber(ch.revenueSharePercent)}٪`}
                      />
                    ) : null,
                  )}
                </div>
                <div className="ext-share-legend">
                  {report.channels.map((ch, i) => (
                    <span key={ch.id ?? `leg-${i}`} className="ext-share-legend-item">
                      <span className="ext-source-dot" style={{ '--pill-color': ch.themeColor }} />
                      <span>{ch.name}:</span>
                      <strong>{toPersianNumber(ch.revenueSharePercent)}٪</strong>
                      <span style={{ opacity: 0.7 }}>({formatToman(ch.grossRevenue)})</span>
                    </span>
                  ))}
                </div>
              </div>

              {/* Unified Channel Table */}
              <div className="ext-card">
                <div className="ext-card-title">
                  <span>جدول مقایسه و جمع‌بندی یکپارچه کانال‌ها</span>
                </div>
                <div className="ext-table-wrap">
                  <table className="ext-table">
                    <thead>
                      <tr>
                        <th>کانال فروش</th>
                        <th>تعداد سفارش</th>
                        <th>فروش ناخالص</th>
                        <th>سهم کل</th>
                        <th>کارمزد و کسورات</th>
                        <th>دریافتی خالص</th>
                        <th>بهای تمام‌شده (COGS)</th>
                        <th>سود خالص واقعی</th>
                        <th>مانده طلب (کل)</th>
                      </tr>
                    </thead>
                    <tbody>
                      {report.channels.map((ch, idx) => (
                        <tr key={ch.id ?? `row-${idx}`}>
                          <td>
                            <span className="ext-channel-badge">
                              <span className="ext-source-dot" style={{ '--pill-color': ch.themeColor }} />
                              <span>{ch.name}</span>
                              {ch.kind === 'external' && (
                                <span className="ext-source-comm">{toPersianNumber(ch.commissionPercent)}٪</span>
                              )}
                            </span>
                          </td>
                          <td>{toPersianNumber(ch.orderCount)}</td>
                          <td><strong>{formatToman(ch.grossRevenue)}</strong></td>
                          <td>{toPersianNumber(ch.revenueSharePercent)}٪</td>
                          <td className={ch.totalFees > 0 ? 'ext-text-loss' : ''}>
                            {ch.totalFees > 0 ? `− ${formatToman(ch.totalFees)}` : '۰'}
                          </td>
                          <td><strong>{formatToman(ch.netRevenue)}</strong></td>
                          <td>{formatToman(ch.totalCogs)}</td>
                          <td className={ch.netProfit >= 0 ? 'ext-text-profit' : 'ext-text-loss'}>
                            {formatToman(ch.netProfit)}
                          </td>
                          <td>
                            {ch.kind === 'external' ? formatToman(ch.remainingReceivable) : 'تسویه آنی'}
                          </td>
                        </tr>
                      ))}
                    </tbody>
                    <tfoot>
                      <tr>
                        <td>جمع کل یکپارچه</td>
                        <td>{toPersianNumber(report.grandOrderCount)}</td>
                        <td>{formatToman(report.grandGrossRevenue)}</td>
                        <td>۱۰۰٪</td>
                        <td className="ext-text-loss">− {formatToman(report.grandTotalFees)}</td>
                        <td>{formatToman(report.grandNetRevenue)}</td>
                        <td>{formatToman(report.grandTotalCogs)}</td>
                        <td className={report.grandNetProfit >= 0 ? 'ext-text-profit' : 'ext-text-loss'}>
                          {formatToman(report.grandNetProfit)}
                        </td>
                        <td>{formatToman(report.totalRemainingReceivables)}</td>
                      </tr>
                    </tfoot>
                  </table>
                </div>
              </div>
            </>
          ) : null}

          {/* Selected Source Isolated Ledger & Settlements */}
          {activeSource && (
            <div className="ext-card">
              <div className="ext-card-title">
                <span className="ext-channel-badge">
                  <span className="ext-source-dot" style={{ '--pill-color': activeSource.themeColor }} />
                  <span>حسابداری مجزای «{activeSource.name}»</span>
                </span>
                <div style={{ display: 'flex', gap: 8 }}>
                  <button
                    type="button"
                    className={`ext-btn ext-btn-sm ${ledgerSubTab === 'orders' ? 'ext-btn-brand' : ''}`}
                    onClick={() => setLedgerSubTab('orders')}
                  >
                    دفتر سفارش‌ها ({toPersianNumber(sourceOrders?.totalCount ?? 0)})
                  </button>
                  <button
                    type="button"
                    className={`ext-btn ext-btn-sm ${ledgerSubTab === 'settlements' ? 'ext-btn-brand' : ''}`}
                    onClick={() => setLedgerSubTab('settlements')}
                  >
                    تسویه‌حساب با پلتفرم
                  </button>
                </div>
              </div>

              {ledgerSubTab === 'orders' ? (
                <>
                  <div style={{ display: 'flex', gap: 8, marginBottom: 12 }}>
                    <input
                      className="ext-input"
                      style={{ maxWidth: 320 }}
                      placeholder="جستجو با کد پلتفرم، نام مشتری یا یادداشت..."
                      value={orderSearch}
                      onChange={(e) => setOrderSearch(e.target.value)}
                    />
                    <button type="button" className="ext-btn" onClick={() => fetchSourceLedger(activeSource.id)}>
                      جستجو
                    </button>
                  </div>

                  {!sourceOrders || sourceOrders.items.length === 0 ? (
                    <div className="ext-empty">سفارشی در این بازه برای «{activeSource.name}» ثبت نشده است.</div>
                  ) : (
                    <div className="ext-table-wrap">
                      <table className="ext-table">
                        <thead>
                          <tr>
                            <th>تاریخ</th>
                            <th>کد پلتفرم</th>
                            <th>مشتری</th>
                            <th>اقلام</th>
                            <th>فروش ناخالص</th>
                            <th>کارمزد و کسورات</th>
                            <th>دریافتی خالص</th>
                            <th>بهای تمام‌شده</th>
                            <th>سود واقعی</th>
                            <th>عملیات</th>
                          </tr>
                        </thead>
                        <tbody>
                          {sourceOrders.items.map((ord) => {
                            const fees = ord.commissionAmount + ord.fixedFeeAmount + ord.taxAmount
                            const isOpen = expandedOrderId === ord.id
                            return (
                              <>
                                <tr key={ord.id}>
                                  <td>{formatDateTime(ord.orderedAt)}</td>
                                  <td><strong>{ord.externalReferenceCode || '—'}</strong></td>
                                  <td>
                                    {ord.customerName || 'مهمان'}
                                    {ord.customerPhone ? ` (${formatPhoneNumber(ord.customerPhone)})` : ''}
                                  </td>
                                  <td>
                                    <button
                                      type="button"
                                      className="ext-btn ext-btn-sm"
                                      onClick={() => setExpandedOrderId(isOpen ? null : ord.id)}
                                    >
                                      {toPersianNumber(ord.lines.length)} قلم {isOpen ? '▲' : '▼'}
                                    </button>
                                  </td>
                                  <td>{formatToman(ord.grossAmount)}</td>
                                  <td className="ext-text-loss">− {formatToman(fees)}</td>
                                  <td><strong>{formatToman(ord.netReceivableAmount)}</strong></td>
                                  <td>{formatToman(ord.totalCogs)}</td>
                                  <td className={ord.netProfitAmount >= 0 ? 'ext-text-profit' : 'ext-text-loss'}>
                                    {formatToman(ord.netProfitAmount)}
                                  </td>
                                  <td>
                                    <div style={{ display: 'inline-flex', gap: 6, flexWrap: 'wrap' }}>
                                      <button
                                        type="button"
                                        className="ext-btn ext-btn-sm"
                                        onClick={() => {
                                          setInvoiceIncludeInternal(false)
                                          setInvoiceModal(buildInvoiceFromOrder(ord))
                                        }}
                                      >
                                        فاکتور فروش
                                      </button>
                                      {canDelete ? (
                                        <button
                                          type="button"
                                          className="ext-btn ext-btn-sm ext-btn-danger"
                                          onClick={() => handleDeleteExternalOrder(ord.id)}
                                        >
                                          حذف
                                        </button>
                                      ) : null}
                                    </div>
                                  </td>
                                </tr>
                                {isOpen && (
                                  <tr key={`${ord.id}-detail`}>
                                    <td colSpan={10} style={{ whiteSpace: 'normal', background: 'var(--ext-brand-softer)' }}>
                                      <div style={{ display: 'flex', flexWrap: 'wrap', gap: 10 }}>
                                        {ord.lines.map((l) => (
                                          <span key={l.id} className="ext-source-comm" style={{ padding: '5px 10px' }}>
                                            {l.itemName} × {toPersianNumber(l.quantity)} ({formatToman(l.lineTotal)} | بهای تمام‌شده: {formatToman(l.lineCogs)})
                                          </span>
                                        ))}
                                      </div>
                                      {ord.note && <div style={{ marginTop: 6, fontSize: '0.8rem' }}>یادداشت: {ord.note}</div>}
                                    </td>
                                  </tr>
                                )}
                              </>
                            )
                          })}
                        </tbody>
                      </table>
                    </div>
                  )}
                </>
              ) : (
                /* Platform Settlements Manager */
                <div style={{ display: 'flex', flexDirection: 'column', gap: 14 }}>
                  {settlementsData && (
                    <div className="ext-kpi-grid" style={{ gridTemplateColumns: 'repeat(3, minmax(0, 1fr))' }}>
                      <div className="ext-kpi">
                        <span className="ext-kpi-label">کل دریافتی خالص از {activeSource.name}</span>
                        <span className="ext-kpi-value">{formatToman(settlementsData.totalReceivable)}</span>
                      </div>
                      <div className="ext-kpi">
                        <span className="ext-kpi-label">کل مبالغ واریزشده (تسویه)</span>
                        <span className="ext-kpi-value ext-text-profit">{formatToman(settlementsData.totalSettled)}</span>
                      </div>
                      <div className="ext-kpi is-hero">
                        <span className="ext-kpi-label">مانده طلب فعلی</span>
                        <span className="ext-kpi-value">{formatToman(settlementsData.remainingBalance)}</span>
                      </div>
                    </div>
                  )}

                  <form className="ext-bulk-bar" onSubmit={handleCreateSettlement}>
                    <div style={{ flex: '1 1 160px' }}>
                      <label className="ext-field-label">مبلغ واریزی (تومان)</label>
                      <input
                        className="ext-input"
                        inputMode="numeric"
                        placeholder="مثلاً 25000000"
                        value={settlementAmount}
                        onChange={(e) => setSettlementAmount(e.target.value)}
                        required
                      />
                    </div>
                    <div style={{ flex: '1 1 160px' }}>
                      <label className="ext-field-label">شماره پیگیری بانکی</label>
                      <input
                        className="ext-input"
                        placeholder="اختیاری"
                        value={settlementRef}
                        onChange={(e) => setSettlementRef(e.target.value)}
                      />
                    </div>
                    <div style={{ flex: '2 1 200px' }}>
                      <label className="ext-field-label">توضیحات</label>
                      <input
                        className="ext-input"
                        placeholder="مثلاً تسویه هفته اول..."
                        value={settlementNote}
                        onChange={(e) => setSettlementNote(e.target.value)}
                      />
                    </div>
                    {canUpdate ? (
                      <button type="submit" className="ext-btn ext-btn-brand" disabled={savingSettlement}>
                        {savingSettlement ? 'در حال ثبت...' : '+ ثبت واریزی پلتفرم'}
                      </button>
                    ) : null}
                  </form>

                  {!settlementsData || settlementsData.items.length === 0 ? (
                    <div className="ext-empty">هنوز واریزی تسویه‌ای ثبت نشده است.</div>
                  ) : (
                    <div className="ext-table-wrap">
                      <table className="ext-table">
                        <thead>
                          <tr>
                            <th>تاریخ واریز</th>
                            <th>مبلغ واریزی</th>
                            <th>کد پیگیری</th>
                            <th>توضیحات</th>
                            <th>عملیات</th>
                          </tr>
                        </thead>
                        <tbody>
                          {settlementsData.items.map((st) => (
                            <tr key={st.id}>
                              <td>{formatDateTime(st.settledAt)}</td>
                              <td className="ext-text-profit">{formatToman(st.amount)}</td>
                              <td>{st.referenceCode || '—'}</td>
                              <td>{st.note || '—'}</td>
                              <td>
                                {canDelete ? (
                                  <button
                                    type="button"
                                    className="ext-btn ext-btn-sm ext-btn-danger"
                                    onClick={() => handleDeleteSettlement(st.id)}
                                  >
                                    حذف
                                  </button>
                                ) : null}
                              </td>
                            </tr>
                          ))}
                        </tbody>
                      </table>
                    </div>
                  )}
                </div>
              )}
            </div>
          )}
        </div>
      )}

      {/* ══════════════════════════════════════════════════════════════════ */}
      {/* TAB 3: PER-SOURCE ITEMS & MARKUP PRICING                          */}
      {/* ══════════════════════════════════════════════════════════════════ */}
      {activeTab === 'items' && activeSource && (
        <section className="ext-card">
          <div className="ext-card-title">
            <span>آیتم‌های منو و قیمت‌گذاری در «{activeSource.name}»</span>
            <div style={{ display: 'flex', flexWrap: 'wrap', gap: 8 }}>
              {canUpdate && !activeSource.syncPricesWithStore && draftItems.length > 0 && (
                <button
                  type="button"
                  className="ext-btn"
                  onClick={handleSyncAllPricesToStore}
                >
                  همسان‌سازی همه با قیمت فروشگاه
                </button>
              )}
              {canUpdate ? (
                <button
                  type="button"
                  className="ext-btn ext-btn-brand"
                  disabled={savingItems}
                  onClick={handleSaveSourceItems}
                >
                  {savingItems ? 'در حال ذخیره...' : `ذخیره آیتم‌های ${activeSource.name} (${toPersianNumber(draftItems.length)})`}
                </button>
              ) : null}
            </div>
          </div>

          {activeSource.syncPricesWithStore && (
            <div className="ext-banner is-success" style={{ marginBottom: 14 }}>
              <span>
                حالت <strong>«همسان‌سازی خودکار با قیمت فروشگاه»</strong> برای «{activeSource.name}» فعال است. قیمت همه آیتم‌ها دقیقاً برابر منوی کافه است و با هر تغییر قیمت در منو، خودکار بروزرسانی می‌شود (کارمزد پلتفرم و سهم پیک از کل سفارش کسر می‌گردد).
              </span>
              {canUpdate ? (
                <button type="button" className="ext-btn ext-btn-sm" onClick={() => openEditSource(activeSource)}>
                  تغییر تنظیمات
                </button>
              ) : null}
            </div>
          )}

          {/* Bulk Add by Category with Markup % */}
          <div className="ext-bulk-bar">
            <div style={{ flex: '1 1 200px' }}>
              <label className="ext-field-label">افزودن گروهی از دسته‌بندی</label>
              <select
                className="ext-input"
                value={bulkCategoryId}
                onChange={(e) => setBulkCategoryId(e.target.value)}
              >
                <option value="">انتخاب دسته‌بندی...</option>
                <option value="__all__">همه آیتم‌های فعال منو</option>
                {catalogCategories.map((cat) => (
                  <option key={cat.id} value={cat.id}>{cat.name}</option>
                ))}
              </select>
            </div>
            {!activeSource.syncPricesWithStore && (
              <div style={{ width: 155 }}>
                <label className="ext-field-label">ضریب اختلاف قیمت (٪)</label>
                <input
                  className="ext-input"
                  inputMode="decimal"
                  placeholder="0 = هم‌قیمت فروشگاه"
                  value={bulkMarkupPercent}
                  onChange={(e) => setBulkMarkupPercent(e.target.value)}
                />
              </div>
            )}
            {canUpdate ? (
              <button type="button" className="ext-btn ext-btn-brand" onClick={handleBulkAddCategory}>
                + افزودن دسته
              </button>
            ) : null}

            <div style={{ flex: '1 1 210px' }}>
              <label className="ext-field-label">یا افزودن تکی آیتم</label>
              <select
                className="ext-input"
                value={addSingleMenuId}
                onChange={(e) => setAddSingleMenuId(e.target.value)}
              >
                <option value="">انتخاب آیتم...</option>
                {unassignedCatalogItems.map((m) => (
                  <option key={m.menuItemId} value={m.menuItemId}>
                    {m.persianName} ({formatToman(m.basePrice)})
                  </option>
                ))}
              </select>
            </div>
            {canUpdate ? (
              <button type="button" className="ext-btn" onClick={handleAddSingleItem} disabled={!addSingleMenuId}>
                + افزودن تکی
              </button>
            ) : null}
          </div>

          {draftItems.length === 0 ? (
            <div className="ext-empty">
              هنوز آیتمی اضافه نشده است. از نوار بالا یک دسته‌بندی یا آیتم انتخاب کنید.
            </div>
          ) : (
            <div className="ext-table-wrap">
              <table className="ext-table">
                <thead>
                  <tr>
                    <th>آیتم منو</th>
                    <th>نام دلخواه در پلتفرم</th>
                    <th>قیمت کافه</th>
                    <th>قیمت در {activeSource.name} (تومان)</th>
                    <th>بهای تمام‌شده</th>
                    <th>کارمزد تقریبی</th>
                    <th>سود خالص هر عدد</th>
                    <th>وضعیت</th>
                    <th>حذف</th>
                  </tr>
                </thead>
                <tbody>
                  {draftItems.map((row, idx) => {
                    const price = activeSource.syncPricesWithStore ? row.basePrice : parseNum(row.sourcePrice, 0)
                    const estFee = Math.round((price * ((activeSource.commissionPercent || 0) + (activeSource.taxPercent || 0))) / 100)
                    const estProfit = price - estFee - row.unitCogs
                    return (
                      <tr key={row.menuItemId}>
                        <td>
                          <strong>{row.persianName}</strong>
                          <div style={{ fontSize: '0.73rem', opacity: 0.7 }}>{row.categoryName}</div>
                        </td>
                        <td>
                          <input
                            className="ext-input"
                            style={{ minWidth: 140 }}
                            placeholder={row.persianName}
                            value={row.customName}
                            onChange={(e) => {
                              const val = e.target.value
                              setDraftItems((prev) => prev.map((r, i) => (i === idx ? { ...r, customName: val } : r)))
                            }}
                          />
                        </td>
                        <td>{formatToman(row.basePrice)}</td>
                        <td>
                          {activeSource.syncPricesWithStore ? (
                            <span className="ext-source-comm" style={{ padding: '5px 10px' }}>
                              {formatToman(row.basePrice)} (همسان با کافه)
                            </span>
                          ) : (
                            <input
                              className="ext-input"
                              style={{ width: 125 }}
                              inputMode="numeric"
                              value={row.sourcePrice}
                              onChange={(e) => {
                                const val = e.target.value
                                setDraftItems((prev) => prev.map((r, i) => (i === idx ? { ...r, sourcePrice: val } : r)))
                              }}
                            />
                          )}
                        </td>
                        <td>{formatToman(row.unitCogs)}</td>
                        <td className="ext-text-loss">− {formatToman(estFee)}</td>
                        <td className={estProfit >= 0 ? 'ext-text-profit' : 'ext-text-loss'}>
                          {formatToman(estProfit)}
                        </td>
                        <td>
                          <input
                            type="checkbox"
                            checked={row.isAvailable}
                            onChange={(e) => {
                              const checked = e.target.checked
                              setDraftItems((prev) => prev.map((r, i) => (i === idx ? { ...r, isAvailable: checked } : r)))
                            }}
                          />
                        </td>
                        <td>
                          <button
                            type="button"
                            className="ext-btn ext-btn-sm ext-btn-danger"
                            onClick={() => setDraftItems((prev) => prev.filter((_, i) => i !== idx))}
                          >
                            حذف
                          </button>
                        </td>
                      </tr>
                    )
                  })}
                </tbody>
              </table>
            </div>
          )}
        </section>
      )}

      {/* ══════════════════════════════════════════════════════════════════ */}
      {/* TAB 4: SOURCES MANAGER & LIVE THEME STUDIO                        */}
      {/* ══════════════════════════════════════════════════════════════════ */}
      {activeTab === 'settings' && (
        <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
          {editorOpen && (
            <form className="ext-card" onSubmit={handleSaveSource} style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
              <div className="ext-card-title">
                <span>{sourceForm.id ? `ویرایش منبع «${sourceForm.name}»` : 'تعریف منبع سفارش جدید'}</span>
                <button type="button" className="ext-btn ext-btn-sm" onClick={() => setEditorOpen(false)}>
                  انصراف
                </button>
              </div>

              <div className="ext-form-grid">
                <div>
                  <label className="ext-field-label">نام منبع سفارش *</label>
                  <input
                    className="ext-input"
                    placeholder="مثلاً اسنپ‌فود یا تپسی‌فود"
                    value={sourceForm.name}
                    onChange={(e) => setSourceForm((p) => ({ ...p, name: e.target.value }))}
                    required
                  />
                </div>
                <div>
                  <label className="ext-field-label">توضیح کوتاه (اختیاری)</label>
                  <input
                    className="ext-input"
                    placeholder="مثلاً قرارداد ۱۵٪ با تسویه هفتگی"
                    value={sourceForm.description}
                    onChange={(e) => setSourceForm((p) => ({ ...p, description: e.target.value }))}
                  />
                </div>
                <div>
                  <label className="ext-field-label">درصد کارمزد پلتفرم (٪)</label>
                  <input
                    className="ext-input"
                    inputMode="decimal"
                    value={sourceForm.commissionPercent}
                    onChange={(e) => setSourceForm((p) => ({ ...p, commissionPercent: e.target.value }))}
                  />
                </div>
                <div>
                  <label className="ext-field-label">سهم پیک / کارمزد ثابت هر سفارش (تومان)</label>
                  <input
                    className="ext-input"
                    inputMode="numeric"
                    value={sourceForm.fixedFeePerOrder}
                    onChange={(e) => setSourceForm((p) => ({ ...p, fixedFeePerOrder: e.target.value }))}
                  />
                </div>
                <div>
                  <label className="ext-field-label">درصد مالیات (٪)</label>
                  <input
                    className="ext-input"
                    inputMode="decimal"
                    value={sourceForm.taxPercent}
                    onChange={(e) => setSourceForm((p) => ({ ...p, taxPercent: e.target.value }))}
                  />
                </div>
                <div>
                  <label className="ext-field-label">هزینه بسته‌بندی پیش‌فرض (تومان)</label>
                  <input
                    className="ext-input"
                    inputMode="numeric"
                    value={sourceForm.defaultPackagingFee}
                    onChange={(e) => setSourceForm((p) => ({ ...p, defaultPackagingFee: e.target.value }))}
                  />
                </div>
                <div>
                  <label className="ext-field-label">چرخه تسویه پلتفرم (روز)</label>
                  <input
                    className="ext-input"
                    inputMode="numeric"
                    value={sourceForm.settlementDays}
                    onChange={(e) => setSourceForm((p) => ({ ...p, settlementDays: e.target.value }))}
                  />
                </div>
                <div style={{ display: 'flex', flexDirection: 'column', justifyContent: 'center', gap: 9 }}>
                  <label style={{ display: 'inline-flex', alignItems: 'flex-start', gap: 8, fontSize: '0.86rem', fontWeight: 700, cursor: 'pointer' }}>
                    <input
                      type="checkbox"
                      style={{ marginTop: 3 }}
                      checked={sourceForm.syncPricesWithStore}
                      onChange={(e) => setSourceForm((p) => ({ ...p, syncPricesWithStore: e.target.checked }))}
                    />
                    <span>
                      قیمت آیتم‌ها همیشه دقیقاً برابر قیمت فروشگاه (منوی کافه) باشد
                      <span style={{ display: 'block', fontSize: '0.75rem', fontWeight: 500, opacity: 0.78 }}>
                        مناسب اسنپ‌فود و قراردادهای هم‌قیمت با فروشگاه؛ کارمزد پلتفرم و سهم پیک از کل سفارش کسر می‌شود.
                      </span>
                    </span>
                  </label>
                  <label style={{ display: 'inline-flex', alignItems: 'center', gap: 8, fontSize: '0.86rem', fontWeight: 700, cursor: 'pointer' }}>
                    <input
                      type="checkbox"
                      checked={sourceForm.deductInventory}
                      onChange={(e) => setSourceForm((p) => ({ ...p, deductInventory: e.target.checked }))}
                    />
                    کسر خودکار موجودی انبار/مواد هنگام ثبت سفارش
                  </label>
                  <label style={{ display: 'inline-flex', alignItems: 'center', gap: 8, fontSize: '0.86rem', fontWeight: 700, cursor: 'pointer' }}>
                    <input
                      type="checkbox"
                      checked={sourceForm.isActive}
                      onChange={(e) => setSourceForm((p) => ({ ...p, isActive: e.target.checked }))}
                    />
                    منبع فعال باشد
                  </label>
                </div>
              </div>

              {/* Custom POS Theme Color Picker + Live Preview */}
              <div className="ext-form-grid" style={{ alignItems: 'center' }}>
                <div>
                  <label className="ext-field-label">رنگ تم اختصاصی صفحه صندوق (POS)</label>
                  <div className="ext-swatches">
                    {BRAND_PRESETS.map((preset) => (
                      <button
                        key={preset.color}
                        type="button"
                        className={`ext-swatch ${sourceForm.themeColor.toUpperCase() === preset.color ? 'is-selected' : ''}`}
                        style={{ background: preset.color }}
                        title={preset.label}
                        onClick={() => setSourceForm((p) => ({ ...p, themeColor: preset.color }))}
                      />
                    ))}
                    <input
                      type="color"
                      value={sourceForm.themeColor}
                      onChange={(e) => setSourceForm((p) => ({ ...p, themeColor: e.target.value.toUpperCase() }))}
                      style={{ width: 38, height: 32, border: 'none', background: 'transparent', cursor: 'pointer' }}
                      title="انتخاب رنگ دلخواه"
                    />
                    <code style={{ fontSize: '0.8rem', direction: 'ltr' }}>{sourceForm.themeColor}</code>
                  </div>
                </div>

                <div className="ext-mini-preview" style={{ '--preview-color': sourceForm.themeColor }}>
                  <div className="ext-mini-preview-bar">
                    <span>پیش‌نمایش صندوق {sourceForm.name || 'منبع جدید'}</span>
                    <span>کارمزد {toPersianNumber(parseNum(sourceForm.commissionPercent, 0))}٪</span>
                  </div>
                  <div style={{ fontSize: '0.78rem', opacity: 0.85 }}>
                    تمامی دکمه‌ها، کادرها و نوار بالای صندوق این منبع دقیقاً با این رنگ نمایش داده می‌شوند تا صندوقدار در یک نگاه آن را تشخیص دهد.
                  </div>
                </div>
              </div>

              <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 10 }}>
                <button type="button" className="ext-btn" onClick={() => setEditorOpen(false)}>
                  بستن
                </button>
                {(sourceForm.id ? canUpdate : canCreate) ? (
                  <button type="submit" className="ext-btn ext-btn-brand" disabled={savingSource}>
                    {savingSource ? 'در حال ذخیره...' : sourceForm.id ? 'ذخیره تغییرات منبع' : 'ایجاد منبع سفارش'}
                  </button>
                ) : null}
              </div>
            </form>
          )}

          {/* Sources Cards Grid */}
          <div className="ext-sources-grid">
            {sources.map((src) => (
              <div key={src.id} className="ext-source-card" style={{ '--card-color': src.themeColor }}>
                <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 8 }}>
                  <span className="ext-channel-badge" style={{ fontSize: '1rem' }}>
                    <span className="ext-source-dot" style={{ '--pill-color': src.themeColor }} />
                    <span>{src.name}</span>
                  </span>
                  <span className="ext-source-comm">{src.isActive ? 'فعال' : 'غیرفعال'}</span>
                </div>

                {src.description && (
                  <p style={{ margin: 0, fontSize: '0.8rem', opacity: 0.78 }}>{src.description}</p>
                )}

                <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 8, fontSize: '0.8rem' }}>
                  <div>کارمزد: <strong>{toPersianNumber(src.commissionPercent)}٪</strong></div>
                  <div>آیتم‌ها: <strong>{toPersianNumber(src.itemCount)}</strong></div>
                  <div>سفارش‌ها: <strong>{toPersianNumber(src.orderCount)}</strong></div>
                  <div>مانده طلب: <strong>{formatToman(src.remainingReceivable)}</strong></div>
                </div>

                <div style={{ display: 'flex', flexWrap: 'wrap', gap: 7, marginTop: 'auto' }}>
                  <button
                    type="button"
                    className="ext-btn ext-btn-sm"
                    onClick={() => { setSelectedSourceId(src.id); setActiveTab('pos') }}
                  >
                    بازکردن صندوق
                  </button>
                  <button
                    type="button"
                    className="ext-btn ext-btn-sm"
                    onClick={() => { setSelectedSourceId(src.id); setActiveTab('items') }}
                  >
                    آیتم‌ها
                  </button>
                  {canUpdate ? (
                    <button
                      type="button"
                      className="ext-btn ext-btn-sm"
                      onClick={() => openEditSource(src)}
                    >
                      ویرایش
                    </button>
                  ) : null}
                  {canDelete ? (
                    <button
                      type="button"
                      className="ext-btn ext-btn-sm ext-btn-danger"
                      onClick={() => handleDeleteSource(src)}
                    >
                      حذف
                    </button>
                  ) : null}
                </div>
              </div>
            ))}
          </div>
        </div>
      )}

      {/* ══════════════════════════════════════════════════════════════════ */}
      {/* DEDICATED SALES INVOICE MODAL (Thermal 80mm & Formal A5/A4 Print) */}
      {/* ══════════════════════════════════════════════════════════════════ */}
      {invoiceModal && (
        <div className="ext-inv-backdrop" onClick={() => setInvoiceModal(null)}>
          <div className="ext-inv-modal" role="dialog" aria-modal="true" onClick={(e) => e.stopPropagation()}>
            <div className="ext-inv-head">
              <div>
                <h3>فاکتور فروش — {invoiceModal.sourceName}</h3>
                <p className="ext-hero-sub">
                  کد سفارش: <strong dir="ltr">{invoiceModal.referenceCode || '—'}</strong> · تاریخ: {invoiceModal.orderedAtLabel}
                </p>
              </div>
              <button type="button" className="ext-btn ext-btn-sm" onClick={() => setInvoiceModal(null)}>
                بستن
              </button>
            </div>

            <div className="ext-inv-meta">
              <span>مشتری: <strong>{invoiceModal.customerName || 'مهمان'}</strong></span>
              {invoiceModal.customerPhone && (
                <span>تلفن: <strong dir="ltr">{invoiceModal.customerPhone}</strong></span>
              )}
            </div>

            <div className="ext-table-wrap">
              <table className="ext-table">
                <thead>
                  <tr>
                    <th>شرح کالا</th>
                    <th style={{ textAlign: 'center' }}>تعداد</th>
                    <th>فی واحد</th>
                    <th>مبلغ کل</th>
                  </tr>
                </thead>
                <tbody>
                  {(invoiceModal.lines || []).map((l, idx) => (
                    <tr key={idx}>
                      <td><strong>{l.itemName}</strong></td>
                      <td style={{ textAlign: 'center' }}>{toPersianNumber(l.quantity)}</td>
                      <td>{formatToman(l.unitPrice)}</td>
                      <td><strong>{formatToman(l.lineTotal)}</strong></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>

            <div className="ext-inv-totals">
              <div>
                <span>جمع اقلام</span>
                <span>{formatToman(invoiceModal.subtotal)}</span>
              </div>
              {invoiceModal.packagingFee > 0 && (
                <div>
                  <span>هزینه بسته‌بندی</span>
                  <span>+ {formatToman(invoiceModal.packagingFee)}</span>
                </div>
              )}
              {invoiceModal.discountAmount > 0 && (
                <div>
                  <span>تخفیف</span>
                  <span>− {formatToman(invoiceModal.discountAmount)}</span>
                </div>
              )}
              <div className="is-grand">
                <span>جمع کل فاکتور فروش</span>
                <strong>{formatToman(invoiceModal.grossAmount)}</strong>
              </div>
            </div>

            {invoiceModal.note && (
              <div className="ext-inv-note">یادداشت: {invoiceModal.note}</div>
            )}

            <label className="ext-inv-internal-toggle">
              <input
                type="checkbox"
                checked={invoiceIncludeInternal}
                onChange={(e) => setInvoiceIncludeInternal(e.target.checked)}
              />
              <span>درج اطلاعات داخلی مدیریت (کمیسیون، COGS و سود خالص) در چاپ</span>
            </label>

            <div className="ext-inv-actions">
              <button
                type="button"
                className="ext-btn ext-btn-brand"
                onClick={() => openPrintableSalesInvoice(invoiceModal, { mode: 'thermal', includeInternal: invoiceIncludeInternal })}
              >
                چاپ فیش حرارتی (۸۰mm)
              </button>
              <button
                type="button"
                className="ext-btn"
                onClick={() => openPrintableSalesInvoice(invoiceModal, { mode: 'a5', includeInternal: invoiceIncludeInternal })}
              >
                چاپ فاکتور رسمی (A5)
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  )
}
