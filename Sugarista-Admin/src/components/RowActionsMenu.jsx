import { useEffect, useLayoutEffect, useRef, useState } from 'react'
import { createPortal } from 'react-dom'
import './RowActionsMenu.css'

/**
 * Compact portal-backed row actions dropdown for dense admin tables.
 * Uses fixed viewport positioning + auto-flip so rows near the bottom or edges
 * of horizontally scrollable tables are never clipped by `.table-wrap`.
 */
export function RowActionsMenu({ items = [], label = 'عملیات ردیف' }) {
  const visibleItems = items.filter((item) => item && item.show !== false)
  const [open, setOpen] = useState(false)
  const [coords, setCoords] = useState(null)
  const triggerRef = useRef(null)
  const menuRef = useRef(null)

  useLayoutEffect(() => {
    if (!open || !triggerRef.current) {
      return undefined
    }

    const updatePosition = () => {
      const rect = triggerRef.current?.getBoundingClientRect()
      if (!rect) return
      const menuWidth = menuRef.current?.offsetWidth || 184
      const menuHeight = menuRef.current?.offsetHeight || visibleItems.length * 36 + 14
      const spaceBelow = window.innerHeight - rect.bottom
      const openUpward = spaceBelow < menuHeight + 12 && rect.top > menuHeight + 12

      const left = Math.max(8, Math.min(rect.left, window.innerWidth - menuWidth - 8))
      const top = openUpward
        ? Math.max(8, rect.top - menuHeight - 6)
        : Math.min(window.innerHeight - menuHeight - 8, rect.bottom + 6)

      setCoords({ top, left, openUpward })
    }

    updatePosition()
    window.addEventListener('resize', updatePosition)
    return () => {
      window.removeEventListener('resize', updatePosition)
    }
  }, [open, visibleItems.length])

  useEffect(() => {
    if (!open) {
      return undefined
    }

    const handlePointerDown = (event) => {
      if (
        triggerRef.current?.contains(event.target) ||
        menuRef.current?.contains(event.target)
      ) {
        return
      }
      setOpen(false)
    }

    const handleKeyDown = (event) => {
      if (event.key === 'Escape') {
        setOpen(false)
        triggerRef.current?.focus()
      }
    }

    const handleScroll = () => setOpen(false)

    document.addEventListener('mousedown', handlePointerDown)
    document.addEventListener('keydown', handleKeyDown)
    window.addEventListener('scroll', handleScroll, true)
    return () => {
      document.removeEventListener('mousedown', handlePointerDown)
      document.removeEventListener('keydown', handleKeyDown)
      window.removeEventListener('scroll', handleScroll, true)
    }
  }, [open])

  if (visibleItems.length === 0) {
    return null
  }

  return (
    <div className="ram-wrap">
      <button
        ref={triggerRef}
        type="button"
        className={`ram-trigger ${open ? 'is-open' : ''}`}
        aria-label={label}
        aria-haspopup="menu"
        aria-expanded={open}
        title={label}
        onClick={(event) => {
          event.stopPropagation()
          setOpen((current) => !current)
        }}
      >
        <svg viewBox="0 0 16 16" width="15" height="15" fill="currentColor" aria-hidden="true">
          <circle cx="8" cy="3" r="1.35" />
          <circle cx="8" cy="8" r="1.35" />
          <circle cx="8" cy="13" r="1.35" />
        </svg>
      </button>

      {open && typeof document !== 'undefined'
        ? createPortal(
            <div
              ref={menuRef}
              role="menu"
              dir="rtl"
              className={`ram-popover ${coords?.openUpward ? 'is-upward' : ''}`}
              style={
                coords
                  ? { top: `${coords.top}px`, left: `${coords.left}px` }
                  : { top: '-9999px', left: '-9999px' }
              }
            >
              {visibleItems.map((item) => (
                <div key={item.key}>
                  {item.dividerBefore ? <div className="ram-divider" role="separator" /> : null}
                  <button
                    type="button"
                    role="menuitem"
                    disabled={item.disabled}
                    title={item.title}
                    className={`ram-item ${item.danger ? 'is-danger' : ''}`}
                    onClick={(event) => {
                      event.stopPropagation()
                      setOpen(false)
                      item.onClick?.()
                    }}
                  >
                    {item.icon ? <span className="ram-item-icon" aria-hidden="true">{item.icon}</span> : null}
                    <span className="ram-item-label">{item.label}</span>
                  </button>
                </div>
              ))}
            </div>,
            document.body,
          )
        : null}
    </div>
  )
}
