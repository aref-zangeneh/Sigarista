const PERSIAN_DIGITS = '۰۱۲۳۴۵۶۷۸۹'
const ARABIC_INDIC_DIGITS = '٠١٢٣٤٥٦٧٨٩'
const INSTALL_KEY = '__sugaristaSearchableSelectInstalled'

/**
 * Normalizes Persian/Arabic text so search is forgiving about yeh/kaf variants,
 * diacritics, ZWNJ, letter case and Persian/Arabic digits.
 */
export function normalizeSearchText(value) {
  return String(value ?? '')
    .replace(/[يى]/g, 'ی')
    .replace(/ك/g, 'ک')
    .replace(/ة|ۀ/g, 'ه')
    .replace(/\p{Cf}/gu, '')
    .replace(/[\u064B-\u065F\u0670\u0640]/g, '')
    .replace(/[۰-۹]/g, (digit) => String(PERSIAN_DIGITS.indexOf(digit)))
    .replace(/[٠-٩]/g, (digit) => String(ARABIC_INDIC_DIGITS.indexOf(digit)))
    .replace(/\s+/g, ' ')
    .trim()
    .toLowerCase()
}

function getMatchRank(option, normalizedQuery, tokens) {
  const label = normalizeSearchText(option.label ?? option.value ?? '')
  if (!normalizedQuery) return 0
  if (label === normalizedQuery) return 0
  if (label.startsWith(normalizedQuery)) return 1
  if (tokens.length && label.split(' ').some((word) => word.startsWith(tokens[0]))) return 2
  if (label.includes(normalizedQuery)) return 3
  return 4
}

/**
 * Filters option groups by a multi-token query. Every token must appear in the
 * option label (or its optgroup label), so «شیر کم» matches «شیر کم‌چرب».
 * Prefix matches are ranked first so typing «شیر» surfaces «شیر …» before
 * options that merely contain the same letters.
 */
export function filterOptionGroups(groups, query) {
  const normalizedQuery = normalizeSearchText(query)
  const tokens = normalizedQuery ? normalizedQuery.split(' ').filter(Boolean) : []
  const filteredGroups = []

  for (const group of groups ?? []) {
    const groupLabel = group?.label ?? ''
    const matched = []

    for (const option of group?.options ?? []) {
      if (!option || option.hidden) continue
      if (!tokens.length) {
        matched.push({ option, rank: 0 })
        continue
      }

      const haystack =
        option.searchText ?? normalizeSearchText(`${option.label ?? ''} ${groupLabel}`)
      if (tokens.every((token) => haystack.includes(token))) {
        matched.push({
          option,
          rank: getMatchRank(option, normalizedQuery, tokens),
        })
      }
    }

    if (tokens.length) {
      matched.sort((a, b) => a.rank - b.rank)
    }

    if (matched.length) {
      filteredGroups.push({
        ...group,
        options: matched.map((entry) => entry.option),
      })
    }
  }

  return filteredGroups
}

function readOptionElement(option, groupDisabled = false) {
  const label = (option.label || option.textContent || option.value || '')
    .replace(/\s+/g, ' ')
    .trim()

  return {
    value: option.value,
    label,
    disabled: Boolean(groupDisabled || option.disabled),
    selected: Boolean(option.selected),
    element: option,
  }
}

/**
 * Reads the live option/optgroup tree straight from the native <select>, so
 * dynamically updated options are always reflected when the menu opens.
 */
export function collectSelectGroups(select) {
  const groups = []
  let ungrouped = null

  for (const child of Array.from(select?.children ?? [])) {
    if (child.tagName === 'OPTGROUP') {
      ungrouped = null
      const label = (child.label || '').replace(/\s+/g, ' ').trim()
      const options = Array.from(child.children)
        .filter((element) => element.tagName === 'OPTION' && !element.hidden)
        .map((element) => readOptionElement(element, child.disabled))

      if (!options.length) continue
      for (const option of options) {
        option.searchText = normalizeSearchText(`${option.label} ${label}`)
      }
      groups.push({ label, options })
    } else if (child.tagName === 'OPTION' && !child.hidden) {
      if (!ungrouped) {
        ungrouped = { label: '', options: [] }
        groups.push(ungrouped)
      }
      const option = readOptionElement(child, false)
      option.searchText = normalizeSearchText(option.label)
      ungrouped.options.push(option)
    }
  }

  return groups.filter((group) => group.options.length > 0)
}

