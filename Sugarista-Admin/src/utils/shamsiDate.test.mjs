import test from 'node:test'
import assert from 'node:assert/strict'
import {
  gregorianIsoToShamsiLabel,
  gregorianIsoToShamsiInput,
  shamsiTextToGregorianIso,
  gregorianDateTimeToShamsiInput,
  gregorianDateTimeToShamsiLabel,
  shamsiDateTimeTextToGregorianLocal,
  normalizeTimeHHmm,
  toAsciiDigits,
} from './shamsiDate.js'

test('toAsciiDigits converts Persian and Arabic digits cleanly', () => {
  assert.equal(toAsciiDigits('۱۴۰۵/۱۰/۱۰ ۱۴:۳۰'), '1405/10/10 14:30')
  assert.equal(toAsciiDigits('٠٩:٤٥'), '09:45')
  assert.equal(toAsciiDigits('2026-12-31'), '2026-12-31')
  assert.equal(toAsciiDigits(''), '')
})

test('gregorianIsoToShamsiInput and shamsiTextToGregorianIso round-trip accurately', () => {
  const inputVal = gregorianIsoToShamsiInput('2026-12-31')
  assert.equal(inputVal, '1405/10/10')
  assert.equal(shamsiTextToGregorianIso(inputVal), '2026-12-31')
  assert.equal(shamsiTextToGregorianIso('۱۴۰۵/۱۰/۱۰'), '2026-12-31')
  assert.equal(gregorianIsoToShamsiLabel('2026-12-31'), '۱۴۰۵/۱۰/۱۰')

  // Leap year / Nowruz check (1405/01/01 == 2026-03-21)
  assert.equal(gregorianIsoToShamsiInput('2026-03-21'), '1405/01/01')
  assert.equal(shamsiTextToGregorianIso('1405/01/01'), '2026-03-21')

  // Empty & invalid
  assert.equal(gregorianIsoToShamsiInput(''), '')
  assert.equal(shamsiTextToGregorianIso(''), '')
  assert.equal(shamsiTextToGregorianIso('not-a-date'), '')
})

test('gregorianDateTimeToShamsiInput and shamsiDateTimeTextToGregorianLocal round-trip accurately', () => {
  assert.equal(gregorianDateTimeToShamsiInput('2026-12-31T14:30'), '1405/10/10 14:30')
  assert.equal(gregorianDateTimeToShamsiInput('2026-12-31T00:05:59'), '1405/10/10 00:05')
  assert.equal(gregorianDateTimeToShamsiLabel('2026-12-31T14:30'), '۱۴۰۵/۱۰/۱۰ ۱۴:۳۰')

  assert.equal(shamsiDateTimeTextToGregorianLocal('1405/10/10 14:30'), '2026-12-31T14:30')
  assert.equal(shamsiDateTimeTextToGregorianLocal('۱۴۰۵/۱۰/۱۰ ۰۸:۰۵'), '2026-12-31T08:05')
  assert.equal(shamsiDateTimeTextToGregorianLocal('1405/10/10'), '2026-12-31T00:00')

  assert.equal(gregorianDateTimeToShamsiInput(''), '')
  assert.equal(shamsiDateTimeTextToGregorianLocal(''), '')
})

test('normalizeTimeHHmm handles ASCII, Persian, seconds, and rejects invalid times', () => {
  assert.equal(normalizeTimeHHmm('9:05'), '09:05')
  assert.equal(normalizeTimeHHmm('14:30:00'), '14:30')
  assert.equal(normalizeTimeHHmm('۲۳:۵۹'), '23:59')
  assert.equal(normalizeTimeHHmm('00:00'), '00:00')
  assert.equal(normalizeTimeHHmm('24:00'), '')
  assert.equal(normalizeTimeHHmm('12:60'), '')
  assert.equal(normalizeTimeHHmm(''), '')
})
