import { formatPrice, getLinePricingSummary } from './posCart.js'
import { formatBundleSummaryLabels } from './bundlePricing.js'
import { buildQrSvg } from './qrSvg.js'

const PAYMENT_LABELS = {
  Cash: 'پرداخت نقدی',
  PayCash: 'پرداخت نقدی',
  Card: 'کارت‌خوان (پوز)',
  PayCard: 'کارت‌خوان (پوز)',
  CardToCard: 'کارت به کارت',
  PayCardToCard: 'کارت به کارت',
  Wallet: 'کیف پول مشتری',
  PayWallet: 'کیف پول مشتری',
  Split: 'پرداخت ترکیبی',
  PaySplit: 'پرداخت ترکیبی',
  OnlineGateway: 'درگاه پرداخت آنلاین',
  Complimentary: 'رایگان (بدون دریافت وجه)',
  InternalUse: 'مصرف داخلی پرسنل (رایگان)',
}

const SHORT_LEG_LABELS = {
  Cash: 'نقدی',
  Card: 'کارت‌خوان (پوز)',
  CardToCard: 'کارت به کارت',
  Wallet: 'کیف پول',
}

const SERVICE_LABELS = {
  DineIn: 'سرو در سالن',
  TakeAway: 'سفارش بیرون‌بر',
}

const PERSIAN_DIGITS = ['۰', '۱', '۲', '۳', '۴', '۵', '۶', '۷', '۸', '۹']

export function toPersianDigits(value) {
  return String(value ?? '')
    .replace(/[0-9]/g, (d) => PERSIAN_DIGITS[Number(d)])
    .replace(/[\u0660-\u0669]/g, (d) => PERSIAN_DIGITS[d.charCodeAt(0) - 0x0660])
}

export function formatReceiptMoney(amount) {
  const num = Math.round(Number(amount || 0))
  if (!Number.isFinite(num)) return '۰'
  const formatted = Math.abs(num)
    .toString()
    .replace(/\B(?=(\d{3})+(?!\d))/g, '٬')
  return (num < 0 ? '-' : '') + toPersianDigits(formatted)
}

function normalizeText(value) {
  return (value ?? '').toString().trim()
}

function formatReceiptDate(date = new Date()) {
  try {
    const parts = new Intl.DateTimeFormat('fa-IR-u-ca-persian', {
      year: 'numeric',
      month: '2-digit',
      day: '2-digit',
      hour: '2-digit',
      minute: '2-digit',
      hour12: false,
      timeZone: 'Asia/Tehran',
    }).formatToParts(date)
    const get = (type) => parts.find((p) => p.type === type)?.value ?? ''
    const y = get('year')
    const m = get('month')
    const d = get('day')
    const hh = get('hour')
    const mm = get('minute')
    if (y && m && d && hh && mm) {
      return toPersianDigits(`${y}/${m}/${d} — ${hh}:${mm}`)
    }
  } catch {
    // Fallback below
  }
  return toPersianDigits(
    date.toLocaleString('fa-IR', {
      year: 'numeric',
      month: '2-digit',
      day: '2-digit',
      hour: '2-digit',
      minute: '2-digit',
      timeZone: 'Asia/Tehran',
    }),
  )
}

export function formatPaymentBreakdown(method, paymentLegs = []) {
  const validLegs = Array.isArray(paymentLegs)
    ? paymentLegs.filter((leg) => leg && Number(leg.amount) > 0)
    : []

  const grouped = new Map()
  const refsByMethod = new Map()
  for (const leg of validLegs) {
    const key = leg.method || leg.Method
    if (!key) continue
    grouped.set(key, (grouped.get(key) || 0) + Number(leg.amount || leg.Amount || 0))
    const ref = normalizeText(leg.reference ?? leg.Reference)
    if (ref && !refsByMethod.has(key)) {
      refsByMethod.set(key, ref)
    }
  }

  if (grouped.size > 1 || (method === 'Split' && grouped.size > 0)) {
    const parts = Array.from(grouped.entries()).map(([key, amt]) => {
      const label = SHORT_LEG_LABELS[key] ?? PAYMENT_LABELS[key] ?? key
      const ref = key === 'CardToCard' ? refsByMethod.get(key) : ''
      return ref
        ? `${formatReceiptMoney(amt)} ${label} (${ref})`
        : `${formatReceiptMoney(amt)} ${label}`
    })
    return `پرداخت ترکیبی (${parts.join(' + ')})`
  }

  if (grouped.size === 1) {
    const [singleMethod] = grouped.keys()
    const baseLabel = PAYMENT_LABELS[singleMethod] ?? PAYMENT_LABELS[method] ?? singleMethod
    const ref = singleMethod === 'CardToCard' ? refsByMethod.get(singleMethod) : ''
    return ref ? `${baseLabel} (${ref})` : baseLabel
  }

  return PAYMENT_LABELS[method] ?? method ?? 'پرداخت صندوق'
}

function paymentLabel(method, paymentLegs = []) {
  return formatPaymentBreakdown(method, paymentLegs)
}

function serviceLabel(serviceType, deliveryMethodName) {
  if (SERVICE_LABELS[serviceType]) {
    return SERVICE_LABELS[serviceType]
  }
  if (deliveryMethodName) {
    return `ارسال با ${deliveryMethodName}`
  }
  return serviceType ?? '—'
}

function lineDescriptor(line) {
  const parts = []
  if (line.sizeLabel) {
    parts.push(toPersianDigits(line.sizeLabel))
  }
  if (line.options?.length) {
    for (const opt of line.options) {
      const label = typeof opt === 'string' ? opt : opt?.optionName
      if (label) parts.push(`✦ ${toPersianDigits(label)}`)
    }
  }
  if (line.modifierLabels?.length) {
    for (const modifier of line.modifierLabels) {
      if (modifier) parts.push(`✦ ${toPersianDigits(modifier)}`)
    }
  }
  if (line.customDrinkSummary?.length) {
    parts.push(...line.customDrinkSummary.map((entry) => toPersianDigits(entry)))
  }
  if (line.bundleItems?.length) {
    parts.push(
      ...formatBundleSummaryLabels(line.bundleItems, line.quantity).map((entry) =>
        toPersianDigits(entry),
      ),
    )
  }
  return parts.filter(Boolean).join('   ')
}

