import { useEffect, useMemo, useRef, useState } from 'react'
import { useAdmin } from '../context/AdminContext'
import { LOCATION_OPTIONS, UNIT_OPTIONS } from '../constants/adminForms'
import { hasPermission, PERMISSIONS } from '../utils/adminPermissions'
import { toPersianNumber } from '../utils/adminFormatters'
import { PaginatedAdminTable } from '../components/PaginatedAdminTable'
import './IngredientsPage.css'

const KIND_FILTERS = [
  { value: '', label: 'همه اقلام', dotClass: 'ing-filter-dot--all' },
  { value: 'ingredient', label: 'مواد اولیه', dotClass: 'ing-filter-dot--ingredient' },
  { value: 'packaging', label: 'بسته‌بندی', dotClass: 'ing-filter-dot--packaging' },
]

const UNIT_LABELS = {
  ml: 'میلی‌لیتر (ml)',
  l: 'لیتر (l)',
  gr: 'گرم (gr)',
  kg: 'کیلوگرم (kg)',
  oz: 'اونس (oz)',
  tsp: 'قاشق چای‌خوری (tsp)',
  tbsp: 'قاشق غذاخوری (tbsp)',
  cup: 'پیمانه (cup)',
  pieces: 'عدد (pieces)',
}

export function IngredientsPage() {
  const {
    session,
    tableReloadToken,
    ingredientForm,
    setIngredientForm,
    saving,
    setSaving,
    setMessage,
    setError,
    bumpTableReload,
    ingredientColumns,
    apiRequest,
    getReadableError,
    optionalNumber,
    emptyIngredientForm,
  } = useAdmin()

  const [kindFilter, setKindFilter] = useState('')
  const [modalOpen, setModalOpen] = useState(false)
  const [supplierOptions, setSupplierOptions] = useState([])
  const prevReloadTokenRef = useRef(tableReloadToken)

  const canCreate = hasPermission(session, PERMISSIONS.ingredients.create)
  const canUpdate = hasPermission(session, PERMISSIONS.ingredients.update)
  const canSave = ingredientForm.id ? canUpdate : canCreate

  const selectedSupplierIds = Array.isArray(ingredientForm.supplierIds) ? ingredientForm.supplierIds : []
  const selectedKind = ingredientForm.kind ?? 'ingredient'

  const queryParams = useMemo(() => (kindFilter ? { kind: kindFilter } : {}), [kindFilter])

  useEffect(() => {
    let cancelled = false
    async function loadSuppliers() {
      if (!session?.token) return
      try {
        const data = await apiRequest('/admin/suppliers', { token: session.token })
        if (!cancelled) {
          setSupplierOptions(Array.isArray(data) ? data : [])
        }
      } catch {
        // supplier list is optional for this page; keep silent if it fails
      }
    }
    loadSuppliers()
    return () => {
      cancelled = true
    }
  }, [session?.token, apiRequest])

  // Open modal automatically when the user clicks "ویرایش" on a table row
  useEffect(() => {
    if (ingredientForm?.id) {
      setModalOpen(true)
    }
  }, [ingredientForm?.id])

  // Close modal automatically after a successful save reloads the table
  useEffect(() => {
    if (tableReloadToken !== prevReloadTokenRef.current) {
      prevReloadTokenRef.current = tableReloadToken
      setModalOpen(false)
    }
  }, [tableReloadToken])

  // Close modal on Escape key
  useEffect(() => {
    if (!modalOpen) return undefined
    const onKeyDown = (event) => {
      if (event.key === 'Escape' && !saving) {
        setModalOpen(false)
        setIngredientForm({ ...emptyIngredientForm, displayOrder: 0 })
      }
    }
    window.addEventListener('keydown', onKeyDown)
    return () => window.removeEventListener('keydown', onKeyDown)
  }, [modalOpen, saving, setIngredientForm, emptyIngredientForm])

  const openCreateModal = (defaultKind) => {
    setIngredientForm({
      ...emptyIngredientForm,
      displayOrder: 0,
      kind: defaultKind || (kindFilter === 'packaging' ? 'packaging' : 'ingredient'),
    })
    setModalOpen(true)
  }

  const closeModal = () => {
    if (saving) return
    setModalOpen(false)
    setIngredientForm({ ...emptyIngredientForm, displayOrder: 0 })
  }

  function toggleSupplier(supplierId) {
    setIngredientForm((currentForm) => {
      const currentIds = Array.isArray(currentForm.supplierIds) ? currentForm.supplierIds : []
      const has = currentIds.includes(supplierId)
      const nextIds = has ? currentIds.filter((id) => id !== supplierId) : [...currentIds, supplierId]
      let nextPreferred = currentForm.preferredSupplierId ?? ''
      if (!has && !nextPreferred) {
        nextPreferred = supplierId
      }
      if (has && nextPreferred === supplierId) {
        nextPreferred = nextIds[0] ?? ''
      }
      return { ...currentForm, supplierIds: nextIds, preferredSupplierId: nextPreferred }
    })
  }

  async function handleSubmit(event) {
    event.preventDefault()
    if (!canSave) {
      setError(
        ingredientForm.id
          ? 'برای ویرایش قلم مصرفی به دسترسی ویرایش مواد اولیه نیاز دارید.'
          : 'برای ایجاد قلم مصرفی به دسترسی ایجاد مواد اولیه نیاز دارید.',
      )
      return
    }
    setSaving(true)
    setError('')
    setMessage('')

    try {
      const path = ingredientForm.id
        ? `/admin/ingredients/${ingredientForm.id}`
        : '/admin/ingredients'

      await apiRequest(path, {
        method: ingredientForm.id ? 'PUT' : 'POST',
        token: session.token,
        body: {
          persianName: ingredientForm.persianName,
          englishName: ingredientForm.englishName,
          unit: ingredientForm.unit,
          description: ingredientForm.description,
          displayOrder: Number(ingredientForm.displayOrder) || 0,
          isActive: ingredientForm.isActive,
          inventoryLocation: ingredientForm.inventoryLocation,
          unitCost: optionalNumber(ingredientForm.unitCost) ?? 0,
          kind: selectedKind,
          supplierIds: selectedSupplierIds,
          preferredSupplierId: ingredientForm.preferredSupplierId || null,
        },
      })

      setIngredientForm({ ...emptyIngredientForm, displayOrder: 0 })
      setModalOpen(false)
      setMessage(
        selectedKind === 'packaging'
          ? 'بسته‌بندی با موفقیت ذخیره شد.'
          : 'ماده اولیه با موفقیت ذخیره شد.',
      )
      bumpTableReload()
    } catch (requestError) {
      setError(getReadableError(requestError))
    } finally {
      setSaving(false)
    }
  }

  return (
    <div className="ing-page">
      <section className="panel list-panel ing-panel">
        <div className="ing-head">
          <div className="ing-title-group">
            <span className="ing-title-icon" aria-hidden="true">
              <svg viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round">
                <path d="M12 3 4 7v10l8 4 8-4V7z" />
                <path d="M4 7l8 4 8-4M12 11v10" />
              </svg>
            </span>
            <div>
              <h3>مواد اولیه و بسته‌بندی</h3>
              <p>مدیریت اقلام مصرفی دستور پخت، بسته‌بندی، بهای واحد و تامین‌کنندگان</p>
            </div>
          </div>

          {canCreate ? (
            <button type="button" className="ing-create-btn" onClick={() => openCreateModal()}>
              <svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" strokeWidth="2.3" strokeLinecap="round" aria-hidden="true">
                <path d="M12 5v14M5 12h14" />
              </svg>
              <span>افزودن قلم جدید</span>
            </button>
          ) : null}
        </div>

        <div className="ing-toolbar">
          <div className="ing-filter-pills" role="tablist" aria-label="فیلتر نوع قلم مصرفی">
            {KIND_FILTERS.map((filter) => (
              <button
                key={filter.value || 'all'}
                type="button"
                role="tab"
                aria-selected={kindFilter === filter.value}
                className={`ing-filter-pill ${kindFilter === filter.value ? 'active' : ''}`}
                onClick={() => setKindFilter(filter.value)}
              >
                <span className={`ing-filter-dot ${filter.dotClass}`} aria-hidden="true" />
                <span>{filter.label}</span>
              </button>
            ))}
          </div>

          <span className="ing-toolbar-hint">
            برای ویرایش روی دکمه «ویرایش» هر ردیف کلیک کنید
          </span>
        </div>

        <PaginatedAdminTable
          apiPath="/admin/ingredients"
          token={session.token}
          columns={ingredientColumns}
          enabled
          reloadToken={tableReloadToken}
          extraParams={queryParams}
          searchPlaceholder="جستجو در نام فارسی یا انگلیسی..."
          emptyMessage="هنوز قلم مصرفی مطابق با فیلتر انتخاب‌شده ثبت نشده است."
        />
      </section>

      {modalOpen ? (
        <div
          className="ing-modal-backdrop"
          role="dialog"
          aria-modal="true"
          aria-label={ingredientForm.id ? 'ویرایش قلم مصرفی' : 'افزودن قلم جدید'}
          onClick={(event) => {
            if (event.target === event.currentTarget) closeModal()
          }}
        >
          <div className="ing-modal">
            <div className="ing-modal-head">
              <div>
                <h3>
                  {ingredientForm.id
                    ? 'ویرایش قلم مصرفی'
                    : selectedKind === 'packaging'
                      ? 'ثبت بسته‌بندی جدید'
                      : 'ثبت ماده اولیه جدید'}
                </h3>
                <p>
                  {selectedKind === 'packaging'
                    ? 'اقلام بسته‌بندی در خرید انبار، بسته‌بندی هوشمند و ثبت مصرف استفاده می‌شوند.'
                    : 'مواد اولیه در دستور پخت، انبارداری و محاسبه سود و بهای تمام‌شده استفاده می‌شوند.'}
                </p>
              </div>
              <button
                type="button"
                className="ing-modal-close"
                aria-label="بستن"
                onClick={closeModal}
                disabled={saving}
              >
                <svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" strokeWidth="2.2" strokeLinecap="round" aria-hidden="true">
                  <path d="M18 6 6 18M6 6l12 12" />
                </svg>
              </button>
            </div>

            <form className="ing-modal-form" onSubmit={handleSubmit}>
              <div className="ing-kind-switch" role="radiogroup" aria-label="نوع قلم">
                <button
                  type="button"
                  role="radio"
                  aria-checked={selectedKind === 'ingredient'}
                  className={`ing-kind-option ing-kind-option--ingredient ${selectedKind === 'ingredient' ? 'active' : ''}`}
                  onClick={() => setIngredientForm((f) => ({ ...f, kind: 'ingredient' }))}
                >
                  <svg viewBox="0 0 24 24" width="15" height="15" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
                    <path d="M11 20A7 7 0 0 1 9.8 6.1C15.5 5 17 4.48 19 2c1 2 2 4.18 2 8 0 5.5-4.78 10-10 10Z" />
                    <path d="M2 21c0-3 1.85-5.36 5.08-6C9.5 14.52 12 13 13 12" />
                  </svg>
                  <span>ماده اولیه</span>
                </button>
                <button
                  type="button"
                  role="radio"
                  aria-checked={selectedKind === 'packaging'}
                  className={`ing-kind-option ing-kind-option--packaging ${selectedKind === 'packaging' ? 'active' : ''}`}
                  onClick={() => setIngredientForm((f) => ({ ...f, kind: 'packaging' }))}
                >
                  <svg viewBox="0 0 24 24" width="15" height="15" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
                    <path d="M21 8a2 2 0 0 0-1-1.73l-7-4a2 2 0 0 0-2 0l-7 4A2 2 0 0 0 3 8v8a2 2 0 0 0 1 1.73l7 4a2 2 0 0 0 2 0l7-4A2 2 0 0 0 21 16Z" />
                    <path d="m3.3 7 8.7 5 8.7-5M12 22V12" />
                  </svg>
                  <span>بسته‌بندی</span>
                </button>
              </div>

              <div className="ing-form-grid">
                <label className="ing-field">
                  <span>نام فارسی</span>
                  <input
                    autoFocus
                    required
                    placeholder={selectedKind === 'packaging' ? 'مثلاً لیوان بیرون‌بر ۸ اونس' : 'مثلاً شیر پرچرب'}
                    value={ingredientForm.persianName}
                    onChange={(event) =>
                      setIngredientForm((currentForm) => ({ ...currentForm, persianName: event.target.value }))
                    }
                  />
                </label>
                <label className="ing-field">
                  <span>نام انگلیسی</span>
                  <input
                    className="ltr-input"
                    required
                    placeholder={selectedKind === 'packaging' ? 'Takeaway Cup 8oz' : 'Whole Milk'}
                    value={ingredientForm.englishName}
                    onChange={(event) =>
                      setIngredientForm((currentForm) => ({ ...currentForm, englishName: event.target.value }))
                    }
                  />
                </label>
              </div>

              <div className="ing-form-grid">
                <label className="ing-field">
                  <span>واحد اندازه‌گیری</span>
                  <select
                    value={ingredientForm.unit}
                    onChange={(event) =>
                      setIngredientForm((currentForm) => ({ ...currentForm, unit: event.target.value }))
                    }
                  >
                    {UNIT_OPTIONS.map((unit) => (
                      <option key={unit} value={unit}>
                        {UNIT_LABELS[unit] ?? unit}
                      </option>
                    ))}
                  </select>
                </label>
                <label className="ing-field">
                  <span>محل نگهداری</span>
                  <select
                    value={ingredientForm.inventoryLocation}
                    onChange={(event) =>
                      setIngredientForm((currentForm) => ({ ...currentForm, inventoryLocation: event.target.value }))
                    }
                  >
                    {LOCATION_OPTIONS.map((loc) => (
                      <option key={loc.value} value={loc.value}>
                        {loc.label}
                      </option>
                    ))}
                  </select>
                </label>
              </div>

              <div className="ing-form-grid">
                <label className="ing-field">
                  <span>بهای واحد (تومان)</span>
                  <input
                    className="ltr-input"
                    type="number"
                    min="0"
                    step="0.01"
                    placeholder="۰"
                    value={ingredientForm.unitCost}
                    onChange={(event) =>
                      setIngredientForm((currentForm) => ({ ...currentForm, unitCost: event.target.value }))
                    }
                  />
                </label>
                <label className="ing-field">
                  <span>ترتیب نمایش</span>
                  <input
                    className="ltr-input"
                    type="number"
                    min="0"
                    value={ingredientForm.displayOrder}
                    onChange={(event) =>
                      setIngredientForm((currentForm) => ({
                        ...currentForm,
                        displayOrder: Number(event.target.value),
                      }))
                    }
                  />
                </label>
              </div>

              <label className="ing-field">
                <span>توضیح (اختیاری)</span>
                <input
                  placeholder="برند، مشخصات یا نکته مصرفی..."
                  value={ingredientForm.description}
                  onChange={(event) =>
                    setIngredientForm((currentForm) => ({ ...currentForm, description: event.target.value }))
                  }
                />
              </label>

              <div className="ing-active-card">
                <label className="checkbox-row">
                  <input
                    type="checkbox"
                    checked={ingredientForm.isActive}
                    onChange={(event) =>
                      setIngredientForm((currentForm) => ({ ...currentForm, isActive: event.target.checked }))
                    }
                  />
                  <span className="ing-active-copy">
                    <strong>فعال و قابل استفاده</strong>
                    <small>در دستور پخت، خرید انبار و ثبت مصرف در دسترس باشد.</small>
                  </span>
                </label>
              </div>

              <div className="ing-suppliers-section">
                <div className="ing-suppliers-head">
                  <strong>تامین‌کنندگان مرتبط (اختیاری)</strong>
                  {selectedSupplierIds.length > 0 ? (
                    <span className="ing-suppliers-count">
                      {toPersianNumber(selectedSupplierIds.length)} انتخاب‌شده
                    </span>
                  ) : null}
                </div>

                {supplierOptions.length === 0 ? (
                  <p className="ing-suppliers-hint">
                    هنوز تامین‌کننده‌ای ثبت نشده است. از منوی «تامین‌کنندگان» می‌توانید اضافه کنید.
                  </p>
                ) : (
                  <>
                    <div className="ing-supplier-chips">
                      {supplierOptions.map((supplier) => {
                        const isSelected = selectedSupplierIds.includes(supplier.id)
                        return (
                          <button
                            key={supplier.id}
                            type="button"
                            className={`ing-supplier-chip ${isSelected ? 'selected' : ''}`}
                            aria-pressed={isSelected}
                            onClick={() => toggleSupplier(supplier.id)}
                          >
                            {isSelected ? '✓ ' : ''}
                            {supplier.persianName}
                          </button>
                        )
                      })}
                    </div>

                    {selectedSupplierIds.length > 0 ? (
                      <label className="ing-field">
                        <span>تامین‌کننده اصلی (انتخاب سریع در فاکتور)</span>
                        <select
                          value={ingredientForm.preferredSupplierId ?? ''}
                          onChange={(event) =>
                            setIngredientForm((currentForm) => ({
                              ...currentForm,
                              preferredSupplierId: event.target.value,
                            }))
                          }
                        >
                          <option value="">-- بدون اولویت --</option>
                          {selectedSupplierIds.map((supplierId) => {
                            const supplier = supplierOptions.find((s) => s.id === supplierId)
                            return (
                              <option key={supplierId} value={supplierId}>
                                {supplier?.persianName ?? 'تامین‌کننده'}
                              </option>
                            )
                          })}
                        </select>
                      </label>
                    ) : (
                      <p className="ing-suppliers-hint">
                        برای نمایش اولویت‌دار در فاکتور خرید، تامین‌کننده‌های این قلم را انتخاب کنید.
                      </p>
                    )}
                  </>
                )}
              </div>

              <div className="ing-modal-actions">
                <button type="button" className="ghost-button" onClick={closeModal} disabled={saving}>
                  انصراف
                </button>
                {canSave ? (
                  <button type="submit" className="ing-submit-btn" disabled={saving}>
                    {saving
                      ? 'در حال ذخیره...'
                      : ingredientForm.id
                        ? 'ذخیره تغییرات'
                        : selectedKind === 'packaging'
                          ? 'ایجاد بسته‌بندی'
                          : 'ایجاد ماده اولیه'}
                  </button>
                ) : (
                  <span className="table-subtext">فقط مشاهده — ذخیره نیازمند دسترسی مربوطه است.</span>
                )}
              </div>
            </form>
          </div>
        </div>
      ) : null}
    </div>
  )
}
