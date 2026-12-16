import { useCallback, useEffect, useMemo, useState } from 'react'
import { useAdmin } from '../context/AdminContext'
import { apiRequest, getReadableError } from '../utils/adminApi'
import { formatDateTime, toPersianNumber } from '../utils/adminFormatters'
import { toEnglishDigits } from '../utils/persianDigits'
import { ShamsiDatePicker } from '../components/ShamsiDatePicker'
import { hasAnyPermission, hasPermission, PERMISSIONS } from '../utils/adminPermissions'
import './SmartPackagingPage.css'

const EMPTY_CATALOG_FORM = {
  ingredientId: null,
  existingIngredientId: '',
  createMode: 'existing', // 'existing' (pick from Ingredients kind=packaging) | 'new'
  name: '',
  englishName: '',
  code: '',
  unit: 'pieces',
  unitCost: '0',
  customerPrice: '0',
  isChargeable: true,
  category: 'پاکت',
  description: '',
  inventoryTrackingEnabled: true,
  isOptionalAvailable: true,
  isActive: true,
  minAlertQuantity: '10',
}

const EMPTY_RULE_FORM = {
  id: null,
  name: '',
  description: '',
  ruleType: 'OrderLevel',
  priority: '10',
  isActive: true,
  serviceType: 'TakeAway',
  minTotalItems: '',
  menuItemId: '',
  minMenuItemQuantity: '2',
  categoryId: '',
  minCategoryQuantity: '',
  ingredientId: '',
  scope: 'Order',
  quantityMode: 'Fixed',
  quantityValue: '1',
  stepUnits: '2',
  isOptional: false,
  reason: '',
}

function parseNum(value, fallback = 0) {
  if (value === null || value === undefined || value === '') return fallback
  const cleaned = toEnglishDigits(String(value)).replace(/[,،\s]/g, '')
  const num = Number(cleaned)
  return Number.isFinite(num) ? num : fallback
}

function formatToman(v) {
  return `${toPersianNumber(Math.round(Number(v) || 0))} ت`
}