export function buildPosReceiptBundle(input) {
  const {
    result,
    cart = [],
    customerName,
    customerPhone,
    orderNote,
    serviceType,
    tableName,
    deliveryMethodName,
    deliveryFee = 0,
    packagingFee = 0,
    taxTotal = 0,
    subtotalAmount,
    siteSettings,
    createdAt,
    settledDebts = null,
    manualExtraAmount = 0,
    manualExtraReason = '',
    amendment = null,
  } = input

  const layout = siteSettings?.receiptLayout ?? {}
  const customerLayout = layout?.customer ?? {}
  const headerLayout = customerLayout?.header ?? {}
  const footerLayout = customerLayout?.footer ?? {}
  const totalsLayout = customerLayout?.totals ?? {}
  const styleLayout = customerLayout?.style ?? {}

  const cafeName =
    normalizeText(headerLayout.cafeName) || normalizeText(siteSettings?.cafeName) || 'شوگریستا'
  const subtitle =
    headerLayout.subtitle !== undefined && headerLayout.subtitle !== null
      ? normalizeText(headerLayout.subtitle)
      : 'صورت‌حساب سفارش'
  const showAddress = headerLayout.showAddress !== false
  const showPhone = headerLayout.showPhone !== false
  const address = showAddress
    ? normalizeText(headerLayout.customAddress) || normalizeText(siteSettings?.address)
    : ''
  const contactPhone = showPhone
    ? normalizeText(headerLayout.customPhone) || normalizeText(siteSettings?.contactPhone)
    : ''
  const taxId = normalizeText(headerLayout.taxId)
  const showOrnament = headerLayout.showOrnament !== false
  const ornamentIcon = normalizeText(styleLayout.ornamentIcon) || '☕'
  const dividerStyle = normalizeText(styleLayout.dividerStyle) || 'dashed'
  const codeBoxStyle = normalizeText(styleLayout.codeBoxStyle) || 'rounded'
  const footerText = normalizeText(footerLayout.text) || normalizeText(siteSettings?.footerText)
  const showThanks = footerLayout.showThanks !== false
  const thanksText = normalizeText(footerLayout.thanksText) || 'نوش جان! از میزبانی شما خرسندیم ✨'
  const showCafeNameInFooter = footerLayout.showCafeName !== false
  const footerCafeName = normalizeText(footerLayout.cafeNameText) || cafeName
  const showWifi = footerLayout.showWifi === true
  const wifiSsid = normalizeText(footerLayout.wifiSsid)
  const wifiPassword = normalizeText(footerLayout.wifiPassword)
  const instagramHandle = normalizeText(footerLayout.instagramHandle)
  const websiteUrl = normalizeText(footerLayout.websiteUrl)
  const promoBanner = normalizeText(footerLayout.promoBanner)
  const showQrCode = footerLayout.showQrCode === true
  const qrCodeUrl = normalizeText(footerLayout.qrCodeUrl)
  const qrCodeLabel = normalizeText(footerLayout.qrCodeLabel)
  const showItemCount = totalsLayout.showItemCount === true
  const showSavingsBanner = totalsLayout.showSavingsBanner !== false
  const printedAt = formatReceiptDate(createdAt ? new Date(createdAt) : new Date())
  const trackingCode = result?.trackingCode ?? input?.trackingCode ?? '—'

  const computedSubtotal = cart.reduce(
    (sum, line) => sum + getLinePricingSummary(line).lineTotal,
    0,
  )
  const resolvedSubtotal = Number(subtotalAmount ?? computedSubtotal) || 0
  const resolvedPackagingFee = Number(packagingFee ?? result?.packagingFee ?? 0) || 0
  const resolvedDeliveryFee = Number(deliveryFee || 0) || 0
  const resolvedManualExtraAmount = Math.max(0, Number(manualExtraAmount ?? result?.manualExtraAmount ?? 0) || 0)
  const resolvedManualExtraReason = normalizeText(manualExtraReason ?? result?.manualExtraReason)
  const resolvedTaxTotal = Number(taxTotal || 0) || 0
  const orderKind = result?.orderKind ?? input?.orderKind ?? 'Standard'
  const complimentaryReason = normalizeText(result?.complimentaryReason ?? input?.complimentaryReason)
  const isNonRevenue = orderKind === 'InternalUse' || orderKind === 'Complimentary'
  const manualDiscountType = isNonRevenue
    ? null
    : (result?.manualDiscountType ?? input?.manualDiscountType ?? null)
  const manualDiscountValue = isNonRevenue
    ? null
    : (Number(result?.manualDiscountValue ?? input?.manualDiscountValue ?? 0) || null)
  const manualDiscountAmount = isNonRevenue
    ? 0
    : (Number(result?.manualDiscountAmount ?? input?.manualDiscountAmount ?? 0) || 0)
  const manualDiscountReason = isNonRevenue
    ? ''
    : normalizeText(result?.manualDiscountReason ?? input?.manualDiscountReason)
  const discountTotal = isNonRevenue
    ? 0
    : (Number(result?.discountTotal ?? input?.discountTotal ?? manualDiscountAmount) || 0)
  const discountTitle =
    discountTotal > 0
      ? manualDiscountAmount > 0 && manualDiscountAmount === discountTotal
        ? manualDiscountType === 'Percent' && manualDiscountValue
          ? `تخفیف دلخواه (${toPersianDigits(manualDiscountValue)}٪)`
          : 'تخفیف دلخواه'
        : 'تخفیف'
      : null
  const totalAmount = isNonRevenue
    ? 0
    : Number(
        result?.totalAmount ??
          Math.max(0, resolvedSubtotal + resolvedPackagingFee + resolvedDeliveryFee + resolvedTaxTotal - discountTotal),
      )
  const rawSettledDebts =
    Array.isArray(settledDebts) && settledDebts.length > 0
      ? settledDebts
      : Array.isArray(result?.settledDebts) && result.settledDebts.length > 0
        ? result.settledDebts
        : []
  const normalizedSettledDebts = rawSettledDebts
    .map((d) => ({
      orderId: d.orderId ?? null,
      trackingCode: normalizeText(d.trackingCode),
      amountSettled: Number(d.amountSettled ?? d.remainingAmount ?? 0) || 0,
      itemsSummary: normalizeText(d.itemsSummary),
      createdAt: d.createdAt ?? null,
    }))
    .filter((d) => d.trackingCode && d.amountSettled > 0)
  const settledDebtsTotal = normalizedSettledDebts.reduce((sum, d) => sum + d.amountSettled, 0)
  const grandTotalWithDebts = totalAmount + settledDebtsTotal
  const rawLegs = result?.paymentLegs ?? input?.paymentLegs ?? []
  const paymentMethod =
    orderKind === 'InternalUse'
      ? 'مصرف داخلی پرسنل (رایگان)'
      : orderKind === 'Complimentary'
        ? 'مهمان مجموعه / آشنا (رایگان)'
        : paymentLabel(result?.paymentMethod ?? input?.paymentMethod, rawLegs)
  const service = serviceLabel(serviceType, deliveryMethodName)
  const rawGuestName = normalizeText(customerName)
  const guestName = rawGuestName || (orderKind === 'InternalUse' ? 'مصرف داخلی' : 'مهمان گرامی')
  const rawPhone = normalizeText(customerPhone)
  const guestPhone = rawPhone.toUpperCase() === 'POS' ? '' : rawPhone
  const table = normalizeText(tableName)
  const baseNote = normalizeText(orderNote)
  const note =
    isNonRevenue && complimentaryReason
      ? baseNote
        ? `${baseNote} — بابت: ${complimentaryReason}`
        : `بابت: ${complimentaryReason}`
      : baseNote

  const normalizedLines = cart.map((line) => {
    const qty = Math.max(1, Number(line.quantity || 1))
    const rawCompQty = Number(line.complimentaryQuantity ?? 0)
    const complimentaryQuantity =
      Number.isFinite(rawCompQty) && rawCompQty > 0
        ? Math.min(qty, Math.floor(rawCompQty))
        : line.isComplimentary
          ? qty
          : 0
    const isComplimentary = complimentaryQuantity > 0
    const isFullComplimentary = complimentaryQuantity >= qty
    const isPartialComplimentary = complimentaryQuantity > 0 && complimentaryQuantity < qty
    const billableQuantity = Math.max(0, qty - complimentaryQuantity)

    const rawOriginalUnitPrice =
      line.originalUnitPrice != null ? Number(line.originalUnitPrice) : null
    const rawUnitPrice = Number(line.unitPrice || 0)
    const baseUnitPrice =
      Number.isFinite(rawOriginalUnitPrice) && rawOriginalUnitPrice > 0
        ? rawOriginalUnitPrice
        : Number.isFinite(rawUnitPrice) && rawUnitPrice >= 0
          ? rawUnitPrice
          : 0

    const unitPrice = isFullComplimentary ? 0 : baseUnitPrice
    const lineTotal = isFullComplimentary
      ? 0
      : line.lineTotal != null && !isPartialComplimentary
        ? Number(line.lineTotal)
        : baseUnitPrice * billableQuantity

    const originalUnitPrice =
      isComplimentary && Number.isFinite(baseUnitPrice) && baseUnitPrice >= 0
        ? baseUnitPrice
        : null
    const originalLineTotal = originalUnitPrice != null ? originalUnitPrice * qty : null
    const complimentarySavings =
      isComplimentary && originalUnitPrice != null ? originalUnitPrice * complimentaryQuantity : 0
    const complimentaryReason = isComplimentary ? normalizeText(line.complimentaryReason) : ''
    const modifierLabels = Array.isArray(line.modifierLabels) ? line.modifierLabels : []
    const options = Array.isArray(line.options)
      ? line.options.map((opt) =>
          typeof opt === 'string'
            ? { groupName: null, optionName: opt, priceDeltaLabel: null }
            : {
                groupName: opt.groupName ?? null,
                optionName: opt.optionName ?? opt.label ?? '',
                priceDeltaLabel: opt.priceDelta > 0 ? formatReceiptMoney(opt.priceDelta) : (opt.priceDeltaLabel ?? null),
              },
        )
      : []
    const bundleItems = Array.isArray(line.bundleItems)
      ? line.bundleItems
      : Array.isArray(line.bundle?.components)
        ? line.bundle.components
        : []
    const bundleSummaryLines = formatBundleSummaryLabels(bundleItems, qty).map((entry) =>
      toPersianDigits(entry),
    )
    const customDrinkSummary = [
      ...(Array.isArray(line.customDrinkSummary) ? line.customDrinkSummary : []),
      ...bundleSummaryLines,
    ]
    const baristaNote = normalizeText(line.baristaNote)

    return {
      name: line.name || line.persianName || '',
      sizeLabel: line.sizeLabel ?? null,
      descriptor: lineDescriptor({ ...line, bundleItems }),
      quantity: qty,
      quantityLabel: toPersianDigits(qty),
      unitPrice,
      unitPriceLabel: isFullComplimentary ? '۰' : formatReceiptMoney(unitPrice),
      lineTotal,
      totalLabel: isFullComplimentary ? 'رایگان (۰)' : formatReceiptMoney(lineTotal),
      isComplimentary,
      isFullComplimentary,
      isPartialComplimentary,
      complimentaryQuantity,
      complimentaryQuantityLabel: complimentaryQuantity > 0 ? toPersianDigits(complimentaryQuantity) : null,
      billableQuantity,
      billableQuantityLabel: toPersianDigits(billableQuantity),
      complimentarySavings,
      complimentaryAmountLabel:
        complimentarySavings > 0 ? formatReceiptMoney(complimentarySavings) : null,
      complimentaryReason,
      originalUnitPrice,
      originalLineTotal,
      originalUnitPriceLabel: originalUnitPrice != null ? formatReceiptMoney(originalUnitPrice) : null,
      originalTotalLabel: originalLineTotal != null ? formatReceiptMoney(originalLineTotal) : null,
      modifierLabels,
      options,
      customDrinkSummary,
      bundleItems,
      baristaNote,
      payerLabel: normalizeText(line.payerLabel) || null,
    }
  })

  const rawAmendment =
    amendment ??
    (result?.direction || result?.differenceDirection
      ? {
          previousTotal: result.previousTotalAmount,
          newTotal: result.newTotalAmount ?? result.totalAmount,
          differenceAmount: result.differenceAmount,
          direction: result.direction ?? result.differenceDirection,
          settlementMethod: result.settlementMethod,
          settlementReference: result.settlementReference,
          reason: result.reason,
        }
      : null)
  const normalizedAmendment = rawAmendment
    ? {
        previousTotal: Number(rawAmendment.previousTotal ?? 0) || 0,
        newTotal: Number(rawAmendment.newTotal ?? totalAmount) || 0,
        differenceAmount: Number(rawAmendment.differenceAmount ?? 0) || 0,
        direction:
          rawAmendment.direction ||
          (Number(rawAmendment.differenceAmount ?? 0) > 0
            ? 'Collect'
            : Number(rawAmendment.differenceAmount ?? 0) < 0
              ? 'Refund'
              : 'Even'),
        settlementMethod: rawAmendment.settlementMethod ?? null,
        settlementMethodLabel: rawAmendment.settlementMethod
          ? SHORT_LEG_LABELS[rawAmendment.settlementMethod] ??
            PAYMENT_LABELS[rawAmendment.settlementMethod] ??
            rawAmendment.settlementMethod
          : null,
        settlementReference: normalizeText(rawAmendment.settlementReference),
        reason: normalizeText(rawAmendment.reason),
      }
    : null

  const customer = {
    type: 'customer',
    title: normalizedAmendment ? 'فیش اصلاح‌شده (مشتری)' : subtitle,
    cafeName,
    footerCafeName,
    address,
    contactPhone,
    taxId,
    footerText,
    showThanks,
    thanksText,
    showCafeNameInFooter,
    showOrnament,
    ornamentIcon,
    dividerStyle,
    codeBoxStyle,
    showWifi,
    wifiSsid,
    wifiPassword,
    instagramHandle,
    websiteUrl,
    promoBanner,
    showQrCode,
    qrCodeUrl,
    qrCodeLabel,
    showItemCount,
    showSavingsBanner,
    totalItemCount: normalizedLines.reduce((sum, line) => sum + (line.quantity || 1), 0),
    trackingCode,
    printedAt,
    guestName,
    guestPhone,
    service,
    table,
    note,
    paymentMethod,
    subtotalAmount: resolvedSubtotal,
    packagingFee: resolvedPackagingFee,
    deliveryFee: resolvedDeliveryFee,
    manualExtraAmount: resolvedManualExtraAmount,
    manualExtraReason: resolvedManualExtraReason,
    taxTotal: resolvedTaxTotal,
    discountTotal,
    discountTitle,
    manualDiscountType,
    manualDiscountValue,
    manualDiscountAmount,
    manualDiscountReason,
    totalAmount,
    settledDebts: normalizedSettledDebts,
    settledDebtsTotal,
    grandTotalWithDebts,
    amendment: normalizedAmendment,
    layout,
    lines: normalizedLines,
  }

  const barista = {
    type: 'barista',
    title: normalizedAmendment ? 'فیش اصلاح‌شده (آشپزخانه / باریستا)' : 'فیش آشپزخانه / باریستا',
    cafeName,
    trackingCode,
    printedAt,
    guestName,
    service,
    table,
    note,
    amendment: normalizedAmendment,
    layout,
    lines: normalizedLines,
  }

  const renderPayload = {
    copyType: 'Customer',
    header: {
      cafeName,
      address: address || null,
      contactPhone: contactPhone || null,
    },
    order: {
      code: trackingCode,
      channelLabel: 'سفارش حضوری (صندوق)',
      serviceLabel: service || null,
      tableLabel: table || null,
      customerName: rawGuestName && rawGuestName !== 'مهمان' && rawGuestName !== 'مهمان گرامی' ? rawGuestName : null,
      customerPhone: guestPhone || null,
      note: note || null,
      createdAtLabel: printedAt,
      paidAtLabel: printedAt,
      paymentLabel: paymentMethod,
      reference: null,
      pickupAtLabel: null,
    },
    items: normalizedLines.map((line) => ({
      name: line.name,
      sizeLabel: line.sizeLabel,
      quantity: line.quantity,
      quantityLabel: line.quantityLabel,
      modifierLabels: line.modifierLabels,
      unitPriceLabel: line.unitPriceLabel,
      totalLabel: line.totalLabel,
      payerLabel: line.payerLabel,
      baristaNote: line.baristaNote || null,
      options: line.options,
      optionTotalLabel: null,
      customDrinkSummary: line.customDrinkSummary,
      isComplimentary: line.isComplimentary,
      complimentaryQuantity: line.complimentaryQuantity,
      billableQuantity: line.billableQuantity,
      complimentaryAmountLabel: line.complimentaryAmountLabel,
      complimentaryReason: line.complimentaryReason || null,
      originalUnitPriceLabel: line.originalUnitPriceLabel,
      originalTotalLabel: line.originalTotalLabel,
    })),
    totals: {
      subtotalLabel: formatReceiptMoney(resolvedSubtotal),
      packagingFeeLabel: resolvedPackagingFee > 0 ? formatReceiptMoney(resolvedPackagingFee) : null,
      deliveryFeeLabel: resolvedDeliveryFee > 0 ? formatReceiptMoney(resolvedDeliveryFee) : null,
      taxLabel: resolvedTaxTotal > 0 ? formatReceiptMoney(resolvedTaxTotal) : null,
      discountLabel: discountTotal > 0 ? formatReceiptMoney(discountTotal) : null,
      discountTitle: discountTotal > 0 ? discountTitle : null,
      discountNote: discountTotal > 0 && manualDiscountReason ? manualDiscountReason : null,
      totalLabel: formatReceiptMoney(totalAmount),
      amountPaidLabel: formatReceiptMoney(totalAmount),
    },
    footerText: footerText || null,
    timeZoneId: 'Asia/Tehran',
    layout,
  }

  return { customer, barista, renderPayload, trackingCode }
}

