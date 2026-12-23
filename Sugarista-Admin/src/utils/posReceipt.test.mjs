import test from 'node:test'
import assert from 'node:assert/strict'
import {
  buildBaristaReceiptHtml,
  buildCustomerReceiptHtml,
  buildPosReceiptBundle,
  formatCustomerReceiptText,
  formatPaymentBreakdown,
  printHtmlDocument,
  printPosReceipts,
} from './posReceipt.js'
import { buildUpsertPayload, computeManualDiscount } from './posCart.js'
import { buildQrSvg, encodeQrMatrix } from './qrSvg.js'

test('buildUpsertPayload preserves InternalUse and Complimentary order kinds and disables discounts', () => {
  const cart = [
    {
      menuItemId: 'item-1',
      sizeKey: null,
      quantity: 2,
      modifierIds: [],
      optionIds: [],
      baristaNote: '',
    },
  ]

  const internalPayload = buildUpsertPayload({
    orderId: null,
    customerName: 'پرسنل',
    customerPhone: '',
    note: '',
    serviceType: 'DineIn',
    salonTableId: null,
    deliveryMethodId: null,
    cart,
    action: 'InternalUse',
    splitBill: false,
    personalCup: true,
    useSubscription: true,
    orderKind: 'InternalUse',
    complimentaryReason: 'شیفت صبح باریستا',
    excludeFromAccounting: true,
  })

  assert.equal(internalPayload.action, 'InternalUse')
  assert.equal(internalPayload.orderKind, 'InternalUse')
  assert.equal(internalPayload.complimentaryReason, 'شیفت صبح باریستا')
  assert.equal(internalPayload.excludeFromAccounting, true)
  assert.equal(internalPayload.personalCup, false)
  assert.equal(internalPayload.useSubscription, false)
})

test('buildPosReceiptBundle formats InternalUse and Complimentary receipts with zero total and clear labels', () => {
  const cart = [
    {
      name: 'لاته',
      quantity: 1,
      unitPrice: 180000,
      modifierLabels: [],
      options: [],
    },
  ]

  const internalBundle = buildPosReceiptBundle({
    result: {
      trackingCode: 'SG-INT01',
      totalAmount: 0,
      paymentMethod: 'Complimentary',
      orderKind: 'InternalUse',
      complimentaryReason: 'تست عصاره‌گیری',
    },
    cart,
    serviceType: 'DineIn',
    siteSettings: { cafeName: 'شوگریستا' },
  })

  assert.equal(internalBundle.customer.totalAmount, 0)
  assert.equal(internalBundle.customer.paymentMethod, 'مصرف داخلی پرسنل (رایگان)')
  assert.match(internalBundle.customer.note, /تست عصاره‌گیری/)

  const compBundle = buildPosReceiptBundle({
    result: {
      trackingCode: 'SG-CMP01',
      totalAmount: 0,
      paymentMethod: 'Complimentary',
      orderKind: 'Complimentary',
      complimentaryReason: 'مهمان مدیریت',
    },
    cart,
    serviceType: 'TakeAway',
    siteSettings: { cafeName: 'شوگریستا' },
  })

  assert.equal(compBundle.customer.totalAmount, 0)
  assert.equal(compBundle.customer.paymentMethod, 'مهمان مجموعه / آشنا (رایگان)')
  assert.match(compBundle.customer.note, /مهمان مدیریت/)
})