export function SmartPackagingPage() {
  const { session, categoryOptions, menuItemOptions, setMessage, setError } = useAdmin()
  const token = session?.token
  const canCreateCatalog = hasAnyPermission(session, [PERMISSIONS['menu-items'].update, PERMISSIONS.ingredients.create, PERMISSIONS['delivery-methods'].create])
  const canUpdateCatalog = hasAnyPermission(session, [PERMISSIONS['menu-items'].update, PERMISSIONS.ingredients.update, PERMISSIONS['delivery-methods'].update])
  const canDeleteCatalog = hasAnyPermission(session, [PERMISSIONS['menu-items'].update, PERMISSIONS.ingredients.delete, PERMISSIONS['delivery-methods'].delete])
  const canUpdateAssignments = hasPermission(session, PERMISSIONS['menu-items'].update)
  const canSaveRule = hasAnyPermission(session, [PERMISSIONS['menu-items'].update, PERMISSIONS['delivery-methods'].update])
  const canDeleteRule = hasAnyPermission(session, [PERMISSIONS['menu-items'].update, PERMISSIONS['delivery-methods'].delete])

  const [activeTab, setActiveTab] = useState('catalog') // 'catalog' | 'products' | 'rules' | 'analytics'
  const [catalog, setCatalog] = useState([])
  const [products, setProducts] = useState([])
  const [rules, setRules] = useState([])
  const [analytics, setAnalytics] = useState(null)
  const [loading, setLoading] = useState(false)

  // Catalog Editor
  const [catalogForm, setCatalogForm] = useState(EMPTY_CATALOG_FORM)
  const [catalogEditorOpen, setCatalogEditorOpen] = useState(false)
  const [savingCatalog, setSavingCatalog] = useState(false)

  // Product Assignment Editor
  const [productSearch, setProductSearch] = useState('')
  const [editingProduct, setEditingProduct] = useState(null)
  const [productDraftLines, setProductDraftLines] = useState([])
  const [savingProduct, setSavingProduct] = useState(false)

  // Rule Editor
  const [ruleForm, setRuleForm] = useState(EMPTY_RULE_FORM)
  const [ruleEditorOpen, setRuleEditorOpen] = useState(false)
  const [savingRule, setSavingRule] = useState(false)

  // Analytics Date Filter
  const [fromDate, setFromDate] = useState('')
  const [toDate, setToDate] = useState('')

  const activeCatalog = useMemo(() => catalog.filter((c) => c.isActive), [catalog])

  const loadCatalog = useCallback(async () => {
    if (!token) return
    const data = await apiRequest('/admin/smart-packaging/catalog?includeInactive=true', { token })
    setCatalog(Array.isArray(data) ? data : [])
  }, [token])

  const loadProducts = useCallback(async () => {
    if (!token) return
    const data = await apiRequest('/admin/smart-packaging/product-assignments', { token })
    setProducts(Array.isArray(data) ? data : [])
  }, [token])

  const loadRules = useCallback(async () => {
    if (!token) return
    const data = await apiRequest('/admin/smart-packaging/rules', { token })
    setRules(Array.isArray(data) ? data : [])
  }, [token])

  const loadAnalytics = useCallback(async () => {
    if (!token) return
    const params = new URLSearchParams()
    if (fromDate) params.set('from', `${fromDate}T00:00:00+03:30`)
    if (toDate) params.set('to', `${toDate}T23:59:59+03:30`)
    const qs = params.toString() ? `?${params.toString()}` : ''
    const data = await apiRequest(`/admin/smart-packaging/analytics${qs}`, { token })
    setAnalytics(data)
  }, [token, fromDate, toDate])

  useEffect(() => {
    if (!token) return
    setLoading(true)
    Promise.all([loadCatalog(), loadProducts(), loadRules()])
      .catch((err) => setError(getReadableError(err)))
      .finally(() => setLoading(false))
  }, [token, loadCatalog, loadProducts, loadRules, setError])

  useEffect(() => {
    if (activeTab === 'analytics') {
      loadAnalytics().catch((err) => setError(getReadableError(err)))
    }
  }, [activeTab, loadAnalytics, setError])

  // ── Catalog CRUD ────────────────────────────────────────────────────────
  function handlePickExistingPackagingIngredient(ingredientId) {
    const found = catalog.find((c) => c.ingredientId === ingredientId)
    if (!found) {
      setCatalogForm((p) => ({ ...p, existingIngredientId: '' }))
      return
    }
    setCatalogForm((p) => ({
      ...p,
      existingIngredientId: found.ingredientId,
      name: found.name,
      englishName: found.englishName || '',
      code: found.code || '',
      unit: found.unit || 'pieces',
      unitCost: String(Math.round(found.unitCost || 0)),
      customerPrice: String(Math.round(found.customerPrice || found.unitCost || 0)),
      isChargeable: found.isChargeable ?? true,
      category: found.category || 'پاکت',
      description: found.description ?? '',
      inventoryTrackingEnabled: found.inventoryTrackingEnabled ?? true,
      isOptionalAvailable: found.isOptionalAvailable ?? true,
      isActive: found.isActive ?? true,
      minAlertQuantity: String(found.minAlertQuantity ?? 0),
    }))
  }

  async function handleSaveCatalog(e) {
    e.preventDefault()
    if (catalogForm.ingredientId ? !canUpdateCatalog : !canCreateCatalog) {
      setError('برای ذخیرهٔ قلم بسته‌بندی دسترسی کافی ندارید.')
      return
    }
    if (savingCatalog) return
    if (!catalogForm.ingredientId && catalogForm.createMode === 'existing' && !catalogForm.existingIngredientId) {
      setError('لطفاً یک قلم بسته‌بندی از لیست مواد اولیه انتخاب کنید.')
      return
    }
    if (!catalogForm.name.trim()) return
    setSavingCatalog(true)
    setError('')
    const body = {
      existingIngredientId: !catalogForm.ingredientId && catalogForm.createMode === 'existing'
        ? catalogForm.existingIngredientId
        : null,
      name: catalogForm.name.trim(),
      englishName: catalogForm.englishName.trim() || null,
      code: catalogForm.code.trim() || null,
      unit: catalogForm.unit || 'pieces',
      unitCost: Math.max(0, parseNum(catalogForm.unitCost, 0)),
      customerPrice: Math.max(0, parseNum(catalogForm.customerPrice, 0)),
      isChargeable: Boolean(catalogForm.isChargeable),
      category: catalogForm.category.trim() || 'عمومی',
      description: catalogForm.description.trim() || null,
      inventoryTrackingEnabled: Boolean(catalogForm.inventoryTrackingEnabled),
      isOptionalAvailable: Boolean(catalogForm.isOptionalAvailable),
      isActive: Boolean(catalogForm.isActive),
      minAlertQuantity: Math.max(0, parseNum(catalogForm.minAlertQuantity, 0)),
    }
    try {
      if (catalogForm.ingredientId) {
        await apiRequest(`/admin/smart-packaging/catalog/${catalogForm.ingredientId}`, {
          method: 'PUT',
          token,
          body,
        })
        setMessage(`قلم بسته‌بندی «${body.name}» به‌روزرسانی شد.`)
      } else {
        await apiRequest('/admin/smart-packaging/catalog', {
          method: 'POST',
          token,
          body,
        })
        setMessage(`قلم بسته‌بندی «${body.name}» به کاتالوگ اضافه شد.`)
      }
      setCatalogEditorOpen(false)
      setCatalogForm(EMPTY_CATALOG_FORM)
      await loadCatalog()
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setSavingCatalog(false)
    }
  }

  async function handleDeleteCatalog(item) {
    if (!canDeleteCatalog) {
      setError('برای حذف/غیرفعال‌سازی قلم بسته‌بندی دسترسی کافی ندارید.')
      return
    }
    if (!window.confirm(`آیا قلم «${item.name}» غیرفعال/حذف شود؟`)) return
    try {
      const res = await apiRequest(`/admin/smart-packaging/catalog/${item.ingredientId}`, {
        method: 'DELETE',
        token,
      })
      setMessage(res?.message || 'انجام شد.')
      await loadCatalog()
    } catch (err) {
      setError(getReadableError(err))
    }
  }

  // ── Product Assignments CRUD ────────────────────────────────────────────
  function encodeVariantTarget(variantSizeKey, menuItemOptionId) {
    if (menuItemOptionId) return `option:${menuItemOptionId}`
    if (variantSizeKey) return `size:${variantSizeKey.toLowerCase()}`
    return ''
  }

  function decodeVariantTarget(target) {
    if (!target) return { variantSizeKey: null, menuItemOptionId: null }
    if (target.startsWith('size:')) return { variantSizeKey: target.slice(5), menuItemOptionId: null }
    if (target.startsWith('option:')) return { variantSizeKey: null, menuItemOptionId: target.slice(7) }
    return { variantSizeKey: null, menuItemOptionId: null }
  }

  function openProductEditor(prod) {
    if (!canUpdateAssignments) {
      setError('برای ویرایش بسته‌بندی محصولات به دسترسی ویرایش آیتم‌های منو نیاز دارید.')
      return
    }
    setEditingProduct(prod)
    setProductDraftLines(
      prod.lines.length > 0
        ? prod.lines.map((l) => ({
            ingredientId: l.ingredientId,
            variantTarget: encodeVariantTarget(l.variantSizeKey, l.menuItemOptionId),
            quantity: String(l.quantity),
            customerPriceOverride: l.customerPriceOverride != null ? String(Math.round(l.customerPriceOverride)) : '',
            isChargeable: Boolean(l.isChargeable),
            isDefault: Boolean(l.isDefault),
            isActive: Boolean(l.isActive),
            applyOnTakeAwayOnly: Boolean(l.applyOnTakeAwayOnly),
            note: l.note ?? '',
          }))
        : [
            {
              ingredientId: activeCatalog[0]?.ingredientId ?? '',
              variantTarget: '',
              quantity: '1',
              customerPriceOverride: '',
              isChargeable: true,
              isDefault: true,
              isActive: true,
              applyOnTakeAwayOnly: true,
              note: '',
            },
          ],
    )
  }

  async function handleSaveProductAssignments(e) {
    e.preventDefault()
    if (!canUpdateAssignments) {
      setError('برای ذخیرهٔ بسته‌بندی محصولات به دسترسی ویرایش آیتم‌های منو نیاز دارید.')
      return
    }
    if (!editingProduct || savingProduct) return
    setSavingProduct(true)
    setError('')
    try {
      await apiRequest(`/admin/smart-packaging/product-assignments/${editingProduct.menuItemId}`, {
        method: 'PUT',
        token,
        body: {
          lines: productDraftLines
            .filter((l) => l.ingredientId && parseNum(l.quantity, 0) > 0)
            .map((l) => {
              const { variantSizeKey, menuItemOptionId } = decodeVariantTarget(l.variantTarget)
              return {
                ingredientId: l.ingredientId,
                quantity: parseNum(l.quantity, 1),
                customerPriceOverride: l.customerPriceOverride !== '' ? Math.max(0, parseNum(l.customerPriceOverride, 0)) : null,
                isChargeable: Boolean(l.isChargeable),
                isDefault: Boolean(l.isDefault),
                isActive: Boolean(l.isActive),
                applyOnTakeAwayOnly: Boolean(l.applyOnTakeAwayOnly),
                note: l.note?.trim() || null,
                variantSizeKey,
                menuItemOptionId,
              }
            }),
        },
      })
      setMessage(`بسته‌بندی اختصاصی «${editingProduct.persianName}» ذخیره شد.`)
      setEditingProduct(null)
      await loadProducts()
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setSavingProduct(false)
    }
  }

  // ── Rules CRUD ──────────────────────────────────────────────────────────
  function openRuleEdit(rule) {
    const cond = rule.condition || {}
    const act = (rule.actions && rule.actions[0]) || {}
    setRuleForm({
      id: rule.id,
      name: rule.name,
      description: rule.description ?? '',
      ruleType: rule.ruleType || 'OrderLevel',
      priority: String(rule.priority ?? 10),
      isActive: Boolean(rule.isActive),
      serviceType: cond.serviceType ?? 'TakeAway',
      minTotalItems: cond.minTotalItems != null ? String(cond.minTotalItems) : '',
      menuItemId: cond.menuItemId ?? '',
      minMenuItemQuantity: cond.minMenuItemQuantity != null ? String(cond.minMenuItemQuantity) : '2',
      categoryId: cond.categoryId ?? '',
      minCategoryQuantity: cond.minCategoryQuantity != null ? String(cond.minCategoryQuantity) : '',
      ingredientId: act.ingredientId ?? '',
      scope: act.scope === 2 || act.scope === 'Optional' ? 'Optional' : 'Order',
      quantityMode: act.quantityMode || 'Fixed',
      quantityValue: String(act.quantityValue ?? 1),
      stepUnits: String(act.stepUnits ?? 2),
      isOptional: Boolean(act.isOptional),
      reason: act.reason ?? '',
    })
    setRuleEditorOpen(true)
  }

  async function handleSaveRule(e) {
    e.preventDefault()
    if (!canSaveRule) {
      setError('برای ذخیرهٔ قانون بسته‌بندی دسترسی کافی ندارید.')
      return
    }
    if (!ruleForm.name.trim() || !ruleForm.ingredientId || savingRule) return
    setSavingRule(true)
    setError('')
    const body = {
      name: ruleForm.name.trim(),
      description: ruleForm.description.trim() || null,
      ruleType: ruleForm.ruleType,
      priority: Math.max(0, Math.round(parseNum(ruleForm.priority, 10))),
      isActive: Boolean(ruleForm.isActive),
      effectiveFrom: null,
      effectiveTo: null,
      condition: {
        serviceType: ruleForm.serviceType || null,
        minTotalItems: ruleForm.minTotalItems ? Math.max(1, Math.round(parseNum(ruleForm.minTotalItems, 1))) : null,
        menuItemId: ruleForm.menuItemId || null,
        minMenuItemQuantity: ruleForm.menuItemId ? Math.max(1, Math.round(parseNum(ruleForm.minMenuItemQuantity, 1))) : null,
        categoryId: ruleForm.categoryId || null,
        minCategoryQuantity: ruleForm.categoryId ? Math.max(1, Math.round(parseNum(ruleForm.minCategoryQuantity, 1))) : null,
      },
      actions: [
        {
          ingredientId: ruleForm.ingredientId,
          scope: ruleForm.scope === 'Optional' ? 2 : 1,
          quantityMode: ruleForm.quantityMode,
          quantityValue: Math.max(0.01, parseNum(ruleForm.quantityValue, 1)),
          stepUnits: Math.max(1, Math.round(parseNum(ruleForm.stepUnits, 1))),
          isOptional: Boolean(ruleForm.isOptional),
          reason: ruleForm.reason.trim() || ruleForm.name.trim(),
        },
      ],
    }

    try {
      if (ruleForm.id) {
        await apiRequest(`/admin/smart-packaging/rules/${ruleForm.id}`, { method: 'PUT', token, body })
        setMessage(`قانون «${body.name}» به‌روزرسانی شد.`)
      } else {
        await apiRequest('/admin/smart-packaging/rules', { method: 'POST', token, body })
        setMessage(`قانون هوشمند «${body.name}» ایجاد شد.`)
      }
      setRuleEditorOpen(false)
      setRuleForm(EMPTY_RULE_FORM)
      await loadRules()
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setSavingRule(false)
    }
  }

  async function handleDeleteRule(rule) {
    if (!canDeleteRule) {
      setError('برای حذف قانون بسته‌بندی دسترسی کافی ندارید.')
      return
    }
    if (!window.confirm(`قانون «${rule.name}» حذف شود؟`)) return
    try {
      await apiRequest(`/admin/smart-packaging/rules/${rule.id}`, { method: 'DELETE', token })
      setMessage('قانون حذف شد.')
      await loadRules()
    } catch (err) {
      setError(getReadableError(err))
    }
  }

  const filteredProducts = useMemo(() => {
    const q = productSearch.trim().toLowerCase()
    if (!q) return products
    return products.filter(
      (p) => p.persianName.toLowerCase().includes(q) || p.categoryName.toLowerCase().includes(q),
    )
  }, [products, productSearch])

  return (
    <div className="sp-hub">
      <header className="sp-header">
        <div className="sp-header-top">
          <div>
            <h1 className="sp-title">📦 مدیریت بسته‌بندی هوشمند (Smart Packaging)</h1>
            <p className="sp-sub">
              کاتالوگ مرکزی، بسته‌بندی اختصاصی محصولات، موتور قوانین سطح سفارش (بیرون‌بر / ترکیبی) و گزارش سود و انبار — همه در یک صفحه واحد
            </p>
          </div>
          {activeTab === 'catalog' && canCreateCatalog && (
            <button
              type="button"
              className="sp-btn sp-btn-primary"
              onClick={() => {
                setCatalogForm(EMPTY_CATALOG_FORM)
                setCatalogEditorOpen(true)
              }}
            >
              + افزودن قلم بسته‌بندی
            </button>
          )}
          {activeTab === 'rules' && canSaveRule && (
            <button
              type="button"
              className="sp-btn sp-btn-primary"
              onClick={() => {
                setRuleForm({ ...EMPTY_RULE_FORM, ingredientId: activeCatalog[0]?.ingredientId ?? '' })
                setRuleEditorOpen(true)
              }}
            >
              + تعریف قانون جدید
            </button>
          )}
        </div>

        <nav className="sp-tabs">
          <button type="button" className={`sp-tab ${activeTab === 'catalog' ? 'is-active' : ''}`} onClick={() => setActiveTab('catalog')}>
            ۱. کاتالوگ بسته‌بندی ({toPersianNumber(catalog.length)})
          </button>
          <button type="button" className={`sp-tab ${activeTab === 'products' ? 'is-active' : ''}`} onClick={() => setActiveTab('products')}>
            ۲. بسته‌بندی محصولات ({toPersianNumber(products.filter((p) => p.lines.length > 0).length)})
          </button>
          <button type="button" className={`sp-tab ${activeTab === 'rules' ? 'is-active' : ''}`} onClick={() => setActiveTab('rules')}>
            ۳. قوانین هوشمند ({toPersianNumber(rules.length)})
          </button>
          <button type="button" className={`sp-tab ${activeTab === 'analytics' ? 'is-active' : ''}`} onClick={() => setActiveTab('analytics')}>
            ۴. گزارش‌ها و Audit Log
          </button>
        </nav>
      </header>

      {/* ════════════════ TAB 1: CATALOG ════════════════ */}
      {activeTab === 'catalog' && (
        <section className="sp-card">
          {catalogEditorOpen && (
            <form className="sp-form-grid" onSubmit={handleSaveCatalog}>
              {!catalogForm.ingredientId && (
                <div style={{ gridColumn: '1 / -1', display: 'flex', flexWrap: 'wrap', alignItems: 'center', justifyContent: 'space-between', gap: 10 }}>
                  <div style={{ display: 'flex', gap: 6 }}>
                    <button
                      type="button"
                      className={`sp-btn sp-btn-sm ${catalogForm.createMode === 'existing' ? 'sp-btn-primary' : ''}`}
                      onClick={() => setCatalogForm((p) => ({ ...p, createMode: 'existing' }))}
                    >
                      انتخاب از مواد اولیه (دسته بسته‌بندی)
                    </button>
                    <button
                      type="button"
                      className={`sp-btn sp-btn-sm ${catalogForm.createMode === 'new' ? 'sp-btn-primary' : ''}`}
                      onClick={() => setCatalogForm((p) => ({ ...EMPTY_CATALOG_FORM, createMode: 'new' }))}
                    >
                      + ثبت قلم کاملاً جدید
                    </button>
                  </div>
                  {catalogForm.createMode === 'existing' && (
                    <div className="sp-field" style={{ flex: '1 1 280px', maxWidth: 420 }}>
                      <select
                        className="sp-input"
                        required
                        value={catalogForm.existingIngredientId}
                        onChange={(e) => handlePickExistingPackagingIngredient(e.target.value)}
                      >
                        <option value="">-- انتخاب قلم بسته‌بندی از مواد اولیه ({toPersianNumber(catalog.length)} مورد) --</option>
                        {catalog.map((c) => (
                          <option key={c.ingredientId} value={c.ingredientId}>
                            {c.name} — بهای تمام‌شده: {formatToman(c.unitCost)} {c.hasProfile ? '(تنظیم‌شده ✓)' : '(جدید)'}
                          </option>
                        ))}
                      </select>
                    </div>
                  )}
                </div>
              )}
              <div className="sp-field">
                <label>نام بسته‌بندی *</label>
                <input className="sp-input" required value={catalogForm.name} onChange={(e) => setCatalogForm((p) => ({ ...p, name: e.target.value }))} placeholder="مثلاً پاکت پنجره‌ای" />
              </div>
              <div className="sp-field">
                <label>کد یکتا (SKU)</label>
                <input className="sp-input" value={catalogForm.code} onChange={(e) => setCatalogForm((p) => ({ ...p, code: e.target.value }))} placeholder="مثلاً PKG-BAG-01" />
              </div>
              <div className="sp-field">
                <label>دسته‌بندی</label>
                <input className="sp-input" value={catalogForm.category} onChange={(e) => setCatalogForm((p) => ({ ...p, category: e.target.value }))} placeholder="پاکت / جعبه / هولدر / کاتلری" />
              </div>
              <div className="sp-field">
                <label>بهای تمام‌شده برای کافه (تومان)</label>
                <input className="sp-input" inputMode="numeric" value={catalogForm.unitCost} onChange={(e) => setCatalogForm((p) => ({ ...p, unitCost: e.target.value }))} />
              </div>
              <div className="sp-field">
                <label>مبلغ دریافتی از مشتری (تومان)</label>
                <input className="sp-input" inputMode="numeric" value={catalogForm.customerPrice} onChange={(e) => setCatalogForm((p) => ({ ...p, customerPrice: e.target.value }))} />
              </div>
              <div className="sp-toggles">
                <label className="sp-toggle-label">
                  <input type="checkbox" checked={catalogForm.isChargeable} onChange={(e) => setCatalogForm((p) => ({ ...p, isChargeable: e.target.checked }))} />
                  <span>مشمول هزینه برای مشتری</span>
                </label>
                <label className="sp-toggle-label">
                  <input type="checkbox" checked={catalogForm.inventoryTrackingEnabled} onChange={(e) => setCatalogForm((p) => ({ ...p, inventoryTrackingEnabled: e.target.checked }))} />
                  <span>کنترل و کسر خودکار از انبار</span>
                </label>
                <label className="sp-toggle-label">
                  <input type="checkbox" checked={catalogForm.isOptionalAvailable} onChange={(e) => setCatalogForm((p) => ({ ...p, isOptionalAvailable: e.target.checked }))} />
                  <span>قابل انتخاب دستی در POS</span>
                </label>
                <label className="sp-toggle-label">
                  <input type="checkbox" checked={catalogForm.isActive} onChange={(e) => setCatalogForm((p) => ({ ...p, isActive: e.target.checked }))} />
                  <span>فعال</span>
                </label>
              </div>
              <div style={{ gridColumn: '1 / -1', display: 'flex', justifyContent: 'flex-end', gap: 8 }}>
                <button type="button" className="sp-btn" onClick={() => setCatalogEditorOpen(false)}>انصراف</button>
                {(catalogForm.ingredientId ? canUpdateCatalog : canCreateCatalog) ? (
                  <button type="submit" className="sp-btn sp-btn-primary" disabled={savingCatalog}>
                    {savingCatalog ? 'در حال ذخیره...' : 'ذخیره در کاتالوگ'}
                  </button>
                ) : (
                  <span style={{ fontSize: 12, opacity: 0.75 }}>فقط مشاهده — دسترسی ذخیره ندارید.</span>
                )}
              </div>
            </form>
          )}

          {loading ? (
            <div className="sp-empty">در حال بارگذاری کاتالوگ...</div>
          ) : catalog.length === 0 ? (
            <div className="sp-empty">هنوز قلم بسته‌بندی تعریف نشده است.</div>
          ) : (
            <div className="sp-table-wrap">
              <table className="sp-table">
                <thead>
                  <tr>
                    <th>کد</th>
                    <th>نام قلم</th>
                    <th>دسته</th>
                    <th>بهای تمام‌شده کافه</th>
                    <th>قیمت مشتری</th>
                    <th>حاشیه هر عدد</th>
                    <th>موجودی انبار</th>
                    <th>وضعیت</th>
                    <th>عملیات</th>
                  </tr>
                </thead>
                <tbody>
                  {catalog.map((item) => (
                    <tr key={item.ingredientId} style={{ opacity: item.isActive ? 1 : 0.55 }}>
                      <td><code dir="ltr">{item.code}</code></td>
                      <td><strong>{item.name}</strong></td>
                      <td><span className="sp-pill">{item.category}</span></td>
                      <td>{formatToman(item.unitCost)}</td>
                      <td>
                        {item.isChargeable ? (
                          <strong>{formatToman(item.customerPrice)}</strong>
                        ) : (
                          <span className="sp-pill is-warn">رایگان برای مشتری</span>
                        )}
                      </td>
                      <td>
                        <span className={`sp-pill ${item.marginPerUnit >= 0 ? 'is-ok' : 'is-bad'}`}>
                          {formatToman(item.marginPerUnit)}
                        </span>
                      </td>
                      <td>
                        {item.inventoryTrackingEnabled ? toPersianNumber(item.currentStock) : 'بدون انبار'}
                      </td>
                      <td>
                        <span className={`sp-pill ${item.isActive ? 'is-ok' : 'is-bad'}`}>
                          {item.isActive ? 'فعال' : 'غیرفعال'}
                        </span>
                      </td>
                      <td style={{ display: 'flex', gap: 6 }}>
                        {canUpdateCatalog ? (
                        <button
                          type="button"
                          className="sp-btn sp-btn-sm"
                          onClick={() => {
                            setCatalogForm({
                              ingredientId: item.ingredientId,
                              existingIngredientId: item.ingredientId,
                              createMode: 'existing',
                              name: item.name,
                              englishName: item.englishName,
                              code: item.code,
                              unit: item.unit,
                              unitCost: String(Math.round(item.unitCost)),
                              customerPrice: String(Math.round(item.customerPrice)),
                              isChargeable: item.isChargeable,
                              category: item.category,
                              description: item.description ?? '',
                              inventoryTrackingEnabled: item.inventoryTrackingEnabled,
                              isOptionalAvailable: item.isOptionalAvailable,
                              isActive: item.isActive,
                              minAlertQuantity: String(item.minAlertQuantity),
                            })
                            setCatalogEditorOpen(true)
                          }}
                        >
                          ویرایش
                        </button>
                        ) : null}
                        {canDeleteCatalog ? (
                          <button type="button" className="sp-btn sp-btn-sm sp-btn-danger" onClick={() => handleDeleteCatalog(item)}>
                            {item.orderUsageCount > 0 || item.productUsageCount > 0 ? 'غیرفعال' : 'حذف'}
                          </button>
                        ) : null}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </section>
      )}

      {/* ════════════════ TAB 2: PRODUCT-LEVEL PACKAGING ════════════════ */}
      {activeTab === 'products' && (
        <section className="sp-card sp-prod-section">
          <div className="sp-card-head">
            <div>
              <h3>بسته‌بندی محصولات</h3>
              <p className="sp-sub">روی هر محصول بزنید تا همان‌جا زیر خودش ویرایش شود</p>
            </div>
            <input
              className="sp-input sp-prod-search"
              placeholder="جستجوی محصول یا دسته..."
              value={productSearch}
              onChange={(e) => setProductSearch(e.target.value)}
            />
          </div>

          {filteredProducts.length === 0 ? (
            <div className="sp-empty">محصولی با این جستجو یافت نشد.</div>
          ) : (
            <div className="sp-prod-list">
              {filteredProducts.map((p) => {
                const isOpen = editingProduct?.menuItemId === p.menuItemId
                const hasVariants = (p.availableVariants?.length ?? 0) > 0
                return (
                  <div key={p.menuItemId} className={`sp-prod-row${isOpen ? ' is-open' : ''}`}>
                    <div className="sp-prod-summary">
                      <div className="sp-prod-info">
                        <div className="sp-prod-title-line">
                          <strong className="sp-prod-name">{p.persianName}</strong>
                          <span className="sp-prod-cat">{p.categoryName}</span>
                        </div>
                        <div className="sp-prod-chips">
                          {p.lines.length === 0 ? (
                            <span className="sp-prod-empty-hint">بدون بسته‌بندی</span>
                          ) : (
                            p.lines.map((l) => (
                              <span key={l.id} className="sp-pill is-ok sp-prod-chip">
                                {l.packagingName}
                                {l.variantLabel ? ` · ${l.variantLabel}` : ''} × {toPersianNumber(l.quantity)}
                                {' · '}
                                {l.isChargeable ? formatToman(l.effectiveCustomerPrice) : 'رایگان'}
                              </span>
                            ))
                          )}
                        </div>
                      </div>
                      {canUpdateAssignments ? (
                        <button
                          type="button"
                          className={`sp-btn sp-btn-sm${isOpen ? ' sp-btn-active' : ''}`}
                          onClick={() => (isOpen ? setEditingProduct(null) : openProductEditor(p))}
                        >
                          {isOpen ? 'بستن' : p.lines.length > 0 ? 'ویرایش' : '+ افزودن'}
                        </button>
                      ) : null}
                    </div>

                    {isOpen && (
                      <form className="sp-prod-inline-editor" onSubmit={handleSaveProductAssignments}>
                        <div className="sp-prod-inline-lines">
                          {productDraftLines.map((line, idx) => (
                            <div
                              key={idx}
                              className={`sp-prod-draft-row${hasVariants ? ' has-variants' : ''}`}
                            >
                              <select
                                className="sp-input"
                                value={line.ingredientId}
                                onChange={(e) =>
                                  setProductDraftLines((prev) =>
                                    prev.map((r, i) => (i === idx ? { ...r, ingredientId: e.target.value } : r)),
                                  )
                                }
                              >
                                <option value="">-- انتخاب بسته‌بندی --</option>
                                {activeCatalog.map((c) => (
                                  <option key={c.ingredientId} value={c.ingredientId}>
                                    {c.name} ({c.isChargeable ? formatToman(c.customerPrice) : 'رایگان'})
                                  </option>
                                ))}
                              </select>

                              {hasVariants && (
                                <select
                                  className="sp-input"
                                  title="اعمال روی سایز یا آپشن خاص"
                                  value={line.variantTarget ?? ''}
                                  onChange={(e) =>
                                    setProductDraftLines((prev) =>
                                      prev.map((r, i) => (i === idx ? { ...r, variantTarget: e.target.value } : r)),
                                    )
                                  }
                                >
                                  <option value="">همه سایزها</option>
                                  {p.availableVariants.map((v) => {
                                    const val = encodeVariantTarget(v.variantSizeKey, v.menuItemOptionId)
                                    return (
                                      <option key={val} value={val}>
                                        {v.label}
                                      </option>
                                    )
                                  })}
                                </select>
                              )}

                              <input
                                className="sp-input"
                                inputMode="decimal"
                                placeholder="ضریب"
                                title="تعداد مصرف به ازای هر ۱ عدد محصول"
                                value={line.quantity}
                                onChange={(e) =>
                                  setProductDraftLines((prev) =>
                                    prev.map((r, i) => (i === idx ? { ...r, quantity: e.target.value } : r)),
                                  )
                                }
                              />

                              <input
                                className="sp-input"
                                inputMode="numeric"
                                placeholder="قیمت دلخواه"
                                title="خالی = قیمت کاتالوگ"
                                value={line.customerPriceOverride}
                                onChange={(e) =>
                                  setProductDraftLines((prev) =>
                                    prev.map((r, i) => (i === idx ? { ...r, customerPriceOverride: e.target.value } : r)),
                                  )
                                }
                              />

                              <div className="sp-prod-draft-flags">
                                <label className="sp-toggle-label">
                                  <input
                                    type="checkbox"
                                    checked={line.isChargeable}
                                    onChange={(e) =>
                                      setProductDraftLines((prev) =>
                                        prev.map((r, i) => (i === idx ? { ...r, isChargeable: e.target.checked } : r)),
                                      )
                                    }
                                  />
                                  <span>پولی</span>
                                </label>
                                <label className="sp-toggle-label">
                                  <input
                                    type="checkbox"
                                    checked={line.applyOnTakeAwayOnly}
                                    onChange={(e) =>
                                      setProductDraftLines((prev) =>
                                        prev.map((r, i) => (i === idx ? { ...r, applyOnTakeAwayOnly: e.target.checked } : r)),
                                      )
                                    }
                                  />
                                  <span>بیرون‌بر</span>
                                </label>
                                <button
                                  type="button"
                                  className="sp-btn sp-btn-sm sp-btn-danger"
                                  title="حذف این ردیف"
                                  onClick={() => setProductDraftLines((prev) => prev.filter((_, i) => i !== idx))}
                                >
                                  حذف
                                </button>
                              </div>
                            </div>
                          ))}
                        </div>

                        <div className="sp-prod-inline-actions">
                          <button
                            type="button"
                            className="sp-btn sp-btn-sm"
                            onClick={() =>
                              setProductDraftLines((prev) => [
                                ...prev,
                                {
                                  ingredientId: activeCatalog[0]?.ingredientId ?? '',
                                  variantTarget: '',
                                  quantity: '1',
                                  customerPriceOverride: '',
                                  isChargeable: true,
                                  isDefault: true,
                                  isActive: true,
                                  applyOnTakeAwayOnly: true,
                                  note: '',
                                },
                              ])
                            }
                          >
                            + افزودن قلم
                          </button>
                          <div className="sp-prod-inline-save-group">
                            <button
                              type="button"
                              className="sp-btn sp-btn-sm"
                              onClick={() => setEditingProduct(null)}
                            >
                              انصراف
                            </button>
                            <button type="submit" className="sp-btn sp-btn-primary sp-btn-sm" disabled={savingProduct}>
                              {savingProduct ? 'در حال ذخیره...' : 'ذخیره'}
                            </button>
                          </div>
                        </div>
                      </form>
                    )}
                  </div>
                )
              })}
            </div>
          )}
        </section>
      )}

      {/* ════════════════ TAB 3: RULES ENGINE ════════════════ */}
      {activeTab === 'rules' && (
        <section className="sp-card">
          {ruleEditorOpen && (
            <form className="sp-form-grid" onSubmit={handleSaveRule}>
              <div className="sp-field">
                <label>نام قانون *</label>
                <input className="sp-input" required value={ruleForm.name} onChange={(e) => setRuleForm((p) => ({ ...p, name: e.target.value }))} placeholder="مثلاً پاکت کرافت برای بیش از ۱ کروسان" />
              </div>
              <div className="sp-field">
                <label>اولویت اجرا (عدد کمتر = اولویت بالاتر)</label>
                <input className="sp-input" inputMode="numeric" value={ruleForm.priority} onChange={(e) => setRuleForm((p) => ({ ...p, priority: e.target.value }))} />
              </div>
              <div className="sp-field">
                <label>شرط نوع سفارش</label>
                <select className="sp-input" value={ruleForm.serviceType} onChange={(e) => setRuleForm((p) => ({ ...p, serviceType: e.target.value }))}>
                  <option value="TakeAway">فقط بیرون‌بر (TakeAway)</option>
                  <option value="DineIn">فقط سالن (DineIn)</option>
                  <option value="">همه سفارش‌ها</option>
                </select>
              </div>
              <div className="sp-field">
                <label>حداقل تعداد کل اقلام سفارش (اختیاری)</label>
                <input className="sp-input" inputMode="numeric" placeholder="مثلاً 2" value={ruleForm.minTotalItems} onChange={(e) => setRuleForm((p) => ({ ...p, minTotalItems: e.target.value }))} />
              </div>
              <div className="sp-field">
                <label>شرط محصول خاص (اختیاری)</label>
                <select className="sp-input" value={ruleForm.menuItemId} onChange={(e) => setRuleForm((p) => ({ ...p, menuItemId: e.target.value }))}>
                  <option value="">— بدون محدودیت محصول —</option>
                  {(menuItemOptions ?? []).map((m) => (
                    <option key={m.id} value={m.id}>{m.persianName || m.name}</option>
                  ))}
                </select>
              </div>
              {ruleForm.menuItemId && (
                <div className="sp-field">
                  <label>حداقل تعداد این محصول</label>
                  <input className="sp-input" inputMode="numeric" value={ruleForm.minMenuItemQuantity} onChange={(e) => setRuleForm((p) => ({ ...p, minMenuItemQuantity: e.target.value }))} />
                </div>
              )}
              <div className="sp-field">
                <label>شرط دسته‌بندی (اختیاری)</label>
                <select className="sp-input" value={ruleForm.categoryId} onChange={(e) => setRuleForm((p) => ({ ...p, categoryId: e.target.value }))}>
                  <option value="">— بدون محدودیت دسته —</option>
                  {(categoryOptions ?? []).map((c) => (
                    <option key={c.id} value={c.id}>{c.name || c.label}</option>
                  ))}
                </select>
              </div>
              {ruleForm.categoryId && (
                <div className="sp-field">
                  <label>حداقل تعداد در این دسته</label>
                  <input className="sp-input" inputMode="numeric" value={ruleForm.minCategoryQuantity} onChange={(e) => setRuleForm((p) => ({ ...p, minCategoryQuantity: e.target.value }))} />
                </div>
              )}
              <div className="sp-field">
                <label>بسته‌بندی پیشنهادی *</label>
                <select className="sp-input" required value={ruleForm.ingredientId} onChange={(e) => setRuleForm((p) => ({ ...p, ingredientId: e.target.value }))}>
                  <option value="">-- انتخاب کنید --</option>
                  {activeCatalog.map((c) => (
                    <option key={c.ingredientId} value={c.ingredientId}>{c.name}</option>
                  ))}
                </select>
              </div>
              <div className="sp-field">
                <label>نحوه محاسبه تعداد</label>
                <select className="sp-input" value={ruleForm.quantityMode} onChange={(e) => setRuleForm((p) => ({ ...p, quantityMode: e.target.value }))}>
                  <option value="Fixed">ثابت برای هر سفارش (مثلاً ۱ عدد)</option>
                  <option value="PerMatchingUnit">به ازای هر عدد محصول منطبق</option>
                  <option value="PerNMatchingUnits">به ازای هر N عدد (مثلاً هر ۲ نوشیدنی ۱ هولدر)</option>
                  <option value="PerOrderItem">به ازای هر قلم کل سفارش</option>
                </select>
              </div>
              <div className="sp-field">
                <label>مقدار / تعداد</label>
                <input className="sp-input" inputMode="decimal" value={ruleForm.quantityValue} onChange={(e) => setRuleForm((p) => ({ ...p, quantityValue: e.target.value }))} />
              </div>
              {ruleForm.quantityMode === 'PerNMatchingUnits' && (
                <div className="sp-field">
                  <label>گام تعداد (N)</label>
                  <input className="sp-input" inputMode="numeric" value={ruleForm.stepUnits} onChange={(e) => setRuleForm((p) => ({ ...p, stepUnits: e.target.value }))} />
                </div>
              )}
              <div className="sp-field">
                <label>توضیح علت پیشنهاد در POS</label>
                <input className="sp-input" value={ruleForm.reason} onChange={(e) => setRuleForm((p) => ({ ...p, reason: e.target.value }))} placeholder="مثلاً حمل چند محصول" />
              </div>
              <div className="sp-toggles">
                <label className="sp-toggle-label">
                  <input type="checkbox" checked={ruleForm.isActive} onChange={(e) => setRuleForm((p) => ({ ...p, isActive: e.target.checked }))} />
                  <span>قانون فعال باشد</span>
                </label>
              </div>
              <div style={{ gridColumn: '1 / -1', display: 'flex', justifyContent: 'flex-end', gap: 8 }}>
                <button type="button" className="sp-btn" onClick={() => setRuleEditorOpen(false)}>انصراف</button>
                {canSaveRule ? (
                  <button type="submit" className="sp-btn sp-btn-primary" disabled={savingRule}>
                    {savingRule ? 'در حال ذخیره...' : 'ذخیره قانون'}
                  </button>
                ) : (
                  <span style={{ fontSize: 12, opacity: 0.75 }}>فقط مشاهده — دسترسی ذخیره ندارید.</span>
                )}
              </div>
            </form>
          )}

          {rules.length === 0 ? (
            <div className="sp-empty">هنوز قانونی تعریف نشده است. مثلاً قانون «پاکت کرافت برای بیش از ۱ کروسان» یا «هولدر برای نوشیدنی» بسازید.</div>
          ) : (
            <div className="sp-table-wrap">
              <table className="sp-table">
                <thead>
                  <tr>
                    <th>اولویت</th>
                    <th>نام قانون</th>
                    <th>شرط</th>
                    <th>عملیات پیشنهادی</th>
                    <th>وضعیت</th>
                    <th>مدیریت</th>
                  </tr>
                </thead>
                <tbody>
                  {rules.map((r) => {
                    const act = r.actions?.[0]
                    const pkg = catalog.find((c) => c.ingredientId === act?.ingredientId)
                    return (
                      <tr key={r.id}>
                        <td><strong>{toPersianNumber(r.priority)}</strong></td>
                        <td><strong>{r.name}</strong></td>
                        <td>
                          <span className="sp-pill">
                            {r.condition?.serviceType === 'TakeAway' ? 'بیرون‌بر' : r.condition?.serviceType === 'DineIn' ? 'سالن' : 'همه'}
                            {r.condition?.minTotalItems ? ` · حداقل ${toPersianNumber(r.condition.minTotalItems)} قلم` : ''}
                          </span>
                        </td>
                        <td>
                          {pkg?.name ?? 'بسته‌بندی'} × {toPersianNumber(act?.quantityValue ?? 1)} ({act?.quantityMode === 'PerNMatchingUnits' ? `هر ${toPersianNumber(act.stepUnits)} عدد` : act?.quantityMode === 'PerMatchingUnit' ? 'به ازای هر عدد' : 'ثابت'})
                        </td>
                        <td>
                          <span className={`sp-pill ${r.isActive ? 'is-ok' : 'is-bad'}`}>{r.isActive ? 'فعال' : 'غیرفعال'}</span>
                        </td>
                        <td style={{ display: 'flex', gap: 6 }}>
                          {canSaveRule ? (
                            <button type="button" className="sp-btn sp-btn-sm" onClick={() => openRuleEdit(r)}>ویرایش</button>
                          ) : null}
                          {canDeleteRule ? (
                            <button type="button" className="sp-btn sp-btn-sm sp-btn-danger" onClick={() => handleDeleteRule(r)}>حذف</button>
                          ) : null}
                          {!canSaveRule && !canDeleteRule ? <span style={{ fontSize: 12, opacity: 0.75 }}>—</span> : null}
                        </td>
                      </tr>
                    )
                  })}
                </tbody>
              </table>
            </div>
          )}
        </section>
      )}

      {/* ════════════════ TAB 4: ANALYTICS & AUDIT LOG ════════════════ */}
      {activeTab === 'analytics' && (
        <div style={{ display: 'flex', flexDirection: 'column', gap: 14 }}>
          <section className="sp-card">
            <div className="sp-card-head">
              <h3>گزارش تحلیلی مصرف و سودآوری بسته‌بندی</h3>
              <div style={{ display: 'flex', flexWrap: 'wrap', gap: 8, alignItems: 'center' }}>
                <div style={{ width: 160 }}>
                  <ShamsiDatePicker value={fromDate} onChange={setFromDate} showHint={false} placeholder="از تاریخ" />
                </div>
                <div style={{ width: 160 }}>
                  <ShamsiDatePicker value={toDate} onChange={setToDate} showHint={false} placeholder="تا تاریخ" />
                </div>
                <button type="button" className="sp-btn sp-btn-primary" onClick={loadAnalytics}>بروزرسانی</button>
              </div>
            </div>

            {analytics ? (
              <>
                <div className="sp-kpi-grid">
                  <div className="sp-kpi"><span>تعداد مصرف کل</span><strong>{toPersianNumber(analytics.totalUnitsConsumed)}</strong></div>
                  <div className="sp-kpi"><span>درآمد از مشتری</span><strong>{formatToman(analytics.totalCustomerRevenue)}</strong></div>
                  <div className="sp-kpi"><span>بهای تمام‌شده کافه</span><strong>{formatToman(analytics.totalCafeCost)}</strong></div>
                  <div className="sp-kpi">
                    <span>سود / زیان بسته‌بندی</span>
                    <strong style={{ color: analytics.netPackagingMargin >= 0 ? 'var(--ok)' : 'var(--bad)' }}>
                      {formatToman(analytics.netPackagingMargin)}
                    </strong>
                  </div>
                  <div className="sp-kpi"><span>اقلام رایگان (هزینه کافه)</span><strong>{toPersianNumber(analytics.freeItemsCount)} ({formatToman(analytics.freeItemsCost)})</strong></div>
                  <div className="sp-kpi"><span>نرخ تغییر دستی ادمین</span><strong>{toPersianNumber(analytics.systemOverrideRatePercent)}٪</strong></div>
                </div>

                {analytics.usageByItem?.length > 0 && (
                  <div className="sp-table-wrap">
                    <table className="sp-table">
                      <thead>
                        <tr>
                          <th>قلم بسته‌بندی</th>
                          <th>مصرف کل</th>
                          <th>تعداد سفارش</th>
                          <th>بهای تمام‌شده</th>
                          <th>درآمد مشتری</th>
                          <th>سود / زیان</th>
                          <th>موارد رایگان</th>
                        </tr>
                      </thead>
                      <tbody>
                        {analytics.usageByItem.map((u) => (
                          <tr key={u.ingredientId}>
                            <td><strong>{u.packagingName}</strong></td>
                            <td>{toPersianNumber(u.totalQuantity)}</td>
                            <td>{toPersianNumber(u.orderCount)}</td>
                            <td>{formatToman(u.totalCafeCost)}</td>
                            <td>{formatToman(u.totalCustomerRevenue)}</td>
                            <td style={{ color: u.netMargin >= 0 ? 'var(--ok)' : 'var(--bad)', fontWeight: 700 }}>{formatToman(u.netMargin)}</td>
                            <td>{toPersianNumber(u.freeCount)}</td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                )}
              </>
            ) : (
              <div className="sp-empty">در حال بارگذاری گزارش...</div>
            )}
          </section>

          {analytics?.recentAuditLogs?.length > 0 && (
            <section className="sp-card">
              <h3>تاریخچه تغییرات بسته‌بندی (Audit Log)</h3>
              <div className="sp-table-wrap">
                <table className="sp-table">
                  <thead>
                    <tr>
                      <th>زمان</th>
                      <th>قلم</th>
                      <th>عملیات</th>
                      <th>تعداد (قبل ← بعد)</th>
                      <th>قیمت واحد</th>
                      <th>منبع</th>
                      <th>توضیح</th>
                    </tr>
                  </thead>
                  <tbody>
                    {analytics.recentAuditLogs.map((log) => (
                      <tr key={log.id}>
                        <td>{formatDateTime(log.changedAt)}</td>
                        <td><strong>{log.packagingName}</strong></td>
                        <td><span className="sp-pill">{log.action}</span></td>
                        <td>
                          {log.oldQuantity != null ? toPersianNumber(log.oldQuantity) : '—'} ← {log.newQuantity != null ? toPersianNumber(log.newQuantity) : '—'}
                        </td>
                        <td>{log.newPrice != null ? formatToman(log.newPrice) : '—'}</td>
                        <td>{log.source}</td>
                        <td>{log.reason || '—'}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </section>
          )}
        </div>
      )}
    </div>
  )
}