function padLine(left, right, width = 32) {
  const l = left.toString()
  const r = right.toString()
  const space = Math.max(1, width - l.length - r.length)
  return `${l}${' '.repeat(space)}${r}`
}

function divider(width = 32) {
  return '-'.repeat(width)
}

export function formatCustomerReceiptText(receipt) {
  const width = 32
  const lines = [
    receipt.cafeName,
    receipt.address,
    receipt.contactPhone,
    divider(width),
    receipt.title,
    `شماره: ${receipt.trackingCode}`,
    `زمان: ${receipt.printedAt}`,
    `نوع: ${receipt.service}${receipt.table ? ` · میز ${receipt.table}` : ''}`,
    `مشتری: ${receipt.guestName}`,
  ]

  if (receipt.guestPhone) {
    lines.push(`تلفن: ${receipt.guestPhone}`)
  }

  if (receipt.note) {
    lines.push(`یادداشت: ${receipt.note}`)
  }

  lines.push(divider(width))

  receipt.lines.forEach((line) => {
    const compTag = line.isPartialComplimentary
      ? ` (${toPersianDigits(line.complimentaryQuantity)} عدد رایگان)`
      : line.isComplimentary
        ? ' (رایگان)'
        : ''
    lines.push(`${line.quantity} × ${line.name}${compTag}`)
    if (line.descriptor && line.descriptor !== line.name) {
      lines.push(`  ${line.descriptor}`)
    }
    if (line.isPartialComplimentary) {
      lines.push(
        `  محاسبه: ${toPersianDigits(line.billableQuantity)} × ${formatPrice(line.unitPrice)} | رایگان: ${toPersianDigits(line.complimentaryQuantity)} (−${formatPrice(line.complimentarySavings)})`,
      )
      if (line.complimentaryReason) {
        lines.push(`  دلیل رایگان شدن: ${line.complimentaryReason}`)
      }
      const leftLabel =
        line.originalLineTotal && line.originalLineTotal > 0
          ? `اصلی ${formatPrice(line.originalLineTotal)}`
          : formatPrice(line.unitPrice)
      lines.push(padLine(leftLabel, `${formatPrice(line.lineTotal)} تومان`, width))
    } else if (line.isComplimentary) {
      if (line.complimentaryReason) {
        lines.push(`  دلیل رایگان شدن: ${line.complimentaryReason}`)
      }
      const leftLabel =
        line.originalLineTotal && line.originalLineTotal > 0
          ? `اصلی ${formatPrice(line.originalLineTotal)}`
          : 'رایگان'
      lines.push(padLine(leftLabel, '۰ تومان (رایگان)', width))
    } else {
      lines.push(padLine(formatPrice(line.unitPrice), formatPrice(line.lineTotal), width))
    }
  })

  lines.push(divider(width))
  if (receipt.packagingFee > 0) {
    lines.push(padLine('هزینه بسته‌بندی', `${formatPrice(receipt.packagingFee)} تومان`, width))
  }
  if (receipt.deliveryFee > 0) {
    lines.push(padLine('هزینه ارسال / پیک', `${formatPrice(receipt.deliveryFee)} تومان`, width))
  }
  if (receipt.manualExtraAmount > 0) {
    const extraLabel = receipt.manualExtraReason ? `مبلغ اضافه (${receipt.manualExtraReason})` : 'مبلغ اضافه دستی'
    lines.push(padLine(extraLabel, `+${formatPrice(receipt.manualExtraAmount)} تومان`, width))
  }
  if (receipt.discountTotal > 0) {
    lines.push(padLine(receipt.discountTitle || 'تخفیف', `-${formatPrice(receipt.discountTotal)} تومان`, width))
    if (receipt.manualDiscountReason) {
      lines.push(`بابت تخفیف: ${receipt.manualDiscountReason}`)
    }
  }
  lines.push(padLine('مبلغ قابل پرداخت', `${formatPrice(receipt.totalAmount)} تومان`, width))
  if (receipt.amendment) {
    const am = receipt.amendment
    const absDiff = Math.abs(Number(am.differenceAmount || 0))
    const methodSuffix = am.settlementMethodLabel ? ` (${am.settlementMethodLabel})` : ''
    lines.push(divider(width))
    lines.push('*** جزئیات اصلاح سفارش ***')
    lines.push(padLine('مبلغ قبلی سفارش', `${formatPrice(am.previousTotal)} تومان`, width))
    lines.push(padLine('مبلغ جدید سفارش', `${formatPrice(am.newTotal)} تومان`, width))
    if (am.direction === 'Collect' && absDiff > 0) {
      lines.push(padLine(`مابه‌التفاوت دریافت‌شده${methodSuffix}`, `+${formatPrice(absDiff)} تومان`, width))
    } else if (am.direction === 'Refund' && absDiff > 0) {
      lines.push(padLine(`مابه‌التفاوت استردادشده${methodSuffix}`, `${formatPrice(absDiff)} تومان`, width))
    } else {
      lines.push('تغییر اقلام بدون اختلاف مبلغ')
    }
    if (am.settlementReference) {
      lines.push(`کد پیگیری: ${am.settlementReference}`)
    }
    if (am.reason) {
      lines.push(`توضیح اصلاح: ${am.reason}`)
    }
  }
  if (Array.isArray(receipt.settledDebts) && receipt.settledDebts.length > 0) {
    lines.push(divider(width))
    lines.push('تسویه بدهی قبلی (محاسبه‌شده در همین فیش):')
    for (const d of receipt.settledDebts) {
      const desc = d.itemsSummary ? `سفارش #${d.trackingCode} (${d.itemsSummary})` : `سفارش #${d.trackingCode}`
      lines.push(padLine(desc, `${formatPrice(d.amountSettled)} تومان`, width))
    }
    lines.push(padLine('جمع کل پرداخت‌شده (با بدهی)', `${formatPrice(receipt.grandTotalWithDebts ?? (receipt.totalAmount + (receipt.settledDebtsTotal || 0)))} تومان`, width))
  }
  lines.push(`شیوهٔ پرداخت: ${receipt.paymentMethod}`)
  lines.push('')
  lines.push('نوش جان! از میزبانی شما خرسندیم ✨')
  lines.push('')

  return lines.join('\n')
}