test('buildPosReceiptBundle includes bundle sub-items for barista and customer thermal receipts', () => {
  const bundleReceipt = buildPosReceiptBundle({
    result: {
      trackingCode: 'SG-BND01',
      totalAmount: 430000,
      paymentMethod: 'Card',
    },
    cart: [
      {
        name: 'باندل صبحانه کافه',
        quantity: 2,
        unitPrice: 430000,
        modifierLabels: [],
        options: [],
        isBundle: true,
        bundleItems: [
          { persianName: 'آمریکانو', quantity: 1, sizeLabel: null, unitPrice: 200000 },
          { persianName: 'چیزکیک سن‌سباستین', quantity: 1, sizeLabel: null, unitPrice: 300000 },
        ],
      },
    ],
    serviceType: 'DineIn',
    siteSettings: { cafeName: 'شوگریستا' },
  })

  const summary = bundleReceipt.renderPayload.items[0].customDrinkSummary
  assert.equal(summary.length, 2)
  assert.match(summary[0], /شامل: ۲ × آمریکانو/)
  assert.match(summary[1], /شامل: ۲ × چیزکیک سن‌سباستین/)
})

test('computeManualDiscount handles fixed amount, percentage, Persian digits, and limit clamping', () => {
  const fixed = computeManualDiscount(250000, 'Amount', '۵۰۰۰۰')
  assert.equal(fixed.amount, 50000)
  assert.equal(fixed.finalTotal, 200000)
  assert.equal(fixed.exceedsLimit, false)

  const pct = computeManualDiscount(250000, 'Percent', '۱۰')
  assert.equal(pct.amount, 25000)
  assert.equal(pct.finalTotal, 225000)
  assert.equal(pct.exceedsLimit, false)

  const overPct = computeManualDiscount(250000, 'Percent', '120')
  assert.equal(overPct.exceedsLimit, true)
  assert.equal(overPct.amount, 250000)
  assert.equal(overPct.finalTotal, 0)

  const overAmt = computeManualDiscount(100000, 'Amount', '150000')
  assert.equal(overAmt.exceedsLimit, true)
  assert.equal(overAmt.amount, 100000)
  assert.equal(overAmt.finalTotal, 0)
})

test('buildUpsertPayload includes manual discount for Standard orders and strips it for non-revenue orders', () => {
  const cart = [{ menuItemId: 'item-1', sizeKey: null, quantity: 1, modifierIds: [], optionIds: [] }]

  const std = buildUpsertPayload({
    orderId: null,
    customerName: 'علی',
    customerPhone: '',
    note: '',
    serviceType: 'DineIn',
    salonTableId: null,
    deliveryMethodId: null,
    cart,
    action: 'PayCard',
    splitBill: false,
    orderKind: 'Standard',
    manualDiscountType: 'Percent',
    manualDiscountValue: '۱۵',
    manualDiscountReason: 'مشتری وفادار',
  })
  assert.equal(std.manualDiscountType, 'Percent')
  assert.equal(std.manualDiscountValue, 15)
  assert.equal(std.manualDiscountReason, 'مشتری وفادار')

  const comp = buildUpsertPayload({
    orderId: null,
    customerName: 'مهمان',
    customerPhone: '',
    note: '',
    serviceType: 'DineIn',
    salonTableId: null,
    deliveryMethodId: null,
    cart,
    action: 'Complimentary',
    splitBill: false,
    orderKind: 'Complimentary',
    manualDiscountType: 'Percent',
    manualDiscountValue: '10',
    manualDiscountReason: 'نباید ارسال شود',
  })
  assert.equal(comp.manualDiscountType, null)
  assert.equal(comp.manualDiscountValue, null)
  assert.equal(comp.manualDiscountReason, null)
})

