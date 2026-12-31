import { useEffect, useId, useRef } from 'react'
import {
  gregorianDateTimeToShamsiInput,
  gregorianIsoToShamsiInput,
  normalizeTimeHHmm,
  shamsiDateTimeTextToGregorianLocal,
  shamsiTextToGregorianIso,
} from '../utils/shamsiDate'
import { ensureJalaliDatePickerStarted } from '../utils/jalaliDatePickerSetup'
import './ShamsiDatePicker.css'

function readGregorianDateValue(visibleInput, hiddenInput) {
  if (!visibleInput.value.trim()) {
    return ''
  }
  if (hiddenInput.value) {
    return hiddenInput.value.slice(0, 10)
  }
  return shamsiTextToGregorianIso(visibleInput.value)
}

function readGregorianDateTimeValue(visibleInput, hiddenInput) {
  if (!visibleInput.value.trim()) {
    return ''
  }
  if (hiddenInput.value) {
    const raw = hiddenInput.value.trim()
    const match = raw.match(/^(\d{4}-\d{2}-\d{2})[T\s](\d{2}:\d{2})/)
    if (match) {
      return `${match[1]}T${match[2]}`
    }
  }
  return shamsiDateTimeTextToGregorianLocal(visibleInput.value)
}

export function ShamsiDatePicker({
  value,
  onChange,
  required = false,
  disabled = false,
  placeholder = 'انتخاب تاریخ شمسی',
  minDate,
  maxDate,
  showHint = false,
  className = '',
  id,
  style,
}) {
  const visibleRef = useRef(null)
  const gregorianRef = useRef(null)
  const valueRef = useRef(value || '')
  const onChangeRef = useRef(onChange)
  const reactId = useId().replace(/:/g, '')
  const gregorianInputId = `jalali-gregorian-${reactId}`

  valueRef.current = value || ''
  onChangeRef.current = onChange

  useEffect(() => {
    ensureJalaliDatePickerStarted()
  }, [])

  useEffect(() => {
    const visibleInput = visibleRef.current
    const hiddenInput = gregorianRef.current
    if (!visibleInput || !hiddenInput) {
      return undefined
    }

    function syncFromPicker() {
      // The picker dispatches jdp:change before writing the hidden Gregorian field.
      queueMicrotask(() => {
        const next = readGregorianDateValue(visibleInput, hiddenInput)
        if (next !== valueRef.current) {
          valueRef.current = next
          onChangeRef.current?.(next)
        }
      })
    }

    visibleInput.addEventListener('jdp:change', syncFromPicker)
    visibleInput.addEventListener('change', syncFromPicker)

    return () => {
      visibleInput.removeEventListener('jdp:change', syncFromPicker)
      visibleInput.removeEventListener('change', syncFromPicker)
    }
  }, [])

  useEffect(() => {
    const visibleInput = visibleRef.current
    const hiddenInput = gregorianRef.current
    if (!visibleInput || !hiddenInput) {
      return
    }

    if (value) {
      const iso = typeof value === 'string' ? value.slice(0, 10) : value
      hiddenInput.value = iso
      visibleInput.value = gregorianIsoToShamsiInput(value)
      return
    }

    hiddenInput.value = ''
    visibleInput.value = ''
  }, [value])

  return (
    <div className={`shamsi-date-field ${className}`.trim()} style={style}>
      <input
        ref={visibleRef}
        id={id}
        type="text"
        dir="ltr"
        data-jdp
        data-jdp-only-date
        data-jdp-target-value-input={`#${gregorianInputId}`}
        data-jdp-target-value-type="gregorian"
        {...(minDate ? { 'data-jdp-min-date': minDate } : {})}
        {...(maxDate ? { 'data-jdp-max-date': maxDate } : {})}
        className="shamsi-date-input ltr-input"
        placeholder={placeholder}
        required={required}
        disabled={disabled}
        autoComplete="off"
      />
      <input type="hidden" id={gregorianInputId} ref={gregorianRef} />
      {showHint ? <small className="table-subtext"></small> : null}
    </div>
  )
}

/**
 * Shamsi (Jalali) Date + 24h Time picker.
 * Accepts & emits standard Gregorian local datetime ("YYYY-MM-DDTHH:mm") so it is
 * a drop-in replacement for native <input type="datetime-local"> with zero API changes.
 */