function canEnhanceSelect(select) {
  if (!select || !select.isConnected) return false
  if (select.disabled || select.matches?.(':disabled')) return false
  if (select.getAttribute('aria-disabled') === 'true') return false
  if (select.dataset.searchable === 'off') return false
  return true
}

function getSelectLabelText(select) {
  const ariaLabel = select.getAttribute('aria-label')?.trim()
  if (ariaLabel) return ariaLabel

  const labelledBy = select.getAttribute('aria-labelledby')
  if (labelledBy) {
    const text = labelledBy
      .split(/\s+/)
      .map((id) => document.getElementById(id)?.textContent ?? '')
      .join(' ')
      .replace(/\s+/g, ' ')
      .trim()
    if (text) return text
  }

  for (const label of Array.from(select.labels ?? [])) {
    const clone = label.cloneNode(true)
    clone.querySelectorAll('select, input, textarea, option').forEach((element) => element.remove())
    const text = (clone.textContent || '').replace(/\s+/g, ' ').trim()
    if (text) return text
  }

  return ''
}

function now() {
  return typeof performance !== 'undefined' && typeof performance.now === 'function'
    ? performance.now()
    : Date.now()
}

export function installSearchableSelects() {
  if (typeof document === 'undefined' || typeof window === 'undefined') {
    return () => {}
  }
  if (document[INSTALL_KEY]) {
    return document[INSTALL_KEY]
  }

  let active = null
  let panelCounter = 0
  let suppressClickUntil = 0

  function findEnabledIndex(start, step) {
    if (!active) return -1
    const total = active.flatOptions.length
    if (!total) return -1
    let cursor = start
    for (let i = 0; i < total; i += 1) {
      cursor = (cursor + step + total) % total
      if (!active.flatOptions[cursor].disabled) {
        return cursor
      }
    }
    return -1
  }

  function scrollRowIntoView(listEl, row) {
    const listRect = listEl.getBoundingClientRect()
    const rowRect = row.getBoundingClientRect()
    if (rowRect.top < listRect.top) {
      listEl.scrollTop -= listRect.top - rowRect.top + 6
    } else if (rowRect.bottom > listRect.bottom) {
      listEl.scrollTop += rowRect.bottom - listRect.bottom + 6
    }
  }

  function setActiveIndex(index, { scroll = true } = {}) {
    if (!active) return
    const total = active.flatOptions.length
    const nextIndex = index >= 0 && index < total ? index : -1
    active.activeIndex = nextIndex

    const rows = active.listEl.querySelectorAll('.sq-select-option')
    rows.forEach((row) => {
      row.classList.toggle('is-active', Number(row.dataset.index) === nextIndex)
    })

    if (nextIndex < 0) {
      active.searchInput.removeAttribute('aria-activedescendant')
      return
    }

    const row = active.listEl.querySelector(
      `.sq-select-option[data-index="${nextIndex}"]`,
    )
    if (!row) return
    active.searchInput.setAttribute('aria-activedescendant', row.id)
    if (scroll) scrollRowIntoView(active.listEl, row)
  }

  function stepActive(step) {
    if (!active) return
    const total = active.flatOptions.length
    if (!total) return
    const start = active.activeIndex < 0 ? (step > 0 ? -1 : total) : active.activeIndex
    const nextIndex = findEnabledIndex(start, step)
    if (nextIndex >= 0) setActiveIndex(nextIndex)
  }

  function renderOptions() {
    if (!active) return
    const { groups, query, listEl, panel, searchInput } = active
    const filtered = filterOptionGroups(groups, query)
    const flatOptions = []
    const fragment = document.createDocumentFragment()

    for (const group of filtered) {
      if (group.label) {
        const heading = document.createElement('div')
        heading.className = 'sq-select-group-label'
        heading.textContent = group.label
        heading.setAttribute('aria-hidden', 'true')
        fragment.appendChild(heading)
      }

      for (const option of group.options) {
        const index = flatOptions.length
        flatOptions.push(option)

        const row = document.createElement('div')
        row.className = 'sq-select-option'
        row.id = `${panel.id}-option-${index}`
        row.dataset.index = String(index)
        row.setAttribute('role', 'option')
        row.setAttribute('aria-selected', option.selected ? 'true' : 'false')
        if (option.selected) row.classList.add('is-selected')
        if (option.disabled) {
          row.classList.add('is-disabled')
          row.setAttribute('aria-disabled', 'true')
        }

        const label = document.createElement('span')
        label.className = 'sq-select-option-label'
        label.textContent = option.label || option.value || '—'
        row.appendChild(label)

        const check = document.createElement('span')
        check.className = 'sq-select-check'
        check.setAttribute('aria-hidden', 'true')
        row.appendChild(check)

        fragment.appendChild(row)
      }
    }

    active.filtered = filtered
    active.flatOptions = flatOptions

    if (!flatOptions.length) {
      listEl.replaceChildren()
      const empty = document.createElement('div')
      empty.className = 'sq-select-empty'
      empty.textContent = 'گزینه‌ای یافت نشد'
      listEl.appendChild(empty)
      active.activeIndex = -1
      searchInput.removeAttribute('aria-activedescendant')
      return
    }

    listEl.replaceChildren(fragment)

    const normalizedQuery = normalizeSearchText(query)
    let nextActive = -1
    if (!normalizedQuery) {
      const selectedIndex = flatOptions.findIndex(
        (option) => option.selected && !option.disabled,
      )
      nextActive = selectedIndex >= 0 ? selectedIndex : findEnabledIndex(-1, 1)
    } else {
      nextActive = findEnabledIndex(-1, 1)
    }
    setActiveIndex(nextActive, { scroll: true })
  }

  function positionPanel() {
    if (!active) return
    const { select, panel, listEl, direction, searchInput } = active
    if (!select.isConnected) {
      closePopup()
      return
    }

    const rect = select.getBoundingClientRect()
    const margin = 8
    const viewportWidth = document.documentElement.clientWidth || window.innerWidth
    const viewportHeight = window.innerHeight
    const width = Math.min(Math.max(rect.width, 240), viewportWidth - margin * 2)
    let left = direction === 'rtl' ? rect.right - width : rect.left
    left = Math.min(Math.max(margin, left), viewportWidth - width - margin)

    const spaceAbove = rect.top - margin
    const spaceBelow = viewportHeight - rect.bottom - margin
    const placeAbove = spaceBelow < 240 && spaceAbove > spaceBelow
    const available = Math.max(120, placeAbove ? spaceAbove : spaceBelow)
    const panelMax = Math.max(120, available - 6)
    const listMax = Math.max(72, Math.min(300, panelMax - 58))

    panel.style.width = `${Math.round(width)}px`
    panel.style.left = `${Math.round(left)}px`
    panel.classList.toggle('opens-up', placeAbove)
    if (placeAbove) {
      panel.style.top = 'auto'
      panel.style.bottom = `${Math.round(viewportHeight - rect.top + 6)}px`
    } else {
      panel.style.bottom = 'auto'
      panel.style.top = `${Math.round(rect.bottom + 6)}px`
    }
    listEl.style.maxHeight = `${Math.round(listMax)}px`
    searchInput.focus({ preventScroll: true })
  }

  function emitChange(select) {
    select.dispatchEvent(new Event('change', { bubbles: true }))
  }

  function setNativeSelectValue(select, value) {
    const descriptor = Object.getOwnPropertyDescriptor(HTMLSelectElement.prototype, 'value')
    if (descriptor?.set) {
      descriptor.set.call(select, value)
    } else {
      select.value = value
    }
  }

  function chooseOption(option, index) {
    if (!active || !option || option.disabled) return
    const { select } = active

    if (select.multiple) {
      const nativeOption = option.element
      if (!nativeOption) return
      const nextSelected = !nativeOption.selected
      nativeOption.selected = nextSelected
      option.selected = nextSelected
      emitChange(select)

      const row = active.listEl.querySelector(`.sq-select-option[data-index="${index}"]`)
      if (row) {
        row.classList.toggle('is-selected', nextSelected)
        row.setAttribute('aria-selected', nextSelected ? 'true' : 'false')
      }
      return
    }

    if (select.value !== option.value) {
      setNativeSelectValue(select, option.value)
      emitChange(select)
    }
    closePopup({ returnFocus: true })
  }

  function onSearchInput(event) {
    if (!active) return
    active.query = event.target.value
    renderOptions()
  }

  function onSearchKeyDown(event) {
    if (!active || event.isComposing) return
    switch (event.key) {
      case 'ArrowDown':
        event.preventDefault()
        stepActive(1)
        break
      case 'ArrowUp':
        event.preventDefault()
        stepActive(-1)
        break
      case 'Enter':
        event.preventDefault()
        if (active.activeIndex >= 0) {
          const option = active.flatOptions[active.activeIndex]
          if (option && !option.disabled) chooseOption(option, active.activeIndex)
        }
        break
      case 'Escape':
        event.preventDefault()
        closePopup({ returnFocus: true })
        break
      case 'Tab':
        closePopup({ returnFocus: true })
        break
      default:
        break
    }
  }

  function onListPointerMove(event) {
    if (!active) return
    const row = event.target instanceof Element ? event.target.closest('.sq-select-option') : null
    if (!row || !active.listEl.contains(row)) return
    const index = Number(row.dataset.index)
    if (index !== active.activeIndex) setActiveIndex(index, { scroll: false })
  }

  function onListClick(event) {
    if (!active) return
    const row = event.target instanceof Element ? event.target.closest('.sq-select-option') : null
    if (!row || !active.listEl.contains(row)) return
    const index = Number(row.dataset.index)
    const option = active.flatOptions[index]
    if (!option || option.disabled) return
    chooseOption(option, index)
  }

  function closePopup({ returnFocus = false } = {}) {
    if (!active) return
    const current = active
    active = null
    current.select.removeAttribute('data-searchable-open')
    current.panel.remove()
    if (returnFocus && current.select.isConnected) {
      try {
        current.select.focus({ preventScroll: true })
      } catch {
        current.select.focus()
      }
    }
  }

  function openSelect(select, { initialQuery = '' } = {}) {
    if (!canEnhanceSelect(select)) return
    const rect = select.getBoundingClientRect()
    if (!rect.width && !rect.height) return
    if (active) closePopup()

    const groups = collectSelectGroups(select)
    const panel = document.createElement('div')
    panel.className = 'sq-select-panel'
    if (select.multiple) panel.classList.add('is-multiple')
    panel.id = `sq-select-panel-${++panelCounter}`
    const direction =
      (typeof window.getComputedStyle === 'function' && window.getComputedStyle(select).direction) ||
      document.documentElement.dir ||
      'rtl'
    panel.dir = direction
    panel.innerHTML = `
      <div class="sq-select-search-wrap">
        <svg class="sq-select-search-icon" viewBox="0 0 20 20" width="15" height="15" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" aria-hidden="true">
          <circle cx="9" cy="9" r="5.5"></circle>
          <path d="M13.2 13.2L17 17"></path>
        </svg>
        <input class="sq-select-search-input" type="text" autocomplete="off" autocapitalize="off" spellcheck="false" placeholder="جست‌وجو…" aria-label="جست‌وجو در گزینه‌ها" />
      </div>
      <div class="sq-select-list" role="listbox"></div>
    `

    const searchInput = panel.querySelector('.sq-select-search-input')
    const listEl = panel.querySelector('.sq-select-list')
    const listId = `${panel.id}-list`
    listEl.id = listId
    searchInput.setAttribute('role', 'combobox')
    searchInput.setAttribute('aria-expanded', 'true')
    searchInput.setAttribute('aria-controls', listId)
    searchInput.setAttribute('aria-haspopup', 'listbox')
    searchInput.setAttribute('aria-autocomplete', 'list')
    const selectLabel = getSelectLabelText(select)
    if (selectLabel) searchInput.setAttribute('aria-label', `جست‌وجو در ${selectLabel}`)
    if (select.multiple) {
      listEl.setAttribute('aria-multiselectable', 'true')
      searchInput.setAttribute('aria-multiselectable', 'true')
    }

    active = {
      select,
      panel,
      searchInput,
      listEl,
      groups,
      query: initialQuery,
      filtered: [],
      flatOptions: [],
      activeIndex: -1,
      direction,
    }

    searchInput.value = initialQuery
    searchInput.addEventListener('input', onSearchInput)
    searchInput.addEventListener('keydown', onSearchKeyDown)
    listEl.addEventListener('mousedown', (event) => event.preventDefault())
    listEl.addEventListener('pointermove', onListPointerMove)
    listEl.addEventListener('click', onListClick)

    document.body.appendChild(panel)
    renderOptions()
    positionPanel()
    select.setAttribute('data-searchable-open', 'true')
  }

  function onDocumentPointerDown(event) {
    const target = event.target instanceof Element ? event.target : null
    if (!target) {
      if (active) closePopup()
      return
    }
    if (active && active.panel.contains(target)) return

    const select = target.closest('select')
    if (select && canEnhanceSelect(select)) {
      if (event.pointerType === 'mouse' && event.button !== 0) return
      event.preventDefault()
      suppressClickUntil = now() + 700
      if (active && active.select === select) {
        closePopup()
        return
      }
      openSelect(select)
      return
    }

    if (active) closePopup()
  }

  function onDocumentMouseDown(event) {
    const target = event.target instanceof Element ? event.target : null
    const select = target ? target.closest('select') : null
    if (select && canEnhanceSelect(select) && event.button === 0) {
      event.preventDefault()
    }
  }

  function onDocumentClick(event) {
    const target = event.target instanceof Element ? event.target : null
    const select = target ? target.closest('select') : null
    if (!select) return
    event.preventDefault()
    if (now() < suppressClickUntil) return
    if (canEnhanceSelect(select) && (!active || active.select !== select)) {
      openSelect(select)
    }
  }

  function onDocumentKeyDown(event) {
    if (event.isComposing) return
    const target = event.target
    if (!(target instanceof HTMLSelectElement)) return
    if (!canEnhanceSelect(target)) return

    const key = event.key
    const openKeys =
      key === 'ArrowDown' || key === 'ArrowUp' || key === 'Enter' || key === ' ' || key === 'F4'
    const printable =
      key.length === 1 && key !== ' ' && !event.ctrlKey && !event.metaKey && !event.altKey
    if (!openKeys && !printable) return

    event.preventDefault()
    if (openKeys) {
      openSelect(target)
    } else {
      openSelect(target, { initialQuery: key })
    }
  }

  function onScroll(event) {
    if (!active) return
    const target = event.target
    if (target instanceof Node && active.panel.contains(target)) return
    closePopup()
  }

  function onResize() {
    if (active) closePopup()
  }

  function onWindowBlur() {
    if (active) closePopup()
  }

  document.addEventListener('pointerdown', onDocumentPointerDown, true)
  document.addEventListener('mousedown', onDocumentMouseDown, true)
  document.addEventListener('click', onDocumentClick, true)
  document.addEventListener('keydown', onDocumentKeyDown, true)
  window.addEventListener('scroll', onScroll, true)
  window.addEventListener('resize', onResize, true)
  window.addEventListener('blur', onWindowBlur)

  function destroy() {
    closePopup()
    document.removeEventListener('pointerdown', onDocumentPointerDown, true)
    document.removeEventListener('mousedown', onDocumentMouseDown, true)
    document.removeEventListener('click', onDocumentClick, true)
    document.removeEventListener('keydown', onDocumentKeyDown, true)
    window.removeEventListener('scroll', onScroll, true)
    window.removeEventListener('resize', onResize, true)
    window.removeEventListener('blur', onWindowBlur)
    delete document[INSTALL_KEY]
  }

  document[INSTALL_KEY] = destroy
  return destroy
}
