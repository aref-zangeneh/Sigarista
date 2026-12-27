import { useEffect, useMemo, useRef, useState } from 'react'
import { useAdmin } from '../context/AdminContext'
import { PaginatedAdminTable } from '../components/PaginatedAdminTable'
import { ImageUploader } from '../components/ImageUploader'
import { GeminiDraftButton } from '../components/GeminiDraftButton.jsx'
import { hasPermission, PERMISSIONS } from '../utils/adminPermissions'
import './CategoryPage.css'

const VISIBILITY_FILTERS = [
  { key: 'all', label: 'همه' },
  { key: 'public', label: 'نمایش در منو و POS' },
  { key: 'posOnly', label: 'فقط در POS' },
  { key: 'inactive', label: 'غیرفعال' },
]

export function CategoryPage() {
  const {
    session,
    tableReloadToken,
    categoryForm,
    setCategoryForm,
    saving,
    handleCategorySubmit,
    resetCategoryForm,
    categoryColumns,
  } = useAdmin()

  const canCreate = hasPermission(session, PERMISSIONS.categories.create)
  const canUpdate = hasPermission(session, PERMISSIONS.categories.update)
  const canSave = categoryForm.id ? canUpdate : canCreate
  const [modalOpen, setModalOpen] = useState(false)
  const [visibilityFilter, setVisibilityFilter] = useState('all')
  const prevReloadTokenRef = useRef(tableReloadToken)

  const categoryQueryParams = useMemo(() => {
    if (visibilityFilter === 'public') return { isActive: 'true', showInPublicMenu: 'true' }
    if (visibilityFilter === 'posOnly') return { isActive: 'true', showInPublicMenu: 'false' }
    if (visibilityFilter === 'inactive') return { isActive: 'false' }
    return {}
  }, [visibilityFilter])

  // Open modal automatically when the user clicks "ویرایش" on a table row
  useEffect(() => {
    if (categoryForm?.id) {
      setModalOpen(true)
    }
  }, [categoryForm?.id])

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
        resetCategoryForm()
      }
    }
    window.addEventListener('keydown', onKeyDown)
    return () => window.removeEventListener('keydown', onKeyDown)
  }, [modalOpen, saving, resetCategoryForm])

  const openCreateModal = () => {
    resetCategoryForm()
    setModalOpen(true)
  }

  const closeModal = () => {
    if (saving) return
    setModalOpen(false)
    resetCategoryForm()
  }

  return (
    <div className="category-page">
      <section className="panel list-panel category-panel">
        <div className="panel-head category-head">
          <div>
            <h3>دسته‌بندی‌ها</h3>
            <p>فیلترها و گروه‌بندی منوی دیجیتال مشتریان</p>
          </div>
          {canCreate ? (
            <button type="button" onClick={openCreateModal}>
              + دسته‌بندی جدید
            </button>
          ) : null}
        </div>

        <div className="category-filter-pills" role="tablist" aria-label="فیلتر وضعیت نمایش دسته‌بندی‌ها">
          {VISIBILITY_FILTERS.map((tab) => (
            <button
              key={tab.key}
              type="button"
              role="tab"
              aria-selected={visibilityFilter === tab.key}
              className={`category-filter-pill ${visibilityFilter === tab.key ? 'active' : ''}`}
              onClick={() => setVisibilityFilter(tab.key)}
            >
              {tab.label}
            </button>
          ))}
        </div>

        <PaginatedAdminTable
          apiPath="/admin/categories"
          token={session.token}
          columns={categoryColumns}
          enabled
          reloadToken={tableReloadToken}
          extraParams={categoryQueryParams}
          searchPlaceholder="جستجو در دسته‌بندی‌ها..."
        />
      </section>

      {modalOpen ? (
        <div
          className="category-modal-backdrop"
          role="dialog"
          aria-modal="true"
          aria-label={categoryForm.id ? 'ویرایش دسته‌بندی' : 'دسته‌بندی جدید'}
          onClick={(event) => {
            if (event.target === event.currentTarget) closeModal()
          }}
        >
          <div className="category-modal">
            <div className="category-modal-head">
              <div>
                <h3>{categoryForm.id ? 'ویرایش دسته‌بندی' : 'دسته‌بندی جدید'}</h3>
                <p>اطلاعات دسته‌بندی را وارد کنید.</p>
              </div>
              <button
                type="button"
                className="category-modal-close"
                aria-label="بستن"
                onClick={closeModal}
              >
                ×
              </button>
            </div>

            <form
              className="category-modal-form"
              onSubmit={(event) => {
                if (!canSave) {
                  event.preventDefault()
                  return
                }
                handleCategorySubmit(event)
              }}
            >
              <div className="category-modal-grid">
                <label>
                  <span>نام دسته‌بندی</span>
                  <input
                    autoFocus
                    required
                    value={categoryForm.name}
                    onChange={(event) =>
                      setCategoryForm((currentForm) => ({ ...currentForm, name: event.target.value }))
                    }
                  />
                </label>

                <label>
                  <span>اسلاگ انگلیسی</span>
                  <input
                    className="ltr-input"
                    required
                    value={categoryForm.slug}
                    onChange={(event) =>
                      setCategoryForm((currentForm) => ({ ...currentForm, slug: event.target.value }))
                    }
                  />
                </label>
              </div>

              <div className="category-modal-grid">
                <label>
                  <span>ترتیب نمایش</span>
                  <input
                    className="ltr-input"
                    type="number"
                    value={categoryForm.displayOrder}
                    onChange={(event) =>
                      setCategoryForm((currentForm) => ({
                        ...currentForm,
                        displayOrder: Number(event.target.value),
                      }))
                    }
                  />
                </label>

                <label className="checkbox-row" style={{ alignSelf: 'end', paddingBottom: '0.45rem' }}>
                  <input
                    type="checkbox"
                    checked={categoryForm.isActive}
                    onChange={(event) =>
                      setCategoryForm((currentForm) => ({
                        ...currentForm,
                        isActive: event.target.checked,
                      }))
                    }
                  />
                  <span>دسته‌بندی فعال باشد</span>
                </label>
              </div>

              <div className="category-visibility-box">
                <label
                  className="checkbox-row"
                  title="در صورت برداشتن این تیک، این دسته‌بندی و تمام آیتم‌های داخل آن از منوی دیجیتال مشتری مخفی می‌شوند اما در صندوق فروش (POS) کاملاً فعال و قابل فروش می‌مانند."
                >
                  <input
                    type="checkbox"
                    checked={categoryForm.showInPublicMenu !== false}
                    onChange={(event) =>
                      setCategoryForm((currentForm) => ({
                        ...currentForm,
                        showInPublicMenu: event.target.checked,
                      }))
                    }
                  />
                  <span>نمایش در منوی مشتری (خاموش = فقط در POS)</span>
                </label>
                <p className="category-visibility-hint">
                  {categoryForm.showInPublicMenu === false
                    ? 'این دسته‌بندی و تمام آیتم‌های داخل آن در منوی دیجیتال مشتری نمایش داده نمی‌شوند، اما در POS کاملاً فعال و قابل سفارش هستند.'
                    : 'این دسته‌بندی و آیتم‌های فعال آن هم در منوی دیجیتال مشتری و هم در POS نمایش داده می‌شوند.'}
                </p>
              </div>

              <div className="form-section">
                <h4>تصویر دسته‌بندی (اختیاری)</h4>
                <ImageUploader
                  label="عکس دسته‌بندی"
                  hint="عکس مربعی و تمیز در منوی مشتری کنار نام دسته‌بندی نمایش داده می‌شود."
                  value={categoryForm.imageUrl ?? ''}
                  token={session?.token}
                  onChange={(url) =>
                    setCategoryForm((currentForm) => ({
                      ...currentForm,
                      imageUrl: url ?? '',
                    }))
                  }
                />
              </div>

              <div className="category-modal-actions">
                <GeminiDraftButton
                  section="category"
                  label="پیشنهاد اسلاگ با Gemini"
                  getPayload={() => ({
                    title: categoryForm.name || categoryForm.slug,
                  })}
                  onDraft={(draft) =>
                    setCategoryForm((cur) => ({
                      ...cur,
                      name: cur.name?.trim() ? cur.name : (draft.name ?? cur.name),
                      slug: draft.slug ?? cur.slug,
                    }))
                  }
                />
                <button type="button" className="ghost-button" onClick={closeModal} disabled={saving}>
                  انصراف
                </button>
                {canSave ? (
                  <button type="submit" disabled={saving}>
                    {saving ? 'در حال ذخیره...' : categoryForm.id ? 'ذخیره تغییرات' : 'ایجاد دسته‌بندی'}
                  </button>
                ) : (
                  <span className="table-subtext">فقط مشاهده — ذخیرهٔ دسته‌بندی نیازمند دسترسی مربوطه است.</span>
                )}
              </div>
            </form>
          </div>
        </div>
      ) : null}
    </div>
  )
}
