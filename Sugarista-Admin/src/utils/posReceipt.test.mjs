import assert from 'node:assert/strict'
import test from 'node:test'
import {
  buildCustomerReceiptHtml,
  buildPosReceiptBundle,
  formatBaristaReceiptText,
  formatCopiesLabel,
  formatCustomerReceiptText,
  printPosReceiptsDirect,
} from './posReceipt.js'

test('buildPosReceiptBundle renders Collect amendment details cleanly on customer and barista receipts', () => {
  const bundle = buildPosReceiptBundle({
    result: {
      trackingCode: 'POS-4041',
      totalAmount: 150000,
      paymentMethod: 'Split',
      paymentLegs: [
        { method: 'Cash', amount: 100000 },
        { method: 'Card', amount: 50000 },
      ],
    },
    cart: [
      {
        name: 'لاته',
        quantity: 1,
        unitPrice: 150000,
        lineTotal: 150000,
        modifierLabels: [],
      },
    ],
    customerName: 'سارا احمدی',
    customerPhone: '09121112233',
    serviceType: 'TakeAway',
    amendment: {
      previousTotal: 100000,
      newTotal: 150000,
      differenceAmount: 50000,
      direction: 'Collect',
      settlementMethod: 'Card',
      reason: 'تعویض اسپرسو با لاته',
    },
  })

  assert.equal(bundle.customer.title, 'فیش اصلاح‌شده (مشتری)')
  assert.equal(bundle.barista.title, 'فیش اصلاح‌شده (آشپزخانه / باریستا)')
  assert.equal(bundle.customer.amendment.direction, 'Collect')

  const customerText = formatCustomerReceiptText(bundle.customer)
  assert.match(customerText, /جزئیات اصلاح سفارش/)
  assert.match(customerText, /مبلغ قبلی سفارش/)
  assert.match(customerText, /مبلغ جدید سفارش/)
  assert.match(customerText, /مابه‌التفاوت دریافت‌شده/)
  assert.match(customerText, /تعویض اسپرسو با لاته/)

  const baristaText = formatBaristaReceiptText(bundle.barista)
  assert.match(baristaText, /فیش اصلاح‌شده/)
})

test('buildPosReceiptBundle renders Refund amendment details cleanly', () => {
  const bundle = buildPosReceiptBundle({
    result: {
      trackingCode: 'POS-4042',
      previousTotalAmount: 180000,
      newTotalAmount: 120000,
      differenceAmount: -60000,
      differenceDirection: 'Refund',
      settlementMethod: 'Wallet',
      reason: 'حذف کیک از سفارش',
      paymentMethod: 'Card',
    },
    cart: [
      {
        name: 'آمریکانو',
        quantity: 1,
        unitPrice: 120000,
        lineTotal: 120000,
        modifierLabels: [],
      },
    ],
    customerName: 'مهمان',
    serviceType: 'DineIn',
  })

  const customerText = formatCustomerReceiptText(bundle.customer)
  assert.match(customerText, /مابه‌التفاوت استردادشده/)
  assert.match(customerText, /کیف پول/)
  assert.match(customerText, /حذف کیک از سفارش/)
})

test('buildPosReceiptBundle renders per-item complimentary tag, zero price, original price, and optional reason', () => {
  const bundle = buildPosReceiptBundle({
    result: {
      trackingCode: 'POS-4090',
      totalAmount: 100000,
      paymentMethod: 'Card',
    },
    cart: [
      {
        name: 'اسپرسو',
        quantity: 1,
        unitPrice: 100000,
        lineTotal: 100000,
        modifierLabels: [],
      },
      {
        name: 'کیک هویج',
        quantity: 1,
        unitPrice: 0,
        originalUnitPrice: 180000,
        isComplimentary: true,
        complimentaryReason: 'هدیه تولد مشتری',
        modifierLabels: [],
      },
      {
        name: 'کوکی',
        quantity: 1,
        unitPrice: 0,
        originalUnitPrice: 65000,
        isComplimentary: true,
        complimentaryReason: '',
        modifierLabels: [],
      },
    ],
    customerName: 'علی رضایی',
    serviceType: 'DineIn',
  })

  const customerText = formatCustomerReceiptText(bundle.customer)
  assert.match(customerText, /کیک هویج \(رایگان\)/)
  assert.match(customerText, /دلیل رایگان شدن: هدیه تولد مشتری/)
  assert.match(customerText, /۰ تومان \(رایگان\)/)
  assert.match(customerText, /کوکی \(رایگان\)/)

  const customerHtml = buildCustomerReceiptHtml(bundle.customer)
  assert.match(customerHtml, /رایگان/)
  assert.match(customerHtml, /دلیل: هدیه تولد مشتری/)
  assert.match(customerHtml, /۰ تومان \(رایگان\)/)

  assert.equal(bundle.renderPayload.items[1].isComplimentary, true)
  assert.equal(bundle.renderPayload.items[1].complimentaryReason, 'هدیه تولد مشتری')
  assert.equal(bundle.renderPayload.items[1].totalLabel, 'رایگان (۰)')
  assert.equal(bundle.renderPayload.items[2].isComplimentary, true)
  assert.equal(bundle.renderPayload.items[2].complimentaryReason, null)
})