export function ShamsiDateTimePicker({
  value,
  onChange,
  required = false,
  disabled = false,
  placeholder = 'انتخاب تاریخ و ساعت شمسی',
  minDate,
  maxDate,
  className = '',
  id,
  style,
}) {
  const visibleRef = useRef(null)
  const gregorianRef = useRef(null)
  const valueRef = useRef(value || '')
  const onChangeRef = useRef(onChange)
  const reactId = useId().replace(/:/g, '')
  const gregorianInputId = `jalali-gregorian-dt-${reactId}`

  valueRef.current = value || ''
  onChangeRef.current = onChange

  useEffect(() => {
    ensureJalaliDatePickerStarted()
  }, [])

  useEffect(() => {
    const visibleInput = visibleRef.current
    const hiddenInput = gregorianRef.current
    if (!visibleInput || !hiddenInput) {
      return undefined
    }

    function syncFromPicker() {
      queueMicrotask(() => {
        const next = readGregorianDateTimeValue(visibleInput, hiddenInput)
        if (next !== valueRef.current) {
          valueRef.current = next
          onChangeRef.current?.(next)
        }
      })
    }

    visibleInput.addEventListener('jdp:change', syncFromPicker)
    visibleInput.addEventListener('change', syncFromPicker)

    return () => {
      visibleInput.removeEventListener('jdp:change', syncFromPicker)
      visibleInput.removeEventListener('change', syncFromPicker)
    }
  }, [])

  useEffect(() => {
    const visibleInput = visibleRef.current
    const hiddenInput = gregorianRef.current
    if (!visibleInput || !hiddenInput) {
      return
    }

    if (value) {
      hiddenInput.value = value
      visibleInput.value = gregorianDateTimeToShamsiInput(value)
      return
    }

    hiddenInput.value = ''
    visibleInput.value = ''
  }, [value])

  return (
    <div className={`shamsi-date-field shamsi-datetime-field ${className}`.trim()} style={style}>
      <input
        ref={visibleRef}
        id={id}
        type="text"
        dir="ltr"
        data-jdp
        data-jdp-target-value-input={`#${gregorianInputId}`}
        data-jdp-target-value-type="gregorian"
        {...(minDate ? { 'data-jdp-min-date': minDate } : {})}
        {...(maxDate ? { 'data-jdp-max-date': maxDate } : {})}
        className="shamsi-date-input shamsi-datetime-input ltr-input"
        placeholder={placeholder}
        required={required}
        disabled={disabled}
        autoComplete="off"
      />
      <input type="hidden" id={gregorianInputId} ref={gregorianRef} />
    </div>
  )
}

/**
 * Persian 24-hour Time picker (no English AM/PM).
 * Accepts & emits "HH:mm" so it is a drop-in replacement for native <input type="time">.
 */
export function ShamsiTimePicker({
  value,
  onChange,
  required = false,
  disabled = false,
  placeholder = 'ساعت',
  className = '',
  id,
  style,
}) {
  const visibleRef = useRef(null)
  const valueRef = useRef(normalizeTimeHHmm(value))
  const onChangeRef = useRef(onChange)

  valueRef.current = normalizeTimeHHmm(value)
  onChangeRef.current = onChange

  useEffect(() => {
    ensureJalaliDatePickerStarted()
  }, [])

  useEffect(() => {
    const visibleInput = visibleRef.current
    if (!visibleInput) {
      return undefined
    }

    function syncFromPicker() {
      queueMicrotask(() => {
        const next = normalizeTimeHHmm(visibleInput.value)
        if (next !== valueRef.current) {
          valueRef.current = next
          onChangeRef.current?.(next)
        }
      })
    }

    visibleInput.addEventListener('jdp:change', syncFromPicker)
    visibleInput.addEventListener('change', syncFromPicker)

    return () => {
      visibleInput.removeEventListener('jdp:change', syncFromPicker)
      visibleInput.removeEventListener('change', syncFromPicker)
    }
  }, [])

  useEffect(() => {
    const visibleInput = visibleRef.current
    if (!visibleInput) {
      return
    }
    visibleInput.value = normalizeTimeHHmm(value)
  }, [value])

  return (
    <div className={`shamsi-date-field shamsi-time-field ${className}`.trim()} style={style}>
      <input
        ref={visibleRef}
        id={id}
        type="text"
        dir="ltr"
        data-jdp
        data-jdp-only-time
        className="shamsi-date-input shamsi-time-input ltr-input"
        placeholder={placeholder}
        required={required}
        disabled={disabled}
        autoComplete="off"
      />
    </div>
  )
}
