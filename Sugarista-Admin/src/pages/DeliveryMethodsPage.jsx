import { useCallback, useEffect, useMemo, useState } from 'react'
import { Link } from 'react-router-dom'
import { useAdmin } from '../context/AdminContext'
import { formatPrice } from '../utils/posCart'
import { hasPermission, PERMISSIONS } from '../utils/adminPermissions'
import { NeshanMapPicker } from '../components/NeshanMapPicker.jsx'
import './DeliveryMethodsPage.css'

const FULFILLMENT_LABELS = {
  Courier: 'ارسال با پیک',
  Pickup: 'تحویل حضوری در کافه',
  DineIn: 'سرو در سالن',
  Postal: 'ارسال پستی',
}

const TEHRAN_REGION_PRESETS = {
  all: Array.from({ length: 22 }, (_, i) => i + 1),
  north: [1, 2, 3],
  center: [6, 7, 11, 12],
  west: [2, 5, 9, 21, 22],
  east: [4, 8, 13, 14],
  south: [10, 15, 16, 17, 18, 19, 20],
}

const DEFAULT_RULES = {
  restrictionMode: 'Radius',
  matchStrategy: 'Either',
  maxRadiusKm: 4,
  minRadiusKm: 0,
  minOrderAmount: 0,
  freeDeliveryThreshold: '',
  perKmExtraFee: 0,
  baseIncludedKm: 0,
  estimatedMinutesMin: 25,
  estimatedMinutesMax: 50,
  vehicleType: 'motorcycle',
  allowedTehranZones: [],
  zoneOverrides: [],
  customAreas: [],
  categoryRuleMode: 'AllowAllExcept',
  categoryIds: [],
  allowedMenuItemIds: [],
  blockedMenuItemIds: [],
  customerRestrictionMessage: '',
}

const emptyMethodForm = {
  id: '',
  persianName: '',
  englishName: '',
  description: '',
  deliveryFee: 0,
  displayOrder: 0,
  isActive: true,
  fulfillmentType: 'Courier',
  isAvailableOnline: true,
  requiresAddress: true,
  requiresCustomerLogin: true,
  rules: { ...DEFAULT_RULES },
  packagings: [],
}

const emptyPackagingRow = { ingredientId: '', quantityPerOrder: 1 }

const emptyCustomAreaDraft = {
  name: '',
  type: 'neighborhood',
  keywordsText: '',
  points: [],
  fee: '',
  minOrderAmount: '',
  estimatedMinutes: '',
}