test('buildPosReceiptBundle renders manual POS discount on customer receipt, HTML, text, and print payload', () => {
  const bundle = buildPosReceiptBundle({
    result: {
      trackingCode: 'SG-DSC01',
      totalAmount: 180000,
      paymentMethod: 'Card',
      discountTotal: 20000,
      manualDiscountType: 'Percent',
      manualDiscountValue: 10,
      manualDiscountAmount: 20000,
      manualDiscountReason: 'مشتری وفادار',
    },
    cart: [
      {
        name: 'لاته',
        quantity: 1,
        unitPrice: 200000,
        modifierLabels: [],
        options: [],
      },
    ],
    serviceType: 'DineIn',
    siteSettings: { cafeName: 'شوگریستا' },
  })

  assert.equal(bundle.customer.discountTotal, 20000)
  assert.equal(bundle.customer.discountTitle, 'تخفیف دلخواه (۱۰٪)')
  assert.equal(bundle.customer.totalAmount, 180000)
  assert.equal(bundle.renderPayload.totals.discountLabel, '۲۰٬۰۰۰')
  assert.equal(bundle.renderPayload.totals.discountTitle, 'تخفیف دلخواه (۱۰٪)')
  assert.equal(bundle.renderPayload.totals.discountNote, 'مشتری وفادار')

  const text = formatCustomerReceiptText(bundle.customer)
  assert.match(text, /تخفیف دلخواه \(۱۰٪\)/)
  assert.match(text, /مشتری وفادار/)

  const html = buildCustomerReceiptHtml(bundle.customer)
  assert.match(html, /تخفیف دلخواه \(۱۰٪\)/)
  assert.match(html, /مشتری وفادار/)
})