export function formatBaristaReceiptText(receipt) {
  const width = 32
  const lines = [
    receipt.cafeName,
    receipt.amendment ? '*** فیش اصلاح‌شده — باریستا ***' : '*** باریستا ***',
    divider(width),
    `سفارش #${receipt.trackingCode}`,
    `زمان: ${receipt.printedAt}`,
    `${receipt.service}${receipt.table ? ` · میز ${receipt.table}` : ''}`,
    `مشتری: ${receipt.guestName}`,
  ]

  if (receipt.note) {
    lines.push(`یادداشت سفارش: ${receipt.note}`)
  }

  lines.push(divider(width))

  receipt.lines.forEach((line, index) => {
    lines.push(`${line.quantity} × ${line.name}`)
    if (line.sizeLabel) {
      lines.push(`  اندازه: ${line.sizeLabel}`)
    }
    if (line.modifierLabels.length) {
      lines.push(`  تغییرات: ${line.modifierLabels.join('، ')}`)
    }
    if (line.baristaNote) {
      lines.push(`  >> ${line.baristaNote}`)
    }
    if (index < receipt.lines.length - 1) {
      lines.push('')
    }
  })

  lines.push(divider(width))
  lines.push('')

  return lines.join('\n')
}

function escapeHtml(value) {
  return (value ?? '')
    .toString()
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;')
}

