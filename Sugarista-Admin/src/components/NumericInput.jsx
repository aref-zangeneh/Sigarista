import { useEffect, useState } from 'react'

function normalizeDigits(raw, allowDecimal = false) {
  const str = String(raw ?? '')
    .replace(/[۰-۹]/g, (d) => String(d.charCodeAt(0) - 0x06f0))
    .replace(/[٠-٩]/g, (d) => String(d.charCodeAt(0) - 0x0660))
    .replace(/٫/g, '.')

  if (!allowDecimal) {
    return str.replace(/[^0-9]/g, '')
  }

  let seenDot = false
  let out = ''
  for (const ch of str) {
    if (ch >= '0' && ch <= '9') {
      out += ch
    } else if (ch === '.' && !seenDot) {
      seenDot = true
      out += '.'
    }
  }
  return out
}

function toDisplayString(value) {
  if (value === null || value === undefined || value === '') return ''
  return String(value)
}

/**
 * Frictionless numeric input for settings & studio forms:
 * - Accepts Persian, Arabic, and Latin digits seamlessly
 * - Allows clearing/backspacing without snapping to 0 or min mid-typing
 * - Updates parent live when value is inside [min, max]
 * - Clamps cleanly on blur or Enter
 */
export function NumericInput({
  value,
  onValueChange,
  onChange,
  min,
  max,
  step,
  allowEmpty = false,
  allowDecimal = false,
  fallback,
  onBlur,
  onKeyDown,
  className = '',
  style,
  disabled,
  placeholder,
  ...rest
}) {
  const emitValue = onValueChange ?? onChange
  const [focused, setFocused] = useState(false)
  const [draft, setDraft] = useState(() => toDisplayString(value))

  useEffect(() => {
    if (!focused) {
      setDraft(toDisplayString(value))
    }
  }, [value, focused])

  const clampNum = (num) => {
    let next = num
    if (min !== undefined && min !== null && Number.isFinite(Number(min))) {
      next = Math.max(Number(min), next)
    }
    if (max !== undefined && max !== null && Number.isFinite(Number(max))) {
      next = Math.min(Number(max), next)
    }
    return next
  }

  const commitDraft = (currentDraft) => {
    const cleaned = normalizeDigits(currentDraft, allowDecimal)
    if (cleaned === '' || cleaned === '.') {
      if (allowEmpty) {
        setDraft('')
        emitValue?.(null)
        return null
      }
      const fb = fallback !== undefined ? fallback : min !== undefined ? Number(min) : 0
      const clampedFb = clampNum(Number(fb) || 0)
      setDraft(String(clampedFb))
      emitValue?.(clampedFb)
      return clampedFb
    }
    const parsed = Number(cleaned)
    if (!Number.isFinite(parsed)) {
      const fb = fallback !== undefined ? fallback : min !== undefined ? Number(min) : 0
      const clampedFb = clampNum(Number(fb) || 0)
      setDraft(String(clampedFb))
      emitValue?.(clampedFb)
      return clampedFb
    }
    const clamped = clampNum(parsed)
    setDraft(String(clamped))
    emitValue?.(clamped)
    return clamped
  }

  const handleChange = (event) => {
    const cleaned = normalizeDigits(event.target.value, allowDecimal)
    setDraft(cleaned)

    if (cleaned === '' || cleaned === '.') {
      if (allowEmpty) {
        emitValue?.(null)
      }
      return
    }

    const parsed = Number(cleaned)
    if (!Number.isFinite(parsed)) return

    const withinMin = min === undefined || min === null || parsed >= Number(min)
    const withinMax = max === undefined || max === null || parsed <= Number(max)
    if (withinMin && withinMax) {
      emitValue?.(parsed)
    }
  }

  const handleBlur = (event) => {
    setFocused(false)
    const committed = commitDraft(draft)
    onBlur?.(event, committed)
  }

  const handleKeyDown = (event) => {
    if (event.key === 'Enter') {
      commitDraft(draft)
    }
    onKeyDown?.(event)
  }

  return (
    <input
      {...rest}
      type="text"
      inputMode={allowDecimal ? 'decimal' : 'numeric'}
      dir="ltr"
      className={className ? `ltr-input ${className}` : 'ltr-input'}
      style={style}
      disabled={disabled}
      placeholder={placeholder}
      value={draft}
      onFocus={() => setFocused(true)}
      onChange={handleChange}
      onBlur={handleBlur}
      onKeyDown={handleKeyDown}
    />
  )
}
