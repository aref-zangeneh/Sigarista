import assert from 'node:assert/strict'
import test from 'node:test'
import {
  buildCartLineKey,
  buildUpsertPayload,
  computeCartTotals,
  computeCustomerClubPreview,
  computeSplitPaymentSummary,
  findMissingRequiredOptionGroup,
  getLinePricingSummary,
  orderToCart,
} from './posCart.js'

const americanoItem = {
  id: 'item-americano',
  persianName: 'آمریکانو',
  imageUrl: null,
  taxPercent: 0,
  optionGroups: [
    {
      id: 'grp-water',
      persianName: 'مقدار آب',
      isRequired: true,
      selectionMode: 'Single',
      minSelections: 1,
      maxSelections: 1,
      displayOrder: 0,
      options: [
        { id: 'opt-100ml', persianName: '۱۰۰ میل آب', priceDelta: 0, isDefault: false, isAvailable: false },
        { id: 'opt-200ml', persianName: '۲۰۰ میل آب', priceDelta: 0, isDefault: false, isAvailable: false },
      ],
    },
    {
      id: 'grp-syrup',
      persianName: 'سیروپ دلخواه',
      isRequired: false,
      selectionMode: 'Multi',
      minSelections: 0,
      maxSelections: 2,
      displayOrder: 1,
      options: [
        { id: 'opt-hazelnut', persianName: 'سیروپ فندوق', priceDelta: 35000, isDefault: false, isAvailable: true },
      ],
    },
  ],
}

test('findMissingRequiredOptionGroup catches missing required options and passes once selected', () => {
  const missing = findMissingRequiredOptionGroup(americanoItem, [])
  assert.ok(missing)
  assert.equal(missing.group.persianName, 'مقدار آب')
  assert.equal(missing.min, 1)

  assert.equal(findMissingRequiredOptionGroup(americanoItem, ['opt-100ml']), null)
  assert.equal(findMissingRequiredOptionGroup(americanoItem, ['opt-200ml', 'opt-hazelnut']), null)
})

test('buildCartLineKey distinguishes identical items with different selected options', () => {
  const k1 = buildCartLineKey('item-americano', null, [], ['opt-100ml'])
  const k2 = buildCartLineKey('item-americano', null, [], ['opt-200ml'])
  assert.notEqual(k1, k2)
})

test('orderToCart and buildUpsertPayload preserve optionIds and resolved option metadata', () => {
  const order = {
    lines: [
      {
        menuItemId: 'item-americano',
        persianName: 'آمریکانو',
        sizeKey: null,
        sizeLabel: null,
        quantity: 2,
        unitPrice: 125000,
        taxPercent: 0,
        modifierIds: [],
        modifierLabels: [],
        optionIds: ['opt-100ml', 'opt-hazelnut'],
        optionLabels: ['۱۰۰ میل آب', 'سیروپ فندوق'],
        baristaNote: '',
      },
    ],
  }

  const cart = orderToCart(order, [americanoItem])
  assert.equal(cart.length, 1)
  assert.deepEqual(cart[0].optionIds, ['opt-100ml', 'opt-hazelnut'])
  assert.equal(cart[0].options.length, 2)
  assert.equal(cart[0].options[0].optionName, '۱۰۰ میل آب')
  assert.equal(cart[0].options[1].priceDelta, 35000)

  const payload = buildUpsertPayload({
    serviceType: 'DineIn',
    cart,
    action: 'PayCash',
  })
  assert.deepEqual(payload.items[0].optionIds, ['opt-100ml', 'opt-hazelnut'])
})

test('computeSplitPaymentSummary handles Cash + CardToCard + Card combinations and Persian digits', () => {
  const partial = computeSplitPaymentSummary(255000, {
    Cash: '۱۰۰۰۰۰',
    CardToCard: '',
    Card: '',
  })
  assert.equal(partial.isExactMatch, false)
  assert.equal(partial.remainingAmount, 155000)
  assert.equal(partial.excessAmount, 0)

  const exact = computeSplitPaymentSummary(255000, {
    Cash: '۱۰۰۰۰۰',
    Card: '',
    CardToCard: '155000',
    cardToCardReference: 'TRK-8899',
  })
  assert.equal(exact.isExactMatch, true)
  assert.equal(exact.remainingAmount, 0)
  assert.equal(exact.excessAmount, 0)
  assert.equal(exact.effectiveMethod, 'Split')
  assert.equal(exact.legs.length, 2)
  assert.deepEqual(exact.legs[0], { method: 'Cash', label: 'نقدی', amount: 100000, reference: null })
  assert.deepEqual(exact.legs[1], {
    method: 'CardToCard',
    label: 'کارت به کارت',
    amount: 155000,
    reference: 'TRK-8899',
  })

  const excess = computeSplitPaymentSummary(200000, {
    Cash: '120000',
    Card: '100000',
  })
  assert.equal(excess.isExactMatch, false)
  assert.equal(excess.excessAmount, 20000)
})