function buildCustomerBodyHtml(receipt) {
  const dividerClass =
    receipt.dividerStyle === 'dotted'
      ? 'divider divider--dotted'
      : receipt.dividerStyle === 'solid'
        ? 'divider divider--solid'
        : receipt.dividerStyle === 'double'
          ? 'divider divider--double'
          : 'divider'
  const ornamentIcon = receipt.ornamentIcon && receipt.ornamentIcon !== 'none' ? receipt.ornamentIcon : ''
  const ornamentHtml =
    receipt.showOrnament !== false && ornamentIcon
      ? `<div class="cafe-ornament">✦ ${escapeHtml(ornamentIcon)} ✦</div>`
      : `<div class="${dividerClass}"></div>`
  const codeBadgeClass =
    receipt.codeBoxStyle === 'solid'
      ? 'ticket-badge ticket-badge--solid'
      : receipt.codeBoxStyle === 'minimal'
        ? 'ticket-badge ticket-badge--minimal'
        : 'ticket-badge'
  const qrSvg = receipt.showQrCode && receipt.qrCodeUrl ? buildQrSvg(receipt.qrCodeUrl, 128) : ''
  const cleanIg = receipt.instagramHandle
    ? receipt.instagramHandle.startsWith('@')
      ? receipt.instagramHandle
      : `@${receipt.instagramHandle}`
    : ''

  return `
    <div class="center brand">${escapeHtml(toPersianDigits(receipt.cafeName))}</div>
    ${receipt.title ? `<div class="center section-title" style="font-size:12px;color:#444;margin-bottom:6px;">${escapeHtml(toPersianDigits(receipt.title))}</div>` : ''}
    ${receipt.address ? `<div class="center muted">${escapeHtml(toPersianDigits(receipt.address))}</div>` : ''}
    ${receipt.contactPhone ? `<div class="center muted">تلفن تماس: ${escapeHtml(toPersianDigits(receipt.contactPhone))}</div>` : ''}
    ${receipt.taxId ? `<div class="center muted">شناسه اقتصادی / صنفی: ${escapeHtml(toPersianDigits(receipt.taxId))}</div>` : ''}
    ${ornamentHtml}
    <div class="${codeBadgeClass}">شماره سفارش: #${escapeHtml(receipt.trackingCode)}</div>
    <div class="row"><span>تاریخ و ساعت</span><span>${escapeHtml(receipt.printedAt)}</span></div>
    <div class="row"><span>شیوهٔ پذیرایی</span><strong>${escapeHtml(toPersianDigits(receipt.service))}${receipt.table ? ` · میز شماره ${escapeHtml(toPersianDigits(receipt.table))}` : ''}</strong></div>
    <div class="row"><span>مشتری گرامی</span><span>${escapeHtml(toPersianDigits(receipt.guestName))}</span></div>
    ${receipt.guestPhone ? `<div class="row"><span>شماره همراه</span><span>${escapeHtml(toPersianDigits(receipt.guestPhone))}</span></div>` : ''}
    ${receipt.note ? `<div class="line-meta" style="margin-top:4px;">توضیحات مهمان: ${escapeHtml(toPersianDigits(receipt.note))}</div>` : ''}
    <div class="${dividerClass}"></div>
    ${receipt.lines
      .map(
        (line) => `
          <div class="line-title">${escapeHtml(toPersianDigits(line.quantity))} × ${escapeHtml(toPersianDigits(line.name))}${
            line.isPartialComplimentary
              ? ` <span style="display:inline-block;border:1px solid #111;border-radius:4px;padding:0 4px;font-size:10px;font-weight:800;margin-right:4px;">${escapeHtml(toPersianDigits(line.complimentaryQuantity))} عدد رایگان</span>`
              : line.isComplimentary
                ? ' <span style="display:inline-block;border:1px solid #111;border-radius:4px;padding:0 4px;font-size:10px;font-weight:800;margin-right:4px;">رایگان</span>'
                : ''
          }</div>
          ${line.descriptor ? `<div class="line-meta" style="padding-right:8px;">${escapeHtml(line.descriptor)}</div>` : ''}
          ${
            line.isPartialComplimentary
              ? `<div class="line-meta" style="padding-right:8px;font-size:10.5px;color:#333;">محاسبه شده: ${escapeHtml(toPersianDigits(line.billableQuantity))} عدد × ${escapeHtml(formatPrice(line.unitPrice))} تومان · رایگان: ${escapeHtml(toPersianDigits(line.complimentaryQuantity))} عدد (−${escapeHtml(formatPrice(line.complimentarySavings))} تومان)</div>`
              : ''
          }
          ${line.isComplimentary && line.complimentaryReason ? `<div class="line-meta" style="padding-right:8px;font-weight:600;">دلیل: ${escapeHtml(toPersianDigits(line.complimentaryReason))}</div>` : ''}
          ${!line.isComplimentary && line.quantity > 1 ? `<div class="line-meta" style="padding-right:8px;font-size:10px;color:#555;">(نرخ واحد: ${escapeHtml(formatPrice(line.unitPrice))} تومان)</div>` : ''}
          <div class="row" style="margin-top:2px;"><span>جمع:</span>${
            line.isPartialComplimentary
              ? `<strong>${line.originalLineTotal && line.originalLineTotal > 0 ? `<s style="color:#666;font-weight:500;margin-left:5px;">${escapeHtml(formatPrice(line.originalLineTotal))}</s> ` : ''}${escapeHtml(formatPrice(line.lineTotal))} تومان</strong>`
              : line.isComplimentary
                ? `<strong>${line.originalLineTotal && line.originalLineTotal > 0 ? `<s style="color:#666;font-weight:500;margin-left:5px;">${escapeHtml(formatPrice(line.originalLineTotal))}</s> ` : ''}۰ تومان (رایگان)</strong>`
                : `<strong>${escapeHtml(formatPrice(line.lineTotal))} تومان</strong>`
          }</div>
        `,
      )
      .join('')}
    <div class="${dividerClass}"></div>
    ${receipt.showItemCount ? `<div class="row"><span>تعداد کل اقلام</span><span>${escapeHtml(toPersianDigits(receipt.totalItemCount ?? receipt.lines.length))} عدد</span></div>` : ''}
    <div class="row"><span>جمع کل اقلام</span><span>${escapeHtml(formatPrice(receipt.subtotalAmount))} تومان</span></div>
    ${receipt.packagingFee > 0 ? `<div class="row"><span>هزینه بسته‌بندی</span><span>${escapeHtml(formatPrice(receipt.packagingFee))} تومان</span></div>` : ''}
    ${receipt.deliveryFee > 0 ? `<div class="row"><span>هزینه ارسال / پیک</span><span>${escapeHtml(formatPrice(receipt.deliveryFee))} تومان</span></div>` : ''}
    ${receipt.manualExtraAmount > 0 ? `<div class="row"><span>${escapeHtml(receipt.manualExtraReason ? `مبلغ اضافه (${toPersianDigits(receipt.manualExtraReason)})` : 'مبلغ اضافه دستی')}</span><span>+${escapeHtml(formatPrice(receipt.manualExtraAmount))} تومان</span></div>` : ''}
    ${receipt.taxTotal > 0 ? `<div class="row"><span>مالیات بر ارزش افزوده</span><span>${escapeHtml(formatPrice(receipt.taxTotal))} تومان</span></div>` : ''}
    ${receipt.discountTotal > 0 ? `<div class="row" style="font-weight:700;"><span>${escapeHtml(receipt.discountTitle || 'تخفیف')}</span><span>−${escapeHtml(formatPrice(receipt.discountTotal))} تومان</span></div>` : ''}
    ${receipt.discountTotal > 0 && receipt.manualDiscountReason ? `<div class="line-meta" style="margin-bottom:4px;">بابت تخفیف: ${escapeHtml(toPersianDigits(receipt.manualDiscountReason))}</div>` : ''}
    <div class="row total"><span>مبلغ قابل پرداخت</span><span>${escapeHtml(formatPrice(receipt.totalAmount))} تومان</span></div>
    ${
      receipt.amendment
        ? (() => {
            const am = receipt.amendment
            const absDiff = Math.abs(Number(am.differenceAmount || 0))
            const methodLabel = am.settlementMethodLabel ? ` (${escapeHtml(am.settlementMethodLabel)})` : ''
            const diffRow =
              am.direction === 'Collect' && absDiff > 0
                ? `<div class="row" style="font-weight:800;font-size:12px;margin-top:4px;"><span>مابه‌التفاوت دریافت‌شده${methodLabel}</span><span style="white-space:nowrap;">+${escapeHtml(formatPrice(absDiff))} تومان</span></div>`
                : am.direction === 'Refund' && absDiff > 0
                  ? `<div class="row" style="font-weight:800;font-size:12px;margin-top:4px;"><span>مابه‌التفاوت استردادشده به مشتری${methodLabel}</span><span style="white-space:nowrap;">${escapeHtml(formatPrice(absDiff))} تومان</span></div>`
                  : `<div class="center" style="font-weight:700;font-size:11.5px;margin-top:4px;">تغییر اقلام بدون اختلاف مبلغ</div>`
            return `<div class="receipt-box" style="text-align:right;margin:8px 0;">
              <div style="font-weight:800;margin-bottom:4px;text-align:center;">✦ جزئیات اصلاح سفارش ✦</div>
              <div class="row" style="font-size:11px;margin:2px 0;"><span>مبلغ قبلی سفارش</span><span>${escapeHtml(formatPrice(am.previousTotal))} تومان</span></div>
              <div class="row" style="font-size:11px;margin:2px 0;"><span>مبلغ جدید سفارش</span><span>${escapeHtml(formatPrice(am.newTotal))} تومان</span></div>
              <div class="divider" style="margin:5px 0;"></div>
              ${diffRow}
              ${am.settlementReference ? `<div class="line-meta" style="margin-top:3px;">کد پیگیری: <span dir="ltr">${escapeHtml(toPersianDigits(am.settlementReference))}</span></div>` : ''}
              ${am.reason ? `<div class="line-meta" style="margin-top:2px;">علت اصلاح: ${escapeHtml(toPersianDigits(am.reason))}</div>` : ''}
            </div>`
          })()
        : ''
    }
    ${
      Array.isArray(receipt.settledDebts) && receipt.settledDebts.length > 0
        ? `<div class="receipt-box" style="text-align:right;margin:8px 0;">
            <div style="font-weight:800;margin-bottom:4px;">تسویه بدهی‌های قبلی (در همین فاکتور)</div>
            ${receipt.settledDebts
              .map(
                (d) =>
                  `<div class="row" style="font-size:11px;margin:2px 0;">
                    <span>سفارش <span dir="ltr">#${escapeHtml(d.trackingCode)}</span>${d.itemsSummary ? ` (${escapeHtml(toPersianDigits(d.itemsSummary))})` : ''}</span>
                    <span style="white-space:nowrap;font-weight:700;">+${escapeHtml(formatPrice(d.amountSettled))} تومان</span>
                  </div>`,
              )
              .join('')}
            <div class="divider" style="margin:5px 0;"></div>
            <div class="row" style="font-weight:800;font-size:12.5px;">
              <span>جمع کل پرداخت‌شده (سفارش فعلی + بدهی)</span>
              <span>${escapeHtml(formatPrice(receipt.grandTotalWithDebts ?? (receipt.totalAmount + (receipt.settledDebtsTotal || 0))))} تومان</span>
            </div>
          </div>`
        : ''
    }
    ${receipt.discountTotal > 0 && receipt.showSavingsBanner !== false ? `<div class="receipt-box">✨ سود شما از این سفارش: ${escapeHtml(formatPrice(receipt.discountTotal))} تومان ✨</div>` : ''}
    <div class="row" style="margin-top:6px;"><span>شیوهٔ پرداخت</span><span>${escapeHtml(receipt.paymentMethod)}</span></div>
    <div class="row" style="font-weight:700;"><span>وضعیت پرداخت</span><span>تسویه شد ✓</span></div>
    <div class="divider divider--dotted" style="margin:10px 0;"></div>
    ${receipt.promoBanner ? `<div class="receipt-box receipt-box--promo">${escapeHtml(toPersianDigits(receipt.promoBanner))}</div>` : ''}
    ${receipt.showWifi && (receipt.wifiSsid || receipt.wifiPassword) ? `<div class="receipt-box"><div style="font-weight:800;">وای‌فای رایگان مهمان (Wi-Fi)</div>${receipt.wifiSsid ? `<div>شبکه: <span dir="ltr">${escapeHtml(receipt.wifiSsid)}</span></div>` : ''}${receipt.wifiPassword ? `<div>رمز عبور: <span dir="ltr">${escapeHtml(receipt.wifiPassword)}</span></div>` : ''}</div>` : ''}
    ${qrSvg ? `<div class="center" style="margin:8px 0;">${qrSvg}${receipt.qrCodeLabel ? `<div class="muted" style="margin-top:3px;">${escapeHtml(toPersianDigits(receipt.qrCodeLabel))}</div>` : ''}</div>` : ''}
    ${cleanIg ? `<div class="center muted">اینستاگرام: <span dir="ltr">${escapeHtml(cleanIg)}</span></div>` : ''}
    ${receipt.websiteUrl ? `<div class="center muted">وب‌سایت: <span dir="ltr">${escapeHtml(receipt.websiteUrl)}</span></div>` : ''}
    ${receipt.footerText ? `<div class="center muted" style="margin-top:4px;margin-bottom:4px;">${escapeHtml(toPersianDigits(receipt.footerText))}</div>` : ''}
    ${receipt.showThanks !== false ? `<div class="center" style="font-weight:700;font-size:12px;margin:6px 0;">${escapeHtml(toPersianDigits(receipt.thanksText || receipt.layout?.customer?.footer?.thanksText || 'نوش جان! از میزبانی شما خرسندیم ✨'))}</div>` : ''}
    ${receipt.showCafeNameInFooter !== false ? `<div class="center" style="font-weight:700;font-size:11px;margin:4px 0;">« ${escapeHtml(toPersianDigits(receipt.footerCafeName || receipt.cafeName))} »</div>` : ''}
    ${ornamentHtml}
  `
}

