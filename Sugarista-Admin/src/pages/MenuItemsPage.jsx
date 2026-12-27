import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { Link } from 'react-router-dom'
import { useAdmin } from '../context/AdminContext'
import { hasPermission, PERMISSIONS } from '../utils/adminPermissions'
import { PaginatedAdminTable } from '../components/PaginatedAdminTable'
import { DataTable, formatMoney } from '../components/DataTable'
import { ImageUploader } from '../components/ImageUploader'
import { MenuItemOptionGroupsPanel } from '../components/MenuItemOptionGroupsPanel'
import { MenuItemsFilterPanel } from '../components/MenuItemsFilterPanel'
import { MenuItemBundlePanel } from '../components/MenuItemBundlePanel.jsx'
import { MenuItemInlinePricingPanel } from '../components/MenuItemInlinePricingPanel.jsx'
import { MenuItemPriceHistoryModal } from '../components/MenuItemPriceHistoryModal.jsx'
import { NumberStepperInput } from '../components/NumberStepperInput.jsx'
import { GeminiDraftButton } from '../components/GeminiDraftButton.jsx'
import { Tip } from '../components/Tip'
import { buildMenuItemPricingColumns } from '../components/adminTableColumns'
import {
  VOLUME_UNITS,
  formatVolumeValue,
  inferDefaultVolumeUnit,
  parseVolumeValue,
} from '../utils/volumeUnit'
import { getMenuItemOrderableError } from '../utils/menuItemPricingHelpers'
import {
  EMPTY_MENU_ITEM_FILTERS,
  buildMenuItemsQueryParams,
  clearMenuItemsFilter,
  countActiveMenuItemsFilters,
  describeMenuItemsFilters,
} from '../utils/menuItemsFilters'
import './MenuSectionMinimal.css'
import './MenuItemsPage.css'

const DEFAULT_OPEN_SECTIONS = {
  identity: true,
  pricing: true,
  media: false,
  details: false,
  display: false,
  recipe: false,
}

const SECTION_KEYS = Object.keys(DEFAULT_OPEN_SECTIONS)

function CollapsibleFormSection({ title, subtitle, badge, badgeActive = false, isOpen, onToggle, children }) {
  return (
    <div className={`mi-accordion-card ${isOpen ? 'is-open' : ''}`}>
      <button
        type="button"
        className="mi-accordion-toggle"
        aria-expanded={isOpen}
        onClick={onToggle}
      >
        <span className="mi-accordion-title-group">
          <span className="mi-accordion-title">{title}</span>
          {subtitle ? <span className="mi-accordion-subtitle">{subtitle}</span> : null}
        </span>
        <span className="mi-accordion-meta">
          {badge ? (
            <span className={`mi-accordion-badge ${badgeActive ? 'is-active' : ''}`}>
              {badge}
            </span>
          ) : null}
          <span className="mi-accordion-chevron" aria-hidden="true">
            <svg viewBox="0 0 16 16" width="14" height="14">
              <path
                d="M4 6l4 4 4-4"
                fill="none"
                stroke="currentColor"
                strokeWidth="1.8"
                strokeLinecap="round"
                strokeLinejoin="round"
              />
            </svg>
          </span>
        </span>
      </button>
      {isOpen ? <div className="mi-accordion-body">{children}</div> : null}
    </div>
  )
}

