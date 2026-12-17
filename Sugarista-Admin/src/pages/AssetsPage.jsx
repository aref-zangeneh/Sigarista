import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { useAdmin } from '../context/AdminContext'
import { apiRequest, getReadableError } from '../utils/adminApi'
import { uploadImage, validateImageFile } from '../utils/imageUpload'
import { toPersianNumber } from '../utils/adminFormatters'
import { gregorianIsoToShamsiLabel } from '../utils/shamsiDate'
import { ShamsiDatePicker } from '../components/ShamsiDatePicker'
import { useEscapeKey } from '../hooks/useEscapeKey'
import './AssetsPage.css'

const CATEGORY_PRESETS = [
  'تجهیزات برقی',
  'تجهیزات آشپزخانه',
  'مبلمان و دکوراسیون',
  'ابزار و ظروف',
  'الکترونیک و نرم‌افزار',
  'نوشیدنی‌ساز',
  'سایر',
]

const LOCATION_PRESETS = ['سالن', 'بار', 'آشپزخانه', 'انبار', 'دفتر', 'فضای بیرونی']

const STATUS_OPTIONS = [
  { value: 'active', label: 'در سرویس' },
  { value: 'retired', label: 'خارج از رده' },
  { value: 'all', label: 'همه' },
]

const MAX_PHOTOS = 5

function emptyAssetForm() {
  return {
    id: null,
    persianName: '',
    englishName: '',
    category: CATEGORY_PRESETS[0],
    customCategory: '',
    serialNumber: '',
    location: LOCATION_PRESETS[0],
    purchaseDate: '',
    unitPrice: '',
    quantity: 1,
    supplierName: '',
    note: '',
    existingPhotoCount: 0,
  }
}

function formatNumber(value) {
  return Number(value || 0).toLocaleString('fa-IR')
}

async function uploadAssetPhoto(assetId, file, token) {
  return uploadImage(`/admin/assets/${assetId}/photos`, file, token)
}

function Icon({ name, size = 16, className = '' }) {
  const common = {
    width: size,
    height: size,
    viewBox: '0 0 24 24',
    fill: 'none',
    stroke: 'currentColor',
    strokeWidth: 1.8,
    strokeLinecap: 'round',
    strokeLinejoin: 'round',
    'aria-hidden': true,
    className,
  }

  switch (name) {
    case 'plus':
      return <svg {...common}><path d="M12 5v14M5 12h14" /></svg>
    case 'refresh':
      return (
        <svg {...common}>
          <path d="M20 11a8 8 0 0 0-14.6-3.6L4 9" />
          <path d="M4 4v5h5" />
          <path d="M4 13a8 8 0 0 0 14.6 3.6L20 15" />
          <path d="M20 20v-5h-5" />
        </svg>
      )
    case 'search':
      return (
        <svg {...common}>
          <circle cx="11" cy="11" r="7" />
          <path d="M21 21l-4.3-4.3" />
        </svg>
      )
    case 'close':
      return <svg {...common}><path d="M6 6l12 12M18 6L6 18" /></svg>
    case 'image':
      return (
        <svg {...common}>
          <rect x="3" y="3" width="18" height="18" rx="3" />
          <circle cx="8.5" cy="8.5" r="1.5" />
          <path d="M21 15l-5-5L5 21" />
        </svg>
      )
    case 'edit':
      return (
        <svg {...common}>
          <path d="M12 20h9" />
          <path d="M16.5 3.5a2.1 2.1 0 0 1 3 3L7 19l-4 1 1-4Z" />
        </svg>
      )
    case 'trash':
      return (
        <svg {...common}>
          <path d="M3 6h18" />
          <path d="M8 6V4h8v2" />
          <path d="M19 6l-1 14H6L5 6" />
          <path d="M10 11v6M14 11v6" />
        </svg>
      )
    case 'archive':
      return (
        <svg {...common}>
          <rect x="3" y="4" width="18" height="4" rx="1" />
          <path d="M5 8v11h14V8" />
          <path d="M10 12h4" />
        </svg>
      )
    case 'restore':
      return (
        <svg {...common}>
          <path d="M3 12a9 9 0 1 0 3-6.7L3 8" />
          <path d="M3 3v5h5" />
        </svg>
      )
    case 'pin':
      return (
        <svg {...common}>
          <path d="M12 21s7-5.7 7-11a7 7 0 1 0-14 0c0 5.3 7 11 7 11z" />
          <circle cx="12" cy="10" r="2.5" />
        </svg>
      )
    case 'upload':
      return (
        <svg {...common}>
          <path d="M12 16V4" />
          <path d="M7 9l5-5 5 5" />
          <path d="M4 20h16" />
        </svg>
      )
    case 'box':
      return (
        <svg {...common}>
          <path d="M21 8l-9-5-9 5 9 5 9-5z" />
          <path d="M3 8v8l9 5 9-5V8" />
          <path d="M12 13v8" />
        </svg>
      )
    case 'warning':
      return (
        <svg {...common}>
          <path d="M12 3l9.5 17h-19Z" />
          <path d="M12 9v5M12 17.5v.01" />
        </svg>
      )
    case 'check':
      return <svg {...common}><polyline points="20 6 9 17 4 12" /></svg>
    case 'arrow-right':
      return <svg {...common}><path d="M5 12h14M13 6l6 6-6 6" /></svg>
    case 'arrow-left':
      return <svg {...common}><path d="M19 12H5M11 18l-6-6 6-6" /></svg>
    default:
      return null
  }
}