function buildBaristaBodyHtml(receipt) {
  return `
    <div class="center brand">${escapeHtml(toPersianDigits(receipt.cafeName))}</div>
    <div class="center section-title">${receipt.amendment ? '*** فیش اصلاح‌شده (آشپزخانه / باریستا) ***' : '*** فیش آشپزخانه / باریستا ***'}</div>
    ${receipt.amendment ? `<div class="receipt-box" style="margin:6px 0;font-weight:800;">⚠ سفارش اصلاح شده — طبق این فیش آماده شود</div>` : ''}
    <div class="divider"></div>
    <div class="center ticket-code">#${escapeHtml(receipt.trackingCode)}</div>
    <div class="row"><span>زمان</span><span>${escapeHtml(receipt.printedAt)}</span></div>
    <div class="row"><span>نوع</span><span>${escapeHtml(toPersianDigits(receipt.service))}${receipt.table ? ` · میز ${escapeHtml(toPersianDigits(receipt.table))}` : ''}</span></div>
    <div class="row"><span>مشتری</span><span>${escapeHtml(toPersianDigits(receipt.guestName))}</span></div>
    ${receipt.note ? `<div class="barista-note">یادداشت سفارش: ${escapeHtml(toPersianDigits(receipt.note))}</div>` : ''}
    <div class="divider"></div>
    ${receipt.lines
      .map(
        (line) => `
          <div class="line-title">${escapeHtml(toPersianDigits(line.quantity))} × ${escapeHtml(toPersianDigits(line.name))}</div>
          ${line.sizeLabel ? `<div class="line-meta">اندازه: ${escapeHtml(toPersianDigits(line.sizeLabel))}</div>` : ''}
          ${line.options?.length ? `<div class="line-meta">${escapeHtml(line.options.map((o) => `✦ ${toPersianDigits(typeof o === 'string' ? o : o.optionName)}`).join('   '))}</div>` : ''}
          ${line.modifierLabels?.length ? `<div class="line-meta">${escapeHtml(line.modifierLabels.map((m) => `✦ ${toPersianDigits(m)}`).join('   '))}</div>` : ''}
          ${line.baristaNote ? `<div class="barista-note">! ${escapeHtml(toPersianDigits(line.baristaNote))}</div>` : ''}
        `,
      )
      .join('')}
  `
}