export function MenuItemsPage() {
  const {
    session,
    categoryOptions,
    tableReloadToken,
    menuItemForm,
    setMenuItemForm,
    saving,
    handleMenuItemSubmit,
    resetMenuItemForm,
    menuItemColumns,
    apiRequest,
    getReadableError,
    setMessage,
    setError,
    saving: sharedSaving,
    setSaving,
    toPersianNumber,
    formatDateTime,
    ingredientOptions,
    menuItemOptions,
    bumpTableReload,
    loadAdminData,
    priceHistoryMenuItem,
    openMenuItemPriceHistory,
    closeMenuItemPriceHistory,
  } = useAdmin()

  const canCreate = hasPermission(session, PERMISSIONS['menu-items'].create)
  const canUpdate = hasPermission(session, PERMISSIONS['menu-items'].update)
  const canDelete = hasPermission(session, PERMISSIONS['menu-items'].delete)
  const canTogglePublicUnavailable =
    canUpdate || hasPermission(session, PERMISSIONS['site-settings'].update)
  const [hideUnavailableInPublicMenu, setHideUnavailableInPublicMenu] = useState(false)
  const [hideUnavailableSaving, setHideUnavailableSaving] = useState(false)
  const [pricingItems, setPricingItems] = useState([])
  const [pricingLoading, setPricingLoading] = useState(true)
  const [markupByItem, setMarkupByItem] = useState({})
  const [manualByItem, setManualByItem] = useState({})
  const [bulkMarkup, setBulkMarkup] = useState('30')
  const [volumeUnitOverrides, setVolumeUnitOverrides] = useState({})
  const [openSections, setOpenSections] = useState(DEFAULT_OPEN_SECTIONS)
  const [activeTab, setActiveTab] = useState(() => (menuItemForm.id ? 'editor' : 'list'))
  const [menuItemFilters, setMenuItemFilters] = useState(EMPTY_MENU_ITEM_FILTERS)
  const [debouncedMenuItemFilters, setDebouncedMenuItemFilters] = useState(EMPTY_MENU_ITEM_FILTERS)
  const [menuItemFilterFacets, setMenuItemFilterFacets] = useState(null)
  const editorFormRef = useRef(null)
  const prevEditingIdRef = useRef(menuItemForm.id ?? '')

  useEffect(() => {
    const timeoutId = window.setTimeout(() => {
      setDebouncedMenuItemFilters(menuItemFilters)
    }, 280)

    return () => window.clearTimeout(timeoutId)
  }, [menuItemFilters])

  useEffect(() => {
    if (!session?.token) {
      return undefined
    }
    let active = true
    apiRequest('/admin/menu-items/public-visibility-settings', { token: session.token })
      .then((res) => {
        if (active) {
          setHideUnavailableInPublicMenu(Boolean(res?.hideUnavailableItemsInPublicMenu))
        }
      })
      .catch(() => {})
    return () => {
      active = false
    }
  }, [apiRequest, session?.token])

  const handleToggleHideUnavailableInPublicMenu = useCallback(
    async (nextValue) => {
      if (!canTogglePublicUnavailable || hideUnavailableSaving) return
      setHideUnavailableSaving(true)
      setError('')
      setMessage('')
      try {
        const res = await apiRequest('/admin/menu-items/public-visibility-settings', {
          method: 'PUT',
          token: session.token,
          body: { hideUnavailableItemsInPublicMenu: nextValue },
        })
        const saved = Boolean(res?.hideUnavailableItemsInPublicMenu)
        setHideUnavailableInPublicMenu(saved)
        setMessage(
          saved
            ? 'آیتم‌های ناموجود از این پس در منوی مشتری مخفی می‌شوند (در POS همچنان نمایش داده می‌شوند).'
            : 'نمایش آیتم‌های ناموجود در منوی مشتری دوباره فعال شد.',
        )
      } catch (err) {
        setError(getReadableError(err))
      } finally {
        setHideUnavailableSaving(false)
      }
    },
    [apiRequest, canTogglePublicUnavailable, getReadableError, hideUnavailableSaving, session?.token, setError, setMessage],
  )

  useEffect(() => {
    if (!session?.token) {
      return undefined
    }

    let cancelled = false
    apiRequest('/admin/menu-items/filter-facets', { token: session.token })
      .then((data) => {
        if (!cancelled) {
          setMenuItemFilterFacets(data)
        }
      })
      .catch(() => {
        // Facets only power autocomplete suggestions; filtering still works
        // with free-text values when this optional request fails.
      })

    return () => {
      cancelled = true
    }
  }, [apiRequest, session?.token, tableReloadToken])

  const menuItemsQueryParams = useMemo(
    () => buildMenuItemsQueryParams(debouncedMenuItemFilters),
    [debouncedMenuItemFilters],
  )

  const activeMenuItemFilterCount = useMemo(
    () => countActiveMenuItemsFilters(menuItemFilters),
    [menuItemFilters],
  )

  const menuItemFilterChips = useMemo(
    () =>
      describeMenuItemsFilters(menuItemFilters, {
        categories: categoryOptions,
        facets: menuItemFilterFacets,
      }),
    [menuItemFilters, categoryOptions, menuItemFilterFacets],
  )

  const resetMenuItemFilters = useCallback(() => {
    setMenuItemFilters({ ...EMPTY_MENU_ITEM_FILTERS })
  }, [])

  const removeMenuItemFilter = useCallback((filterKey) => {
    setMenuItemFilters((current) => clearMenuItemsFilter(current, filterKey))
  }, [])

  const toggleSection = useCallback((sectionKey) => {
    setOpenSections((current) => ({
      ...current,
      [sectionKey]: !current[sectionKey],
    }))
  }, [])

  const allSectionsOpen = useMemo(
    () => SECTION_KEYS.every((key) => openSections[key]),
    [openSections],
  )

  const handleToggleAllSections = useCallback(() => {
    const nextValue = !allSectionsOpen
    setOpenSections(
      SECTION_KEYS.reduce((acc, key) => {
        acc[key] = nextValue
        return acc
      }, {}),
    )
  }, [allSectionsOpen])

  const galleryCount = useMemo(
    () =>
      (menuItemForm.galleryImageUrls ?? '')
        .split('\n')
        .map((line) => line.trim())
        .filter(Boolean).length,
    [menuItemForm.galleryImageUrls],
  )

  const configuredSizesCount = useMemo(
    () =>
      ['small', 'medium', 'large'].filter(
        (key) => menuItemForm[`${key}Price`] !== '' && menuItemForm[`${key}Price`] != null && Number(menuItemForm[`${key}Price`]) > 0,
      ).length,
    [menuItemForm.smallPrice, menuItemForm.mediumPrice, menuItemForm.largePrice],
  )

  const recipeLinesCount = (menuItemForm.recipeLines ?? []).length

  const scrollToEditor = useCallback(() => {
    editorFormRef.current?.scrollIntoView({ behavior: 'smooth', block: 'start' })
  }, [])

  useEffect(() => {
    const currentId = menuItemForm.id ?? ''
    if (currentId && currentId !== prevEditingIdRef.current) {
      setActiveTab('editor')
      setTimeout(() => scrollToEditor(), 0)
    }
    prevEditingIdRef.current = currentId
  }, [menuItemForm.id, scrollToEditor])

  const canSaveMenuItem = menuItemForm.id ? canUpdate : canCreate

  const handleStartNewItem = () => {
    if (!canCreate) {
      setError('برای ایجاد آیتم منوی جدید به دسترسی ایجاد آیتم‌های منو نیاز دارید.')
      return
    }
    resetMenuItemForm()
    setActiveTab('editor')
    setTimeout(() => scrollToEditor(), 0)
  }

  const handleBackToList = () => {
    resetMenuItemForm()
    setActiveTab('list')
  }

  const selectedCategory = useMemo(
    () => (categoryOptions ?? []).find((cat) => cat.id === menuItemForm.categoryId),
    [categoryOptions, menuItemForm.categoryId],
  )
  const defaultVolumeUnit = useMemo(
    () =>
      inferDefaultVolumeUnit(
        [
          selectedCategory?.label,
          selectedCategory?.slug,
          menuItemForm.persianName,
          menuItemForm.englishName,
        ]
          .filter(Boolean)
          .join(' '),
      ),
    [selectedCategory, menuItemForm.persianName, menuItemForm.englishName],
  )

  useEffect(() => {
    setVolumeUnitOverrides({})
  }, [menuItemForm.id])

  const getVolumeParts = (fieldName) => {
    const raw = menuItemForm[fieldName] ?? ''
    const fallbackUnit = volumeUnitOverrides[fieldName] ?? defaultVolumeUnit
    return parseVolumeValue(raw, fallbackUnit)
  }

  const updateVolumeAmount = (fieldName, nextAmount) => {
    const { unit } = getVolumeParts(fieldName)
    setMenuItemForm((currentForm) => ({
      ...currentForm,
      [fieldName]: formatVolumeValue(nextAmount, unit),
    }))
  }

  const updateVolumeUnit = (fieldName, nextUnit) => {
    const { amount } = getVolumeParts(fieldName)
    setVolumeUnitOverrides((current) => ({ ...current, [fieldName]: nextUnit }))
    if (amount) {
      setMenuItemForm((currentForm) => ({
        ...currentForm,
        [fieldName]: formatVolumeValue(amount, nextUnit),
      }))
    }
  }

  const loadPricing = useCallback(async () => {
    if (!session?.token) return
    try {
      const data = await apiRequest('/admin/menu-items/pricing', { token: session.token })
      setPricingItems(Array.isArray(data) ? data : [])
    } catch (requestError) {
      setError(getReadableError(requestError))
    } finally {
      setPricingLoading(false)
    }
  }, [session?.token, apiRequest])

  useEffect(() => {
    loadPricing()
  }, [loadPricing])

  useEffect(() => {
    loadPricing()
  }, [tableReloadToken])

  const applyPricing = useCallback(
    async ({ itemIds, markupPercent, manualPrice }) => {
      if (!canUpdate) {
        setError('برای تغییر قیمت آیتم‌های منو به دسترسی ویرایش آیتم‌های منو نیاز دارید.')
        return
      }
      setSaving(true)
      setError('')
      setMessage('')
      try {
        const hasManual = manualPrice !== '' && manualPrice != null && Number(manualPrice) > 0
        const computed = markupPercent === '' || markupPercent == null ? 0 : Number(markupPercent)

        if (hasManual && (Number.isNaN(Number(manualPrice)) || Number(manualPrice) <= 0)) {
          setError('قیمت دستی باید عددی بزرگ‌تر از صفر باشد.')
          return
        }

        if (!hasManual && (Number.isNaN(computed) || computed < 0)) {
          setError('درصد سود باید عددی بزرگ‌تر یا مساوی صفر باشد.')
          return
        }

        const updated = await apiRequest('/admin/menu-items/apply-pricing', {
          method: 'POST',
          token: session.token,
          body: {
            markupPercent: hasManual ? null : computed,
            itemIds: itemIds ?? [],
            manualPrice: hasManual ? Number(manualPrice) : null,
          },
        })

        const count = Array.isArray(updated) ? updated.length : 0
        setMessage(
          count > 0
            ? hasManual
              ? `قیمت ${toPersianNumber(count)} آیتم که تک‌به‌تک روی ${toPersianNumber(Number(manualPrice))} تومان تنظیم شد.`
              : `قیمت ${toPersianNumber(count)} آیتم بر اساس درصد سود ${toPersianNumber(computed)}٪ به‌روزرسانی شد.`
            : 'قلمی با فرمول قابل قیمت‌گذاری پیدا نشد. اول فرمول را در صفحه «دستور پخت» ثبت کنید.',
        )
        setMarkupByItem({})
        setManualByItem({})
        await loadPricing()
      } catch (requestError) {
        setError(getReadableError(requestError))
      } finally {
        setSaving(false)
      }
    },
    [session?.token, apiRequest, loadPricing, toPersianNumber, setError, setMessage, setSaving, canUpdate],
  )

  const handleMarkupChange = useCallback((itemId, value) => {
    setMarkupByItem((current) => ({ ...current, [itemId]: value }))
  }, [])

  const addRecipeLine = () => {
    setMenuItemForm((currentForm) => ({
      ...currentForm,
      recipeLines: [
        ...(currentForm.recipeLines ?? []),
        { ingredientId: '', quantity: '', showToCustomer: true },
      ],
    }))
  }

  const updateRecipeLine = (index, patch) => {
    setMenuItemForm((currentForm) => ({
      ...currentForm,
      recipeLines: (currentForm.recipeLines ?? []).map((line, lineIndex) =>
        lineIndex === index ? { ...line, ...patch } : line),
    }))
  }

  const removeRecipeLine = (index) => {
    setMenuItemForm((currentForm) => ({
      ...currentForm,
      recipeLines: (currentForm.recipeLines ?? []).filter((_, lineIndex) => lineIndex !== index),
    }))
  }

  const handleManualChange = useCallback((itemId, value) => {
    setManualByItem((current) => ({ ...current, [itemId]: value }))
  }, [])

  const pricingColumns = useMemo(
    () =>
      buildMenuItemPricingColumns({
        toPersianNumber,
        formatMoney,
        markupByItem,
        onMarkupChange: handleMarkupChange,
        onApplyMarkup: ({ id, markupPercent }) => applyPricing({ itemIds: [id], markupPercent }),
        manualByItem,
        onManualChange: handleManualChange,
        onApplyManual: ({ id, manualPrice }) => applyPricing({ itemIds: [id], manualPrice }),
      }),
    [markupByItem, handleMarkupChange, manualByItem, handleManualChange, applyPricing, toPersianNumber],
  )

  return (
      <section className="mi-page menu-minimal-scope">
        <div className="mi-tabs-bar" role="tablist" aria-label="بخش‌های مدیریت آیتم‌های منو">
          <button
            type="button"
            role="tab"
            aria-selected={activeTab === 'list'}
            className={`mi-tab-btn ${activeTab === 'list' ? 'is-active' : ''}`}
            onClick={() => setActiveTab('list')}
          >
            📋 لیست آیتم‌های منو
            {menuItemOptions?.length ? (
              <span className="mi-tab-count">{toPersianNumber(menuItemOptions.length)}</span>
            ) : null}
          </button>
          <button
            type="button"
            role="tab"
            aria-selected={activeTab === 'editor'}
            className={`mi-tab-btn ${activeTab === 'editor' ? 'is-active' : ''}`}
            onClick={() => setActiveTab('editor')}
          >
            {menuItemForm.id
              ? `✏️ ویرایش: ${menuItemForm.persianName || 'آیتم انتخاب‌شده'}`
              : '➕ ساخت آیتم جدید'}
          </button>
          <button
            type="button"
            role="tab"
            aria-selected={activeTab === 'pricing'}
            className={`mi-tab-btn ${activeTab === 'pricing' ? 'is-active' : ''}`}
            onClick={() => setActiveTab('pricing')}
          >
            💰 قیمت‌گذاری سریع
            {pricingItems?.length ? (
              <span className="mi-tab-count">{toPersianNumber(pricingItems.length)}</span>
            ) : null}
          </button>
          <button
            type="button"
            role="tab"
            aria-selected={activeTab === 'extras'}
            className={`mi-tab-btn ${activeTab === 'extras' ? 'is-active' : ''}`}
            onClick={() => setActiveTab('extras')}
          >
            ⚙️ بسته‌بندی، پکیج‌ها و آپشن‌ها
          </button>
        </div>

        {activeTab === 'editor' ? (
        <form ref={editorFormRef} className="panel mi-editor-panel" onSubmit={handleMenuItemSubmit}>
          <div className="panel-head">
            <div>
              <div className="mi-editor-title-wrap">
                <h3>{menuItemForm.id ? 'ویرایش آیتم منو' : 'افزودن آیتم جدید منو'}</h3>
                <span className={`mi-mode-pill ${menuItemForm.id ? 'is-editing' : ''}`}>
                  {menuItemForm.id ? 'در حال ویرایش' : 'آیتم جدید'}
                </span>
              </div>
              <p>آیتم‌های منو هم در بخش پرفروش‌ها و هم در منوی عمومی نمایش داده می‌شوند.</p>
            </div>
            <div className="mi-head-actions">
              <button type="button" className="ghost-button" onClick={handleBackToList}>
                ← بازگشت به لیست
              </button>
              <GeminiDraftButton
                section="menu-item"
                label="تولید توضیحات با Gemini"
                getPayload={() => ({
                  title: menuItemForm.persianName || menuItemForm.englishName,
                  context: [
                    selectedCategory?.name ? `دسته‌بندی: ${selectedCategory.name}` : '',
                    menuItemForm.englishName ? `نام انگلیسی: ${menuItemForm.englishName}` : '',
                  ]
                    .filter(Boolean)
                    .join(' | '),
                })}
                onDraft={(draft) =>
                  setMenuItemForm((cur) => ({
                    ...cur,
                    englishName: cur.englishName?.trim() ? cur.englishName : (draft.englishName ?? cur.englishName),
                    description: draft.description ?? cur.description,
                    tags: draft.tags ?? cur.tags,
                    badge: draft.badge ?? cur.badge,
                    allergens: draft.allergens ?? cur.allergens,
                  }))
                }
              />
              <button
                type="button"
                className="ghost-button"
                onClick={handleToggleAllSections}
              >
                {allSectionsOpen ? 'بستن همه بخش‌ها' : 'باز کردن همه بخش‌ها'}
              </button>
              <button type="button" className="ghost-button" onClick={resetMenuItemForm}>
                پاک کردن فرم
              </button>
            </div>
          </div>

          <div className="mi-accordion-list">
            <CollapsibleFormSection
              title="هویت و دسته‌بندی"
              subtitle="نام، دسته‌بندی و توضیحات نمایشی"
              badge={menuItemForm.persianName?.trim() ? menuItemForm.persianName.trim() : 'الزامی'}
              badgeActive={Boolean(menuItemForm.persianName?.trim())}
              isOpen={openSections.identity}
              onToggle={() => toggleSection('identity')}
            >
              <div className="mi-grid-3">
              <label>
                <span>دسته‌بندی</span>
                <select
                  value={menuItemForm.categoryId}
                  onChange={(event) =>
                    setMenuItemForm((currentForm) => ({
                      ...currentForm,
                      categoryId: event.target.value,
                    }))
                  }
                >
                  <option value="">یک دسته‌بندی انتخاب کنید</option>
                  {categoryOptions.map((category) => (
                    <option key={category.id} value={category.id}>
                      {category.name}
                      {category.showInPublicMenu === false ? ' (فقط در POS)' : ''}
                    </option>
                  ))}
                </select>
              </label>
              <label>
                <span>نام فارسی</span>
                <input
                  value={menuItemForm.persianName}
                  onChange={(event) =>
                    setMenuItemForm((currentForm) => ({
                      ...currentForm,
                      persianName: event.target.value,
                    }))
                  }
                />
              </label>
              <label>
                <span>نام انگلیسی</span>
                <input
                  className="ltr-input"
                  value={menuItemForm.englishName}
                  onChange={(event) =>
                    setMenuItemForm((currentForm) => ({
                      ...currentForm,
                      englishName: event.target.value,
                    }))
                  }
                />
              </label>
            </div>
              <label>
                <span>توضیحات</span>
                <textarea
                  rows="3"
                  value={menuItemForm.description}
                  onChange={(event) =>
                    setMenuItemForm((currentForm) => ({
                      ...currentForm,
                      description: event.target.value,
                    }))
                  }
                />
              </label>
            </CollapsibleFormSection>

            <CollapsibleFormSection
              title="قیمت‌گذاری، موجودی و سایزها"
              subtitle="قیمت پایه، خرید، موجودی و سایزهای محصول"
              badge={
                configuredSizesCount > 0
                  ? `${toPersianNumber(configuredSizesCount)} سایز`
                  : menuItemForm.price
                    ? formatMoney(Number(menuItemForm.price))
                    : 'تنظیم نشده'
              }
              badgeActive={configuredSizesCount > 0 || Boolean(menuItemForm.price)}
              isOpen={openSections.pricing}
              onToggle={() => toggleSection('pricing')}
            >
              <div className="mi-base-price-grid">
              <label>
                <span>قیمت فروش پایه (آیتم بدون سایز)</span>
                <input
                  className="ltr-input"
                  type="number"
                  min="0"
                  placeholder="مثلاً چیزکیک: ۲۰۰۰۰۰"
                  value={menuItemForm.price ?? ''}
                  onChange={(event) =>
                    setMenuItemForm((currentForm) => ({
                      ...currentForm,
                      price: event.target.value,
                    }))
                  }
                />
                <Tip k="menu-items.base_price" />
              </label>
              <label>
                <span>قیمت خرید / بهای تمام‌شده (تومان — اختیاری)</span>
                <input
                  className="ltr-input"
                  type="number"
                  min="0"
                  placeholder="مثلاً کیک خریداری‌شده: ۱۰۰۰۰۰"
                  value={menuItemForm.purchasePrice ?? ''}
                  onChange={(event) =>
                    setMenuItemForm((currentForm) => ({
                      ...currentForm,
                      purchasePrice: event.target.value,
                    }))
                  }
                />
              </label>
            </div>
            {(() => {
              const saleVal =
                Number(menuItemForm.price) ||
                Number(menuItemForm.mediumPrice) ||
                Number(menuItemForm.smallPrice) ||
                Number(menuItemForm.largePrice) ||
                0
              const buyVal = Number(menuItemForm.purchasePrice)
              const hasBuy = menuItemForm.purchasePrice !== '' && Number.isFinite(buyVal) && buyVal >= 0
              const profit = hasBuy && saleVal > 0 ? saleVal - buyVal : null
              const marginPct = profit != null && saleVal > 0 ? Math.round((profit / saleVal) * 1000) / 10 : null
              const markupPct = profit != null && buyVal > 0 ? Math.round((profit / buyVal) * 1000) / 10 : null

              return (
                <>
                  {hasBuy && saleVal > 0 ? (
                    <div className={`price-profit-banner ${profit <= 0 ? 'is-warning' : ''}`}>
                      <div>
                        <strong>
                          سود خالص هر عدد: {formatMoney(profit)}
                        </strong>
                        <span>
                          حاشیه سود فروش: {toPersianNumber(marginPct)}٪
                          {markupPct != null ? ` • درصد سود روی خرید: ${toPersianNumber(markupPct)}٪` : ''}
                        </span>
                      </div>
                      {menuItemForm.id ? (
                        <button
                          type="button"
                          className="link-button"
                          onClick={() =>
                            openMenuItemPriceHistory({
                              id: menuItemForm.id,
                              persianName: menuItemForm.persianName,
                              englishName: menuItemForm.englishName,
                            })
                          }
                        >
                          مشاهده لاگ و روند قیمت
                        </button>
                      ) : null}
                    </div>
                  ) : menuItemForm.id ? (
                    <div className="option-groups-actions">
                      <button
                        type="button"
                        className="link-button"
                        onClick={() =>
                          openMenuItemPriceHistory({
                            id: menuItemForm.id,
                            persianName: menuItemForm.persianName,
                            englishName: menuItemForm.englishName,
                          })
                        }
                      >
                        مشاهده لاگ و روند تغییرات قیمت
                      </button>
                    </div>
                  ) : null}

                  <label>
                    <span>یادداشت تغییر قیمت (اختیاری — در لاگ تاریخچه قیمت ثبت می‌شود)</span>
                    <input
                      maxLength="500"
                      placeholder="مثلاً افزایش قیمت خرید از قنادی به ۱۲۰ هزار تومان"
                      value={menuItemForm.priceChangeNote ?? ''}
                      onChange={(event) =>
                        setMenuItemForm((currentForm) => ({
                          ...currentForm,
                          priceChangeNote: event.target.value,
                        }))
                      }
                    />
                  </label>
                </>
              )
            })()}

            <div className="inventory-track-box">
              <label className="checkbox-row">
                <input
                  type="checkbox"
                  checked={Boolean(menuItemForm.trackInventory)}
                  onChange={(event) =>
                    setMenuItemForm((currentForm) => ({
                      ...currentForm,
                      trackInventory: event.target.checked,
                      stockQuantity:
                        event.target.checked && currentForm.stockQuantity === ''
                          ? 0
                          : currentForm.stockQuantity,
                      minStockAlert:
                        event.target.checked && currentForm.minStockAlert === ''
                          ? 2
                          : currentForm.minStockAlert,
                    }))
                  }
                />
                <span>
                  <strong>مدیریت تعداد موجودی برای این آیتم فعال باشد</strong>{' '}
                  (مناسب کیک، دسر و کالاهای آماده — با هر فروش خودکار کسر و هنگام اتمام غیرقابل سفارش می‌شود)
                </span>
              </label>

              {menuItemForm.trackInventory ? (
                <div className="mi-grid-2">
                  <label>
                    <span>تعداد موجودی فعلی</span>
                    <NumberStepperInput
                      min={0}
                      value={menuItemForm.stockQuantity ?? 0}
                      ariaLabel="تعداد موجودی فعلی"
                      onChange={(nextValue) =>
                        setMenuItemForm((currentForm) => ({
                          ...currentForm,
                          stockQuantity: nextValue,
                        }))
                      }
                    />
                  </label>
                  <label>
                    <span>حداقل موجودی هشدار (موجودی کم)</span>
                    <NumberStepperInput
                      min={0}
                      value={menuItemForm.minStockAlert ?? 0}
                      ariaLabel="حداقل موجودی هشدار"
                      onChange={(nextValue) =>
                        setMenuItemForm((currentForm) => ({
                          ...currentForm,
                          minStockAlert: nextValue,
                        }))
                      }
                    />
                  </label>
                </div>
              ) : null}
            </div>

            <div className="mi-variant-grid">
              {[
                ['small', 'کوچک'],
                ['medium', 'متوسط'],
                ['large', 'بزرگ'],
              ].map(([variantKey, variantLabel]) => (
                <div key={variantKey} className="variant-card">
                  <div className="variant-card-head">
                    <strong>{menuItemForm[`${variantKey}Name`]?.trim() || variantLabel}</strong>
                    <span>سایز {variantLabel}</span>
                  </div>
                  <label>
                    <span>نام نمایشی سایز (اختیاری)</span>
                    <input
                      placeholder={variantLabel}
                      maxLength="60"
                      value={menuItemForm[`${variantKey}Name`] ?? ''}
                      onChange={(event) =>
                        setMenuItemForm((currentForm) => ({
                          ...currentForm,
                          [`${variantKey}Name`]: event.target.value,
                        }))
                      }
                    />
                  </label>
                  <div className="mi-grid-2">
                    <label>
                      <span>قیمت</span>
                      <input
                        className="ltr-input"
                        type="number"
                        min="0"
                        value={menuItemForm[`${variantKey}Price`]}
                        onChange={(event) =>
                          setMenuItemForm((currentForm) => ({
                            ...currentForm,
                            [`${variantKey}Price`]: event.target.value,
                          }))
                        }
                      />
                    </label>
                    <label>
                      <span>قیمت پیشنهادی</span>
                      <input
                        className="ltr-input"
                        type="number"
                        min="0"
                        value={menuItemForm[`${variantKey}SpecialOfferPrice`]}
                        onChange={(event) =>
                          setMenuItemForm((currentForm) => ({
                            ...currentForm,
                            [`${variantKey}SpecialOfferPrice`]: event.target.value,
                          }))
                        }
                      />
                    </label>
                  </div>
                  <label>
                    <span>حجم / وزن همین سایز</span>
                    <div className="volume-input-group">
                      <input
                        className="ltr-input"
                        type="number"
                        min="0"
                        step="any"
                        placeholder="مثلاً ۳۶۰"
                        value={getVolumeParts(`${variantKey}Volume`).amount}
                        onChange={(event) =>
                          updateVolumeAmount(`${variantKey}Volume`, event.target.value)
                        }
                      />
                      <select
                        aria-label="واحد حجم یا وزن سایز"
                        value={getVolumeParts(`${variantKey}Volume`).unit}
                        onChange={(event) =>
                          updateVolumeUnit(`${variantKey}Volume`, event.target.value)
                        }
                      >
                        {VOLUME_UNITS.map((unitOption) => (
                          <option key={unitOption} value={unitOption}>
                            {unitOption}
                          </option>
                        ))}
                      </select>
                    </div>
                  </label>
                </div>
              ))}
            </div>

              <div className="mi-grid-2">
                <label>
                  <span>قیمت پیشنهادی عمومی</span>
                  <input
                    className="ltr-input"
                    type="number"
                    min="0"
                    value={menuItemForm.specialOfferPrice}
                    onChange={(event) =>
                      setMenuItemForm((currentForm) => ({
                        ...currentForm,
                        specialOfferPrice: event.target.value,
                      }))
                    }
                  />
                </label>
                <label>
                  <span>درصد مالیات</span>
                  <input
                    className="ltr-input"
                    type="number"
                    min="0"
                    step="0.01"
                    value={menuItemForm.taxPercent}
                    onChange={(event) =>
                      setMenuItemForm((currentForm) => ({
                        ...currentForm,
                        taxPercent: event.target.value,
                      }))
                    }
                  />
                </label>
              </div>
            </CollapsibleFormSection>

            <CollapsibleFormSection
              title="تصاویر محصول"
              subtitle="تصویر کاور مربعی و گالری تصاویر تکمیلی"
              badge={
                menuItemForm.imageUrl || galleryCount > 0
                  ? `${menuItemForm.imageUrl ? 'تصویر اصلی' : ''}${menuItemForm.imageUrl && galleryCount > 0 ? ' + ' : ''}${galleryCount > 0 ? `${toPersianNumber(galleryCount)} گالری` : ''}`
                  : 'بدون تصویر'
              }
              badgeActive={Boolean(menuItemForm.imageUrl || galleryCount > 0)}
              isOpen={openSections.media}
              onToggle={() => toggleSection('media')}
            >
              <div className="mi-grid-2">
                <ImageUploader
                  label="تصویر اصلی"
                  hint="برای نمایش در منوی مشتری — طبق طراحی، تصویر مربعی بهترین نتیجه را می‌دهد"
                  value={menuItemForm.imageUrl ?? ''}
                  token={session?.token}
                  onChange={(url) =>
                    setMenuItemForm((currentForm) => ({
                      ...currentForm,
                      imageUrl: url ?? '',
                    }))
                  }
                />
                <ImageUploader
                  label="گالری تصاویر"
                  hint="با کشیدن فایل، هر تعداد عکس اضافه کنید؛ ترتیب با فلش‌ها قابل جابه‌جایی است"
                  multiple
                  allowUrl={false}
                  value={(menuItemForm.galleryImageUrls ?? '')
                    .split('\n')
                    .map((line) => line.trim())
                    .filter(Boolean)}
                  token={session?.token}
                  onChange={(urls) =>
                    setMenuItemForm((currentForm) => ({
                      ...currentForm,
                      galleryImageUrls: (urls ?? []).join('\n'),
                    }))
                  }
                />
              </div>
            </CollapsibleFormSection>

            <CollapsibleFormSection
              title="جزئیات محصول"
              subtitle="زمان آماده‌سازی، کالری، حجم و آلرژن‌ها"
              badge={
                menuItemForm.preparingDurationMinutes || menuItemForm.calories || menuItemForm.volume
                  ? [
                      menuItemForm.preparingDurationMinutes ? `${toPersianNumber(menuItemForm.preparingDurationMinutes)} دقیقه` : '',
                      menuItemForm.calories ? `${toPersianNumber(menuItemForm.calories)} کالری` : '',
                    ]
                      .filter(Boolean)
                      .join(' • ') || 'تکمیل شده'
                  : 'اختیاری'
              }
              badgeActive={Boolean(
                menuItemForm.preparingDurationMinutes ||
                  menuItemForm.calories ||
                  menuItemForm.volume ||
                  menuItemForm.allergens?.trim(),
              )}
              isOpen={openSections.details}
              onToggle={() => toggleSection('details')}
            >
              <div className="mi-grid-3">
                <label>
                  <span>زمان آماده‌سازی (دقیقه)</span>
                  <input
                    className="ltr-input"
                    type="number"
                    min="0"
                    value={menuItemForm.preparingDurationMinutes}
                    onChange={(event) =>
                      setMenuItemForm((currentForm) => ({
                        ...currentForm,
                        preparingDurationMinutes: event.target.value,
                      }))
                    }
                  />
                </label>
                <label>
                  <span>کالری</span>
                  <input
                    className="ltr-input"
                    type="number"
                    min="0"
                    value={menuItemForm.calories}
                    onChange={(event) =>
                      setMenuItemForm((currentForm) => ({
                        ...currentForm,
                        calories: event.target.value,
                      }))
                    }
                  />
                </label>
                <label>
                  <span>حجم / وزن عمومی</span>
                  <div className="volume-input-group">
                    <input
                      className="ltr-input"
                      type="number"
                      min="0"
                      step="any"
                      placeholder="مثلاً ۳۶۰"
                      value={getVolumeParts('volume').amount}
                      onChange={(event) => updateVolumeAmount('volume', event.target.value)}
                    />
                    <select
                      aria-label="واحد حجم یا وزن عمومی"
                      value={getVolumeParts('volume').unit}
                      onChange={(event) => updateVolumeUnit('volume', event.target.value)}
                    >
                      {VOLUME_UNITS.map((unitOption) => (
                        <option key={unitOption} value={unitOption}>
                          {unitOption}
                        </option>
                      ))}
                    </select>
                  </div>
                </label>
              </div>
              <label>
                <span>آلرژن‌ها (با کاما یا خط جدید جدا کنید)</span>
                <textarea
                  rows="2"
                  value={menuItemForm.allergens}
                  onChange={(event) =>
                    setMenuItemForm((currentForm) => ({
                      ...currentForm,
                      allergens: event.target.value,
                    }))
                  }
                />
              </label>
            </CollapsibleFormSection>

            <CollapsibleFormSection
              title="نمایش و وضعیت"
              subtitle="برچسب‌ها، نشان ویژه، ترتیب نمایش و وضعیت انتشار"
              badge={
                menuItemForm.isActive
                  ? menuItemForm.isOrderable
                    ? 'فعال • قابل سفارش'
                    : 'فعال • ناموجود'
                  : 'غیرفعال'
              }
              badgeActive={Boolean(menuItemForm.isActive)}
              isOpen={openSections.display}
              onToggle={() => toggleSection('display')}
            >
              <label>
                <span>برچسب‌ها (با کاما جدا کنید)</span>
                <input
                  value={menuItemForm.tags}
                  onChange={(event) =>
                    setMenuItemForm((currentForm) => ({ ...currentForm, tags: event.target.value }))
                  }
                />
              </label>
              <div className="mi-grid-2">
                <label>
                  <span>نشان ویژه</span>
                  <input
                    value={menuItemForm.badge}
                    onChange={(event) =>
                      setMenuItemForm((currentForm) => ({ ...currentForm, badge: event.target.value }))
                    }
                  />
                </label>
                <label>
                  <span>حروف کوتاه</span>
                  <input
                    className="ltr-input"
                    value={menuItemForm.shortLabel}
                    onChange={(event) =>
                      setMenuItemForm((currentForm) => ({
                        ...currentForm,
                        shortLabel: event.target.value,
                      }))
                    }
                  />
                </label>
                <label>
                  <span>ترتیب نمایش</span>
                  <input
                    className="ltr-input"
                    type="number"
                    value={menuItemForm.displayOrder}
                    onChange={(event) =>
                      setMenuItemForm((currentForm) => ({
                        ...currentForm,
                        displayOrder: Number(event.target.value),
                      }))
                    }
                  />
                </label>
                <label>
                  <span>گرادینت پس‌زمینه</span>
                  <input
                    className="ltr-input"
                    value={menuItemForm.accent}
                    onChange={(event) =>
                      setMenuItemForm((currentForm) => ({ ...currentForm, accent: event.target.value }))
                    }
                  />
                </label>
              </div>
              <div className="mi-toggles-row">
                <label className="mi-toggle-chip">
                  <input
                    type="checkbox"
                    checked={menuItemForm.featured}
                    onChange={(event) =>
                      setMenuItemForm((currentForm) => ({
                        ...currentForm,
                        featured: event.target.checked,
                      }))
                    }
                  />
                  <span>در بخش ویژه نمایش داده شود</span>
                </label>
                <label className="mi-toggle-chip">
                  <input
                    type="checkbox"
                    checked={menuItemForm.isActive}
                    onChange={(event) =>
                      setMenuItemForm((currentForm) => ({
                        ...currentForm,
                        isActive: event.target.checked,
                      }))
                    }
                  />
                  <span>قابل نمایش باشد</span>
                </label>
                <label className="mi-toggle-chip">
                  <input
                    type="checkbox"
                    checked={menuItemForm.isOrderable}
                    onChange={(event) =>
                      setMenuItemForm((currentForm) => ({
                        ...currentForm,
                        isOrderable: event.target.checked,
                      }))
                    }
                  />
                  <span>قابل سفارش باشد</span>
                </label>
                <label className="mi-toggle-chip" title="در صورت برداشتن این تیک، آیتم از منوی دیجیتال مشتری محو می‌شود ولی در صندوق فروش (POS) همچنان موجود و قابل فروش است.">
                  <input
                    type="checkbox"
                    checked={menuItemForm.showInPublicMenu !== false}
                    onChange={(event) =>
                      setMenuItemForm((currentForm) => ({
                        ...currentForm,
                        showInPublicMenu: event.target.checked,
                      }))
                    }
                  />
                  <span>نمایش در منوی مشتری (خاموش = فقط در POS)</span>
                </label>
              </div>
              {selectedCategory?.showInPublicMenu === false ? (
                <p className="form-hint" style={{ color: 'var(--accent)', fontWeight: 600 }}>
                  دسته‌بندی «{selectedCategory.name}» روی حالت «فقط در POS» قرار دارد؛ بنابراین این آیتم تا زمانی که در این دسته‌بندی است در منوی مشتری نمایش داده نمی‌شود و فقط در POS فعال است.
                </p>
              ) : null}
              {getMenuItemOrderableError(menuItemForm) ? (
                <p className="form-hint mi-orderable-price-hint">
                  {getMenuItemOrderableError(menuItemForm)}
                </p>
              ) : null}
            </CollapsibleFormSection>

            <CollapsibleFormSection
              title="محتویات (مواد اولیه)"
              subtitle="مبنای کسر از انبار، نمایش به مشتری و محاسبه بهای تمام‌شده"
              badge={recipeLinesCount > 0 ? `${toPersianNumber(recipeLinesCount)} ماده` : 'بدون ماده'}
              badgeActive={recipeLinesCount > 0}
              isOpen={openSections.recipe}
              onToggle={() => toggleSection('recipe')}
            >
              <p className="form-hint">
                مواد تشکیل‌دهندهٔ آیتم را از میان مواد اولیه انتخاب کنید. مواردی که «نمایش به مشتری» دارند
                در منوی دیجیتال به مشتری نشان داده می‌شوند؛ مقدار مصرف هم مبنای کسر از انبار و قیمت‌گذاری خودکار است.
              </p>
              {(menuItemForm.recipeLines ?? []).length === 0 ? (
                <p className="form-hint">هنوز ماده‌ای انتخاب نشده است.</p>
              ) : (
                <div className="mi-recipe-list">
                  {(menuItemForm.recipeLines ?? []).map((line, index) => {
                    const selectedOption = (ingredientOptions ?? []).find(
                      (option) => option.id === line.ingredientId,
                    )
                    const pickableOptions = (ingredientOptions ?? []).filter(
                      (option) =>
                        option.kind === 'ingredient' &&
                        (option.isActive || option.id === line.ingredientId),
                    )

                    return (
                      <div key={index} className="recipe-line-row">
                        {selectedOption || !line.ingredientId ? (
                          <select
                            value={line.ingredientId}
                            onChange={(event) =>
                              updateRecipeLine(index, { ingredientId: event.target.value })
                            }
                          >
                            <option value="">-- انتخاب ماده --</option>
                            {pickableOptions.map((option) => (
                              <option key={option.id} value={option.id}>
                                {option.persianName} ({option.unit})
                              </option>
                            ))}
                          </select>
                        ) : (
                          <span className="recipe-line-static" title="این قلم در صفحه دستور پخت ثبت شده است">
                            {line.ingredientPersianName || 'قلم ثبت‌شدهٔ قبلی'}
                          </span>
                        )}
                        <input
                          className="ltr-input recipe-line-qty"
                          type="number"
                          min="0.001"
                          step="0.001"
                          placeholder="مقدار"
                          title="مقدار مصرف در هر عدد آیتم"
                          value={line.quantity ?? ''}
                          onChange={(event) =>
                            updateRecipeLine(index, { quantity: event.target.value })
                          }
                        />
                        <label className="recipe-line-show">
                          <input
                            type="checkbox"
                            checked={line.showToCustomer !== false}
                            onChange={(event) =>
                              updateRecipeLine(index, { showToCustomer: event.target.checked })
                            }
                          />
                          <span>نمایش به مشتری</span>
                        </label>
                        <button
                          type="button"
                          className="recipe-line-remove"
                          title="حذف این ماده"
                          onClick={() => removeRecipeLine(index)}
                        >
                          −
                        </button>
                      </div>
                    )
                  })}
                </div>
              )}
              <div className="mi-recipe-footer">
                <button type="button" className="ghost-button recipe-line-add" onClick={addRecipeLine}>
                  + افزودن ماده
                </button>
              </div>
            </CollapsibleFormSection>
          </div>

          <div className="mi-form-footer">
            <span className="mi-form-footer-hint">
              {menuItemForm.id
                ? 'تغییرات پس از ذخیره بلافاصله در منوی دیجیتال و صندوق اعمال می‌شوند.'
                : 'پس از تکمیل اطلاعات بالا، روی ذخیره بزنید تا آیتم به منو اضافه شود.'}
            </span>
            <div className="mi-form-footer-actions">
              <button type="button" className="ghost-button" onClick={handleBackToList}>
                انصراف / لیست
              </button>
              <button type="button" className="ghost-button" onClick={resetMenuItemForm}>
                پاک کردن فرم
              </button>
              {canSaveMenuItem ? (
                <button type="submit" className="primary-button" disabled={saving || !categoryOptions.length}>
                  {saving ? 'در حال ذخیره...' : menuItemForm.id ? 'ذخیره تغییرات آیتم' : 'ذخیره آیتم منو'}
                </button>
              ) : (
                <p className="table-subtext">فقط مشاهده — ذخیرهٔ آیتم منو نیازمند دسترسی مربوطه است.</p>
              )}
            </div>
          </div>
        </form>
        ) : null}

        {activeTab === 'list' ? (
        <section className="panel mi-list-panel">
          <div className="panel-head">
            <div>
              <h3>آیتم‌های موجود منو</h3>
              <p>لیست کامل محصولات منو با جستجو، فیلتر و صفحه‌بندی مستقیم از سرور</p>
            </div>
            <div className="mi-head-actions">
              {canCreate ? (
                <button
                  type="button"
                  className="primary-button"
                  onClick={handleStartNewItem}
                >
                  + افزودن آیتم جدید
                </button>
              ) : null}
            </div>
          </div>
          <div className={`mi-public-visibility-bar ${hideUnavailableInPublicMenu ? 'is-active' : ''}`}>
            <div className="mi-public-visibility-copy">
              <strong>مخفی‌کردن خودکار آیتم‌های ناموجود در منوی مشتری</strong>
              <span>
                {hideUnavailableInPublicMenu
                  ? 'روشن — آیتم‌های ناموجود یا غیرقابل سفارش در منوی دیجیتال مشتری نمایش داده نمی‌شوند (در POS و پنل مدیریت بدون تغییر باقی می‌مانند).'
                  : 'خاموش — آیتم‌های ناموجود در منوی دیجیتال مشتری نمایش داده می‌شوند.'}
              </span>
            </div>
            <label className="mi-public-visibility-switch">
              <input
                type="checkbox"
                checked={hideUnavailableInPublicMenu}
                disabled={!canTogglePublicUnavailable || hideUnavailableSaving}
                onChange={(event) => handleToggleHideUnavailableInPublicMenu(event.target.checked)}
              />
              <span className="mi-public-visibility-status">
                {hideUnavailableSaving
                  ? 'در حال ذخیره...'
                  : hideUnavailableInPublicMenu
                    ? 'فعال (فقط منوی مشتری)'
                    : 'غیرفعال'}
              </span>
            </label>
          </div>
          <MenuItemsFilterPanel
            filters={menuItemFilters}
            onChange={setMenuItemFilters}
            onReset={resetMenuItemFilters}
            categories={categoryOptions}
            facets={menuItemFilterFacets}
            activeCount={activeMenuItemFilterCount}
            chips={menuItemFilterChips}
            onRemoveFilter={removeMenuItemFilter}
          />
          <PaginatedAdminTable
            apiPath="/admin/menu-items"
            token={session.token}
            columns={menuItemColumns}
            enabled
            reloadToken={tableReloadToken}
            searchPlaceholder="جستجو در نام، توضیح، دسته یا نشان..."
            extraParams={menuItemsQueryParams}
          />
        </section>
        ) : null}

        {activeTab === 'pricing' ? (
        <MenuItemInlinePricingPanel
          canUpdate={canUpdate}
          items={pricingItems}
          loading={pricingLoading}
          saving={sharedSaving}
          token={session.token}
          apiRequest={apiRequest}
          getReadableError={getReadableError}
          toPersianNumber={toPersianNumber}
          setMessage={setMessage}
          setError={setError}
          onReload={async () => {
            await loadPricing()
            if (bumpTableReload) bumpTableReload()
          }}
          onApplyBulkMarkup={applyPricing}
          onOpenPriceHistory={openMenuItemPriceHistory}
        />
        ) : null}

        {activeTab === 'extras' ? (
        <>
        <section
          className="panel"
          style={{
            display: 'flex',
            flexWrap: 'wrap',
            alignItems: 'center',
            justifyContent: 'space-between',
            gap: '0.85rem',
            padding: '0.95rem 1.15rem',
          }}
        >
          <div>
            <h3 style={{ margin: '0 0 0.25rem', fontSize: '0.98rem' }}>📦 بسته‌بندی هوشمند و بهای تمام‌شده</h3>
            <p style={{ margin: 0, fontSize: '0.82rem', color: 'var(--muted)' }}>
              مدیریت کامل بسته‌بندی محصولات (با تفکیک سایز و آپشن مثل ۱۸۰ و ۲۲۰ میلی‌لیتر، قوانین بیرون‌بر و گزارش سود) به صفحه اختصاصی منتقل شده است.
            </p>
          </div>
          <div style={{ display: 'flex', alignItems: 'center', gap: '0.5rem', flexWrap: 'wrap' }}>
            <Link to="/admin/smart-packaging" className="primary-button" style={{ textDecoration: 'none' }}>
              باز کردن بسته‌بندی هوشمند
            </Link>
            <Link to="/admin/cost-dashboard" className="ghost-button" style={{ textDecoration: 'none' }}>
              کاست کنترل و شناسنامه هزینه
            </Link>
          </div>
        </section>

        <MenuItemBundlePanel
          session={session}
          apiRequest={apiRequest}
          menuItemOptions={menuItemOptions}
          getReadableError={getReadableError}
          setMessage={setMessage}
          setError={setError}
          toPersianNumber={toPersianNumber}
          formatMoney={formatMoney}
          focusMenuItemId={menuItemForm.id ?? ''}
          onBundleSaved={() => {
            if (bumpTableReload) bumpTableReload()
            if (loadAdminData) loadAdminData()
            loadPricing()
          }}
        />

        <MenuItemOptionGroupsPanel
          session={session}
          apiRequest={apiRequest}
          menuItemOptions={menuItemOptions}
          ingredientOptions={ingredientOptions}
          getReadableError={getReadableError}
          setMessage={setMessage}
          setError={setError}
          setSaving={setSaving}
          toPersianNumber={toPersianNumber}
          formatMoney={formatMoney}
          focusMenuItemId={menuItemForm.id ?? ''}
        />
        </>
        ) : null}

        <MenuItemPriceHistoryModal
          menuItem={priceHistoryMenuItem}
          onClose={closeMenuItemPriceHistory}
          session={session}
          apiRequest={apiRequest}
          getReadableError={getReadableError}
          toPersianNumber={toPersianNumber}
          formatDateTime={formatDateTime}
        />
      </section>
  )
}