test('buildPosReceiptBundle renders partial complimentary quantity clearly on customer receipt while barista gets full count', () => {
  const bundle = buildPosReceiptBundle({
    result: {
      trackingCode: 'POS-6200',
      totalAmount: 400000,
      paymentMethod: 'Card',
    },
    cart: [
      {
        name: 'چایی',
        quantity: 6,
        unitPrice: 100000,
        originalUnitPrice: 100000,
        isComplimentary: true,
        complimentaryQuantity: 2,
        complimentaryReason: 'مهمان مجموعه',
        modifierLabels: [],
      },
    ],
    customerName: 'مریم',
    serviceType: 'DineIn',
  })

  const line = bundle.customer.lines[0]
  assert.equal(line.quantity, 6)
  assert.equal(line.complimentaryQuantity, 2)
  assert.equal(line.billableQuantity, 4)
  assert.equal(line.isPartialComplimentary, true)
  assert.equal(line.isFullComplimentary, false)
  assert.equal(line.originalLineTotal, 600000)
  assert.equal(line.complimentarySavings, 200000)
  assert.equal(line.lineTotal, 400000)
  assert.equal(bundle.customer.subtotalAmount, 400000)

  const customerText = formatCustomerReceiptText(bundle.customer)
  assert.match(customerText, /چایی \(۲ عدد رایگان\)/)
  assert.match(customerText, /دلیل رایگان شدن: مهمان مجموعه/)
  assert.match(customerText, /۴۰۰٬۰۰۰ تومان/)

  const customerHtml = buildCustomerReceiptHtml(bundle.customer)
  assert.match(customerHtml, /۲ عدد رایگان/)
  assert.match(customerHtml, /محاسبه شده: ۴ عدد/)
  assert.match(customerHtml, /رایگان: ۲ عدد/)
  assert.match(customerHtml, /۴۰۰٬۰۰۰ تومان/)
  assert.match(customerHtml, /۶۰۰٬۰۰۰/)

  const baristaText = formatBaristaReceiptText(bundle.barista)
  assert.match(baristaText, /6 × چایی/)
  assert.doesNotMatch(baristaText, /رایگان/)

  assert.equal(bundle.renderPayload.items[0].complimentaryQuantity, 2)
  assert.equal(bundle.renderPayload.items[0].billableQuantity, 4)
  assert.equal(bundle.renderPayload.items[0].totalLabel, '۴۰۰٬۰۰۰')
  assert.equal(bundle.renderPayload.items[0].originalTotalLabel, '۶۰۰٬۰۰۰')
  assert.equal(bundle.renderPayload.items[0].complimentaryAmountLabel, '۲۰۰٬۰۰۰')
})

test('printPosReceiptsDirect dispatches directly to server thermal queue without browser dialogs', async () => {
  assert.equal(formatCopiesLabel(['customer', 'barista']), 'مشتری و آشپزخانه')
  assert.equal(formatCopiesLabel(['customer']), 'مشتری')
  assert.equal(formatCopiesLabel(['barista']), 'آشپزخانه')

  const calls = []
  const res = await printPosReceiptsDirect({
    orderId: 'ord-77',
    copies: ['barista'],
    localAgentConnected: false,
    enqueueServerPrint: async (orderId, copies) => {
      calls.push({ orderId, copies })
      return {
        ok: true,
        trackingCode: 'POS-777',
        copies,
        jobIds: ['job-1'],
        agentOnline: true,
        printerName: 'GA-E200I',
      }
    },
  })

  assert.equal(calls.length, 1)
  assert.deepEqual(calls[0], { orderId: 'ord-77', copies: ['barista'] })
  assert.equal(res.ok, true)
  assert.equal(res.method, 'server-queue')
  assert.equal(res.agentOnline, true)
  assert.equal(res.trackingCode, 'POS-777')
})