function wrapReceiptHtmlDocument(title, bodyHtml, options = {}) {
  const { fontFaceCss = '', standalone = false } = options
  const standaloneCss = standalone
    ? `
    html, body {
      margin: 0;
      padding: 0;
      background: #f3f4f6;
      width: auto;
    }
    .standalone-shell {
      min-height: 100vh;
      display: flex;
      flex-direction: column;
      align-items: center;
      padding: 16px 12px 32px;
      gap: 12px;
    }
    .print-toolbar {
      width: 72mm;
      max-width: 100%;
      display: flex;
      gap: 8px;
      justify-content: center;
    }
    .print-toolbar button {
      flex: 1;
      border: 1px solid #111827;
      background: #111827;
      color: #fff;
      padding: 8px 10px;
      border-radius: 8px;
      font-family: inherit;
      font-size: 12px;
      font-weight: 700;
      cursor: pointer;
    }
    .print-toolbar button.secondary {
      background: #fff;
      color: #111827;
    }
    .receipt-sheet {
      width: 72mm;
      background: #fff;
      box-shadow: 0 4px 18px rgba(0, 0, 0, 0.08);
      border-radius: 6px;
    }
    @media print {
      html, body {
        background: #fff !important;
        width: 72mm;
        margin: 0;
        padding: 0;
      }
      .standalone-shell {
        display: block;
        padding: 0;
        min-height: 0;
      }
      .print-toolbar {
        display: none !important;
      }
      .receipt-sheet {
        width: 72mm;
        box-shadow: none;
        border-radius: 0;
      }
    }
    `
    : ''
  const wrappedBody = standalone
    ? `<div class="standalone-shell">
    <div class="print-toolbar">
      <button type="button" onclick="window.print()">چاپ مجدد</button>
      <button type="button" class="secondary" onclick="window.close()">بستن</button>
    </div>
    <div class="receipt-sheet">${bodyHtml}</div>
  </div>
  <script>
    (function () {
      var printed = false;
      function doPrint() {
        if (printed) return;
        printed = true;
        setTimeout(function () {
          try { window.focus(); window.print(); } catch (e) {}
        }, 100);
      }
      window.addEventListener('afterprint', function () {
        setTimeout(function () { try { window.close(); } catch (e) {} }, 250);
      });
      if (document.fonts && document.fonts.ready) {
        var t = setTimeout(doPrint, 400);
        document.fonts.ready.then(function () { clearTimeout(t); doPrint(); }, doPrint);
      } else {
        window.addEventListener('load', doPrint);
        setTimeout(doPrint, 400);
      }
    })();
  </script>`
    : bodyHtml

  return `<!DOCTYPE html>
<html lang="fa" dir="rtl">
<head>
  <meta charset="utf-8" />
  <title>${escapeHtml(title)}</title>
  <style>
    ${fontFaceCss}
    @page { size: 72mm auto; margin: 0; }
    html, body { margin: 0; padding: 0; background: #fff; }
    body {
      font-family: 'SugaristaReceipt', Vazirmatn, Tahoma, Arial, sans-serif;
      font-size: 12px;
      line-height: 1.5;
      color: #000;
      width: 72mm;
      box-sizing: border-box;
    }
    .receipt {
      padding: 3mm 2mm;
      box-sizing: border-box;
    }
    .receipt-page-break {
      page-break-after: always;
      break-after: page;
    }
    .center { text-align: center; }
    .brand { font-size: 16px; font-weight: 800; margin-bottom: 4px; }
    .section-title { font-weight: 700; margin-bottom: 4px; }
    .muted { color: #222; font-size: 11px; }
    .divider { border-top: 1px dashed #000; margin: 8px 0; }
    .divider--dotted { border-top-style: dotted; }
    .divider--solid { border-top-style: solid; }
    .divider--double { border-top: 3px double #000; }
    .ticket-badge--solid { border-radius: 0; border-width: 2px; }
    .ticket-badge--minimal { border: none; padding: 2px 0; }
    .receipt-box {
      border: 1.5px solid #000;
      border-radius: 6px;
      padding: 5px 8px;
      text-align: center;
      font-size: 11px;
      margin: 6px 0;
    }
    .receipt-box--promo {
      border-style: double;
      border-width: 3px;
      font-weight: 700;
    }
    .row { display: flex; justify-content: space-between; gap: 8px; }
    .line-title { font-weight: 700; margin-top: 6px; font-size: 13px; }
    .line-meta { color: #111; font-size: 11px; margin-top: 2px; }
    .barista-note {
      margin-top: 4px;
      padding: 4px 6px;
      border: 1.5px solid #000;
      font-weight: 700;
      font-size: 12px;
    }
    .ticket-code {
      font-size: 22px;
      font-weight: 800;
      letter-spacing: 1px;
      margin: 6px 0;
    }
    .ticket-badge {
      border: 1.5px solid #000;
      border-radius: 6px;
      padding: 4px 8px;
      text-align: center;
      font-weight: 800;
      font-size: 13px;
      margin: 6px 0;
    }
    .total {
      font-size: 15px;
      font-weight: 800;
      border-top: 2px solid #000;
      border-bottom: 2px solid #000;
      padding: 5px 0;
      margin: 6px 0;
    }
    .cafe-ornament {
      display: flex;
      align-items: center;
      justify-content: center;
      gap: 8px;
      margin: 8px 0;
      font-size: 11px;
      letter-spacing: 3px;
      color: #000;
    }
    .cafe-ornament::before,
    .cafe-ornament::after {
      content: '';
      flex: 1;
      border-top: 1.5px solid #000;
    }
    ${standaloneCss}
  </style>
</head>
<body>
  ${wrappedBody}
</body>
</html>`
}

export function buildCustomerReceiptHtml(receipt, options) {
  return wrapReceiptHtmlDocument(receipt.title, `<div class="receipt">${buildCustomerBodyHtml(receipt)}</div>`, options)
}

export function buildBaristaReceiptHtml(receipt, options) {
  return wrapReceiptHtmlDocument(receipt.title, `<div class="receipt">${buildBaristaBodyHtml(receipt)}</div>`, options)
}

export function buildCombinedReceiptsHtml(bundle, copies = ['customer', 'barista'], options) {
  const blocks = []
  if (copies.includes('customer')) {
    blocks.push(
      `<div class="receipt ${copies.includes('barista') ? 'receipt-page-break' : ''}">${buildCustomerBodyHtml(bundle.customer)}</div>`,
    )
  }
  if (copies.includes('barista')) {
    blocks.push(`<div class="receipt">${buildBaristaBodyHtml(bundle.barista)}</div>`)
  }
  return wrapReceiptHtmlDocument(`فیش سفارش #${bundle.trackingCode}`, blocks.join('\n'), options)
}

const PRINT_AGENT_URL =
  (typeof import.meta !== 'undefined' && import.meta.env?.VITE_POS_PRINT_AGENT_URL) ||
  'http://127.0.0.1:9101'

export async function fetchPrintAgentHealth() {
  const controller = new AbortController()
  const timeout = window.setTimeout(() => controller.abort(), 450)
  try {
    const response = await fetch(`${PRINT_AGENT_URL}/health`, {
      method: 'GET',
      signal: controller.signal,
    })
    if (!response.ok) {
      return { connected: false }
    }
    const data = await response.json()
    return {
      connected: Boolean(data?.ok),
      printerName: data?.printerName || 'GA-E200I',
      printerReady: data?.printerReady !== false,
      printerStatus: data?.printerStatus || 'ready',
      paperWidthMm: data?.paperWidthMm || 80,
      printableWidthMm: data?.printableWidthMm || 72,
      format: data?.format || 'escpos-raw',
    }
  } catch {
    return { connected: false }
  } finally {
    window.clearTimeout(timeout)
  }
}

export async function fetchPosReceiptPreviews(bundle) {
  const controller = new AbortController()
  const timeout = window.setTimeout(() => controller.abort(), 6000)
  try {
    const response = await fetch(`${PRINT_AGENT_URL}/preview`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({
        payload: bundle.renderPayload,
        customer: bundle.customer,
        barista: bundle.barista,
        trackingCode: bundle.trackingCode,
        holdAutoPrint: true,
      }),
      signal: controller.signal,
    })
    if (!response.ok) {
      return null
    }
    const data = await response.json()
    if (!data?.ok) return null
    return {
      customerPng: data.customerPng || null,
      baristaPng: data.baristaPng || null,
    }
  } catch {
    return null
  } finally {
    window.clearTimeout(timeout)
  }
}

