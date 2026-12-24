import vazirRegularUrl from '../assets/fonts/Vazirmatn-Regular.woff2?inline'
import vazirBoldUrl from '../assets/fonts/Vazirmatn-Bold.woff2?inline'
import vazirExtraBoldUrl from '../assets/fonts/Vazirmatn-ExtraBold.woff2?inline'
import { toPersianNumber } from './adminFormatters'

let fontsPromise = null

function formatToman(value) {
  const rounded = Math.round(Number(value) || 0)
  return `${toPersianNumber(rounded)} تومان`
}

/**
 * Guarantees bundled Vazirmatn fonts are fully loaded into document.fonts
 * before rendering a single glyph onto canvas. Prevents any fallback font
 * or garbled Persian characters on thermal printers.
 */
async function ensureReceiptFonts() {
  if (typeof FontFace === 'undefined' || !document.fonts) return
  if (!fontsPromise) {
    fontsPromise = (async () => {
      const specs = [
        { family: 'SugaristaReceipt', url: vazirRegularUrl, weight: '400' },
        { family: 'SugaristaReceipt', url: vazirBoldUrl, weight: '700' },
        { family: 'SugaristaReceipt', url: vazirExtraBoldUrl, weight: '800' },
      ]
      for (const spec of specs) {
        const ff = new FontFace(spec.family, `url(${spec.url})`, {
          weight: spec.weight,
          style: 'normal',
        })
        await ff.load()
        document.fonts.add(ff)
      }
      await document.fonts.ready
    })().catch(() => {
      // Allow retry on next print if transient load error occurred
      fontsPromise = null
    })
  }
  await fontsPromise
}

function wrapTextLines(ctx, text, maxWidth) {
  const clean = String(text ?? '').replace(/\s+/g, ' ').trim()
  if (!clean) return ['']
  const words = clean.split(' ')
  const lines = []
  let current = ''

  for (const word of words) {
    const candidate = current ? `${current} ${word}` : word
    if (ctx.measureText(candidate).width <= maxWidth) {
      current = candidate
    } else {
      if (current) lines.push(current)
      current = word
    }
  }
  if (current) lines.push(current)
  return lines
}

function drawDashedRule(ctx, x1, x2, y, dash = [8, 6], lineWidth = 2) {
  ctx.save()
  ctx.strokeStyle = '#000000'
  ctx.lineWidth = lineWidth
  ctx.setLineDash(dash)
  ctx.beginPath()
  ctx.moveTo(x1, y)
  ctx.lineTo(x2, y)
  ctx.stroke()
  ctx.restore()
}

function drawSolidRule(ctx, x1, x2, y, lineWidth = 2.5) {
  ctx.save()
  ctx.strokeStyle = '#000000'
  ctx.lineWidth = lineWidth
  ctx.beginPath()
  ctx.moveTo(x1, y)
  ctx.lineTo(x2, y)
  ctx.stroke()
  ctx.restore()
}

function drawRoundedRect(ctx, x, y, w, h, r) {
  ctx.beginPath()
  ctx.moveTo(x + r, y)
  ctx.lineTo(x + w - r, y)
  ctx.quadraticCurveTo(x + w, y, x + w, y + r)
  ctx.lineTo(x + w, y + h - r)
  ctx.quadraticCurveTo(x + w, y + h, x + w - r, y + h)
  ctx.lineTo(x + r, y + h)
  ctx.quadraticCurveTo(x, y + h, x, y + h - r)
  ctx.lineTo(x, y + r)
  ctx.quadraticCurveTo(x, y, x + r, y)
  ctx.closePath()
}

/**
 * Renders a crisp, ultra-minimal 80mm thermal sales invoice as a lossless
 * black-and-white bitmap PNG data URL (1152px wide — 2x 576px 203dpi head).
 * Because thermal drivers receive pure pixels with pre-shaped Persian glyphs,
 * garbled/random characters are completely eliminated across macOS/Windows/Linux.
 */