export function AssetsPage() {
  const { session, setMessage, setError } = useAdmin()
  const token = session?.token

  function has(permissionKey) {
    if (!session) return false
    if (session.isSuperAdmin) return true
    return (session.permissions ?? []).includes(permissionKey)
  }

  const canCreate = has('admin.assets.create')
  const canUpdate = has('admin.assets.update')
  const canDelete = has('admin.assets.delete')

  const [assets, setAssets] = useState([])
  const [summary, setSummary] = useState(null)
  const [total, setTotal] = useState(0)
  const [page, setPage] = useState(1)
  const [searchInput, setSearchInput] = useState('')
  const [search, setSearch] = useState('')
  const [categoryFilter, setCategoryFilter] = useState('')
  const [activeFilter, setActiveFilter] = useState('active')
  const [loading, setLoading] = useState(true)
  const [form, setForm] = useState(emptyAssetForm)
  const [saving, setSaving] = useState(false)
  const [pendingFiles, setPendingFiles] = useState([])
  const [dragOver, setDragOver] = useState(false)
  const [detail, setDetail] = useState(null)
  const [formOpen, setFormOpen] = useState(false)
  const [retireTarget, setRetireTarget] = useState(null)
  const [disposalNote, setDisposalNote] = useState('')
  const [deleteTarget, setDeleteTarget] = useState(null)
  const [actionBusy, setActionBusy] = useState(false)
  const [photoBusy, setPhotoBusy] = useState(false)
  const fileInputRef = useRef(null)
  const detailFileInputRef = useRef(null)

  useEffect(() => {
    const timer = window.setTimeout(() => {
      setSearch(searchInput.trim())
      setPage(1)
    }, 300)
    return () => window.clearTimeout(timer)
  }, [searchInput])

  const load = useCallback(async () => {
    if (!token) return null
    setLoading(true)
    try {
      const params = new URLSearchParams({ page, pageSize: 25 })
      if (search) params.set('search', search)
      if (categoryFilter) params.set('category', categoryFilter)
      if (activeFilter === 'active') params.set('activeOnly', 'true')
      if (activeFilter === 'retired') params.set('activeOnly', 'false')
      const [listResult, summaryResult] = await Promise.all([
        apiRequest(`/admin/assets?${params.toString()}`, { token }),
        apiRequest('/admin/assets/summary', { token }),
      ])
      setAssets(Array.isArray(listResult.items) ? listResult.items : [])
      setTotal(listResult.totalCount ?? 0)
      setSummary(summaryResult)
      return listResult
    } catch (requestError) {
      setError(getReadableError(requestError))
      return null
    } finally {
      setLoading(false)
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [activeFilter, categoryFilter, page, search, token])

  useEffect(() => {
    load()
  }, [load])

  const objectUrls = useMemo(
    () => pendingFiles.map((file) => URL.createObjectURL(file)),
    [pendingFiles],
  )
  useEffect(() => () => objectUrls.forEach((url) => URL.revokeObjectURL(url)), [objectUrls])

  const resetFeedback = () => {
    setMessage('')
    setError('')
  }

  const closeForm = () => {
    setFormOpen(false)
    setError('')
  }

  useEscapeKey(formOpen, closeForm)
  useEscapeKey(Boolean(detail) && !formOpen, () => setDetail(null))
  useEscapeKey(Boolean(retireTarget) && !formOpen && !detail, () => setRetireTarget(null))
  useEscapeKey(Boolean(deleteTarget) && !formOpen && !detail, () => setDeleteTarget(null))

  const refreshDetail = async (assetId) => {
    const result = await load()
    const updated = result?.items?.find((item) => item.id === assetId) ?? null
    setDetail(updated)
  }

  const openCreate = () => {
    resetFeedback()
    setForm(emptyAssetForm())
    setPendingFiles([])
    setDetail(null)
    setDragOver(false)
    setFormOpen(true)
  }

  const openEdit = (asset) => {
    resetFeedback()
    const isPresetCategory = CATEGORY_PRESETS.includes(asset.category)
    setForm({
      id: asset.id,
      persianName: asset.persianName ?? '',
      englishName: asset.englishName ?? '',
      category: isPresetCategory ? asset.category : '__custom',
      customCategory: isPresetCategory ? '' : (asset.category ?? ''),
      serialNumber: asset.serialNumber ?? '',
      location: asset.location ?? '',
      purchaseDate: asset.purchaseDate ?? '',
      unitPrice: asset.unitPrice ?? '',
      quantity: asset.quantity ?? 1,
      supplierName: asset.supplierName ?? '',
      note: asset.note ?? '',
      existingPhotoCount: asset.photos?.length ?? 0,
    })
    setPendingFiles([])
    setDetail(null)
    setDragOver(false)
    setFormOpen(true)
  }

  const maxPendingFiles = Math.max(0, MAX_PHOTOS - (Number(form.existingPhotoCount) || 0))
  const canAddPendingFiles = maxPendingFiles > 0

  const acceptPendingFiles = (fileList) => {
    const incoming = [...(fileList ?? [])]
    if (!incoming.length) return
    if (!canAddPendingFiles) {
      setError(`حداکثر ${MAX_PHOTOS} عکس برای هر قلم قابل ثبت است.`)
      return
    }

    for (const file of incoming) {
      const validationError = validateImageFile(file)
      if (validationError) {
        setError(validationError)
        return
      }
    }

    const remaining = Math.max(0, maxPendingFiles - pendingFiles.length)
    if (incoming.length > remaining) {
      setError(`فقط ${toPersianNumber(remaining)} ظرفیت عکس دیگر باقی مانده است.`)
    } else {
      setError('')
    }
    setPendingFiles([...pendingFiles, ...incoming].slice(0, maxPendingFiles))
  }

  const handlePendingFileSelect = (event) => {
    acceptPendingFiles(event.target.files)
    event.target.value = ''
  }

  const removePendingFile = (index) => {
    setPendingFiles((current) => current.filter((_, fileIndex) => fileIndex !== index))
  }

  const onUploadDrop = (event) => {
    event.preventDefault()
    setDragOver(false)
    if (!canAddPendingFiles) return
    acceptPendingFiles(event.dataTransfer?.files)
  }

  const submit = async (event) => {
    event.preventDefault()
    resetFeedback()

    if (form.category === '__custom' && !form.customCategory.trim()) {
      setError('نام دستهٔ جدید را وارد کنید.')
      return
    }

    setSaving(true)
    try {
      const selectedCategory = form.category === '__custom' ? form.customCategory.trim() : form.category
      const body = {
        persianName: form.persianName.trim(),
        englishName: form.englishName.trim() || null,
        category: selectedCategory,
        serialNumber: form.serialNumber.trim() || null,
        location: form.location.trim(),
        purchaseDate: form.purchaseDate || null,
        unitPrice: Number(form.unitPrice) || 0,
        quantity: Number(form.quantity) || 1,
        supplierName: form.supplierName.trim() || null,
        note: form.note.trim() || null,
      }

      let assetId
      if (form.id) {
        await apiRequest(`/admin/assets/${form.id}`, { method: 'PUT', token, body })
        assetId = form.id
        setMessage('اموال بروزرسانی شد.')
      } else {
        const created = await apiRequest('/admin/assets', { method: 'POST', token, body })
        assetId = created.id
        setMessage('قلم اموال ثبت شد.')
      }

      for (const file of pendingFiles) {
        await uploadAssetPhoto(assetId, file, token)
      }

      setForm(emptyAssetForm())
      setPendingFiles([])
      setFormOpen(false)
      setDragOver(false)
      if (fileInputRef.current) fileInputRef.current.value = ''
      await load()
    } catch (requestError) {
      setError(getReadableError(requestError))
    } finally {
      setSaving(false)
    }
  }

  const openExistingPhotoPicker = () => {
    resetFeedback()
    detailFileInputRef.current?.click()
  }

  const handleExistingPhotoFile = async (event) => {
    const file = event.target.files?.[0]
    event.target.value = ''
    if (!file || !detail) return

    const fileError = validateImageFile(file)
    if (fileError) {
      setError(fileError)
      return
    }

    resetFeedback()
    setPhotoBusy(true)
    try {
      await uploadAssetPhoto(detail.id, file, token)
      setMessage('عکس اضافه شد.')
      await refreshDetail(detail.id)
    } catch (uploadError) {
      setError(getReadableError(uploadError))
    } finally {
      setPhotoBusy(false)
    }
  }

  const setPrimaryPhoto = async (photoId) => {
    if (!detail) return
    resetFeedback()
    setPhotoBusy(true)
    try {
      await apiRequest(`/admin/assets/photos/${photoId}/primary`, { method: 'PUT', token })
      await refreshDetail(detail.id)
      setMessage('عکس اصلی تغییر یافت.')
    } catch (requestError) {
      setError(getReadableError(requestError))
    } finally {
      setPhotoBusy(false)
    }
  }

  const deletePhoto = async (photoId) => {
    if (!detail) return
    resetFeedback()
    setPhotoBusy(true)
    try {
      await apiRequest(`/admin/assets/photos/${photoId}`, { method: 'DELETE', token })
      await refreshDetail(detail.id)
      setMessage('عکس حذف شد.')
    } catch (requestError) {
      setError(getReadableError(requestError))
    } finally {
      setPhotoBusy(false)
    }
  }

  const openRetire = (asset) => {
    resetFeedback()
    setDisposalNote('')
    setRetireTarget(asset)
  }

  const confirmRetire = async () => {
    if (!retireTarget) return
    const assetName = retireTarget.persianName
    resetFeedback()
    setActionBusy(true)
    try {
      await apiRequest(`/admin/assets/${retireTarget.id}/status`, {
        method: 'PUT',
        token,
        body: { isActive: false, disposalNote: disposalNote.trim() || null },
      })
      setRetireTarget(null)
      setDisposalNote('')
      setMessage(`«${assetName}» به خارج از رده منتقل شد.`)
      await load()
    } catch (requestError) {
      setError(getReadableError(requestError))
    } finally {
      setActionBusy(false)
    }
  }

  const restoreAsset = async (asset) => {
    resetFeedback()
    setActionBusy(true)
    try {
      await apiRequest(`/admin/assets/${asset.id}/status`, {
        method: 'PUT',
        token,
        body: { isActive: true, disposalNote: null },
      })
      setMessage(`«${asset.persianName}» به سرویس برگشت.`)
      await load()
    } catch (requestError) {
      setError(getReadableError(requestError))
    } finally {
      setActionBusy(false)
    }
  }

  const openDelete = (asset) => {
    resetFeedback()
    setDeleteTarget(asset)
  }

  const confirmDelete = async () => {
    if (!deleteTarget) return
    const assetName = deleteTarget.persianName
    resetFeedback()
    setActionBusy(true)
    try {
      await apiRequest(`/admin/assets/${deleteTarget.id}`, { method: 'DELETE', token })
      setDeleteTarget(null)
      if (detail?.id === deleteTarget.id) setDetail(null)
      setMessage(`«${assetName}» حذف شد.`)
      await load()
    } catch (requestError) {
      setError(getReadableError(requestError))
    } finally {
      setActionBusy(false)
    }
  }

  const clearFilters = () => {
    setSearchInput('')
    setSearch('')
    setCategoryFilter('')
    setActiveFilter('active')
    setPage(1)
  }

  const hasActiveFilters = Boolean(searchInput.trim() || categoryFilter || activeFilter !== 'active')
  const totalPages = Math.max(1, Math.ceil(total / 25))
  const detailPhotos = detail?.photos ?? []
  const pendingValue = (Number(form.unitPrice) || 0) * (Number(form.quantity) || 0)
  const uploadHint = !canAddPendingFiles
    ? `حداکثر ${toPersianNumber(MAX_PHOTOS)} عکس برای این قلم ثبت شده است.`
    : form.existingPhotoCount > 0
      ? `${toPersianNumber(form.existingPhotoCount)} عکس ثبت‌شده — تا ${toPersianNumber(maxPendingFiles)} عکس دیگر می‌توانید اضافه کنید.`
      : `JPEG، PNG، WebP، GIF یا BMP — حداکثر ۱۰ مگابایت برای هر عکس، تا ${toPersianNumber(MAX_PHOTOS)} عکس.`

  return (
    <div className="ar-page">
      <section className="ar-hero">
        <div className="ar-hero-head">
          <div className="ar-title-wrap">
            <span className="ar-eyebrow">دفتر اموال کافه</span>
            <h1>اموال و تجهیزات</h1>
            <p>هر قلم اموال با تعداد، قیمت واحد و گالری عکس ثبت می‌شود؛ دفتر اموال دقیق کافه.</p>
          </div>
          <div className="ar-hero-actions">
            <button type="button" className="ar-btn ar-btn--ghost" onClick={load} disabled={loading}>
              <Icon name="refresh" size={15} className={loading ? 'ar-spin' : ''} />
              {loading ? 'در حال بروزرسانی...' : 'بروزرسانی'}
            </button>
            {canCreate ? (
              <button type="button" className="ar-btn ar-btn--primary" onClick={openCreate}>
                <Icon name="plus" size={16} />
                ثبت قلم جدید
              </button>
            ) : null}
          </div>
        </div>

        {summary ? (
          <div className="ar-kpis" aria-label="خلاصهٔ اموال">
            <div className="ar-kpi is-ok">
              <span className="ar-kpi-label">
                <i className="ar-kpi-dot" aria-hidden="true" />
                اقلام فعال
              </span>
              <strong className="ar-kpi-value">{toPersianNumber(summary.activeItems)}</strong>
            </div>
            <div className="ar-kpi is-bad">
              <span className="ar-kpi-label">
                <i className="ar-kpi-dot" aria-hidden="true" />
                خارج از رده
              </span>
              <strong className="ar-kpi-value">{toPersianNumber(summary.retiredItems)}</strong>
            </div>
            <div className="ar-kpi">
              <span className="ar-kpi-label">
                <i className="ar-kpi-dot" aria-hidden="true" />
                کل واحدها
              </span>
              <strong className="ar-kpi-value">{toPersianNumber(summary.totalUnits)}</strong>
            </div>
            <div className="ar-kpi is-accent">
              <span className="ar-kpi-label">
                <i className="ar-kpi-dot" aria-hidden="true" />
                ارزش دفتری فعال
              </span>
              <strong className="ar-kpi-value">
                {formatNumber(summary.activeValue)} <small>تومان</small>
              </strong>
            </div>
            <div className="ar-kpi">
              <span className="ar-kpi-label">
                <i className="ar-kpi-dot" aria-hidden="true" />
                ارزش خارج از رده
              </span>
              <strong className="ar-kpi-value">
                {formatNumber(summary.retiredValue)} <small>تومان</small>
              </strong>
            </div>
          </div>
        ) : null}
      </section>

      <section className="ar-ledger">
        <div className="ar-ledger-head">
          <div className="ar-ledger-title">
            <h2>دفتر اموال</h2>
            <span className="ar-count-pill">{toPersianNumber(total)} قلم</span>
            {loading && assets.length ? (
              <span className="ar-loading-inline">
                <span className="ar-spinner ar-spinner--xs" aria-hidden="true" />
                در حال بروزرسانی
              </span>
            ) : null}
          </div>
        </div>

        <form
          className="ar-toolbar"
          onSubmit={(event) => {
            event.preventDefault()
            setSearch(searchInput.trim())
            setPage(1)
          }}
        >
          <div className="ar-search">
            <Icon name="search" size={15} />
            <input
              type="search"
              placeholder="جست‌وجو: نام، سریال یا تأمین‌کننده..."
              aria-label="جست‌وجو در اموال"
              value={searchInput}
              onChange={(event) => setSearchInput(event.target.value)}
            />
          </div>

          <div className="ar-seg" role="group" aria-label="فیلتر وضعیت">
            {STATUS_OPTIONS.map((option) => {
              const count = summary
                ? option.value === 'active'
                  ? summary.activeItems
                  : option.value === 'retired'
                    ? summary.retiredItems
                    : Number(summary.activeItems) + Number(summary.retiredItems)
                : null
              return (
                <button
                  key={option.value}
                  type="button"
                  className={`ar-seg-btn ${activeFilter === option.value ? 'is-active' : ''}`}
                  aria-pressed={activeFilter === option.value}
                  onClick={() => {
                    setActiveFilter(option.value)
                    setPage(1)
                  }}
                >
                  {option.label}
                  {count !== null ? <small>{toPersianNumber(count)}</small> : null}
                </button>
              )
            })}
          </div>

          <select
            className="ar-select"
            aria-label="فیلتر دسته‌بندی"
            value={categoryFilter}
            onChange={(event) => {
              setCategoryFilter(event.target.value)
              setPage(1)
            }}
          >
            <option value="">همهٔ دسته‌ها</option>
            {CATEGORY_PRESETS.map((category) => (
              <option key={category} value={category}>{category}</option>
            ))}
          </select>

          {hasActiveFilters ? (
            <button type="button" className="ar-clear-btn" onClick={clearFilters}>
              پاک کردن فیلترها
            </button>
          ) : null}
        </form>

        {loading && !assets.length ? (
          <div className="ar-loading" role="status" aria-live="polite">
            <span className="ar-spinner" aria-hidden="true" />
            <span>در حال بارگذاری اموال...</span>
          </div>
        ) : !assets.length ? (
          <div className="ar-empty">
            <span className="ar-empty-icon" aria-hidden="true">
              <Icon name="box" size={22} />
            </span>
            <strong>قلمی مطابق فیلترهای فعلی پیدا نشد</strong>
            <p>عبارت جست‌وجو یا فیلترها را تغییر دهید، یا اولین قلم اموال را ثبت کنید.</p>
            {canCreate ? (
              <button type="button" className="ar-btn ar-btn--soft" onClick={openCreate}>
                <Icon name="plus" size={15} />
                ثبت قلم جدید
              </button>
            ) : null}
          </div>
        ) : (
          <div
            className="ar-table-wrap"
            role="table"
            aria-label="دفتر اموال"
            aria-busy={loading}
          >
            <div className="ar-table-head" role="row">
              <span role="columnheader">قلم</span>
              <span role="columnheader">دسته‌بندی</span>
              <span role="columnheader">محل استقرار</span>
              <span role="columnheader">تاریخ خرید</span>
              <span role="columnheader">ارزش دفتری</span>
              <span role="columnheader">وضعیت</span>
              <span role="columnheader" className="ar-th-actions">عملیات</span>
            </div>
            <div className="ar-rows" role="rowgroup">
              {assets.map((asset) => {
                const photos = asset.photos ?? []
                const primary = photos.find((photo) => photo.isPrimary) ?? photos[0]
                const photoCount = photos.length
                return (
                  <div
                    key={asset.id}
                    role="row"
                    className={`ar-row ${asset.isActive ? '' : 'is-retired'}`}
                  >
                    <div role="cell" className="ar-col ar-col--item">
                      <div className="ar-cell-item">
                        <button
                          type="button"
                          className="ar-thumb-btn"
                          onClick={() => setDetail(asset)}
                          title={primary ? 'مشاهده عکس‌ها' : 'افزودن عکس'}
                          aria-label={`عکس‌های ${asset.persianName}`}
                        >
                          {primary ? (
                            <img
                              className="ar-thumb"
                              src={primary.imageUrl}
                              alt={asset.persianName}
                              loading="lazy"
                            />
                          ) : (
                            <span className="ar-thumb ar-thumb--empty">
                              <Icon name="image" size={16} />
                            </span>
                          )}
                        </button>
                        <div className="ar-item-meta">
                          <strong className="ar-item-name" title={asset.persianName}>
                            {asset.persianName}
                          </strong>
                          {asset.englishName || asset.serialNumber ? (
                            <div className="ar-item-sub">
                              {asset.englishName ? (
                                <span className="ltr-text" title={asset.englishName}>
                                  {asset.englishName}
                                </span>
                              ) : null}
                              {asset.serialNumber ? (
                                <span className="ar-serial ltr-text" dir="ltr">
                                  {asset.serialNumber}
                                </span>
                              ) : null}
                            </div>
                          ) : null}
                        </div>
                      </div>
                    </div>

                    <div className="ar-meta">
                      <div role="cell" className="ar-col ar-col--cat">
                        <span className="ar-chip">{asset.category}</span>
                      </div>
                      <div role="cell" className="ar-col ar-col--loc">
                        <span className="ar-location">
                          <Icon name="pin" size={13} />
                          {asset.location}
                        </span>
                      </div>
                      <div role="cell" className="ar-col ar-col--date">
                        <span className="ar-date">
                          {asset.purchaseDate
                            ? gregorianIsoToShamsiLabel(asset.purchaseDate)
                            : '—'}
                        </span>
                      </div>
                    </div>

                    <div role="cell" className="ar-col ar-col--value">
                      <strong className="ar-money ar-money--strong">
                        {formatNumber(asset.totalValue)} <small>تومان</small>
                      </strong>
                      <span className="ar-value-sub">
                        {toPersianNumber(asset.quantity)} × {formatNumber(asset.unitPrice)}{' '}
                        تومان
                      </span>
                    </div>

                    <div role="cell" className="ar-col ar-col--status">
                      {asset.isActive ? (
                        <span className="ar-status is-active">
                          <i aria-hidden="true" />
                          در سرویس
                        </span>
                      ) : (
                        <span
                          className="ar-status is-retired"
                          title={
                            asset.disposalNote ? `علت: ${asset.disposalNote}` : 'خارج از رده'
                          }
                        >
                          <i aria-hidden="true" />
                          خارج از رده
                        </span>
                      )}
                    </div>

                    <div role="cell" className="ar-col ar-col--actions">
                      <div className="ar-row-actions">
                        <button
                          type="button"
                          className="ar-icon-btn"
                          onClick={() => setDetail(asset)}
                          title={`عکس‌ها${photoCount ? ` (${toPersianNumber(photoCount)})` : ''}`}
                          aria-label={`عکس‌های ${asset.persianName}`}
                        >
                          <Icon name="image" size={15} />
                        </button>
                        {canUpdate ? (
                          <button
                            type="button"
                            className="ar-icon-btn"
                            onClick={() => openEdit(asset)}
                            title="ویرایش"
                            aria-label={`ویرایش ${asset.persianName}`}
                          >
                            <Icon name="edit" size={15} />
                          </button>
                        ) : null}
                        {canUpdate ? (
                          asset.isActive ? (
                            <button
                              type="button"
                              className="ar-icon-btn is-danger-hover"
                              onClick={() => openRetire(asset)}
                              disabled={actionBusy}
                              title="خارج از رده کردن"
                              aria-label={`خارج از رده کردن ${asset.persianName}`}
                            >
                              <Icon name="archive" size={15} />
                            </button>
                          ) : (
                            <button
                              type="button"
                              className="ar-icon-btn is-ok-hover"
                              onClick={() => restoreAsset(asset)}
                              disabled={actionBusy}
                              title="بازگشت به سرویس"
                              aria-label={`بازگشت ${asset.persianName} به سرویس`}
                            >
                              <Icon name="restore" size={15} />
                            </button>
                          )
                        ) : null}
                        {canDelete ? (
                          <button
                            type="button"
                            className="ar-icon-btn is-danger-hover"
                            onClick={() => openDelete(asset)}
                            disabled={actionBusy}
                            title="حذف"
                            aria-label={`حذف ${asset.persianName}`}
                          >
                            <Icon name="trash" size={15} />
                          </button>
                        ) : null}
                      </div>
                    </div>
                  </div>
                )
              })}
            </div>
          </div>
        )}

        {totalPages > 1 ? (
          <div className="ar-pagination">
            <button
              type="button"
              className="ar-page-btn"
              disabled={page <= 1 || loading}
              onClick={() => setPage((current) => Math.max(1, current - 1))}
            >
              <Icon name="arrow-right" size={14} />
              قبلی
            </button>
            <span className="ar-page-indicator">
              صفحه {toPersianNumber(page)} از {toPersianNumber(totalPages)}
            </span>
            <button
              type="button"
              className="ar-page-btn"
              disabled={page >= totalPages || loading}
              onClick={() => setPage((current) => Math.min(totalPages, current + 1))}
            >
              بعدی
              <Icon name="arrow-left" size={14} />
            </button>
          </div>
        ) : null}
      </section>

      {/* ── create / edit modal ── */}
      {formOpen ? (
        <div
          className="ar-modal-backdrop"
          onClick={(event) => {
            if (event.target === event.currentTarget) closeForm()
          }}
        >
          <div
            className="ar-modal"
            role="dialog"
            aria-modal="true"
            aria-labelledby="asset-form-title"
          >
            <header className="ar-modal-head">
              <div>
                <span className="ar-eyebrow">{form.id ? 'ویرایش قلم' : 'ثبت قلم جدید'}</span>
                <h3 id="asset-form-title">
                  {form.id ? 'ویرایش قلم اموال' : 'ثبت قلم اموال جدید'}
                </h3>
                <p>فیلدهای ستاره‌دار الزامی‌اند؛ تا {toPersianNumber(MAX_PHOTOS)} عکس می‌توانید ضمیمه کنید.</p>
              </div>
              <button
                type="button"
                className="ar-close-btn"
                onClick={closeForm}
                aria-label="بستن فرم"
              >
                <Icon name="close" size={16} />
              </button>
            </header>

            <form onSubmit={submit} className="ar-form">
              <div className="ar-modal-body">
                <section className="ar-form-section">
                  <div className="ar-section-head">
                    <span>مشخصات قلم</span>
                    <i aria-hidden="true" />
                  </div>
                  <div className="ar-form-grid">
                    <label className="ar-field">
                      <span>نام فارسی *</span>
                      <input
                        value={form.persianName}
                        placeholder="مثلاً اسپرسوساز نیمه‌صنعتی"
                        onChange={(event) =>
                          setForm((current) => ({ ...current, persianName: event.target.value }))
                        }
                        autoFocus
                        required
                      />
                    </label>
                    <label className="ar-field">
                      <span>نام انگلیسی</span>
                      <input
                        className="ltr-input"
                        value={form.englishName}
                        placeholder="Espresso Machine"
                        onChange={(event) =>
                          setForm((current) => ({ ...current, englishName: event.target.value }))
                        }
                      />
                    </label>
                    <label className="ar-field">
                      <span>دسته‌بندی *</span>
                      <select
                        value={form.category}
                        onChange={(event) => {
                          const value = event.target.value
                          setForm((current) => ({
                            ...current,
                            category: value,
                            customCategory: value === '__custom' ? current.customCategory : '',
                          }))
                        }}
                      >
                        {CATEGORY_PRESETS.map((category) => (
                          <option key={category} value={category}>{category}</option>
                        ))}
                        <option value="__custom">دستهٔ دیگر...</option>
                      </select>
                    </label>
                    {form.category === '__custom' ? (
                      <label className="ar-field">
                        <span>نام دستهٔ جدید *</span>
                        <input
                          value={form.customCategory}
                          placeholder="نام دستهٔ جدید"
                          onChange={(event) =>
                            setForm((current) => ({
                              ...current,
                              customCategory: event.target.value,
                            }))
                          }
                          required
                        />
                      </label>
                    ) : null}
                    <label className="ar-field">
                      <span>شماره سریال / شناسه</span>
                      <input
                        className="ltr-input"
                        value={form.serialNumber}
                        placeholder="SN-..."
                        onChange={(event) =>
                          setForm((current) => ({
                            ...current,
                            serialNumber: event.target.value,
                          }))
                        }
                      />
                    </label>
                    <label className="ar-field">
                      <span>محل استقرار *</span>
                      <input
                        list="asset-locations"
                        value={form.location}
                        placeholder="مثلاً بار"
                        onChange={(event) =>
                          setForm((current) => ({ ...current, location: event.target.value }))
                        }
                        required
                      />
                      <datalist id="asset-locations">
                        {LOCATION_PRESETS.map((location) => (
                          <option key={location} value={location} />
                        ))}
                      </datalist>
                    </label>
                  </div>
                </section>

                <section className="ar-form-section">
                  <div className="ar-section-head">
                    <span>خرید و ارزش دفتری</span>
                    <i aria-hidden="true" />
                  </div>
                  <div className="ar-form-grid">
                    <label className="ar-field">
                      <span>تاریخ خرید</span>
                      <ShamsiDatePicker
                        value={form.purchaseDate ?? ''}
                        onChange={(purchaseDate) =>
                          setForm((current) => ({ ...current, purchaseDate }))
                        }
                        showHint={false}
                      />
                    </label>
                    <label className="ar-field">
                      <span>تأمین‌کننده</span>
                      <input
                        value={form.supplierName}
                        placeholder="نام فروشنده یا شرکت"
                        onChange={(event) =>
                          setForm((current) => ({
                            ...current,
                            supplierName: event.target.value,
                          }))
                        }
                      />
                    </label>
                    <label className="ar-field">
                      <span>قیمت واحد (تومان) *</span>
                      <input
                        type="number"
                        min="0"
                        value={form.unitPrice}
                        placeholder="0"
                        onChange={(event) =>
                          setForm((current) => ({ ...current, unitPrice: event.target.value }))
                        }
                        required
                      />
                    </label>
                    <label className="ar-field">
                      <span>تعداد *</span>
                      <input
                        type="number"
                        min="1"
                        value={form.quantity}
                        placeholder="1"
                        onChange={(event) =>
                          setForm((current) => ({ ...current, quantity: event.target.value }))
                        }
                        required
                      />
                    </label>
                    <div className="ar-value-preview">
                      <span>ارزش دفتری (نمایش زندهٔ قیمت × تعداد)</span>
                      <strong>
                        {formatNumber(pendingValue)} <small>تومان</small>
                      </strong>
                    </div>
                  </div>
                </section>

                <section className="ar-form-section">
                  <div className="ar-section-head">
                    <span>عکس‌ها و یادداشت</span>
                    <i aria-hidden="true" />
                  </div>
                  <div className="ar-form-grid">
                    <div className="ar-field ar-field--full">
                      <span>عکس‌ها</span>
                      <div className="ar-upload-box">
                        <div
                          className={`ar-upload-drop ${dragOver ? 'is-drag' : ''}`}
                          onDragEnter={(event) => {
                            event.preventDefault()
                            if (canAddPendingFiles) setDragOver(true)
                          }}
                          onDragOver={(event) => {
                            event.preventDefault()
                            if (canAddPendingFiles) setDragOver(true)
                          }}
                          onDragLeave={() => setDragOver(false)}
                          onDrop={onUploadDrop}
                        >
                          <div className="ar-upload-info">
                            <span className="ar-upload-icon" aria-hidden="true">
                              <Icon name="upload" size={17} />
                            </span>
                            <div>
                              <strong>عکس‌های قلم</strong>
                              <small>{uploadHint}</small>
                            </div>
                          </div>
                          <input
                            ref={fileInputRef}
                            type="file"
                            accept="image/jpeg,image/png,image/webp,image/gif,image/bmp"
                            multiple
                            className="ar-file-input"
                            aria-label="انتخاب عکس‌های قلم"
                            onChange={handlePendingFileSelect}
                            disabled={!canAddPendingFiles}
                          />
                          <button
                            type="button"
                            className="ar-btn ar-btn--soft"
                            disabled={!canAddPendingFiles}
                            onClick={() => fileInputRef.current?.click()}
                          >
                            <Icon name="image" size={15} />
                            انتخاب عکس
                          </button>
                        </div>

                        {pendingFiles.length ? (
                          <div className="ar-pending-wrap">
                            <span className="ar-pending-head">
                              عکس‌های جدید ({toPersianNumber(pendingFiles.length)})
                            </span>
                            <div className="ar-photo-previews">
                              {pendingFiles.map((file, index) => (
                                <figure key={`${file.name}-${file.size}-${index}`} className="ar-preview-card">
                                  <img src={objectUrls[index]} alt="پیش‌نمایش عکس" />
                                  <figcaption title={file.name}>{file.name}</figcaption>
                                  <button
                                    type="button"
                                    className="ar-preview-remove"
                                    onClick={() => removePendingFile(index)}
                                    aria-label={`حذف ${file.name}`}
                                    title="حذف عکس"
                                  >
                                    <Icon name="close" size={11} />
                                  </button>
                                </figure>
                              ))}
                            </div>
                          </div>
                        ) : null}
                      </div>
                    </div>

                    <label className="ar-field ar-field--full">
                      <span>یادداشت</span>
                      <textarea
                        rows={3}
                        value={form.note}
                        placeholder="توضیحات، وضعیت ظاهری، تاریخچهٔ تعمیر..."
                        onChange={(event) =>
                          setForm((current) => ({ ...current, note: event.target.value }))
                        }
                      />
                    </label>
                  </div>
                </section>
              </div>

              <footer className="ar-modal-foot">
                <button type="submit" className="ar-btn ar-btn--primary" disabled={saving}>
                  {saving ? (
                    <>
                      <span className="ar-spinner ar-spinner--sm" aria-hidden="true" />
                      در حال ذخیره...
                    </>
                  ) : form.id ? (
                    'ذخیره تغییرات'
                  ) : (
                    'ثبت قلم'
                  )}
                </button>
                <button type="button" className="ar-btn ar-btn--ghost" onClick={closeForm}>
                  انصراف
                </button>
              </footer>
            </form>
          </div>
        </div>
      ) : null}

      {/* ── photos gallery modal ── */}
      {detail ? (
        <div
          className="ar-modal-backdrop"
          onClick={(event) => {
            if (event.target === event.currentTarget) setDetail(null)
          }}
        >
          <div
            className="ar-modal ar-modal--photos"
            role="dialog"
            aria-modal="true"
            aria-labelledby="asset-photos-title"
          >
            <header className="ar-modal-head">
              <div>
                <span className="ar-eyebrow">گالری عکس</span>
                <h3 id="asset-photos-title">عکس‌های «{detail.persianName}»</h3>
                <p>
                  {detail.category} — {detail.location} — ارزش دفتری {formatNumber(detail.totalValue)} تومان
                </p>
              </div>
              <div className="ar-modal-head-actions">
                {canCreate && detailPhotos.length < MAX_PHOTOS ? (
                  <button
                    type="button"
                    className="ar-btn ar-btn--soft ar-btn--compact"
                    onClick={openExistingPhotoPicker}
                    disabled={photoBusy}
                  >
                    <Icon name="plus" size={14} />
                    افزودن عکس
                  </button>
                ) : null}
                <button
                  type="button"
                  className="ar-close-btn"
                  onClick={() => setDetail(null)}
                  aria-label="بستن گالری"
                >
                  <Icon name="close" size={16} />
                </button>
              </div>
            </header>

            <div className="ar-modal-body">
              <div className="ar-meta-grid">
                <div className="ar-meta-item">
                  <span>دسته‌بندی</span>
                  <strong>{detail.category}</strong>
                </div>
                <div className="ar-meta-item">
                  <span>محل استقرار</span>
                  <strong>{detail.location}</strong>
                </div>
                <div className="ar-meta-item">
                  <span>شماره سریال</span>
                  <strong className="ltr-text" dir="ltr">{detail.serialNumber || '—'}</strong>
                </div>
                <div className="ar-meta-item">
                  <span>تاریخ خرید</span>
                  <strong>
                    {detail.purchaseDate ? gregorianIsoToShamsiLabel(detail.purchaseDate) : '—'}
                  </strong>
                </div>
                <div className="ar-meta-item">
                  <span>تأمین‌کننده</span>
                  <strong>{detail.supplierName || '—'}</strong>
                </div>
                <div className="ar-meta-item">
                  <span>وضعیت</span>
                  <strong>{detail.isActive ? 'در سرویس' : 'خارج از رده'}</strong>
                </div>
              </div>

              {detail.note ? (
                <div className="ar-note-box">
                  <strong>یادداشت</strong>
                  {detail.note}
                </div>
              ) : null}

              {!detail.isActive && detail.disposalNote ? (
                <div className="ar-note-box ar-note-box--danger">
                  <strong>علت خروج از رده</strong>
                  {detail.disposalNote}
                </div>
              ) : null}

              <div className="ar-photo-panel-head">
                <strong>عکس‌ها</strong>
                <span>{toPersianNumber(detailPhotos.length)} از {toPersianNumber(MAX_PHOTOS)}</span>
              </div>

              {!detailPhotos.length ? (
                <div className="ar-photo-empty">
                  <Icon name="image" size={22} />
                  <span>برای این قلم هنوز عکسی ثبت نشده است.</span>
                  {canCreate ? (
                    <button
                      type="button"
                      className="ar-btn ar-btn--soft"
                      onClick={openExistingPhotoPicker}
                      disabled={photoBusy}
                    >
                      <Icon name="plus" size={14} />
                      افزودن اولین عکس
                    </button>
                  ) : null}
                </div>
              ) : (
                <div className="ar-photo-grid">
                  {detailPhotos.map((photo) => (
                    <figure key={photo.id} className="ar-photo-card">
                      <div className="ar-photo-frame">
                        <img src={photo.imageUrl} alt={`عکس ${detail.persianName}`} loading="lazy" />
                        {photo.isPrimary ? (
                          <span className="ar-primary-badge">
                            <Icon name="check" size={11} />
                            اصلی
                          </span>
                        ) : null}
                      </div>
                      <figcaption className="ar-photo-actions">
                        {!photo.isPrimary && canUpdate ? (
                          <button
                            type="button"
                            className="ar-photo-btn"
                            onClick={() => setPrimaryPhoto(photo.id)}
                            disabled={photoBusy}
                          >
                            اصلی کن
                          </button>
                        ) : null}
                        {canDelete ? (
                          <button
                            type="button"
                            className="ar-photo-btn is-danger"
                            onClick={() => deletePhoto(photo.id)}
                            disabled={photoBusy}
                          >
                            حذف
                          </button>
                        ) : null}
                      </figcaption>
                    </figure>
                  ))}
                </div>
              )}

              <input
                ref={detailFileInputRef}
                type="file"
                accept="image/jpeg,image/png,image/webp,image/gif,image/bmp"
                className="ar-file-input"
                aria-label="انتخاب عکس برای قلم"
                onChange={handleExistingPhotoFile}
                disabled={photoBusy || detailPhotos.length >= MAX_PHOTOS}
              />
            </div>

            <footer className="ar-modal-foot">
              <button type="button" className="ar-btn ar-btn--ghost" onClick={() => setDetail(null)}>
                بستن
              </button>
            </footer>
          </div>
        </div>
      ) : null}

      {/* ── retire modal ── */}
      {retireTarget ? (
        <div
          className="ar-modal-backdrop"
          onClick={(event) => {
            if (event.target === event.currentTarget) setRetireTarget(null)
          }}
        >
          <div
            className="ar-modal ar-modal--sm"
            role="dialog"
            aria-modal="true"
            aria-labelledby="asset-retire-title"
          >
            <header className="ar-modal-head">
              <div>
                <span className="ar-eyebrow">تغییر وضعیت</span>
                <h3 id="asset-retire-title">خارج از رده کردن قلم</h3>
              </div>
              <button
                type="button"
                className="ar-close-btn"
                onClick={() => setRetireTarget(null)}
                aria-label="بستن"
              >
                <Icon name="close" size={16} />
              </button>
            </header>
            <div className="ar-modal-body">
              <p className="ar-confirm-text">
                قلم <strong>«{retireTarget.persianName}»</strong> از لیست اقلام در سرویس خارج
                می‌شود و در بخش «خارج از رده» باقی می‌ماند. در صورت نیاز می‌توانید بعداً آن را به
                سرویس برگردانید.
              </p>
              <label className="ar-field">
                <span>علت خروج از رده (اختیاری)</span>
                <textarea
                  rows={2}
                  value={disposalNote}
                  placeholder="فروش، خرابی، واگذاری..."
                  onChange={(event) => setDisposalNote(event.target.value)}
                />
              </label>
            </div>
            <footer className="ar-modal-foot">
              <button
                type="button"
                className="ar-btn ar-btn--danger"
                onClick={confirmRetire}
                disabled={actionBusy}
              >
                {actionBusy ? 'در حال ثبت...' : 'خارج از رده کن'}
              </button>
              <button
                type="button"
                className="ar-btn ar-btn--ghost"
                onClick={() => setRetireTarget(null)}
                disabled={actionBusy}
              >
                انصراف
              </button>
            </footer>
          </div>
        </div>
      ) : null}

      {/* ── delete confirm modal ── */}
      {deleteTarget ? (
        <div
          className="ar-modal-backdrop"
          onClick={(event) => {
            if (event.target === event.currentTarget) setDeleteTarget(null)
          }}
        >
          <div
            className="ar-modal ar-modal--sm"
            role="dialog"
            aria-modal="true"
            aria-labelledby="asset-delete-title"
          >
            <header className="ar-modal-head">
              <div>
                <span className="ar-eyebrow">حذف قلم</span>
                <h3 id="asset-delete-title">حذف قلم اموال</h3>
              </div>
              <button
                type="button"
                className="ar-close-btn"
                onClick={() => setDeleteTarget(null)}
                aria-label="بستن"
              >
                <Icon name="close" size={16} />
              </button>
            </header>
            <div className="ar-modal-body">
              <div className="ar-confirm-icon" aria-hidden="true">
                <Icon name="warning" size={20} />
              </div>
              <p className="ar-confirm-text">
                <strong>«{deleteTarget.persianName}»</strong> به همراه همهٔ عکس‌هایش برای همیشه
                حذف می‌شود. این عملیات قابل بازگشت نیست.
              </p>
            </div>
            <footer className="ar-modal-foot">
              <button
                type="button"
                className="ar-btn ar-btn--danger"
                onClick={confirmDelete}
                disabled={actionBusy}
              >
                {actionBusy ? 'در حال حذف...' : 'حذف برای همیشه'}
              </button>
              <button
                type="button"
                className="ar-btn ar-btn--ghost"
                onClick={() => setDeleteTarget(null)}
                disabled={actionBusy}
              >
                انصراف
              </button>
            </footer>
          </div>
        </div>
      ) : null}
    </div>
  )
}