test('computeCustomerClubPreview stacks loyalty points, stamp reward, tier, birthday, group, and daily cap', () => {
  const preview = computeCustomerClubPreview({
    itemsTotal: 300000,
    grandTotalBeforeDiscounts: 300000,
    customerLookup: {
      exists: true,
      loyaltyEnabled: true,
      loyaltyPoints: 50,
      loyaltyRedeemTomanPerPoint: 1000,
      hasActiveStampReward: true,
      stampRewardPercent: 10,
      membershipTierName: 'طلایی',
      membershipTierDiscountPercent: 5,
      isBirthdayDiscountActive: false,
      birthdayDiscountPercent: 0,
      activeGroupName: 'VIP',
      activeGroupDiscountPercent: 10,
      remainingDailyDiscountAllowance: 100000,
    },
    personalCup: false,
    redeemPoints: 50,
    discountCode: '',
  })

  // 50,000 loyalty + 30,000 stamp + 15,000 tier + 5,000 group (clamped at 100,000 daily cap)
  assert.equal(preview.totalClubDiscount, 100000)
  assert.equal(preview.afterClubTotal, 200000)
  assert.equal(preview.cappedRedeemPoints, 50)
  assert.equal(preview.breakdown.length, 4)
})

test('buildUpsertPayload builds PayCardToCard, PaySplit allocations, club fields, and confidential managerNote', () => {
  const cart = [{ menuItemId: 'item-1', sizeKey: null, quantity: 1, modifierIds: [], optionIds: [] }]

  const splitPayload = buildUpsertPayload({
    orderId: null,
    customerName: 'سارا محمدی',
    customerPhone: '09123334455',
    note: 'کم شیرین',
    serviceType: 'DineIn',
    salonTableId: 'tbl-1',
    cart,
    action: 'PaySplit',
    paymentAllocations: [
      { method: 'Cash', amount: 100000, reference: null },
      { method: 'CardToCard', amount: 150000, reference: '9988' },
    ],
    discountCode: 'CAFE10',
    redeemPoints: 25,
    managerNote: '  مشتری ویژه مدیریت  ',
  })

  assert.equal(splitPayload.action, 'PaySplit')
  assert.equal(splitPayload.customerPhone, '09123334455')
  assert.equal(splitPayload.discountCode, 'CAFE10')
  assert.equal(splitPayload.redeemPoints, 25)
  assert.equal(splitPayload.managerNote, 'مشتری ویژه مدیریت')
  assert.deepEqual(splitPayload.paymentAllocations, [
    { method: 'Cash', amount: 100000, reference: null },
    { method: 'CardToCard', amount: 150000, reference: '9988' },
  ])

  // Non-manager omits managerNote completely so existing DB note is never overwritten
  const cashierPayload = buildUpsertPayload({
    serviceType: 'TakeAway',
    cart,
    action: 'PayCardToCard',
  })
  assert.equal(cashierPayload.action, 'PayCardToCard')
  assert.equal('managerNote' in cashierPayload, false)
})

test('computeCustomerClubPreview excludes admin-removed auto discounts and exposes excludedBreakdown for restore', () => {
  const preview = computeCustomerClubPreview({
    itemsTotal: 200000,
    grandTotalBeforeDiscounts: 200000,
    customerLookup: {
      exists: true,
      hasActiveStampReward: true,
      stampRewardPercent: 20,
      membershipTierName: 'طلایی',
      membershipTierDiscountPercent: 10,
      isBirthdayDiscountActive: true,
      birthdayDiscountPercent: 15,
      activeGroupName: 'VIP',
      activeGroupDiscountPercent: 5,
    },
    excludedAutoDiscounts: ['stamp', 'tier', 'birthday'],
  })

  // Only VIP group (5% = 10,000) remains active; stamp/tier/birthday are moved to excludedBreakdown
  assert.equal(preview.totalClubDiscount, 10000)
  assert.equal(preview.afterClubTotal, 190000)
  assert.deepEqual(
    preview.breakdown.map((r) => r.key),
    ['group'],
  )
  assert.deepEqual(
    preview.excludedBreakdown.map((r) => r.key),
    ['stamp', 'tier', 'birthday'],
  )

  const payload = buildUpsertPayload({
    serviceType: 'DineIn',
    cart: [{ menuItemId: 'item-1', sizeKey: null, quantity: 1, modifierIds: [], optionIds: [] }],
    action: 'PayCash',
    excludedAutoDiscounts: ['tier', 'campaign:11111111-1111-1111-1111-111111111111', 'tier'],
  })
  assert.deepEqual(payload.excludedAutoDiscounts, [
    'tier',
    'campaign:11111111-1111-1111-1111-111111111111',
  ])
})