export function printHtmlDocument(html, options = {}) {
  const {
    loadFallbackMs = 450,
    fontWaitMs = 300,
    safetyTimeoutMs = 12000,
    removeDelayMs = 2500,
    focusDelayMs = 350,
  } = options

  return new Promise((resolve) => {
    const iframe = document.createElement('iframe')
    iframe.setAttribute('aria-hidden', 'true')
    iframe.style.position = 'fixed'
    iframe.style.right = '0'
    iframe.style.bottom = '0'
    iframe.style.width = '0'
    iframe.style.height = '0'
    iframe.style.border = '0'
    iframe.style.opacity = '0'
    iframe.style.pointerEvents = 'none'
    document.body.appendChild(iframe)

    const frameWindow = iframe.contentWindow
    let settled = false
    let started = false
    let loadFallbackTimer = null

    const cleanup = () => {
      if (settled) return
      settled = true
      if (loadFallbackTimer) {
        window.clearTimeout(loadFallbackTimer)
        loadFallbackTimer = null
      }
      iframe.onload = null
      window.setTimeout(() => {
        try {
          iframe.remove()
        } catch {
          // Ignore if already detached
        }
      }, removeDelayMs)
      resolve()
    }

    if (!frameWindow) {
      cleanup()
      return
    }

    const triggerPrint = () => {
      if (started || settled) return
      started = true
      if (loadFallbackTimer) {
        window.clearTimeout(loadFallbackTimer)
        loadFallbackTimer = null
      }
      iframe.onload = null

      let fallbackTimer = null
      let focusTimer = null
      let fontTimer = null
      const mediaQueryList =
        typeof frameWindow.matchMedia === 'function' ? frameWindow.matchMedia('print') : null

      const finish = () => {
        if (fallbackTimer) window.clearTimeout(fallbackTimer)
        if (focusTimer) window.clearTimeout(focusTimer)
        if (fontTimer) window.clearTimeout(fontTimer)
        try {
          frameWindow.removeEventListener?.('afterprint', finish)
        } catch {
          // Ignore cross-frame teardown errors
        }
        window.removeEventListener('afterprint', finish)
        window.removeEventListener('focus', handleParentFocus)
        if (mediaQueryList) {
          if (mediaQueryList.removeEventListener) {
            mediaQueryList.removeEventListener('change', handleMediaChange)
          } else if (mediaQueryList.removeListener) {
            mediaQueryList.removeListener(handleMediaChange)
          }
        }
        cleanup()
      }

      const handleMediaChange = (event) => {
        if (!event.matches) finish()
      }

      // On Safari / some macOS & Windows Chrome setups, iframe afterprint never fires;
      // when the OS print dialog closes, focus returns to the parent window.
      const handleParentFocus = () => {
        if (focusTimer) window.clearTimeout(focusTimer)
        focusTimer = window.setTimeout(finish, focusDelayMs)
      }

      frameWindow.addEventListener?.('afterprint', finish)
      window.addEventListener('afterprint', finish)
      window.addEventListener('focus', handleParentFocus)
      if (mediaQueryList) {
        if (mediaQueryList.addEventListener) {
          mediaQueryList.addEventListener('change', handleMediaChange)
        } else if (mediaQueryList.addListener) {
          mediaQueryList.addListener(handleMediaChange)
        }
      }

      // Always start the hard safety timer immediately so the modal can never hang.
      fallbackTimer = window.setTimeout(finish, safetyTimeoutMs)

      const invokePrint = () => {
        if (settled) return
        try {
          frameWindow.focus?.()
          frameWindow.print?.()
        } catch {
          finish()
        }
      }

      const fontsReady = frameWindow.document?.fonts?.ready
      if (fontsReady && typeof fontsReady.then === 'function' && fontWaitMs > 0) {
        let printed = false
        const runOnce = () => {
          if (printed || settled) return
          printed = true
          if (fontTimer) {
            window.clearTimeout(fontTimer)
            fontTimer = null
          }
          invokePrint()
        }
        fontTimer = window.setTimeout(runOnce, fontWaitMs)
        fontsReady.then(runOnce, runOnce)
      } else {
        invokePrint()
      }
    }

    try {
      frameWindow.document.open()
      frameWindow.document.write(html)
      frameWindow.document.close()
    } catch {
      cleanup()
      return
    }

    // Attach onload AND a fallback timer because macOS Safari/Chrome sometimes
    // never re-fires iframe.onload after document.open()/write()/close().
    if (frameWindow.document.readyState === 'complete') {
      triggerPrint()
    } else {
      iframe.onload = triggerPrint
      loadFallbackTimer = window.setTimeout(triggerPrint, loadFallbackMs)
    }
  })
}

async function tryPrintAgent(bundle, copies = ['customer', 'barista']) {
  const controller = new AbortController()
  const timeout = window.setTimeout(() => controller.abort(), 2500)

  try {
    const response = await fetch(`${PRINT_AGENT_URL}/print`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({
        payload: bundle.renderPayload,
        customer: bundle.customer,
        barista: bundle.barista,
        copies,
        trackingCode: bundle.trackingCode,
      }),
      signal: controller.signal,
    })

    if (!response.ok) {
      const errBody = await response.json().catch(() => ({}))
      throw new Error(errBody?.error || `Print agent responded with ${response.status}`)
    }

    return true
  } catch {
    return false
  } finally {
    window.clearTimeout(timeout)
  }
}

export function formatCopiesLabel(copies = ['customer', 'barista']) {
  const normalized = Array.isArray(copies) ? copies : []
  const hasCustomer = normalized.includes('customer')
  const hasBarista = normalized.includes('barista')
  if (hasCustomer && hasBarista) return 'مشتری و آشپزخانه'
  if (hasCustomer) return 'مشتری'
  if (hasBarista) return 'آشپزخانه'
  return 'فیش'
}

/**
 * Direct thermal-printer dispatch for POS — NEVER opens browser print dialogs or popups.
 *
 * 1. If the local print agent on 127.0.0.1 is already verified online AND a structured
 *    receipt bundle is available, prints directly over localhost (< 1s).
 * 2. Otherwise (every other laptop, tablet, phone, or HTTPS-restricted browser),
 *    enqueues the requested copies into the backend PrintJobs queue so the cafe's
 *    thermal print agent prints them automatically without any browser print dialog.
 */
export async function printPosReceiptsDirect({
  orderId,
  bundle = null,
  copies = ['customer', 'barista'],
  localAgentConnected = false,
  enqueueServerPrint,
}) {
  const normalizedCopies = Array.isArray(copies)
    ? copies.filter((c) => c === 'customer' || c === 'barista')
    : []
  const targetCopies = normalizedCopies.length ? normalizedCopies : ['customer', 'barista']

  if (localAgentConnected && bundle?.renderPayload) {
    const printedLocally = await tryPrintAgent(bundle, targetCopies)
    if (printedLocally) {
      return {
        ok: true,
        method: 'local-agent',
        copies: targetCopies,
        trackingCode: bundle.trackingCode,
        agentOnline: true,
      }
    }
  }

  if (typeof enqueueServerPrint !== 'function' || !orderId) {
    throw new Error('امکان ارسال فیش به چاپگر حرارتی وجود ندارد. لطفاً وضعیت ایجنت چاپگر را بررسی کنید.')
  }

  const serverRes = await enqueueServerPrint(orderId, targetCopies)
  return {
    ok: true,
    method: 'server-queue',
    copies: serverRes?.copies ?? targetCopies,
    trackingCode: serverRes?.trackingCode ?? bundle?.trackingCode ?? '',
    jobIds: serverRes?.jobIds ?? [],
    agentOnline: Boolean(serverRes?.agentOnline),
    printerName: serverRes?.printerName || 'GA-E200I',
  }
}

export function openStandalonePrintWindow(html) {
  if (typeof window === 'undefined' || typeof window.open !== 'function') {
    return { ok: false, blocked: true }
  }
  const win = window.open('', '_blank', 'width=420,height=780')
  if (!win) {
    return { ok: false, blocked: true }
  }
  try {
    win.document.open()
    win.document.write(html)
    win.document.close()
    return { ok: true, blocked: false }
  } catch {
    try {
      win.close?.()
    } catch {
      // Ignore close failure
    }
    return { ok: false, blocked: true }
  }
}

export async function printPosReceipts(inputOrBundle, options = {}) {
  const bundle =
    inputOrBundle?.customer && inputOrBundle?.barista
      ? inputOrBundle
      : buildPosReceiptBundle(inputOrBundle)
  const copies =
    Array.isArray(options.copies) && options.copies.length
      ? options.copies
      : ['customer', 'barista']
  const {
    forceBrowser = false,
    agentConnected,
    fontFaceCss = '',
    preferStandalone = true,
  } = options

  // When agentConnected is explicitly false, skip the network call completely so
  // window.open() runs synchronously inside the user's click gesture and is never
  // blocked by browser pop-up blockers.
  if (!forceBrowser && agentConnected !== false) {
    const agentPrinted = await tryPrintAgent(bundle, copies)
    if (agentPrinted) {
      return { method: 'agent', bundle, copies }
    }
  }

  if (preferStandalone) {
    const standaloneHtml = buildCombinedReceiptsHtml(bundle, copies, {
      standalone: true,
      fontFaceCss,
    })
    const opened = openStandalonePrintWindow(standaloneHtml)
    if (opened.ok) {
      return { method: 'browser-popup', bundle, copies }
    }
    throw new Error('پنجره چاپ توسط مرورگر مسدود شد. لطفاً نمایش Pop-up را برای این سایت مجاز کنید.')
  }

  await printHtmlDocument(buildCombinedReceiptsHtml(bundle, copies, { fontFaceCss }))
  return { method: 'browser', bundle, copies }
}
