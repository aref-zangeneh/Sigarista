import test from 'node:test'
import assert from 'node:assert/strict'
import {
  filterOptionGroups,
  normalizeSearchText,
} from './searchableSelect.js'

const groups = [
  {
    label: '',
    options: [
      { value: 'milk', label: 'شیر کم‌چرب', disabled: false, selected: false },
      { value: 'cream', label: 'خامه صبحانه', disabled: false, selected: false },
      { value: 'hidden', label: 'شیر مخفی', disabled: false, selected: false, hidden: true },
    ],
  },
  {
    label: 'لبنیات',
    options: [
      { value: 'yogurt', label: 'ماست یونانی', disabled: false, selected: false },
      { value: 'cheese', label: 'پنیر', disabled: true, selected: false },
    ],
  },
]

test('normalizeSearchText handles Persian/Arabic variants and digits', () => {
  assert.equal(normalizeSearchText('  شير كامِل ۱۲۳  '), 'شیر کامل 123')
  assert.equal(normalizeSearchText('بسته‌بندی'), 'بستهبندی')
  assert.equal(normalizeSearchText('لاته'), 'لاته')
})

test('filterOptionGroups returns all visible options for an empty query', () => {
  const result = filterOptionGroups(groups, '')
  assert.equal(result.length, 2)
  assert.deepEqual(
    result.flatMap((group) => group.options.map((option) => option.value)),
    ['milk', 'cream', 'yogurt', 'cheese'],
  )
})

test('filterOptionGroups searches by label tokens and ignores ZWNJ/yeh variants', () => {
  assert.deepEqual(
    filterOptionGroups(groups, 'شير').flatMap((group) => group.options.map((o) => o.value)),
    ['milk'],
  )
  assert.deepEqual(
    filterOptionGroups(groups, 'شیر کم').flatMap((group) => group.options.map((o) => o.value)),
    ['milk'],
  )
  assert.deepEqual(
    filterOptionGroups(groups, 'لبنیات').flatMap((group) => group.options.map((o) => o.value)),
    ['yogurt', 'cheese'],
  )
})

test('filterOptionGroups returns an empty list when nothing matches', () => {
  assert.deepEqual(filterOptionGroups(groups, 'قهوه'), [])
})

test('filterOptionGroups ranks prefix matches before middle-of-word matches', () => {
  const options = [
    { value: 'pastry', label: 'خامه شیرینی', disabled: false, selected: false },
    { value: 'milk', label: 'شیر کم‌چرب', disabled: false, selected: false },
    { value: 'plain', label: 'شیر', disabled: false, selected: false },
  ]
  assert.deepEqual(
    filterOptionGroups([{ label: '', options }], 'شیر').flatMap((group) =>
      group.options.map((option) => option.value),
    ),
    ['plain', 'milk', 'pastry'],
  )
})

test('filterOptionGroups never searches hidden options', () => {
  assert.deepEqual(
    filterOptionGroups(groups, 'مخفی').flatMap((group) => group.options.map((o) => o.value)),
    [],
  )
})