export function DeliveryMethodsPage() {
  const { session, apiRequest, getReadableError, saving, setSaving, message, error, setMessage, setError } = useAdmin()
  const canCreate = hasPermission(session, PERMISSIONS['delivery-methods'].create)
  const canUpdate = hasPermission(session, PERMISSIONS['delivery-methods'].update)
  const canDelete = hasPermission(session, PERMISSIONS['delivery-methods'].delete)

  const [methodForm, setMethodForm] = useState(emptyMethodForm)
  const canSaveForm = methodForm.id ? canUpdate : canCreate
  const [packagingRow, setPackagingRow] = useState(emptyPackagingRow)
  const [methods, setMethods] = useState([])
  const [loading, setLoading] = useState(true)
  const [packagingOptions, setPackagingOptions] = useState([])
  const [categories, setCategories] = useState([])
  const [menuItems, setMenuItems] = useState([])
  const [locationConfig, setLocationConfig] = useState(null)
  const [itemSearch, setItemSearch] = useState('')
  const [customAreaDraft, setCustomAreaDraft] = useState(emptyCustomAreaDraft)
  const [showCustomAreaForm, setShowCustomAreaForm] = useState(false)

  const loadMethods = useCallback(async () => {
    if (!session?.token) return
    setLoading(true)
    try {
      const data = await apiRequest('/admin/delivery-methods?includeInactive=true', { token: session.token })
      setMethods(Array.isArray(data) ? data : [])
    } catch (requestError) {
      setError(getReadableError(requestError))
    } finally {
      setLoading(false)
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [session?.token])

  useEffect(() => {
    loadMethods()
  }, [loadMethods])

  useEffect(() => {
    if (!session?.token) return
    apiRequest('/admin/ingredients/options', { token: session.token })
      .then((data) =>
        setPackagingOptions((Array.isArray(data) ? data : []).filter((o) => o.kind === 'packaging' && o.isActive)),
      )
      .catch(() => {})

    apiRequest('/admin/categories', { token: session.token })
      .then((data) => setCategories(Array.isArray(data) ? data : []))
      .catch(() => {})

    apiRequest('/admin/menu-items?page=1&pageSize=250', { token: session.token })
      .then((data) => setMenuItems(Array.isArray(data?.items) ? data.items : Array.isArray(data) ? data : []))
      .catch(() => {})

    apiRequest('/locations/public-config', { token: session.token })
      .then((data) => setLocationConfig(data || null))
      .catch(() => {})
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [session?.token])

  const tehranDistricts = useMemo(() => locationConfig?.tehranDistricts ?? [], [locationConfig])
  const cafeCenter = useMemo(
    () =>
      locationConfig?.cafeLatitude != null && locationConfig?.cafeLongitude != null
        ? { lat: locationConfig.cafeLatitude, lng: locationConfig.cafeLongitude }
        : null,
    [locationConfig],
  )

  const filteredMenuItems = useMemo(() => {
    const q = itemSearch.trim().toLowerCase()
    if (!q) return menuItems.slice(0, 25)
    return menuItems
      .filter((m) => (m.persianName || '').toLowerCase().includes(q) || (m.englishName || '').toLowerCase().includes(q))
      .slice(0, 25)
  }, [itemSearch, menuItems])

  const updateRules = (patch) => {
    setMethodForm((prev) => ({
      ...prev,
      rules: { ...prev.rules, ...patch },
    }))
  }

  const toggleTehranZone = (zoneNum) => {
    const current = methodForm.rules.allowedTehranZones || []
    const exists = current.includes(zoneNum)
    const nextZones = exists ? current.filter((z) => z !== zoneNum) : [...current, zoneNum].sort((a, b) => a - b)
    const nextOverrides = exists
      ? (methodForm.rules.zoneOverrides || []).filter((o) => o.zone !== zoneNum)
      : methodForm.rules.zoneOverrides || []
    updateRules({ allowedTehranZones: nextZones, zoneOverrides: nextOverrides })
  }

  const setZoneOverrideField = (zoneNum, field, value) => {
    const overrides = [...(methodForm.rules.zoneOverrides || [])]
    const idx = overrides.findIndex((o) => o.zone === zoneNum)
    const base = idx >= 0 ? { ...overrides[idx] } : { zone: zoneNum, enabled: true, fee: null, minOrderAmount: null, estimatedMinutes: null }
    base[field] = value === '' ? null : Number(value)
    if (idx >= 0) overrides[idx] = base
    else overrides.push(base)
    updateRules({ zoneOverrides: overrides })
  }

  const toggleCategory = (catId) => {
    const current = methodForm.rules.categoryIds || []
    const next = current.includes(catId) ? current.filter((id) => id !== catId) : [...current, catId]
    updateRules({ categoryIds: next })
  }

  const toggleItemException = (itemId, targetList) => {
    const otherList = targetList === 'allowedMenuItemIds' ? 'blockedMenuItemIds' : 'allowedMenuItemIds'
    const current = methodForm.rules[targetList] || []
    const next = current.includes(itemId) ? current.filter((id) => id !== itemId) : [...current, itemId]
    const cleanedOther = (methodForm.rules[otherList] || []).filter((id) => id !== itemId)
    updateRules({ [targetList]: next, [otherList]: cleanedOther })
  }

  const applyPreset = (presetKey) => {
    setError('')
    setMessage('')
    if (presetKey === 'pickup') {
      setMethodForm({
        ...emptyMethodForm,
        persianName: 'تحویل حضوری در کافه',
        englishName: 'In-Cafe Pickup',
        description: 'ثبت آنلاین و تحویل مستقیم و بدون هزینه ارسال از کافه شوگریستا',
        deliveryFee: 0,
        displayOrder: 1,
        fulfillmentType: 'Pickup',
        isAvailableOnline: true,
        requiresAddress: false,
        requiresCustomerLogin: false,
        rules: {
          ...DEFAULT_RULES,
          restrictionMode: 'None',
          maxRadiusKm: '',
          estimatedMinutesMin: 10,
          estimatedMinutesMax: 20,
          categoryRuleMode: 'AllowAllExcept',
          categoryIds: [],
        },
      })
    } else if (presetKey === 'radius4') {
      setMethodForm({
        ...emptyMethodForm,
        persianName: 'پیک سریع کافه (تا ۴ کیلومتر)',
        englishName: 'Cafe Express Courier (4km)',
        description: 'ارسال فوری تمام اقلام منو از جمله نوشیدنی‌های گرم در محدوده ۴ کیلومتری کافه',
        deliveryFee: 65000,
        displayOrder: 2,
        fulfillmentType: 'Courier',
        isAvailableOnline: true,
        requiresAddress: true,
        requiresCustomerLogin: true,
        rules: {
          ...DEFAULT_RULES,
          restrictionMode: 'Radius',
          maxRadiusKm: locationConfig?.defaultDeliveryRadiusKm ?? 4,
          vehicleType: 'motorcycle',
          estimatedMinutesMin: 20,
          estimatedMinutesMax: 45,
          categoryRuleMode: 'AllowAllExcept',
          categoryIds: [],
        },
      })
    } else if (presetKey === 'cakesTehran') {
      const cakeCats = categories
        .filter((c) => /کیک|دسر|شیرینی|کروسان|کوکی|cake|dessert|pastry/i.test(`${c.name} ${c.slug}`))
        .map((c) => c.id)
      setMethodForm({
        ...emptyMethodForm,
        persianName: 'پیک اختصاصی کیک و دسر (مناطق تهران)',
        englishName: 'Tehran Cakes & Desserts Courier',
        description: 'ارسال ایمن با خودرو ویژه کیک و دسر به مناطق منتخب تهران (بدون نوشیدنی گرم)',
        deliveryFee: 95000,
        displayOrder: 3,
        fulfillmentType: 'Courier',
        isAvailableOnline: true,
        requiresAddress: true,
        requiresCustomerLogin: true,
        rules: {
          ...DEFAULT_RULES,
          restrictionMode: 'TehranZones',
          maxRadiusKm: '',
          vehicleType: 'car',
          allowedTehranZones: [1, 2, 3, 4, 5, 6, 7, 8],
          estimatedMinutesMin: 40,
          estimatedMinutesMax: 75,
          categoryRuleMode: 'AllowOnly',
          categoryIds: cakeCats,
          customerRestrictionMessage: '',
        },
      })
    }
  }

  const startEdit = (method) => {
    const r = method.rules || {}
    setMethodForm({
      id: method.id,
      persianName: method.persianName,
      englishName: method.englishName,
      description: method.description ?? '',
      deliveryFee: method.deliveryFee ?? 0,
      displayOrder: method.displayOrder ?? 0,
      isActive: method.isActive,
      fulfillmentType: method.fulfillmentType || 'Courier',
      isAvailableOnline: method.isAvailableOnline !== false,
      requiresAddress: method.requiresAddress !== false,
      requiresCustomerLogin: method.requiresCustomerLogin !== false,
      rules: {
        ...DEFAULT_RULES,
        ...r,
        maxRadiusKm: r.maxRadiusKm ?? '',
        freeDeliveryThreshold: r.freeDeliveryThreshold ?? '',
        allowedTehranZones: Array.isArray(r.allowedTehranZones) ? r.allowedTehranZones : [],
        zoneOverrides: Array.isArray(r.zoneOverrides) ? r.zoneOverrides : [],
        customAreas: Array.isArray(r.customAreas) ? r.customAreas : [],
        categoryIds: Array.isArray(r.categoryIds) ? r.categoryIds : [],
        allowedMenuItemIds: Array.isArray(r.allowedMenuItemIds) ? r.allowedMenuItemIds : [],
        blockedMenuItemIds: Array.isArray(r.blockedMenuItemIds) ? r.blockedMenuItemIds : [],
        customerRestrictionMessage: r.customerRestrictionMessage ?? '',
      },
      packagings: (method.packagings ?? []).map((line) => ({
        ingredientId: line.ingredientId,
        quantityPerOrder: line.quantityPerOrder,
      })),
    })
    window.scrollTo({ top: 0, behavior: 'smooth' })
  }

  const handleDelete = async (method) => {
    if (!canDelete) {
      setError('برای حذف روش تحویل به دسترسی حذف روش‌های تحویل نیاز دارید.')
      return
    }
    if (!window.confirm(`حذف روش تحویل «${method.persianName}»؟\nسفارش‌های قبلی حفظ می‌شوند.`)) {
      return
    }

    setSaving(true)
    setError('')
    setMessage('')
    try {
      await apiRequest(`/admin/delivery-methods/${method.id}`, { method: 'DELETE', token: session.token })
      setMessage('روش تحویل حذف شد.')
      loadMethods()
    } catch (requestError) {
      setError(getReadableError(requestError))
    } finally {
      setSaving(false)
    }
  }

  const addPackagingRow = () => {
    if (!packagingRow.ingredientId) {
      setError('یک قلم بسته‌بندی انتخاب کنید.')
      return
    }
    if (Number(packagingRow.quantityPerOrder) <= 0) {
      setError('تعداد مصرف در هر سفارش باید بیشتر از صفر باشد.')
      return
    }
    setMethodForm((curr) => ({
      ...curr,
      packagings: [
        ...curr.packagings.filter((line) => line.ingredientId !== packagingRow.ingredientId),
        { ingredientId: packagingRow.ingredientId, quantityPerOrder: Number(packagingRow.quantityPerOrder) },
      ],
    }))
    setPackagingRow(emptyPackagingRow)
    setError('')
  }

  const addCustomArea = () => {
    if (!customAreaDraft.name.trim()) {
      setError('نام محله یا محدوده دلخواه را وارد کنید.')
      return
    }
    if (customAreaDraft.type === 'neighborhood' && !customAreaDraft.keywordsText.trim()) {
      setError('حداقل یک نام محله یا خیابان وارد کنید (مثلاً یوسف‌آباد، اسدآبادی).')
      return
    }
    if (customAreaDraft.type === 'polygon' && (customAreaDraft.points || []).length < 3) {
      setError('برای محدوده روی نقشه حداقل ۳ نقطه روی نقشه کلیک کنید.')
      return
    }

    const newArea = {
      id: `area-${Date.now().toString(36)}`,
      name: customAreaDraft.name.trim(),
      type: customAreaDraft.type,
      enabled: true,
      keywords:
        customAreaDraft.type === 'neighborhood'
          ? customAreaDraft.keywordsText
              .split(/[،,\n]/)
              .map((s) => s.trim())
              .filter(Boolean)
          : [],
      points: customAreaDraft.type === 'polygon' ? customAreaDraft.points : [],
      fee: customAreaDraft.fee === '' ? null : Number(customAreaDraft.fee),
      minOrderAmount: customAreaDraft.minOrderAmount === '' ? null : Number(customAreaDraft.minOrderAmount),
      estimatedMinutes: customAreaDraft.estimatedMinutes === '' ? null : Number(customAreaDraft.estimatedMinutes),
    }

    updateRules({ customAreas: [...(methodForm.rules.customAreas || []), newArea] })
    setCustomAreaDraft(emptyCustomAreaDraft)
    setShowCustomAreaForm(false)
    setError('')
  }

  const handleSubmit = async (event) => {
    event.preventDefault()
    if (!canSaveForm) {
      setError('برای ذخیرهٔ روش تحویل دسترسی کافی ندارید.')
      return
    }
    setSaving(true)
    setError('')
    setMessage('')

    const r = methodForm.rules
    const normalizedRules = {
      restrictionMode: methodForm.requiresAddress ? r.restrictionMode : 'None',
      matchStrategy: r.matchStrategy || 'Either',
      maxRadiusKm: r.maxRadiusKm === '' || r.maxRadiusKm == null ? null : Number(r.maxRadiusKm),
      minRadiusKm: Number(r.minRadiusKm) || 0,
      minOrderAmount: Number(r.minOrderAmount) || 0,
      freeDeliveryThreshold:
        r.freeDeliveryThreshold === '' || r.freeDeliveryThreshold == null ? null : Number(r.freeDeliveryThreshold),
      perKmExtraFee: Number(r.perKmExtraFee) || 0,
      baseIncludedKm: Number(r.baseIncludedKm) || 0,
      estimatedMinutesMin: r.estimatedMinutesMin === '' ? null : Number(r.estimatedMinutesMin),
      estimatedMinutesMax: r.estimatedMinutesMax === '' ? null : Number(r.estimatedMinutesMax),
      vehicleType: r.vehicleType || 'motorcycle',
      allowedTehranZones: r.allowedTehranZones || [],
      zoneOverrides: r.zoneOverrides || [],
      customAreas: r.customAreas || [],
      categoryRuleMode: r.categoryRuleMode || 'AllowAllExcept',
      categoryIds: r.categoryIds || [],
      allowedMenuItemIds: r.allowedMenuItemIds || [],
      blockedMenuItemIds: r.blockedMenuItemIds || [],
      customerRestrictionMessage: r.customerRestrictionMessage || null,
    }

    try {
      const path = methodForm.id ? `/admin/delivery-methods/${methodForm.id}` : '/admin/delivery-methods'
      await apiRequest(path, {
        method: methodForm.id ? 'PUT' : 'POST',
        token: session.token,
        body: {
          id: methodForm.id || null,
          persianName: methodForm.persianName,
          englishName: methodForm.englishName || methodForm.persianName,
          deliveryFee: Number(methodForm.deliveryFee) || 0,
          description: methodForm.description,
          displayOrder: Number(methodForm.displayOrder) || 0,
          isActive: methodForm.isActive,
          fulfillmentType: methodForm.fulfillmentType,
          isAvailableOnline: methodForm.isAvailableOnline,
          requiresAddress: methodForm.requiresAddress,
          requiresCustomerLogin: methodForm.requiresCustomerLogin,
          rules: normalizedRules,
          packagings: methodForm.packagings.map((line) => ({
            ingredientId: line.ingredientId,
            quantityPerOrder: Number(line.quantityPerOrder),
          })),
        },
      })

      setMethodForm({ ...emptyMethodForm })
      setMessage(methodForm.id ? 'روش ارسال با موفقیت به‌روزرسانی شد.' : 'روش ارسال جدید ذخیره شد.')
      loadMethods()
    } catch (requestError) {
      setError(getReadableError(requestError))
    } finally {
      setSaving(false)
    }
  }

  const isPickupOrDineIn = methodForm.fulfillmentType === 'Pickup' || methodForm.fulfillmentType === 'DineIn'
  const showRadiusConfig = !isPickupOrDineIn && methodForm.requiresAddress && ['Radius', 'Hybrid'].includes(methodForm.rules.restrictionMode)
  const showZonesConfig = !isPickupOrDineIn && methodForm.requiresAddress && ['TehranZones', 'Hybrid'].includes(methodForm.rules.restrictionMode)

  return (
    <div className="dm-page">
      {/* Top Banner + Quick Presets */}
      <div className="panel dm-hero">
        <div>
          <h2>روش‌های ارسال، محدودیت شعاع و مناطق ۲۲گانه تهران</h2>
          <p>
            برای هر روش ارسال می‌توانید شعاع کیلومتری، مناطق ۲۲گانه تهران، تعرفه هر منطقه، محدوده دلخواه و دسته‌بندی‌ها/محصولات مجاز (مثلاً کیک و دسر بدون نوشیدنی گرم) را به‌صورت دقیق و تلفیقی تعریف کنید.
          </p>
        </div>
        <div className="dm-hero-actions">
          {!cafeCenter ? (
            <Link to="/site-settings" className="dm-warn-chip">
              ⚠ موقعیت کافه روی نقشه ثبت نشده — تنظیم در تنظیمات سایت ←
            </Link>
          ) : (
            <Link to="/site-settings" className="ghost-button">
              📍 تنظیم موقعیت کافه و کلید نشان
            </Link>
          )}
        </div>
      </div>

      <div className="dm-presets">
        <span>قالب‌های آماده سریع:</span>
        <button type="button" className="ghost-button" onClick={() => applyPreset('pickup')}>
          🏪 تحویل حضوری در کافه
        </button>
        <button type="button" className="ghost-button" onClick={() => applyPreset('radius4')}>
          🛵 پیک سریع کافه تا ۴ کیلومتر (منوی کامل)
        </button>
        <button type="button" className="ghost-button" onClick={() => applyPreset('cakesTehran')}>
          🎂 پیک اختصاصی کیک و دسر (مناطق تهران)
        </button>
      </div>

      {error ? <p className="feedback feedback-error">{error}</p> : null}
      {message ? <p className="feedback feedback-success">{message}</p> : null}

      <section className="dm-layout">
        {/* LEFT/MAIN: Method Builder Form */}
        <form className="panel dm-form" onSubmit={handleSubmit}>
          <div className="panel-head">
            <div>
              <h3>{methodForm.id ? 'ویرایش روش ارسال' : 'تعریف روش ارسال جدید'}</h3>
              <p>قوانین این روش هم در صفحه تسویه حساب (`/checkout`) و هم در بک‌اند اعمال می‌شود.</p>
            </div>
            <button type="button" className="ghost-button" onClick={() => setMethodForm({ ...emptyMethodForm })}>
              فرم جدید
            </button>
          </div>

          {/* Section 1: Basic Info */}
          <div className="dm-block">
            <h4>۱. اطلاعات پایه و تعرفه</h4>
            <div className="dm-grid-2">
              <label>
                <span>نام فارسی *</span>
                <input
                  type="text"
                  required
                  value={methodForm.persianName}
                  onChange={(e) => setMethodForm((p) => ({ ...p, persianName: e.target.value }))}
                  placeholder="مثلاً پیک سریع کافه (تا ۴ کیلومتر)"
                />
              </label>
              <label>
                <span>نام انگلیسی</span>
                <input
                  type="text"
                  className="ltr-input"
                  value={methodForm.englishName}
                  onChange={(e) => setMethodForm((p) => ({ ...p, englishName: e.target.value }))}
                  placeholder="Cafe Express Courier"
                />
              </label>
            </div>

            <div className="dm-grid-3">
              <label>
                <span>نوع تحویل</span>
                <select
                  value={methodForm.fulfillmentType}
                  onChange={(e) => {
                    const nextType = e.target.value
                    const pickupLike = nextType === 'Pickup' || nextType === 'DineIn'
                    setMethodForm((p) => ({
                      ...p,
                      fulfillmentType: nextType,
                      requiresAddress: !pickupLike,
                      requiresCustomerLogin: !pickupLike,
                      rules: {
                        ...p.rules,
                        restrictionMode: pickupLike ? 'None' : p.rules.restrictionMode === 'None' ? 'Radius' : p.rules.restrictionMode,
                      },
                    }))
                  }}
                >
                  <option value="Courier">ارسال با پیک</option>
                  <option value="Pickup">تحویل حضوری در کافه</option>
                  <option value="DineIn">سرو در سالن</option>
                  <option value="Postal">ارسال پستی</option>
                </select>
              </label>

              <label>
                <span>هزینه پایه ارسال (تومان)</span>
                <input
                  type="number"
                  min="0"
                  step="1000"
                  className="ltr-input"
                  value={methodForm.deliveryFee}
                  onChange={(e) => setMethodForm((p) => ({ ...p, deliveryFee: e.target.value }))}
                />
              </label>

              <label>
                <span>ترتیب نمایش</span>
                <input
                  type="number"
                  className="ltr-input"
                  value={methodForm.displayOrder}
                  onChange={(e) => setMethodForm((p) => ({ ...p, displayOrder: e.target.value }))}
                />
              </label>
            </div>

            <div className="dm-grid-4">
              <label>
                <span>حداقل مبلغ سبد (تومان)</span>
                <input
                  type="number"
                  min="0"
                  step="10000"
                  className="ltr-input"
                  value={methodForm.rules.minOrderAmount}
                  onChange={(e) => updateRules({ minOrderAmount: e.target.value })}
                />
              </label>
              <label>
                <span>ارسال رایگان بالای (تومان)</span>
                <input
                  type="number"
                  min="0"
                  step="10000"
                  className="ltr-input"
                  value={methodForm.rules.freeDeliveryThreshold}
                  onChange={(e) => updateRules({ freeDeliveryThreshold: e.target.value })}
                  placeholder="اختیاری"
                />
              </label>
              <label>
                <span>حداقل زمان (دقیقه)</span>
                <input
                  type="number"
                  min="0"
                  className="ltr-input"
                  value={methodForm.rules.estimatedMinutesMin ?? ''}
                  onChange={(e) => updateRules({ estimatedMinutesMin: e.target.value })}
                />
              </label>
              <label>
                <span>حداکثر زمان (دقیقه)</span>
                <input
                  type="number"
                  min="0"
                  className="ltr-input"
                  value={methodForm.rules.estimatedMinutesMax ?? ''}
                  onChange={(e) => updateRules({ estimatedMinutesMax: e.target.value })}
                />
              </label>
            </div>

            <label>
              <span>توضیحات برای مشتری</span>
              <input
                type="text"
                value={methodForm.description}
                onChange={(e) => setMethodForm((p) => ({ ...p, description: e.target.value }))}
                placeholder="توضیح کوتاه زیر عنوان روش ارسال در صفحه تسویه حساب…"
              />
            </label>

            <div className="dm-toggles">
              <label className="dm-check">
                <input
                  type="checkbox"
                  checked={methodForm.isActive}
                  onChange={(e) => setMethodForm((p) => ({ ...p, isActive: e.target.checked }))}
                />
                <span>فعال</span>
              </label>
              <label className="dm-check">
                <input
                  type="checkbox"
                  checked={methodForm.isAvailableOnline}
                  onChange={(e) => setMethodForm((p) => ({ ...p, isAvailableOnline: e.target.checked }))}
                />
                <span>قابل انتخاب در سفارش آنلاین</span>
              </label>
              {!isPickupOrDineIn ? (
                <label className="dm-check">
                  <input
                    type="checkbox"
                    checked={methodForm.requiresAddress}
                    onChange={(e) => setMethodForm((p) => ({ ...p, requiresAddress: e.target.checked }))}
                  />
                  <span>نیاز به آدرس و نقشه</span>
                </label>
              ) : null}
              <label className="dm-check">
                <input
                  type="checkbox"
                  checked={methodForm.requiresCustomerLogin}
                  onChange={(e) => setMethodForm((p) => ({ ...p, requiresCustomerLogin: e.target.checked }))}
                />
                <span>الزامی بودن ورود با موبایل (OTP)</span>
              </label>
            </div>
          </div>

          {/* Section 2: Geographic Restrictions (Model 1: Radius + Model 2: 22 Tehran Zones + Hybrid) */}
          {!isPickupOrDineIn && methodForm.requiresAddress ? (
            <div className="dm-block">
              <h4>۲. محدودیت جغرافیایی (شعاع کیلومتری و مناطق ۲۲گانه تهران)</h4>

              <div className="dm-grid-2">
                <label>
                  <span>مدل محدودیت مکانی</span>
                  <select
                    value={methodForm.rules.restrictionMode}
                    onChange={(e) => updateRules({ restrictionMode: e.target.value })}
                  >
                    <option value="Radius">مدل ۱: شعاع کیلومتری از کافه (مثلاً تا ۴ کیلومتر)</option>
                    <option value="TehranZones">مدل ۲: مناطق ۲۲گانه تهران و محله‌های دلخواه</option>
                    <option value="Hybrid">تلفیقی: شعاع کیلومتری + مناطق تهران</option>
                    <option value="None">بدون محدودیت جغرافیایی</option>
                  </select>
                </label>

                {methodForm.rules.restrictionMode === 'Hybrid' ? (
                  <label>
                    <span>قانون ترکیب شعاع و مناطق</span>
                    <select
                      value={methodForm.rules.matchStrategy}
                      onChange={(e) => updateRules({ matchStrategy: e.target.value })}
                    >
                      <option value="Either">در شعاع مجاز «یا» در مناطق منتخب تهران باشد</option>
                      <option value="Both">هم در شعاع مجاز «و» هم در مناطق منتخب باشد</option>
                    </select>
                  </label>
                ) : (
                  <label>
                    <span>نوع وسیله برای محاسبه مسیر نشان</span>
                    <select
                      value={methodForm.rules.vehicleType || 'motorcycle'}
                      onChange={(e) => updateRules({ vehicleType: e.target.value })}
                    >
                      <option value="motorcycle">موتورسیکلت (پیک موتوری)</option>
                      <option value="car">خودرو (پیک خودرویی / کیک و دسر)</option>
                    </select>
                  </label>
                )}
              </div>

              {showRadiusConfig ? (
                <div className="dm-subbox">
                  <div className="dm-grid-4">
                    <label>
                      <span>حداکثر شعاع (کیلومتر)</span>
                      <input
                        type="number"
                        step="0.5"
                        min="0.5"
                        max="100"
                        className="ltr-input"
                        value={methodForm.rules.maxRadiusKm}
                        onChange={(e) => updateRules({ maxRadiusKm: e.target.value })}
                        placeholder="4"
                      />
                    </label>
                    <label>
                      <span>حداقل فاصله (کیلومتر)</span>
                      <input
                        type="number"
                        step="0.5"
                        min="0"
                        className="ltr-input"
                        value={methodForm.rules.minRadiusKm}
                        onChange={(e) => updateRules({ minRadiusKm: e.target.value })}
                      />
                    </label>
                    <label>
                      <span>کیلومتر مشمول هزینه پایه</span>
                      <input
                        type="number"
                        step="0.5"
                        min="0"
                        className="ltr-input"
                        value={methodForm.rules.baseIncludedKm}
                        onChange={(e) => updateRules({ baseIncludedKm: e.target.value })}
                      />
                    </label>
                    <label>
                      <span>هزینه هر کیلومتر مازاد (تومان)</span>
                      <input
                        type="number"
                        min="0"
                        step="1000"
                        className="ltr-input"
                        value={methodForm.rules.perKmExtraFee}
                        onChange={(e) => updateRules({ perKmExtraFee: e.target.value })}
                      />
                    </label>
                  </div>

                  {cafeCenter && Number(methodForm.rules.maxRadiusKm) > 0 ? (
                    <NeshanMapPicker
                      webMapKey={locationConfig?.neshanWebMapKey || ''}
                      cafeCenter={cafeCenter}
                      radiusKm={Number(methodForm.rules.maxRadiusKm)}
                      mode="radius"
                      height={220}
                    />
                  ) : null}
                </div>
              ) : null}

              {showZonesConfig ? (
                <div className="dm-subbox">
                  <div className="dm-zones-head">
                    <strong>انتخاب مناطق تحت پوشش از ۲۲ منطقه شهرداری تهران ({(methodForm.rules.allowedTehranZones || []).length} منطقه)</strong>
                    <div className="dm-zone-quick-btns">
                      <button type="button" className="ghost-button" onClick={() => updateRules({ allowedTehranZones: TEHRAN_REGION_PRESETS.all })}>همه ۲۲</button>
                      <button type="button" className="ghost-button" onClick={() => updateRules({ allowedTehranZones: [...new Set([...(methodForm.rules.allowedTehranZones || []), ...TEHRAN_REGION_PRESETS.north])].sort((a, b) => a - b) })}>+ شمال</button>
                      <button type="button" className="ghost-button" onClick={() => updateRules({ allowedTehranZones: [...new Set([...(methodForm.rules.allowedTehranZones || []), ...TEHRAN_REGION_PRESETS.center])].sort((a, b) => a - b) })}>+ مرکز</button>
                      <button type="button" className="ghost-button" onClick={() => updateRules({ allowedTehranZones: [...new Set([...(methodForm.rules.allowedTehranZones || []), ...TEHRAN_REGION_PRESETS.west])].sort((a, b) => a - b) })}>+ غرب</button>
                      <button type="button" className="ghost-button" onClick={() => updateRules({ allowedTehranZones: [...new Set([...(methodForm.rules.allowedTehranZones || []), ...TEHRAN_REGION_PRESETS.east])].sort((a, b) => a - b) })}>+ شرق</button>
                      <button type="button" className="ghost-button" onClick={() => updateRules({ allowedTehranZones: [], zoneOverrides: [] })}>پاک کردن</button>
                    </div>
                  </div>

                  <div className="dm-zones-grid">
                    {(tehranDistricts.length ? tehranDistricts : Array.from({ length: 22 }, (_, i) => ({ zone: i + 1, name: `منطقه ${i + 1}`, sampleNeighborhoods: '' }))).map((d) => {
                      const active = (methodForm.rules.allowedTehranZones || []).includes(d.zone)
                      return (
                        <button
                          key={d.zone}
                          type="button"
                          className={`dm-zone-chip ${active ? 'is-active' : ''}`}
                          title={d.sampleNeighborhoods}
                          onClick={() => toggleTehranZone(d.zone)}
                        >
                          <strong>{d.name}</strong>
                          <span>{d.regionGroup || ''}</span>
                        </button>
                      )
                    })}
                  </div>

                  {/* Per-zone fee & min-order overrides */}
                  {(methodForm.rules.allowedTehranZones || []).length > 0 ? (
                    <details className="dm-details">
                      <summary>تعرفه و حداقل خرید اختصاصی هر منطقه (اختیاری)</summary>
                      <div className="dm-overrides-table">
                        {(methodForm.rules.allowedTehranZones || []).map((z) => {
                          const ov = (methodForm.rules.zoneOverrides || []).find((o) => o.zone === z) || {}
                          return (
                            <div key={z} className="dm-override-row">
                              <strong>منطقه {z}</strong>
                              <input
                                type="number"
                                min="0"
                                step="5000"
                                className="ltr-input"
                                placeholder={`هزینه پایه (${formatPrice(methodForm.deliveryFee)})`}
                                value={ov.fee ?? ''}
                                onChange={(e) => setZoneOverrideField(z, 'fee', e.target.value)}
                              />
                              <input
                                type="number"
                                min="0"
                                step="10000"
                                className="ltr-input"
                                placeholder="حداقل سبد (تومان)"
                                value={ov.minOrderAmount ?? ''}
                                onChange={(e) => setZoneOverrideField(z, 'minOrderAmount', e.target.value)}
                              />
                              <input
                                type="number"
                                min="5"
                                className="ltr-input"
                                placeholder="زمان (دقیقه)"
                                value={ov.estimatedMinutes ?? ''}
                                onChange={(e) => setZoneOverrideField(z, 'estimatedMinutes', e.target.value)}
                              />
                            </div>
                          )
                        })}
                      </div>
                    </details>
                  ) : null}

                  {/* Custom Neighborhood / Drawn Polygon Areas */}
                  <div className="dm-custom-areas">
                    <div className="dm-zones-head">
                      <strong>محدوده‌ها و محله‌های دلخواه ({(methodForm.rules.customAreas || []).length})</strong>
                      <button
                        type="button"
                        className="ghost-button"
                        onClick={() => setShowCustomAreaForm((v) => !v)}
                      >
                        {showCustomAreaForm ? 'بستن فرم محدوده' : '+ افزودن محله / رسم محدوده روی نقشه'}
                      </button>
                    </div>

                    {(methodForm.rules.customAreas || []).map((area) => (
                      <div key={area.id} className="dm-custom-area-item">
                        <div>
                          <strong>{area.name}</strong>
                          <small>
                            {area.type === 'polygon'
                              ? `پلیگون نقشه (${area.points?.length || 0} نقطه)`
                              : `کلمات محله: ${(area.keywords || []).join('، ')}`}
                            {area.fee != null ? ` · هزینه: ${formatPrice(area.fee)} ت` : ''}
                            {area.minOrderAmount != null ? ` · حداقل خرید: ${formatPrice(area.minOrderAmount)} ت` : ''}
                          </small>
                        </div>
                        <button
                          type="button"
                          className="ghost-button"
                          onClick={() =>
                            updateRules({
                              customAreas: (methodForm.rules.customAreas || []).filter((a) => a.id !== area.id),
                            })
                          }
                        >
                          حذف
                        </button>
                      </div>
                    ))}

                    {showCustomAreaForm ? (
                      <div className="dm-custom-area-form">
                        <div className="dm-grid-2">
                          <label>
                            <span>نام محدوده / محله *</span>
                            <input
                              type="text"
                              value={customAreaDraft.name}
                              onChange={(e) => setCustomAreaDraft((p) => ({ ...p, name: e.target.value }))}
                              placeholder="مثلاً محله یوسف‌آباد یا محدوده VIP شمال"
                            />
                          </label>
                          <label>
                            <span>نوع تعریف</span>
                            <select
                              value={customAreaDraft.type}
                              onChange={(e) => setCustomAreaDraft((p) => ({ ...p, type: e.target.value }))}
                            >
                              <option value="neighborhood">بر اساس نام محله / خیابان (تطبیق با نشان)</option>
                              <option value="polygon">رسم محدوده دلخواه روی نقشه (Polygon)</option>
                            </select>
                          </label>
                        </div>

                        {customAreaDraft.type === 'neighborhood' ? (
                          <label>
                            <span>نام محله‌ها یا خیابان‌ها (با ویرگول جدا کنید)</span>
                            <input
                              type="text"
                              value={customAreaDraft.keywordsText}
                              onChange={(e) => setCustomAreaDraft((p) => ({ ...p, keywordsText: e.target.value }))}
                              placeholder="یوسف آباد، اسدآبادی، فاطمی"
                            />
                          </label>
                        ) : (
                          <NeshanMapPicker
                            webMapKey={locationConfig?.neshanWebMapKey || ''}
                            cafeCenter={cafeCenter}
                            polygonPoints={customAreaDraft.points}
                            onPolygonChange={(pts) => setCustomAreaDraft((p) => ({ ...p, points: pts }))}
                            mode="polygon"
                            height={240}
                          />
                        )}

                        <div className="dm-grid-3">
                          <label>
                            <span>هزینه اختصاصی (تومان)</span>
                            <input
                              type="number"
                              min="0"
                              className="ltr-input"
                              value={customAreaDraft.fee}
                              onChange={(e) => setCustomAreaDraft((p) => ({ ...p, fee: e.target.value }))}
                              placeholder="اختیاری"
                            />
                          </label>
                          <label>
                            <span>حداقل سبد (تومان)</span>
                            <input
                              type="number"
                              min="0"
                              className="ltr-input"
                              value={customAreaDraft.minOrderAmount}
                              onChange={(e) => setCustomAreaDraft((p) => ({ ...p, minOrderAmount: e.target.value }))}
                              placeholder="اختیاری"
                            />
                          </label>
                          <label>
                            <span>زمان تحویل (دقیقه)</span>
                            <input
                              type="number"
                              min="5"
                              className="ltr-input"
                              value={customAreaDraft.estimatedMinutes}
                              onChange={(e) => setCustomAreaDraft((p) => ({ ...p, estimatedMinutes: e.target.value }))}
                              placeholder="اختیاری"
                            />
                          </label>
                        </div>

                        <button type="button" className="primary-button" onClick={addCustomArea}>
                          افزودن محدوده به روش ارسال
                        </button>
                      </div>
                    ) : null}
                  </div>
                </div>
              ) : null}
            </div>
          ) : null}

          {/* Section 3: Hybrid Category & Product Restrictions */}
          <div className="dm-block">
            <h4>۳. قوانین تلفیقی دسته‌بندی‌ها و محصولات (مثلاً کیک بله، نوشیدنی گرم خیر)</h4>

            <div className="dm-grid-2">
              <label>
                <span>سیاست مجاز بودن اقلام منو</span>
                <select
                  value={methodForm.rules.categoryRuleMode}
                  onChange={(e) => updateRules({ categoryRuleMode: e.target.value })}
                >
                  <option value="AllowAllExcept">همه دسته‌بندی‌ها مجازند «به جز» موارد انتخابی زیر</option>
                  <option value="AllowOnly">«فقط» دسته‌بندی‌های انتخابی زیر مجاز به ارسال هستند</option>
                </select>
              </label>
              <label>
                <span>پیام اختصاصی عدم پوشش برای مشتری (اختیاری)</span>
                <input
                  type="text"
                  value={methodForm.rules.customerRestrictionMessage}
                  onChange={(e) => updateRules({ customerRestrictionMessage: e.target.value })}
                  placeholder="در صورت خالی بودن، پیام دقیق و خودکار سیستم نمایش داده می‌شود"
                />
              </label>
            </div>

            <div className="dm-cat-chips">
              {categories.map((cat) => {
                const selected = (methodForm.rules.categoryIds || []).includes(cat.id)
                const tone = methodForm.rules.categoryRuleMode === 'AllowOnly' ? 'is-allow' : 'is-block'
                return (
                  <button
                    key={cat.id}
                    type="button"
                    className={`dm-cat-chip ${selected ? tone : ''}`}
                    onClick={() => toggleCategory(cat.id)}
                  >
                    {selected ? (methodForm.rules.categoryRuleMode === 'AllowOnly' ? '✓ ' : '✕ ') : ''}
                    {cat.name}
                  </button>
                )
              })}
            </div>

            <details className="dm-details">
              <summary>
                استثناهای سطح محصول (مجاز: {(methodForm.rules.allowedMenuItemIds || []).length} · غیرمجاز:{' '}
                {(methodForm.rules.blockedMenuItemIds || []).length})
              </summary>
              <div className="dm-item-exceptions">
                <input
                  type="search"
                  value={itemSearch}
                  onChange={(e) => setItemSearch(e.target.value)}
                  placeholder="جستجوی نام محصول برای افزودن استثنا…"
                />
                <div className="dm-item-list">
                  {filteredMenuItems.map((item) => {
                    const isAllowed = (methodForm.rules.allowedMenuItemIds || []).includes(item.id)
                    const isBlocked = (methodForm.rules.blockedMenuItemIds || []).includes(item.id)
                    return (
                      <div key={item.id} className="dm-item-row">
                        <span>{item.persianName}</span>
                        <div className="dm-item-btns">
                          <button
                            type="button"
                            className={`dm-mini-btn ${isAllowed ? 'is-allow' : ''}`}
                            onClick={() => toggleItemException(item.id, 'allowedMenuItemIds')}
                          >
                            ✓ همیشه مجاز
                          </button>
                          <button
                            type="button"
                            className={`dm-mini-btn ${isBlocked ? 'is-block' : ''}`}
                            onClick={() => toggleItemException(item.id, 'blockedMenuItemIds')}
                          >
                            ✕ همیشه غیرمجاز
                          </button>
                        </div>
                      </div>
                    )
                  })}
                </div>
              </div>
            </details>
          </div>

          {/* Section 4: Packaging Set */}
          <details className="dm-details">
            <summary>۴. ست بسته‌بندی مصرفی خودکار ({methodForm.packagings.length} قلم)</summary>
            <div className="dm-pack-box">
              <div className="dm-pack-add">
                <select
                  value={packagingRow.ingredientId}
                  onChange={(e) => setPackagingRow((p) => ({ ...p, ingredientId: e.target.value }))}
                >
                  <option value="">انتخاب قلم بسته‌بندی…</option>
                  {packagingOptions.map((opt) => (
                    <option key={opt.id} value={opt.id}>
                      {opt.persianName} ({opt.unit})
                    </option>
                  ))}
                </select>
                <input
                  type="number"
                  min="0.001"
                  step="any"
                  className="ltr-input"
                  style={{ maxWidth: 96 }}
                  value={packagingRow.quantityPerOrder}
                  onChange={(e) => setPackagingRow((p) => ({ ...p, quantityPerOrder: e.target.value }))}
                />
                <button type="button" className="ghost-button" onClick={addPackagingRow}>
                  افزودن
                </button>
              </div>

              {methodForm.packagings.map((line) => {
                const opt = packagingOptions.find((o) => o.id === line.ingredientId)
                return (
                  <div key={line.ingredientId} className="dm-custom-area-item">
                    <span>
                      {opt?.persianName || line.ingredientId} — تعداد: <strong>{line.quantityPerOrder}</strong>
                    </span>
                    <button
                      type="button"
                      className="ghost-button"
                      onClick={() =>
                        setMethodForm((p) => ({
                          ...p,
                          packagings: p.packagings.filter((x) => x.ingredientId !== line.ingredientId),
                        }))
                      }
                    >
                      حذف
                    </button>
                  </div>
                )
              })}
            </div>
          </details>

          <div className="dm-submit-bar">
            {canSaveForm ? (
              <button type="submit" className="primary-button" disabled={saving}>
                {saving ? 'در حال ذخیره…' : methodForm.id ? 'ذخیره تغییرات روش ارسال' : 'ثبت روش ارسال جدید'}
              </button>
            ) : (
              <span className="muted">دسترسی ویرایش روش‌های ارسال ندارید.</span>
            )}
          </div>
        </form>

        {/* RIGHT: Configured Delivery Methods List */}
        <div className="panel dm-list-panel">
          <div className="panel-head">
            <div>
              <h3>روش‌های ارسال تعریف‌شده ({methods.length})</h3>
              <p>مشتریان در صفحه `/checkout` روش‌های آنلاین فعال را با وضعیت پوشش زنده می‌بینند.</p>
            </div>
          </div>

          {loading ? (
            <p className="muted">در حال بارگذاری…</p>
          ) : methods.length === 0 ? (
            <p className="muted">هنوز روشی تعریف نشده است. از قالب‌های آماده بالا در ۱ کلیک شروع کنید.</p>
          ) : (
            <div className="dm-cards">
              {methods.map((m) => {
                const r = m.rules || {}
                const modeLabel =
                  r.restrictionMode === 'None'
                    ? 'بدون محدودیت مکانی'
                    : r.restrictionMode === 'Radius'
                      ? `شعاع تا ${r.maxRadiusKm ?? 4} کیلومتر`
                      : r.restrictionMode === 'TehranZones'
                        ? `${(r.allowedTehranZones || []).length} منطقه تهران`
                        : `تلفیقی (${r.maxRadiusKm ?? 4} کم + ${(r.allowedTehranZones || []).length} منطقه)`
                const catCount = (r.categoryIds || []).length
                const catSummary =
                  catCount === 0
                    ? 'همه اقلام منو'
                    : r.categoryRuleMode === 'AllowOnly'
                      ? `فقط ${catCount} دسته منتخب`
                      : `همه به‌جز ${catCount} دسته`

                return (
                  <article key={m.id} className={`dm-card ${!m.isActive ? 'is-inactive' : ''}`}>
                    <div className="dm-card-top">
                      <div>
                        <strong>{m.persianName}</strong>
                        <small>{m.description || m.englishName}</small>
                      </div>
                      <span className="dm-fee-badge">
                        {Number(m.deliveryFee || 0) > 0 ? `${formatPrice(m.deliveryFee)} ت` : 'رایگان'}
                      </span>
                    </div>

                    <div className="dm-card-pills">
                      <span className="dm-pill">{FULFILLMENT_LABELS[m.fulfillmentType] || m.fulfillmentType}</span>
                      <span className={`dm-pill ${m.isAvailableOnline ? 'is-online' : ''}`}>
                        {m.isAvailableOnline ? 'آنلاین + POS' : 'فقط POS'}
                      </span>
                      <span className="dm-pill">{modeLabel}</span>
                      <span className="dm-pill">{catSummary}</span>
                      {r.freeDeliveryThreshold ? (
                        <span className="dm-pill is-free">رایگان بالای {formatPrice(r.freeDeliveryThreshold)} ت</span>
                      ) : null}
                    </div>

                    <div className="dm-card-actions">
                      <button type="button" className="ghost-button" onClick={() => startEdit(m)}>
                        ویرایش
                      </button>
                      {canDelete ? (
                        <button type="button" className="ghost-button dm-del-btn" onClick={() => handleDelete(m)}>
                          حذف
                        </button>
                      ) : null}
                    </div>
                  </article>
                )
              })}
            </div>
          )}
        </div>
      </section>
    </div>
  )
}