test('per-item complimentary cart key, payload serialization, and orderToCart restoration work cleanly', () => {
  const paidKey = buildCartLineKey('item-americano', null, [], ['opt-100ml'], false)
  const freeKey = buildCartLineKey('item-americano', null, [], ['opt-100ml'], true)
  assert.notEqual(paidKey, freeKey)

  const restored = orderToCart(
    {
      lines: [
        {
          menuItemId: 'item-americano',
          persianName: 'آمریکانو',
          sizeKey: null,
          sizeLabel: null,
          quantity: 1,
          unitPrice: 0,
          originalUnitPrice: 120000,
          isComplimentary: true,
          complimentaryReason: 'جبران تاخیر',
          taxPercent: 0,
          modifierIds: [],
          modifierLabels: [],
          optionIds: ['opt-100ml'],
          optionLabels: ['۱۰۰ میل آب'],
          baristaNote: '',
        },
      ],
    },
    [americanoItem],
  )

  assert.equal(restored.length, 1)
  assert.equal(restored[0].cartKey, freeKey)
  assert.equal(restored[0].unitPrice, 0)
  assert.equal(restored[0].originalUnitPrice, 120000)
  assert.equal(restored[0].isComplimentary, true)
  assert.equal(restored[0].complimentaryReason, 'جبران تاخیر')

  const payload = buildUpsertPayload({
    serviceType: 'TakeAway',
    cart: [
      ...restored,
      {
        menuItemId: 'item-americano',
        sizeKey: null,
        quantity: 1,
        unitPrice: 120000,
        modifierIds: [],
        optionIds: [],
        isComplimentary: false,
        complimentaryReason: 'should-be-ignored',
      },
    ],
    action: 'PayCash',
  })

  assert.equal(payload.items[0].isComplimentary, true)
  assert.equal(payload.items[0].complimentaryQuantity, 1)
  assert.equal(payload.items[0].complimentaryReason, 'جبران تاخیر')
  assert.equal(payload.items[1].isComplimentary, false)
  assert.equal(payload.items[1].complimentaryQuantity, 0)
  assert.equal(payload.items[1].complimentaryReason, null)
})

test('partial complimentary quantity (e.g. 2 free of 6) computes exact line total, tax, payload, and orderToCart', () => {
  const teaLine = {
    menuItemId: 'item-tea',
    sizeKey: null,
    quantity: 6,
    unitPrice: 100000,
    originalUnitPrice: 100000,
    isComplimentary: true,
    complimentaryQuantity: 2,
    complimentaryReason: 'هدیه مشتری',
    taxPercent: 10,
    modifierIds: [],
    optionIds: [],
  }

  const summary = getLinePricingSummary(teaLine)
  assert.equal(summary.quantity, 6)
  assert.equal(summary.complimentaryQuantity, 2)
  assert.equal(summary.billableQuantity, 4)
  assert.equal(summary.isComplimentary, true)
  assert.equal(summary.isPartialComplimentary, true)
  assert.equal(summary.isFullComplimentary, false)
  assert.equal(summary.originalLineTotal, 600000)
  assert.equal(summary.complimentarySavings, 200000)
  assert.equal(summary.lineTotal, 400000)

  const totals = computeCartTotals([teaLine], 0)
  assert.equal(totals.itemsTotal, 400000)
  assert.equal(totals.taxTotal, 40000)
  assert.equal(totals.grandTotal, 440000)

  const payload = buildUpsertPayload({
    serviceType: 'DineIn',
    cart: [teaLine],
    action: 'PayCard',
  })
  assert.equal(payload.items[0].isComplimentary, true)
  assert.equal(payload.items[0].complimentaryQuantity, 2)
  assert.equal(payload.items[0].complimentaryReason, 'هدیه مشتری')

  const restored = orderToCart(
    {
      lines: [
        {
          menuItemId: 'item-tea',
          persianName: 'چایی',
          sizeKey: null,
          sizeLabel: null,
          quantity: 6,
          unitPrice: 100000,
          originalUnitPrice: 100000,
          isComplimentary: true,
          complimentaryQuantity: 2,
          complimentaryReason: 'هدیه مشتری',
          taxPercent: 10,
          modifierIds: [],
          modifierLabels: [],
          optionIds: [],
          optionLabels: [],
          baristaNote: '',
        },
      ],
    },
    [],
  )
  assert.equal(restored[0].complimentaryQuantity, 2)
  assert.equal(restored[0].isComplimentary, true)
  assert.equal(restored[0].unitPrice, 100000)
  assert.equal(restored[0].originalUnitPrice, 100000)
})