export async function renderThermalInvoicePng(invoice, { includeInternal = false } = {}) {
  await ensureReceiptFonts()

  const W = 576 // Standard 80mm printable dots at 203dpi
  const SCALE = 2 // 2x oversampling -> razor sharp 1152px bitmap
  const PAD_X = 20
  const CONTENT_W = W - PAD_X * 2
  const QTY_X = PAD_X + 188
  const FONT = '"SugaristaReceipt", Vazirmatn, Tahoma, sans-serif'

  const lines = Array.isArray(invoice?.lines) ? invoice.lines : []

  // First pass: measure exact canvas height
  const measureCanvas = document.createElement('canvas')
  measureCanvas.width = 16
  measureCanvas.height = 16
  const mctx = measureCanvas.getContext('2d')

  let h = 28 // top padding
  h += 54 // Brand title
  h += 32 // Subtitle
  h += 58 // Source pill badge
  h += 22 // Divider

  // Meta rows
  const metaRows = [
    { label: 'تاریخ', value: invoice?.orderedAtLabel || '—', ltr: false },
    { label: 'کد سفارش', value: invoice?.referenceCode || '—', ltr: true },
    { label: 'مشتری', value: invoice?.customerName || 'مهمان', ltr: false },
  ]
  if (invoice?.customerPhone) {
    metaRows.push({ label: 'تلفن', value: invoice.customerPhone, ltr: true })
  }
  h += metaRows.length * 36 + 16

  // Table header
  h += 48

  // Measure each item line (with wrapping for long names)
  mctx.font = `700 23px ${FONT}`
  const measuredItems = lines.map((l) => {
    const qtyText = toPersianNumber(l.quantity)
    const priceText = formatToman(l.lineTotal ?? Number(l.unitPrice || 0) * Number(l.quantity || 0))
    const wrapped = wrapTextLines(mctx, l.itemName || 'آیتم', CONTENT_W - 235)
    const rowHeight = Math.max(46, wrapped.length * 30 + 18)
    return { wrapped, qtyText, priceText, rowHeight }
  })
  h += measuredItems.reduce((acc, r) => acc + r.rowHeight, 0) + 16

  // Summary rows
  const summaryRows = [{ label: 'جمع اقلام', value: formatToman(invoice?.subtotal || 0) }]
  if (Number(invoice?.packagingFee) > 0) {
    summaryRows.push({ label: 'هزینه بسته‌بندی', value: `+ ${formatToman(invoice.packagingFee)}` })
  }
  if (Number(invoice?.discountAmount) > 0) {
    summaryRows.push({ label: 'تخفیف', value: `- ${formatToman(invoice.discountAmount)}` })
  }
  h += 18 + summaryRows.length * 36 + 74 // Grand total pill

  // Optional note
  let noteLines = []
  if (invoice?.note) {
    mctx.font = `400 20px ${FONT}`
    noteLines = wrapTextLines(mctx, invoice.note, CONTENT_W - 28)
    h += 32 + 34 + noteLines.length * 28 + 16
  }

  // Optional internal box
  if (includeInternal) {
    h += 30 + 44 + 4 * 34 + 22
  }

  // Footer
  h += 54 + 32

  // Second pass: crisp white-background, pure black-ink render
  const canvas = document.createElement('canvas')
  canvas.width = W * SCALE
  canvas.height = Math.ceil(h) * SCALE
  const ctx = canvas.getContext('2d')
  ctx.scale(SCALE, SCALE)

  ctx.fillStyle = '#FFFFFF'
  ctx.fillRect(0, 0, W, Math.ceil(h))

  ctx.fillStyle = '#000000'
  ctx.textBaseline = 'middle'

  let y = 28

  // Header Brand
  ctx.direction = 'rtl'
  ctx.textAlign = 'center'
  ctx.font = `800 40px ${FONT}`
  ctx.fillText('شوگریستا', W / 2, y + 22)
  y += 54

  ctx.font = `400 22px ${FONT}`
  ctx.fillText('فاکتور فروش', W / 2, y + 10)
  y += 32

  // Channel Pill Badge
  const badgeText = `کانال فروش: ${invoice?.sourceName || ''}`
  ctx.font = `700 22px ${FONT}`
  const badgeW = Math.min(CONTENT_W, Math.max(220, ctx.measureText(badgeText).width + 44))
  const badgeH = 42
  drawRoundedRect(ctx, (W - badgeW) / 2, y, badgeW, badgeH, 21)
  ctx.strokeStyle = '#000000'
  ctx.lineWidth = 2.2
  ctx.stroke()
  ctx.fillStyle = '#000000'
  ctx.fillText(badgeText, W / 2, y + badgeH / 2 + 1)
  y += badgeH + 18

  drawDashedRule(ctx, PAD_X, W - PAD_X, y, [8, 6], 1.8)
  y += 18

  // Metadata rows
  for (const row of metaRows) {
    ctx.direction = 'rtl'
    ctx.textAlign = 'right'
    ctx.font = `700 22px ${FONT}`
    ctx.fillText(`${row.label}:`, W - PAD_X, y + 15)

    ctx.direction = row.ltr ? 'ltr' : 'rtl'
    ctx.textAlign = 'left'
    ctx.font = `400 22px ${FONT}`
    ctx.fillText(String(row.value), PAD_X, y + 15)
    y += 36
  }

  y += 8

  // Minimal table header
  drawSolidRule(ctx, PAD_X, W - PAD_X, y, 2.2)
  y += 24
  ctx.direction = 'rtl'
  ctx.font = `800 20px ${FONT}`
  ctx.textAlign = 'right'
  ctx.fillText('شرح کالا', W - PAD_X, y)
  ctx.textAlign = 'center'
  ctx.fillText('تعداد', QTY_X, y)
  ctx.textAlign = 'left'
  ctx.fillText('مبلغ', PAD_X, y)
  y += 21
  drawSolidRule(ctx, PAD_X, W - PAD_X, y, 1.6)
  y += 6

  // Table rows
  for (let i = 0; i < measuredItems.length; i++) {
    const item = measuredItems[i]
    const rowMidY = y + item.rowHeight / 2

    ctx.direction = 'rtl'
    ctx.fillStyle = '#000000'
    ctx.font = `700 23px ${FONT}`
    ctx.textAlign = 'right'
    const textStartY = rowMidY - ((item.wrapped.length - 1) * 30) / 2
    item.wrapped.forEach((ln, idx) => {
      ctx.fillText(ln, W - PAD_X, textStartY + idx * 30)
    })

    ctx.font = `700 23px ${FONT}`
    ctx.textAlign = 'center'
    ctx.fillText(item.qtyText, QTY_X, rowMidY)

    ctx.font = `700 22px ${FONT}`
    ctx.textAlign = 'left'
    ctx.fillText(item.priceText, PAD_X, rowMidY)

    y += item.rowHeight
    if (i < measuredItems.length - 1) {
      drawDashedRule(ctx, PAD_X, W - PAD_X, y, [4, 5], 1.1)
    }
  }

  y += 10
  drawSolidRule(ctx, PAD_X, W - PAD_X, y, 2.2)
  y += 18

  // Summary rows
  for (const row of summaryRows) {
    ctx.direction = 'rtl'
    ctx.font = `400 22px ${FONT}`
    ctx.textAlign = 'right'
    ctx.fillText(row.label, W - PAD_X, y + 14)
    ctx.font = `700 22px ${FONT}`
    ctx.textAlign = 'left'
    ctx.fillText(row.value, PAD_X, y + 14)
    y += 36
  }

  // Grand total inverted black pill (razor-sharp on thermal paper)
  y += 8
  const totalBoxH = 58
  drawRoundedRect(ctx, PAD_X, y, CONTENT_W, totalBoxH, 12)
  ctx.fillStyle = '#000000'
  ctx.fill()
  ctx.fillStyle = '#FFFFFF'
  ctx.direction = 'rtl'
  ctx.font = `800 26px ${FONT}`
  ctx.textAlign = 'right'
  ctx.fillText('جمع کل فاکتور', W - PAD_X - 16, y + totalBoxH / 2 + 1)
  ctx.textAlign = 'left'
  ctx.fillText(formatToman(invoice?.grossAmount || 0), PAD_X + 16, y + totalBoxH / 2 + 1)
  ctx.fillStyle = '#000000'
  y += totalBoxH + 18

  // Note box
  if (noteLines.length > 0) {
    const noteH = 34 + noteLines.length * 28 + 12
    ctx.save()
    drawRoundedRect(ctx, PAD_X, y, CONTENT_W, noteH, 10)
    ctx.setLineDash([6, 5])
    ctx.strokeStyle = '#000000'
    ctx.lineWidth = 1.6
    ctx.stroke()
    ctx.restore()

    ctx.direction = 'rtl'
    ctx.textAlign = 'right'
    ctx.font = `700 20px ${FONT}`
    ctx.fillText('یادداشت:', W - PAD_X - 14, y + 22)
    ctx.font = `400 20px ${FONT}`
    noteLines.forEach((ln, idx) => {
      ctx.fillText(ln, W - PAD_X - 14, y + 50 + idx * 28)
    })
    y += noteH + 16
  }

  // Internal management box
  if (includeInternal) {
    const intRows = [
      { label: 'کمیسیون و کارمزدها', value: `- ${formatToman(invoice?.feesTotal || 0)}` },
      { label: `دریافتی خالص (${invoice?.sourceName || ''})`, value: formatToman(invoice?.netReceivable || 0) },
      { label: 'بهای تمام‌شده (COGS)', value: `- ${formatToman(invoice?.totalCogs || 0)}` },
      { label: 'سود خالص واقعی', value: formatToman(invoice?.netProfit || 0) },
    ]
    const boxH = 44 + intRows.length * 34 + 14
    ctx.save()
    drawRoundedRect(ctx, PAD_X, y, CONTENT_W, boxH, 10)
    ctx.setLineDash([7, 5])
    ctx.strokeStyle = '#000000'
    ctx.lineWidth = 1.8
    ctx.stroke()
    ctx.restore()

    ctx.direction = 'rtl'
    ctx.textAlign = 'center'
    ctx.font = `800 19px ${FONT}`
    ctx.fillText('اطلاعات داخلی مدیریت (غیرقابل ارائه به مشتری)', W / 2, y + 23)
    drawSolidRule(ctx, PAD_X + 12, W - PAD_X - 12, y + 38, 1.2)

    let iy = y + 57
    for (const r of intRows) {
      ctx.font = `400 19px ${FONT}`
      ctx.textAlign = 'right'
      ctx.fillText(r.label, W - PAD_X - 14, iy)
      ctx.font = `700 19px ${FONT}`
      ctx.textAlign = 'left'
      ctx.fillText(r.value, PAD_X + 14, iy)
      iy += 34
    }
    y += boxH + 16
  }

  // Clean minimal footer
  drawDashedRule(ctx, PAD_X, W - PAD_X, y + 8, [6, 6], 1.4)
  ctx.direction = 'rtl'
  ctx.textAlign = 'center'
  ctx.font = `700 21px ${FONT}`
  ctx.fillText('از انتخاب شما سپاسگزاریم', W / 2, y + 36)

  return canvas.toDataURL('image/png')
}

export function getReceiptFontFaceCss() {
  const resolveUrl = (u) => {
    try {
      return new URL(u, window.location.href).href
    } catch {
      return u
    }
  }
  return `
    @font-face {
      font-family: 'SugaristaReceipt';
      src: url('${resolveUrl(vazirRegularUrl)}') format('woff2');
      font-weight: 400;
      font-style: normal;
    }
    @font-face {
      font-family: 'SugaristaReceipt';
      src: url('${resolveUrl(vazirBoldUrl)}') format('woff2');
      font-weight: 700;
      font-style: normal;
    }
    @font-face {
      font-family: 'SugaristaReceipt';
      src: url('${resolveUrl(vazirExtraBoldUrl)}') format('woff2');
      font-weight: 800;
      font-style: normal;
    }
  `
}
