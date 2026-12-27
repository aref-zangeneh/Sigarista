import assert from 'node:assert/strict'
import test from 'node:test'
import {
  buildPosReceiptBundle,
  formatBaristaReceiptText,
  formatCustomerReceiptText,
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