test('encodeQrMatrix and buildQrSvg generate valid scannable ISO QR SVG markup', () => {
  const matrix = encodeQrMatrix('https://sugarista.ir')
  assert.ok(Array.isArray(matrix))
  assert.ok(matrix.length >= 21 && (matrix.length - 17) % 4 === 0)
  // Top-left finder pattern 7x7 corners must be dark (true)
  assert.equal(matrix[0][0], true)
  assert.equal(matrix[0][6], true)
  assert.equal(matrix[6][0], true)
  assert.equal(matrix[6][6], true)

  const svg = buildQrSvg('https://sugarista.ir', 120)
  assert.match(svg, /^<svg\s/)
  assert.match(svg, /width="120"/)
  assert.match(svg, /<path d="/)

  assert.equal(buildQrSvg(''), '')
})

test('buildPosReceiptBundle and buildCustomerReceiptHtml honor dynamic customer receipt layout fields', () => {
  const bundle = buildPosReceiptBundle({
    result: {
      trackingCode: 'SG-DYN01',
      totalAmount: 180000,
      discountTotal: 20000,
      paymentMethod: 'Card',
    },
    cart: [
      {
        name: 'لاته',
        quantity: 2,
        unitPrice: 100000,
        modifierLabels: [],
        options: [],
      },
    ],
    serviceType: 'DineIn',
    siteSettings: {
      cafeName: 'نام قدیمی',
      address: 'آدرس قدیمی',
      contactPhone: '02100000000',
      receiptLayout: {
        customer: {
          header: {
            cafeName: 'کافه و شیرینی‌پزی شوگریستا',
            subtitle: 'Specialty Coffee & Bakery',
            showAddress: true,
            customAddress: 'تهران، بلوار اندرزگو، پلاک ۴۲',
            showPhone: true,
            customPhone: '021-22446688',
            taxId: '411122223333',
            showOrnament: true,
          },
          totals: {
            showItemCount: true,
            showSavingsBanner: true,
          },
          footer: {
            promoBanner: 'با ارائه این فیش ۱۰٪ تخفیف بگیرید',
            showWifi: true,
            wifiSsid: 'Sugarista_VIP',
            wifiPassword: 'latte2026',
            showQrCode: true,
            qrCodeUrl: 'https://sugarista.ir/menu',
            qrCodeLabel: 'اسکن برای منوی دیجیتال',
            instagramHandle: 'sugarista.cafe',
            websiteUrl: 'sugarista.ir',
            showThanks: true,
            thanksText: 'روزتان شیرین!',
            showCafeName: true,
            cafeNameText: 'شوگریستا — شعبه اندرزگو',
          },
          style: {
            dividerStyle: 'double',
            ornamentIcon: '✨',
            codeBoxStyle: 'solid',
          },
        },
      },
    },
  })

  assert.equal(bundle.customer.cafeName, 'کافه و شیرینی‌پزی شوگریستا')
  assert.equal(bundle.customer.footerCafeName, 'شوگریستا — شعبه اندرزگو')
  assert.equal(bundle.customer.title, 'Specialty Coffee & Bakery')
  assert.equal(bundle.customer.address, 'تهران، بلوار اندرزگو، پلاک ۴۲')
  assert.equal(bundle.customer.contactPhone, '021-22446688')
  assert.equal(bundle.customer.taxId, '411122223333')
  assert.equal(bundle.customer.instagramHandle, 'sugarista.cafe')
  assert.equal(bundle.customer.showWifi, true)
  assert.equal(bundle.customer.wifiSsid, 'Sugarista_VIP')
  assert.equal(bundle.customer.showQrCode, true)
  assert.equal(bundle.customer.qrCodeUrl, 'https://sugarista.ir/menu')
  assert.equal(bundle.renderPayload.header.cafeName, 'کافه و شیرینی‌پزی شوگریستا')
  assert.equal(bundle.renderPayload.header.address, 'تهران، بلوار اندرزگو، پلاک ۴۲')

  const html = buildCustomerReceiptHtml(bundle.customer)
  assert.match(html, /کافه و شیرینی‌پزی شوگریستا/)
  assert.match(html, /Specialty Coffee &amp; Bakery/)
  assert.match(html, /۴۱۱۱۲۲۲۲۳۳۳۳/)
  assert.match(html, /تعداد کل اقلام/)
  assert.match(html, /سود شما از این سفارش/)
  assert.match(html, /با ارائه این فیش ۱۰٪ تخفیف بگیرید/)
  assert.match(html, /Sugarista_VIP/)
  assert.match(html, /latte2026/)
  assert.match(html, /<svg\s/)
  assert.match(html, /اسکن برای منوی دیجیتال/)
  assert.match(html, /@sugarista\.cafe/)
  assert.match(html, /شوگریستا — شعبه اندرزگو/)
})

test('formatPaymentBreakdown and buildPosReceiptBundle render CardToCard and Split breakdown while never leaking managerNote', () => {
  assert.equal(formatPaymentBreakdown('CardToCard', []), 'کارت به کارت')
  assert.equal(
    formatPaymentBreakdown('Split', [
      { method: 'Cash', amount: 100000 },
      { method: 'CardToCard', amount: 155000 },
    ]),
    'پرداخت ترکیبی (۱۰۰٬۰۰۰ نقدی + ۱۵۵٬۰۰۰ کارت به کارت)',
  )

  const secretManagerNote = 'یادداشت کاملاً محرمانه ویژه مدیر کل'
  const bundle = buildPosReceiptBundle({
    result: {
      trackingCode: 'SG-SPL01',
      totalAmount: 255000,
      paymentMethod: 'Split',
      paymentLegs: [
        { method: 'Cash', amount: 100000 },
        { method: 'CardToCard', amount: 155000 },
      ],
      managerNote: secretManagerNote,
    },
    cart: [{ name: 'کاپوچینو', quantity: 1, unitPrice: 255000, modifierLabels: [], options: [] }],
    orderNote: 'دارچین اضافه',
    managerNote: secretManagerNote,
    serviceType: 'DineIn',
    siteSettings: { cafeName: 'شوگریستا' },
  })

  assert.equal(
    bundle.customer.paymentMethod,
    'پرداخت ترکیبی (۱۰۰٬۰۰۰ نقدی + ۱۵۵٬۰۰۰ کارت به کارت)',
  )

  const customerHtml = buildCustomerReceiptHtml(bundle.customer)
  const customerText = formatCustomerReceiptText(bundle.customer)
  const baristaHtml = buildBaristaReceiptHtml(bundle.barista)
  const serializedPayload = JSON.stringify(bundle.renderPayload)

  assert.match(customerHtml, /پرداخت ترکیبی \(۱۰۰٬۰۰۰ نقدی \+ ۱۵۵٬۰۰۰ کارت به کارت\)/)
  assert.equal(customerHtml.includes(secretManagerNote), false)
  assert.equal(customerText.includes(secretManagerNote), false)
  assert.equal(baristaHtml.includes(secretManagerNote), false)
  assert.equal(serializedPayload.includes(secretManagerNote), false)
})

function createMockDom({ readyState = 'interactive', fireAfterPrint = false } = {}) {
  let printCalls = 0
  let removed = false
  const winListeners = new Map()
  const frameListeners = new Map()

  const add = (map, evt, fn) => {
    const arr = map.get(evt) || []
    arr.push(fn)
    map.set(evt, arr)
  }
  const remove = (map, evt, fn) => {
    const arr = map.get(evt) || []
    map.set(evt, arr.filter((f) => f !== fn))
  }
  const emit = (map, evt) => {
    for (const fn of [...(map.get(evt) || [])]) fn()
  }

  const frameWindow = {
    document: {
      readyState,
      open() {},
      write() {},
      close() {},
      fonts: { ready: Promise.resolve() },
    },
    addEventListener: (evt, fn) => add(frameListeners, evt, fn),
    removeEventListener: (evt, fn) => remove(frameListeners, evt, fn),
    focus() {},
    print() {
      printCalls += 1
      if (fireAfterPrint) emit(winListeners, 'afterprint')
    },
  }

  const iframe = {
    style: {},
    onload: null,
    contentWindow: frameWindow,
    setAttribute() {},
    remove() {
      removed = true
    },
  }

  const prevWindow = globalThis.window
  const prevDocument = globalThis.document

  globalThis.window = {
    setTimeout: globalThis.setTimeout.bind(globalThis),
    clearTimeout: globalThis.clearTimeout.bind(globalThis),
    addEventListener: (evt, fn) => add(winListeners, evt, fn),
    removeEventListener: (evt, fn) => remove(winListeners, evt, fn),
  }
  globalThis.document = {
    createElement: () => iframe,
    body: {
      appendChild() {},
    },
  }

  return {
    iframe,
    getPrintCalls: () => printCalls,
    isRemoved: () => removed,
    restore() {
      globalThis.window = prevWindow
      globalThis.document = prevDocument
    },
  }
}

test('printHtmlDocument never hangs when iframe.onload does not fire on macOS', async () => {
  const dom = createMockDom({ readyState: 'interactive', fireAfterPrint: false })
  try {
    await printHtmlDocument('<html><body>فیش</body></html>', {
      loadFallbackMs: 25,
      fontWaitMs: 20,
      safetyTimeoutMs: 60,
      removeDelayMs: 20,
      focusDelayMs: 20,
    })
    assert.equal(dom.getPrintCalls(), 1)
    await new Promise((r) => setTimeout(r, 40))
    assert.equal(dom.isRemoved(), true)
  } finally {
    dom.restore()
  }
})

test('printHtmlDocument calls print once even if onload and fallback both compete', async () => {
  const dom = createMockDom({ readyState: 'interactive', fireAfterPrint: true })
  try {
    const p = printHtmlDocument('<html><body>فیش</body></html>', {
      loadFallbackMs: 30,
      fontWaitMs: 20,
      safetyTimeoutMs: 500,
      removeDelayMs: 15,
      focusDelayMs: 20,
    })
    // Trigger onload immediately; fallback timer must not print a second time
    dom.iframe.onload?.()
    await p
    assert.equal(dom.getPrintCalls(), 1)
    await new Promise((r) => setTimeout(r, 30))
    assert.equal(dom.isRemoved(), true)
  } finally {
    dom.restore()
  }
})

test('printPosReceipts uses standalone popup with inline fonts when agentConnected is false', async () => {
  let writtenHtml = ''
  let iframeCreated = false
  const prevWindow = globalThis.window
  const prevDocument = globalThis.document

  globalThis.window = {
    open() {
      return {
        document: {
          open() {},
          write(chunk) {
            writtenHtml += chunk
          },
          close() {},
        },
        close() {},
      }
    },
  }
  globalThis.document = {
    createElement() {
      iframeCreated = true
      throw new Error('Must not create hidden iframe in standalone mode')
    },
  }

  try {
    const bundle = buildPosReceiptBundle({
      result: { trackingCode: 'SG-WEB01', totalAmount: 150000, paymentMethod: 'Card' },
      cart: [{ name: 'اسپرسو', quantity: 1, unitPrice: 150000, modifierLabels: [], options: [] }],
      serviceType: 'TakeAway',
      siteSettings: { cafeName: 'شوگریستا' },
    })

    const res = await printPosReceipts(bundle, {
      copies: ['customer', 'barista'],
      agentConnected: false,
      fontFaceCss: "@font-face { font-family: 'SugaristaReceipt'; src: url(data:font/woff2;base64,AAA); }",
      preferStandalone: true,
    })

    assert.equal(res.method, 'browser-popup')
    assert.equal(iframeCreated, false)
    assert.match(writtenHtml, /SugaristaReceipt/)
    assert.match(writtenHtml, /standalone-shell/)
    assert.match(writtenHtml, /چاپ مجدد/)
    assert.match(writtenHtml, /afterprint/)
  } finally {
    globalThis.window = prevWindow
    globalThis.document = prevDocument
  }
})

test('buildPosReceiptBundle renders settledDebts clearly on customer receipt HTML and text', () => {
  const bundle = buildPosReceiptBundle({
    result: {
      trackingCode: 'SG-202',
      totalAmount: 180000,
      paymentMethod: 'Card',
      settledDebts: [
        {
          orderId: 'debt-1',
          trackingCode: 'SG-101',
          amountSettled: 120000,
          itemsSummary: '۱× اسپرسو',
        },
      ],
    },
    cart: [{ name: 'لاته', quantity: 1, unitPrice: 180000, modifierLabels: [], options: [] }],
    serviceType: 'TakeAway',
    siteSettings: { cafeName: 'شوگریستا' },
  })

  assert.equal(bundle.customer.settledDebtsTotal, 120000)
  assert.equal(bundle.customer.grandTotalWithDebts, 300000)

  const html = buildCustomerReceiptHtml(bundle.customer)
  const text = formatCustomerReceiptText(bundle.customer)

  assert.match(html, /تسویه بدهی‌های قبلی/)
  assert.match(html, /#SG-101/)
  assert.match(html, /اسپرسو/)
  assert.match(html, /۳۰۰٬۰۰۰ تومان/)
  assert.match(text, /#SG-101/)
  assert.match(text, /اسپرسو/)
  assert.match(text, /۳۰۰٬۰۰۰ تومان/)
})

test('buildPosReceiptBundle renders manualExtraAmount and reason on customer receipt', () => {
  const bundle = buildPosReceiptBundle({
    result: { trackingCode: 'SG-EXT01', totalAmount: 225000, paymentMethod: 'Card' },
    cart: [{ name: 'لاته', quantity: 1, unitPrice: 200000, modifierLabels: [], options: [] }],
    manualExtraAmount: 25000,
    manualExtraReason: 'جعبه هدیه ویژه',
    serviceType: 'TakeAway',
    siteSettings: { cafeName: 'شوگریستا' },
  })

  const html = buildCustomerReceiptHtml(bundle.customer)
  const text = formatCustomerReceiptText(bundle.customer)

  assert.match(html, /جعبه هدیه ویژه/)
  assert.match(html, /\+۲۵٬۰۰۰ تومان/)
  assert.match(text, /جعبه هدیه ویژه/)
  assert.match(text, /\+۲۵٬۰۰۰ تومان/)
})
