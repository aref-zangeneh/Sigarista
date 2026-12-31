import { formatMoney } from './DataTable'
import { formatPhoneNumber, toPersianNumber as formatFaNumber } from '../utils/adminFormatters'
import { hasPermission, PERMISSIONS } from '../utils/adminPermissions'
import { RowActionsMenu } from './RowActionsMenu.jsx'

function stockStatusBadge(item) {
  if (item.currentQuantity < 0) {
    return <span className="stock-badge stock-badge--negative">منفی</span>
  }
  if (item.isLowStock) {
    return <span className="stock-badge stock-badge--low">کم</span>
  }
  return <span className="stock-badge stock-badge--ok">مناسب</span>
}

function movementTypeLabel(type) {
  if (type === 'Restock') return 'شارژ موجودی'
  if (type === 'ManualAdjustment') return 'تصحیح دستی'
  if (type === 'SaleDeduction') return 'کسر فروش'
  if (type === 'SaleReversal') return 'برگشت فروش'
  if (type === 'ProductionDeduction') return 'کسر تولید'
  if (type === 'PackagingConsumption') return 'مصرف بسته‌بندی'
  if (type === 'TransferOut') return 'خروج انتقالی'
  if (type === 'TransferIn') return 'ورود انتقالی'
  if (type === 'WarehouseReceipt') return 'رسید ورود به انبار'
  if (type === 'WarehouseIssue') return 'سند خروج از انبار'
  if (type === 'VoucherReversal') return 'ابطال سند انبار'
  return type
}

export function buildCategoryColumns({ toPersianNumber, editCategory, handleDeleteCategory, session }) {
  const canUpdate = hasPermission(session, PERMISSIONS.categories.update)
  const canDelete = hasPermission(session, PERMISSIONS.categories.delete)
  return [
    { accessorKey: 'name', header: 'نام' },
    { accessorKey: 'slug', header: 'اسلاگ', meta: { className: 'ltr-text' } },
    {
      accessorKey: 'displayOrder',
      header: 'ترتیب نمایش',
      cell: ({ getValue }) => toPersianNumber(getValue() ?? 0),
    },
    {
      accessorKey: 'itemCount',
      header: 'تعداد آیتم',
      cell: ({ getValue }) => toPersianNumber(getValue()),
    },
    {
      id: 'status',
      header: 'وضعیت نمایش',
      accessorFn: (row) => `${row.isActive} ${row.showInPublicMenu !== false}`,
      cell: ({ row }) => (
        <>
          {!row.original.isActive
            ? 'مخفی (کلاً غیرفعال)'
            : row.original.showInPublicMenu === false
              ? 'فقط در POS'
              : 'نمایش در منو و POS'}
          {row.original.isActive && row.original.showInPublicMenu === false ? (
            <div className="table-subtext" style={{ color: 'var(--accent)', fontWeight: 700 }}>
              مخفی از منوی مشتری
            </div>
          ) : null}
        </>
      ),
    },
    {
      id: 'actions',
      header: 'عملیات',
      enableSorting: false,
      cell: ({ row }) => (
        <div className="table-actions">
          {canUpdate ? (
            <button type="button" className="link-button" onClick={() => editCategory(row.original)}>
              ویرایش
            </button>
          ) : null}
          {canDelete ? (
            <button
              type="button"
              className="link-button link-danger"
              onClick={() => handleDeleteCategory(row.original.id)}
            >
              حذف
            </button>
          ) : null}
          {!canUpdate && !canDelete ? <span className="table-subtext">—</span> : null}
        </div>
      ),
    },
  ]
}

export function buildMenuItemColumns({
  toPersianNumber,
  joinTags,
  editMenuItem,
  handleDuplicateMenuItem,
  openMenuItemPriceHistory,
  handleDeleteMenuItem,
  session,
}) {
  const canCreate = hasPermission(session, PERMISSIONS['menu-items'].create)
  const canUpdate = hasPermission(session, PERMISSIONS['menu-items'].update)
  const canDelete = hasPermission(session, PERMISSIONS['menu-items'].delete)
  const fmtNum = toPersianNumber ?? formatFaNumber
  return [
    {
      id: 'name',
      header: 'آیتم',
      accessorFn: (row) => `${row.persianName ?? row.name} ${row.englishName}`,
      cell: ({ row }) => {
        const item = row.original
        const name = item.persianName ?? item.name
        const tagText = joinTags ? joinTags(item.tags) : ''
        return (
          <div className="mi-cell-item">
            {item.imageUrl ? (
              <img src={item.imageUrl} alt="" className="mi-cell-thumb" loading="lazy" />
            ) : (
              <span className="mi-cell-thumb mi-cell-thumb--empty" aria-hidden="true">
                {(name || '•').trim().slice(0, 1)}
              </span>
            )}
            <div className="mi-cell-item-body">
              <div className="mi-cell-title-row">
                <strong className="mi-cell-name">{name}</strong>
                {item.featured ? <span className="mi-pill mi-pill--featured" title="آیتم ویژه">★</span> : null}
                {item.isBundle ? (
                  <span className="mi-pill mi-pill--bundle">
                    باندل ({fmtNum(item.bundleItemCount ?? 0)})
                  </span>
                ) : null}
              </div>
              {item.englishName || tagText ? (
                <div className="mi-cell-sub-row">
                  {item.englishName ? <span className="ltr-text">{item.englishName}</span> : null}
                  {item.englishName && tagText ? <span className="mi-dot-sep">·</span> : null}
                  {tagText ? <span>{tagText}</span> : null}
                </div>
              ) : null}
            </div>
          </div>
        )
      },
    },
    {
      accessorKey: 'categoryName',
      header: 'دسته‌بندی',
      cell: ({ getValue }) => <span className="mi-cat-chip">{getValue() || '—'}</span>,
    },
    {
      id: 'price',
      header: 'قیمت',
      accessorFn: (row) => row.price,
      cell: ({ row }) => {
        const item = row.original
        const purchase = item.purchasePrice
        const sale = Number(item.price) || 0
        const profit = purchase != null ? sale - Number(purchase) : null
        const hasSub =
          purchase != null ||
          Boolean(item.specialOfferPrice) ||
          (item.isBundle && Number(item.bundleRegularTotal) > 0)
        return (
          <div className="mi-cell-price">
            <div className="mi-cell-price-main">
              <strong>{formatMoney(item.price)}</strong>
              {item.specialOfferPrice ? (
                <span className="mi-pill mi-pill--offer" title="قیمت پیشنهادی">
                  ویژه {formatMoney(item.specialOfferPrice)}
                </span>
              ) : null}
            </div>
            {hasSub ? (
              <div className="mi-cell-sub-row">
                {purchase != null ? (
                  <span>
                    خرید {formatMoney(purchase)}
                    {profit != null ? ` · سود ${formatMoney(profit)}` : ''}
                  </span>
                ) : null}
                {item.isBundle && Number(item.bundleRegularTotal) > 0 ? (
                  <span>ارزش {formatMoney(item.bundleRegularTotal)}</span>
                ) : null}
              </div>
            ) : null}
          </div>
        )
      },
    },
    {
      id: 'status',
      header: 'وضعیت',
      accessorFn: (row) => `${row.isActive} ${row.isOrderable} ${row.trackInventory ? row.stockQuantity : ''}`,
      cell: ({ row }) => {
        const item = row.original
        const qty = Number(item.stockQuantity ?? 0)
        const minAlert = Number(item.minStockAlert ?? 0)
        const stockState = qty <= 0 ? 'is-out' : qty <= minAlert ? 'is-low' : 'is-ok'
        const isPosOnly =
          item.isActive && (item.showInPublicMenu === false || item.categoryShowInPublicMenu === false)
        const visibilityCls = !item.isActive
          ? 'mi-pill--muted'
          : isPosOnly
            ? 'mi-pill--pos'
            : 'mi-pill--live'
        const visibilityLabel = !item.isActive ? 'مخفی' : isPosOnly ? 'فقط POS' : 'فعال'
        const visibilityTitle = !item.isActive
          ? 'مخفی (کلاً غیرفعال)'
          : item.showInPublicMenu === false
            ? 'مخفی از منوی مشتری — فعال در POS'
            : item.categoryShowInPublicMenu === false
              ? 'مخفی از منوی مشتری (از طریق دسته‌بندی) — فعال در POS'
              : 'نمایش در منوی مشتری و POS'

        return (
          <div className="mi-cell-status-row">
            <span className={`mi-pill ${visibilityCls}`} title={visibilityTitle}>
              <span className="mi-pill-dot" aria-hidden="true" />
              {visibilityLabel}
            </span>
            {!item.isOrderable ? (
              <span className="mi-pill mi-pill--warn" title="فعلاً غیرقابل سفارش">
                غیرقابل سفارش
              </span>
            ) : null}
            {item.trackInventory ? (
              <span className={`mi-pill mi-pill--stock ${stockState}`}>
                {qty <= 0 ? 'ناموجود' : `موجودی ${fmtNum(qty)}`}
              </span>
            ) : null}
          </div>
        )
      },
    },
    {
      accessorKey: 'displayOrder',
      header: 'ترتیب',
      cell: ({ getValue }) => <span className="mi-order-num">{fmtNum(getValue() ?? 0)}</span>,
    },
    {
      id: 'actions',
      header: '',
      enableSorting: false,
      cell: ({ row }) => {
        const item = row.original
        return (
          <RowActionsMenu
            label={`عملیات ${item.persianName ?? item.name ?? ''}`}
            items={[
              {
                key: 'edit',
                show: canUpdate,
                label: 'ویرایش آیتم',
                icon: (
                  <svg viewBox="0 0 16 16" width="14" height="14" fill="none" stroke="currentColor" strokeWidth="1.5" strokeLinecap="round" strokeLinejoin="round">
                    <path d="M11.5 2.5a1.8 1.8 0 0 1 2.5 2.5L5.8 13.2 2.5 14l.8-3.3 8.2-8.2z" />
                  </svg>
                ),
                onClick: () => editMenuItem(item),
              },
              {
                key: 'price-history',
                show: Boolean(openMenuItemPriceHistory),
                label: 'روند قیمت',
                title: 'مشاهده تاریخچه و نمودار روند قیمت خرید و فروش',
                icon: (
                  <svg viewBox="0 0 16 16" width="14" height="14" fill="none" stroke="currentColor" strokeWidth="1.5" strokeLinecap="round" strokeLinejoin="round">
                    <path d="M2 12l3.8-4 3 2.5L14 4.5" />
                    <path d="M10.5 4.5H14V8" />
                  </svg>
                ),
                onClick: () => openMenuItemPriceHistory(item),
              },
              {
                key: 'duplicate',
                show: Boolean(handleDuplicateMenuItem) && canCreate,
                label: 'کپی کامل آیتم',
                title: 'ساخت کپی کامل از این آیتم (به همراه قیمت‌ها، دستور پخت و گروه‌های آپشن)',
                icon: (
                  <svg viewBox="0 0 16 16" width="14" height="14" fill="none" stroke="currentColor" strokeWidth="1.5" strokeLinecap="round" strokeLinejoin="round">
                    <rect x="5" y="5" width="8.5" height="8.5" rx="1.5" />
                    <path d="M11 5V3.5A1.5 1.5 0 0 0 9.5 2h-6A1.5 1.5 0 0 0 2 3.5v6A1.5 1.5 0 0 0 3.5 11H5" />
                  </svg>
                ),
                onClick: () => handleDuplicateMenuItem(item),
              },
              {
                key: 'delete',
                show: canDelete,
                label: 'حذف آیتم',
                danger: true,
                dividerBefore: true,
                icon: (
                  <svg viewBox="0 0 16 16" width="14" height="14" fill="none" stroke="currentColor" strokeWidth="1.5" strokeLinecap="round" strokeLinejoin="round">
                    <path d="M2.5 4.5h11M6 4.5V3a1 1 0 0 1 1-1h2a1 1 0 0 1 1 1v1.5M4.5 4.5l.6 8.5a1 1 0 0 0 1 .9h3.8a1 1 0 0 0 1-.9l.6-8.5" />
                  </svg>
                ),
                onClick: () => handleDeleteMenuItem(item.id),
              },
            ]}
          />
        )
      },
    },
  ]
}

export function buildAddonColumns({ joinTags, setAddonForm, emptyAddonForm, bumpTableReload, addonForm, session, apiRequest, setSaving, setError, setMessage, getReadableError }) {
  const canUpdate = hasPermission(session, PERMISSIONS.addons.update)
  const canDelete = hasPermission(session, PERMISSIONS.addons.delete)
  return [
    {
      id: 'name',
      header: 'نام',
      accessorFn: (row) => `${row.persianName} ${row.englishName}`,
      cell: ({ row }) => (
        <>
          <strong>{row.original.persianName}</strong>
          <div className="table-subtext ltr-text">{row.original.englishName}</div>
        </>
      ),
    },
    {
      accessorKey: 'price',
      header: 'قیمت',
      cell: ({ row }) => (
        <>
          {formatMoney(row.original.price)}
          {row.original.isBundle && Number(row.original.bundleRegularTotal) > 0 ? (
            <div className="table-subtext">
              ارزش جداگانه: {formatMoney(row.original.bundleRegularTotal)}
            </div>
          ) : null}
          {row.original.specialOfferPrice ? (
            <div className="table-subtext">پیشنهاد: {formatMoney(row.original.specialOfferPrice)}</div>
          ) : null}
        </>
      ),
    },
    {
      accessorKey: 'tags',
      header: 'برچسب‌ها',
      cell: ({ getValue }) => joinTags(getValue()),
      enableSorting: false,
    },
    {
      accessorKey: 'displayOrder',
      header: 'ترتیب نمایش',
      cell: ({ getValue }) => formatFaNumber(getValue() ?? 0),
    },
    {
      accessorKey: 'isActive',
      header: 'وضعیت',
      cell: ({ getValue }) => (getValue() ? 'فعال' : 'مخفی'),
    },
    {
      id: 'actions',
      header: 'عملیات',
      enableSorting: false,
      cell: ({ row }) => {
        const addon = row.original
        return (
          <div className="table-actions">
            {canUpdate ? (
              <button
                type="button"
                className="link-button"
                onClick={() =>
                  setAddonForm({
                    id: addon.id,
                    persianName: addon.persianName,
                    englishName: addon.englishName,
                    description: addon.description,
                    price: addon.price,
                    specialOfferPrice: addon.specialOfferPrice ?? '',
                    tags: joinTags(addon.tags),
                    displayOrder: addon.displayOrder,
                    isActive: addon.isActive,
                  })
                }
              >
                ویرایش
              </button>
            ) : null}
            {canDelete ? (
              <button
                type="button"
                className="link-button link-danger"
                onClick={async () => {
                  if (!window.confirm('از حذف این افزودنی مطمئن هستید؟')) return
                  setSaving(true)
                  setError('')
                  setMessage('')
                  try {
                    await apiRequest(`/admin/addons/${addon.id}`, { method: 'DELETE', token: session.token })
                    if (addonForm.id === addon.id) setAddonForm(emptyAddonForm)
                    bumpTableReload()
                    setMessage('افزودنی حذف شد.')
                  } catch (requestError) {
                    setError(getReadableError(requestError))
                  } finally {
                    setSaving(false)
                  }
                }}
              >
                حذف
              </button>
            ) : null}
            {!canUpdate && !canDelete ? <span className="table-subtext">—</span> : null}
          </div>
        )
      },
    },
  ]
}

function discountStatusLabel(discount) {
  if (!discount.isActive) {
    return 'غیرفعال'
  }

  const startsAt = discount.startsAt ? new Date(discount.startsAt) : null
  const endsAt = discount.endsAt ? new Date(discount.endsAt) : null

  if (startsAt && startsAt.toISOString() > new Date().toISOString()) {
    return 'زمان‌بندی‌شده'
  }

  if (endsAt && endsAt.toISOString() < new Date().toISOString()) {
    return 'منقضی'
  }

  return 'فعال'
}

export function buildDiscountColumns({ setDiscountForm, emptyDiscountForm, bumpTableReload, discountForm, session, apiRequest, setSaving, setError, setMessage, getReadableError }) {
  const canUpdate = hasPermission(session, PERMISSIONS.discounts.update)
  const canDelete = hasPermission(session, PERMISSIONS.discounts.delete)
  return [
    {
      accessorKey: 'name',
      header: 'نام',
      cell: ({ row }) => <strong>{row.original.name}</strong>,
    },
    {
      accessorKey: 'code',
      header: 'کد',
      cell: ({ getValue }) => getValue() || 'خودکار',
      enableSorting: false,
    },
    {
      accessorKey: 'value',
      header: 'مقدار تخفیف',
      enableSorting: false,
      cell: ({ row }) => {
        const discount = row.original
        if (discount.type === 'TieredCart') {
          const tiers = discount.tiers || []
          return <span className="ltr-text">{`پلکانی (${tiers.length} پله)`}</span>
        }
        if (discount.type === 'BuyXGetY') {
          return <span className="ltr-text">{`خرید ${discount.buyQuantity} بگیر ${discount.getQuantity}`}</span>
        }
        const isPercent = discount.valueKind === 'Percentage' || discount.valueKind === 'percentage'
        const amount = isPercent ? `${discount.value}٪` : formatMoney(discount.value)
        return <span className="ltr-text">{amount}</span>
      },
    },
    {
      accessorKey: 'isStackable',
      header: 'قابل ترکیب',
      enableSorting: false,
      cell: ({ getValue }) => (getValue() ? 'بله' : 'خیر'),
    },
    {
      accessorKey: 'isActive',
      header: 'وضعیت',
      enableSorting: false,
      cell: ({ row }) => discountStatusLabel(row.original),
    },
    {
      id: 'actions',
      header: 'عملیات',
      enableSorting: false,
      cell: ({ row }) => {
        const discount = row.original
        return (
          <div className="table-actions">
            {canUpdate ? (
            <button
              type="button"
              className="link-button"
              onClick={() =>
                setDiscountForm({
                  id: discount.id,
                  type: discount.type === 'TieredCart' ? 'TieredCart' : 'AmountOff',
                  name: discount.name,
                  description: discount.description ?? '',
                  code: discount.code ?? '',
                  valueKind: discount.valueKind === 'FixedAmount' ? 'fixed' : 'percent',
                  value: discount.value,
                  maxDiscountAmount: discount.maxDiscountAmount ?? '',
                  minCartAmount: discount.minCartAmount,
                  startsAt: discount.startsAt ? discount.startsAt.slice(0, 10) : '',
                  endsAt: discount.endsAt ? discount.endsAt.slice(0, 10) : '',
                  priority: discount.priority,
                  isStackable: discount.isStackable,
                  maxTotalUses: discount.maxTotalUses ?? '',
                  maxUsesPerCustomer: discount.maxUsesPerCustomer ?? '',
                  customerGroup: discount.customerGroup ? String(discount.customerGroup) : 'all',
                  appliesTo: discount.appliesTo ? String(discount.appliesTo) : 'order',
                  tiers: (discount.tiers || []).map((tier) => ({
                    thresholdAmount: tier.thresholdAmount,
                    valueKind: tier.valueKind === 'FixedAmount' ? 'fixed' : 'percent',
                    value: tier.value,
                  })),
                  buyQuantity: discount.buyQuantity ?? 1,
                  getQuantity: discount.getQuantity ?? 1,
                  freeItemSelection: discount.freeItemSelection || 'Cheapest',
                  maxApplications: discount.maxApplications ?? '',
                  isFlashSale: discount.isFlashSale === true,
                  startTime: discount.schedules?.[0]?.startTime ? String(discount.schedules[0].startTime).slice(0, 5) : '',
                  endTime: discount.schedules?.[0]?.endTime ? String(discount.schedules[0].endTime).slice(0, 5) : '',
                  scheduleDay: discount.schedules?.[0]?.dayOfWeek != null ? String(discount.schedules[0].dayOfWeek) : '',
                  menuItemIds: [],
                  categoryIds: [],
                  isActive: discount.isActive,
                })
              }
            >
              ویرایش
            </button>
            ) : null}
            {canUpdate ? (
            <button
              type="button"
              className="link-button"
              onClick={async () => {
                if (!window.confirm('آیا از غیرفعال کردن این تخفیف مطمئن هستید؟')) {
                  return
                }

                setSaving(true)
                setError('')
                setMessage('')

                try {
                  await apiRequest(`/admin/discounts/${discount.id}`, {
                    method: 'PUT',
                    token: session.token,
                    body: {
                      id: discount.id,
                      name: discount.name,
                      description: discount.description ?? '',
                      code: discount.code ?? '',
                      type: discount.type === 'TieredCart' ? 'TieredCart' : 'AmountOff',
                      valueKind: discount.valueKind === 'FixedAmount' ? 'FixedAmount' : 'Percentage',
                      value: discount.value,
                      maxDiscountAmount: discount.maxDiscountAmount ?? null,
                      minCartAmount: discount.minCartAmount,
                      startsAt: discount.startsAt ? new Date(discount.startsAt).toISOString() : null,
                      endsAt: discount.endsAt ? new Date(discount.endsAt).toISOString() : null,
                      isActive: !discount.isActive,
                      priority: discount.priority,
                      isStackable: discount.isStackable,
                      maxTotalUses: discount.maxTotalUses ?? null,
                      maxUsesPerCustomer: discount.maxUsesPerCustomer ?? null,
                      appliesTo: discount.appliesTo ? discount.appliesTo : 'Order',
                      customerGroup: discount.customerGroup ? discount.customerGroup : 'All',
                      menuItemIds: [],
                      categoryIds: [],
                      schedules: (discount.schedules || []).map((schedule) => ({
                        dayOfWeek: schedule.dayOfWeek ?? null,
                        startTime: schedule.startTime ? String(schedule.startTime).slice(0, 5) : null,
                        endTime: schedule.endTime ? String(schedule.endTime).slice(0, 5) : null,
                      })),
                      tiers: (discount.tiers || []).map((tier) => ({
                        thresholdAmount: tier.thresholdAmount,
                        valueKind: tier.valueKind === 'FixedAmount' ? 'FixedAmount' : 'Percentage',
                        value: tier.value,
                      })),
                      buyQuantity: discount.buyQuantity ?? 1,
                      getQuantity: discount.getQuantity ?? 1,
                      freeItemSelection: discount.freeItemSelection || 'Cheapest',
                      maxApplications: discount.maxApplications ?? null,
                      isFlashSale: discount.isFlashSale === true,
                    },
                  })

                  if (discountForm.id === discount.id) {
                    setDiscountForm(emptyDiscountForm)
                  }

                  setMessage(discount.isActive ? 'تخفیف غیرفعال شد.' : 'تخفیف فعال شد.')
                  bumpTableReload()
                } catch (requestError) {
                  setError(getReadableError(requestError))
                } finally {
                  setSaving(false)
                }
              }}
            >
              {discount.isActive ? 'غیرفعال‌سازی' : 'فعال‌سازی'}
            </button>
            ) : null}
            {canDelete ? (
            <button
              type="button"
              className="link-button link-danger"
              onClick={async () => {
                if (!window.confirm('از حذف این تخفیف مطمئن هستید؟')) {
                  return
                }

                setSaving(true)
                setError('')
                setMessage('')

                try {
                  await apiRequest(`/admin/discounts/${discount.id}`, { method: 'DELETE', token: session.token })
                  if (discountForm.id === discount.id) {
                    setDiscountForm(emptyDiscountForm)
                  }
                  bumpTableReload()
                  setMessage('تخفیف حذف شد.')
                } catch (requestError) {
                  setError(getReadableError(requestError))
                } finally {
                  setSaving(false)
                }
              }}
            >
              حذف
            </button>
            ) : null}
            {!canUpdate && !canDelete ? <span className="table-subtext">—</span> : null}
          </div>
        )
      },
    },
  ]
}

export function buildModifierColumns({ toPersianNumber, setModifierForm, emptyModifierForm, bumpTableReload, modifierForm, session, apiRequest, setSaving, setError, setMessage, getReadableError }) {
  const canUpdate = hasPermission(session, PERMISSIONS.modifiers.update)
  const canDelete = hasPermission(session, PERMISSIONS.modifiers.delete)
  return [
    {
      id: 'name',
      header: 'عنوان',
      accessorFn: (row) => `${row.persianName} ${row.englishName}`,
      cell: ({ row }) => (
        <>
          <strong>{row.original.persianName}</strong>
          <div className="table-subtext ltr-text">{row.original.englishName}</div>
        </>
      ),
    },
    {
      accessorKey: 'displayOrder',
      header: 'ترتیب نمایش',
      cell: ({ getValue }) => toPersianNumber(getValue() ?? 0),
    },
    {
      accessorKey: 'isActive',
      header: 'وضعیت',
      cell: ({ getValue }) => (getValue() ? 'فعال' : 'مخفی'),
    },
    {
      id: 'actions',
      header: 'عملیات',
      enableSorting: false,
      cell: ({ row }) => {
        const modifier = row.original
        return (
          <div className="table-actions">
            {canUpdate ? (
              <button
                type="button"
                className="link-button"
                onClick={() =>
                  setModifierForm({
                    id: modifier.id,
                    persianName: modifier.persianName,
                    englishName: modifier.englishName,
                    displayOrder: modifier.displayOrder,
                    isActive: modifier.isActive,
                  })
                }
              >
                ویرایش
              </button>
            ) : null}
            {canDelete ? (
              <button
                type="button"
                className="link-button link-danger"
                onClick={async () => {
                  if (!window.confirm('از حذف این گزینه مطمئن هستید؟')) return
                  setSaving(true)
                  setError('')
                  setMessage('')
                  try {
                    await apiRequest(`/admin/modifiers/${modifier.id}`, { method: 'DELETE', token: session.token })
                    if (modifierForm.id === modifier.id) setModifierForm(emptyModifierForm)
                    bumpTableReload()
                    setMessage('گزینه تغییر سفارش حذف شد.')
                  } catch (requestError) {
                    setError(getReadableError(requestError))
                  } finally {
                    setSaving(false)
                  }
                }}
              >
                حذف
              </button>
            ) : null}
            {!canUpdate && !canDelete ? <span className="table-subtext">—</span> : null}
          </div>
        )
      },
    },
  ]
}

export function buildIngredientColumns({ setIngredientForm, emptyIngredientForm, bumpTableReload, ingredientForm, session, apiRequest, setSaving, setError, setMessage, getReadableError, LOCATION_OPTIONS }) {
  const canUpdate = hasPermission(session, PERMISSIONS.ingredients.update)
  const canDelete = hasPermission(session, PERMISSIONS.ingredients.delete)
  return [
    {
      id: 'name',
      header: 'نام قلم',
      accessorFn: (row) => `${row.persianName} ${row.englishName} ${row.description ?? ''}`,
      cell: ({ row }) => (
        <div className="ing-name-cell">
          <strong>{row.original.persianName}</strong>
          <div className="table-subtext ltr-text">{row.original.englishName}</div>
          {row.original.description ? (
            <div className="ing-desc-snippet" title={row.original.description}>
              {row.original.description}
            </div>
          ) : null}
        </div>
      ),
    },
    {
      accessorKey: 'kind',
      header: 'نوع',
      cell: ({ getValue }) =>
        getValue() === 'packaging' ? (
          <span className="ing-kind-badge ing-kind-badge--packaging">بسته‌بندی</span>
        ) : (
          <span className="ing-kind-badge ing-kind-badge--ingredient">ماده اولیه</span>
        ),
    },
    {
      accessorKey: 'unitCost',
      header: 'بهای واحد',
      cell: ({ getValue }) => {
        const val = Number(getValue() ?? 0)
        return val > 0 ? (
          <span className="ing-cost-cell">
            {formatMoney(val)}
            <small>ت</small>
          </span>
        ) : (
          <span className="table-subtext">—</span>
        )
      },
    },
    {
      accessorKey: 'unit',
      header: 'واحد',
      cell: ({ getValue }) => <span className="ing-unit-chip">{getValue()}</span>,
    },
    {
      accessorKey: 'inventoryLocation',
      header: 'انبار',
      cell: ({ getValue }) => (
        <span className="ing-loc-chip">
          {LOCATION_OPTIONS.find((o) => o.value === getValue())?.label ?? getValue()}
        </span>
      ),
    },
    {
      id: 'suppliers',
      header: 'تامین‌کنندگان',
      cell: ({ row }) => {
        const names = row.original.supplierNames ?? []
        if (names.length === 0) return <span className="table-subtext">—</span>
        const preferredId = row.original.preferredSupplierId
        const namesWithStar = names.filter((_, index) => (row.original.supplierIds ?? [])[index] === preferredId)
        const rest = names.filter((_, index) => (row.original.supplierIds ?? [])[index] !== preferredId)
        return (
          <div className="ing-suppliers-cell">
            {namesWithStar.length > 0 ? (
              <span className="ing-preferred-badge">★ {namesWithStar.join('، ')}</span>
            ) : null}
            {rest.length > 0 ? <span className="table-subtext">{rest.join('، ')}</span> : null}
          </div>
        )
      },
    },
    {
      accessorKey: 'isActive',
      header: 'وضعیت',
      cell: ({ getValue }) =>
        getValue() ? (
          <span className="ing-status-pill ing-status-pill--active">فعال</span>
        ) : (
          <span className="ing-status-pill ing-status-pill--inactive">غیرفعال</span>
        ),
    },
    {
      id: 'actions',
      header: 'عملیات',
      enableSorting: false,
      cell: ({ row }) => {
        const ingredient = row.original
        return (
          <div className="table-actions">
            {canUpdate ? (
            <button
              type="button"
              className="link-button"
              onClick={() =>
                setIngredientForm({
                id: ingredient.id,
                persianName: ingredient.persianName,
                englishName: ingredient.englishName,
                unit: ingredient.unit,
                description: ingredient.description,
                displayOrder: ingredient.displayOrder,
                isActive: ingredient.isActive,
                inventoryLocation: ingredient.inventoryLocation ?? 'main',
                unitCost: ingredient.unitCost ?? '',
                kind: ingredient.kind ?? 'ingredient',
                supplierIds: ingredient.supplierIds ?? [],
                preferredSupplierId: ingredient.preferredSupplierId ?? '',
              })
              }
            >
              ویرایش
            </button>
            ) : null}
            {canDelete ? (
            <button
              type="button"
              className="link-button link-danger"
              onClick={async () => {
                if (!window.confirm('از حذف این ماده اولیه مطمئن هستید؟')) return
                setSaving(true)
                setError('')
                setMessage('')
                try {
                  await apiRequest(`/admin/ingredients/${ingredient.id}`, { method: 'DELETE', token: session.token })
                  if (ingredientForm.id === ingredient.id) setIngredientForm(emptyIngredientForm)
                  bumpTableReload()
                  setMessage('ماده اولیه حذف شد.')
                } catch (requestError) {
                  setError(getReadableError(requestError))
                } finally {
                  setSaving(false)
                }
              }}
            >
              حذف
            </button>
            ) : null}
            {!canUpdate && !canDelete ? <span className="table-subtext">—</span> : null}
          </div>
        )
      },
    },
  ]
}

export function buildRecipeColumns({ setRecipeState, session, apiRequest, setSaving, setError, setMessage, getReadableError, recipeState }) {
  const canUpdate = hasPermission(session, PERMISSIONS.recipes.update)
  const canDelete = hasPermission(session, PERMISSIONS.recipes.delete)
  return [
    {
      id: 'ingredient',
      header: 'ماده اولیه',
      accessorFn: (row) => `${row.ingredientPersianName} ${row.ingredientEnglishName}`,
      cell: ({ row }) => (
        <>
          <strong>{row.original.ingredientPersianName}</strong>
          <div className="table-subtext ltr-text">{row.original.ingredientEnglishName}</div>
        </>
      ),
    },
    {
      accessorKey: 'quantity',
      header: 'مقدار',
      meta: { className: 'ltr-text' },
    },
    { accessorKey: 'unit', header: 'واحد', meta: { className: 'ltr-text' } },
    {
      id: 'showToCustomer',
      header: 'نمایش به مشتری',
      cell: ({ row }) => {
        const shown = row.original.showToCustomer !== false
        return shown ? (
          <span className="recipe-visibility recipe-visible">نمایش داده می‌شود</span>
        ) : (
          <span className="recipe-visibility recipe-hidden">مخفی</span>
        )
      },
    },
    {
      id: 'actions',
      header: 'عملیات',
      enableSorting: false,
      cell: ({ row }) => {
        const line = row.original
        return (
          <div className="table-actions">
            {canUpdate ? (
              <button
                type="button"
                className="link-button"
                onClick={() =>
                  setRecipeState((current) => ({
                    ...current,
                    lineForm: {
                      ingredientId: line.ingredientId,
                      quantity: String(line.quantity),
                      showToCustomer: line.showToCustomer !== false,
                    },
                  }))
                }
              >
                ویرایش مقدار
              </button>
            ) : null}
            {canUpdate ? (
            <button
              type="button"
              className="link-button"
              onClick={async () => {
                const menuItemId = recipeState?.selectedMenuItemId
                if (!menuItemId) return
                setSaving(true)
                setError('')
                setMessage('')
                try {
                  await apiRequest(`/admin/recipes/${menuItemId}`, {
                    method: 'POST',
                    token: session.token,
                    body: {
                      menuItemId,
                      ingredientId: line.ingredientId,
                      quantity: Number(line.quantity),
                      showToCustomer: !(line.showToCustomer !== false),
                    },
                  })
                  setRecipeState((current) => ({
                    ...current,
                    lines: current.lines.map((x) =>
                      x.id === line.id ? { ...x, showToCustomer: !(x.showToCustomer !== false) } : x),
                  }))
                  setMessage(
                    line.showToCustomer !== false
                      ? `"${line.ingredientPersianName}" از منوی مشتری مخفی شد.`
                      : `"${line.ingredientPersianName}" به مشتری نمایش داده می‌شود.`,
                  )
                } catch (requestError) {
                  setError(getReadableError(requestError))
                } finally {
                  setSaving(false)
                }
              }}
            >
              {line.showToCustomer !== false ? 'مخفی کردن' : 'نمایش به مشتری'}
            </button>
            ) : null}
            {canDelete ? (
            <button
              type="button"
              className="link-button link-danger"
              onClick={async () => {
                if (!window.confirm(`از حذف "${line.ingredientPersianName}" از دستور پخت مطمئن هستید؟`)) return
                setSaving(true)
                setError('')
                setMessage('')
                try {
                  await apiRequest(`/admin/recipes/${line.id}`, { method: 'DELETE', token: session.token })
                  setRecipeState((current) => ({
                    ...current,
                    lines: current.lines.filter((x) => x.id !== line.id),
                  }))
                  setMessage('ماده از دستور پخت حذف شد.')
                } catch (requestError) {
                  setError(getReadableError(requestError))
                } finally {
                  setSaving(false)
                }
              }}
            >
              حذف
            </button>
            ) : null}
            {!canUpdate && !canDelete ? <span className="table-subtext">—</span> : null}
          </div>
        )
      },
    },
  ]
}

export function buildInventoryColumns({
  setInventoryAction,
  setRestockForm,
  setAdjustForm,
  setAlertForm,
  emptyRestockForm,
  emptyAdjustForm,
  setStockHistory,
  session,
  apiRequest,
  setError,
  getReadableError,
}) {
  const canCreate = hasPermission(session, PERMISSIONS.inventory.create)
  const canUpdate = hasPermission(session, PERMISSIONS.inventory.update)
  return [
    {
      id: 'name',
      header: 'ماده اولیه',
      accessorFn: (row) => `${row.persianName} ${row.englishName}`,
      cell: ({ row }) => (
        <>
          <strong>{row.original.persianName}</strong>
          <div className="table-subtext ltr-text">{row.original.englishName}</div>
        </>
      ),
    },
    {
      id: 'currentQuantity',
      header: 'موجودی فعلی',
      accessorFn: (row) => row.currentQuantity,
      cell: ({ row }) => (
        <span className="ltr-text">
          {row.original.currentQuantity} {row.original.unit}
        </span>
      ),
      meta: { className: 'ltr-text' },
    },
    {
      id: 'minAlertQuantity',
      header: 'حد هشدار',
      accessorFn: (row) => row.minAlertQuantity,
      cell: ({ row }) => (
        <span className="ltr-text">
          {row.original.minAlertQuantity} {row.original.unit}
        </span>
      ),
      meta: { className: 'ltr-text' },
    },
    {
      id: 'status',
      header: 'وضعیت',
      enableSorting: false,
      cell: ({ row }) => stockStatusBadge(row.original),
    },
    {
      id: 'actions',
      header: 'عملیات',
      enableSorting: false,
      cell: ({ row }) => {
        const item = row.original
        return (
          <div className="table-actions">
            {canCreate ? (
              <button
                type="button"
                className="link-button"
                onClick={() => {
                  setInventoryAction({ ingredientId: item.ingredientId, mode: 'restock' })
                  setRestockForm(emptyRestockForm)
                }}
              >
                شارژ
              </button>
            ) : null}
            {canUpdate ? (
              <>
                <button
                  type="button"
                  className="link-button"
                  onClick={() => {
                    setInventoryAction({ ingredientId: item.ingredientId, mode: 'adjust' })
                    setAdjustForm(emptyAdjustForm)
                  }}
                >
                  تصحیح
                </button>
                <button
                  type="button"
                  className="link-button"
                  onClick={() => {
                    setInventoryAction({ ingredientId: item.ingredientId, mode: 'alert' })
                    setAlertForm({ minAlertQuantity: String(item.minAlertQuantity) })
                  }}
                >
                  حد هشدار
                </button>
              </>
            ) : null}
            <button
              type="button"
              className="link-button"
              onClick={async () => {
                setInventoryAction({ ingredientId: item.ingredientId, mode: 'history' })
                setStockHistory([])
                try {
                  const history = await apiRequest(`/admin/inventory/${item.ingredientId}/history`, {
                    token: session.token,
                  })
                  setStockHistory(history)
                } catch (requestError) {
                  setError(getReadableError(requestError))
                }
              }}
            >
              تاریخچه
            </button>
          </div>
        )
      },
    },
  ]
}

const CONSUMPTION_STATUS_META = {
  out: { label: 'تمام شده', tone: 'danger' },
  critical: { label: 'خیلی کم (≤۳ روز)', tone: 'danger' },
  low: { label: 'زیر حد آلارم', tone: 'danger' },
  watch: { label: 'مراقبت (≤۷ روز)', tone: 'warn' },
  ok: { label: 'سالم', tone: 'ok' },
}

export function buildInventoryConsumptionColumns({
  toPersianNumber,
  KIND_OPTIONS,
  LOCATION_OPTIONS,
}) {
  return [
    {
      id: 'name',
      header: 'قلم',
      accessorFn: (row) => `${row.persianName} ${row.englishName} ${row.kind}`,
      cell: ({ row }) => (
        <>
          <strong>{row.original.persianName}</strong>
          <div className="table-subtext ltr-text">{row.original.englishName}</div>
          <div className="table-subtext">
            {row.original.kind === 'packaging' ? 'بسته‌بندی' : 'ماده اولیه'} •{' '}
            {LOCATION_OPTIONS.find((o) => o.value === row.original.inventoryLocation)?.label ?? row.original.inventoryLocation}
          </div>
        </>
      ),
    },
    {
      id: 'current',
      header: 'موجودی زنده',
      cell: ({ row }) => (
        <strong>{toPersianNumber(row.original.currentQuantity)} {row.original.unit}</strong>
      ),
    },
    {
      id: 'consumed',
      header: 'مصرف بازه',
      cell: ({ row }) =>
        row.original.consumedQuantity > 0
          ? <>{toPersianNumber(row.original.consumedQuantity)} {row.original.unit}</>
          : '—',
    },
    {
      id: 'dailyAvg',
      header: 'میانگین روزانه',
      cell: ({ row }) =>
        row.original.dailyAvg > 0
          ? <>{toPersianNumber(row.original.dailyAvg)} {row.original.unit}</>
          : '—',
    },
    {
      id: 'daysRemaining',
      header: 'روزهای باقی‌مانده',
      cell: ({ row }) =>
        row.original.daysRemaining != null
          ? <strong>{toPersianNumber(row.original.daysRemaining)} روز</strong>
          : '—',
    },
    {
      id: 'status',
      header: 'وضعیت',
      cell: ({ row }) => {
        const meta = CONSUMPTION_STATUS_META[row.original.status] ?? { label: row.original.status, tone: 'ok' }
        return <span className={`status-badge consumption-badge--${meta.tone}`}>{meta.label}</span>
      },
    },
    {
      id: 'suggested',
      header: 'پیشنهاد سفارش',
      cell: ({ row }) =>
        row.original.suggestedOrderQuantity > 0
          ? <strong>{toPersianNumber(row.original.suggestedOrderQuantity)} {row.original.unit}</strong>
          : '—',
    },
    {
      id: 'purchases',
      header: 'خرید در بازه',
      cell: ({ row }) => toPersianNumber(row.original.purchasesInWindow ?? 0),
    },
  ]
}

export function buildMenuItemPricingColumns({
  toPersianNumber,
  formatMoney,
  markupByItem,
  onMarkupChange,
  onApplyMarkup,
  manualByItem,
  onManualChange,
  onApplyManual,
  formatShamsiDate,
}) {
  function previewPrice(cost, factor, markupPercent) {
    if (!cost || cost <= 0) return null
    const markup = markupPercent === '' || markupPercent == null ? 0 : Number(markupPercent) / 100
    const raw = cost * factor * (1 + markup)
    return Math.ceil(raw / 1000) * 1000
  }

  function markupFor(item) {
    if (item.id in markupByItem) return markupByItem[item.id]
    return item.markupPercent ?? ''
  }

  function manualFor(item) {
    return item.id in manualByItem ? manualByItem[item.id] : ''
  }

  return [
    {
      id: 'name',
      header: 'قلم منو',
      accessorFn: (row) => `${row.persianName} ${row.englishName}`,
      cell: ({ row }) => (
        <>
          <strong>{row.original.persianName}</strong>
          <div className="table-subtext ltr-text">{row.original.englishName}</div>
          <div className="table-subtext">{row.original.categoryName}</div>
        </>
      ),
    },
    {
      id: 'cost',
      header: 'قیمت تمام‌شده (هر واحد)',
      cell: ({ row }) =>
        row.original.hasRecipe ? (
          <strong>{formatMoney(row.original.costPerServing)}</strong>
        ) : (
          <span className="table-subtext">فرمول تعریف نشده</span>
        ),
    },
    {
      id: 'recipe',
      header: 'سطرهای فرمول',
      cell: ({ row }) => (row.original.hasRecipe ? toPersianNumber(row.original.recipeLineCount) : '—'),
    },
    {
      id: 'current',
      header: 'قیمت فعلی',
      cell: ({ row }) => {
        const parts = []
        if (row.original.smallPrice != null && row.original.smallPrice !== '') {
          parts.push(`ک: ${formatMoney(row.original.smallPrice)}`)
        }
        if (row.original.mediumPrice != null && row.original.mediumPrice !== '') {
          parts.push(`م: ${formatMoney(row.original.mediumPrice)}`)
        }
        if (row.original.largePrice != null && row.original.largePrice !== '') {
          parts.push(`ل: ${formatMoney(row.original.largePrice)}`)
        }
        return parts.length > 0 ? parts.join(' / ') : '—'
      },
    },
    {
      id: 'markup',
      header: 'درصد سود',
      cell: ({ row }) => (
        <input
          className="ltr-input pricing-markup-input"
          type="number"
          min="0"
          step="1"
          placeholder={row.original.markupPercent ?? '۰'}
          value={markupFor(row.original)}
          onChange={(event) => onMarkupChange(row.original.id, event.target.value)}
        />
      ),
    },
    {
      id: 'preview',
      header: 'قیمت نهایی (پیش‌نمایش)',
      cell: ({ row }) => {
        const manualValue = manualFor(row.original)
        const markupPercent = markupFor(row.original)
        const previews = []
        const variants = [
          { label: 'ک', price: row.original.smallPrice, factor: row.original.smallCostShare },
          { label: 'م', price: row.original.mediumPrice, factor: row.original.mediumCostShare },
          { label: 'ل', price: row.original.largePrice, factor: row.original.largeCostShare },
        ]
        for (const variant of variants) {
          if (variant.price == null) continue
          let computed
          if (manualValue !== '' && manualValue != null) {
            const manual = Number(manualValue)
            computed = manual > 0 ? Math.ceil(manual * variant.factor / 1000) * 1000 : null
          } else {
            computed = previewPrice(row.original.costPerServing, variant.factor, markupPercent)
          }
          previews.push(
            <div key={variant.label}>
              {variant.label}: <strong>{formattedMoney(computed, formatMoney)}</strong>
            </div>,
          )
        }
        return row.original.hasRecipe && previews.length > 0 ? previews : '—'
      },
    },
    {
      id: 'manual',
      header: 'قیمت دستی (تومان)',
      cell: ({ row }) => (
        <input
          className="ltr-input pricing-markup-input"
          type="number"
          min="0"
          step="1000"
          placeholder="مثلاً ۱۲۰۰۰۰"
          value={manualFor(row.original)}
          onChange={(event) => onManualChange(row.original.id, event.target.value)}
        />
      ),
    },
    {
      id: 'actions',
      header: 'اعمال تک‌به‌تک',
      enableSorting: false,
      cell: ({ row }) => (
        <div className="table-actions table-actions-vertical">
          <button
            type="button"
            className="link-button"
            disabled={!row.original.hasRecipe}
            onClick={() => onApplyMarkup({ id: row.original.id, markupPercent: markupFor(row.original) })}
          >
            اعمال درصد سود
          </button>
          <button
            type="button"
            className="link-button"
            disabled={!row.original.hasRecipe || manualFor(row.original) === ''}
            onClick={() => onApplyManual({ id: row.original.id, manualPrice: manualFor(row.original) })}
          >
            اعمال قیمت دستی
          </button>
        </div>
      ),
    },
  ]
}

function formattedMoney(value, formatMoney) {
  return value == null ? '—' : formatMoney(value)
}

export function buildStockHistoryColumns({ formatDateTime }) {
  return [
    {
      accessorKey: 'occurredAt',
      header: 'تاریخ',
      cell: ({ getValue }) => <span className="ltr-text">{formatDateTime(getValue())}</span>,
      meta: { className: 'ltr-text' },
    },
    {
      accessorKey: 'movementType',
      header: 'نوع',
      cell: ({ getValue }) => movementTypeLabel(getValue()),
    },
    {
      accessorKey: 'quantity',
      header: 'مقدار',
      cell: ({ getValue }) => {
        const value = getValue()
        return (
          <span className={`ltr-text ${value >= 0 ? 'text-green' : 'text-red'}`}>
            {value >= 0 ? '+' : ''}
            {value}
          </span>
        )
      },
      meta: { className: 'ltr-text' },
    },
    {
      id: 'note',
      header: 'توضیح',
      accessorFn: (row) => row.note ?? row.sourceMenuItemName ?? '—',
      enableSorting: false,
    },
  ]
}

export function buildSalePreviewColumns({ toPersianNumber, quantitySold }) {
  return [
    {
      id: 'name',
      header: 'ماده اولیه',
      accessorFn: (row) => `${row.ingredientPersianName} ${row.ingredientEnglishName}`,
      cell: ({ row }) => (
        <>
          <strong>{row.original.ingredientPersianName}</strong>
          <div className="table-subtext ltr-text">{row.original.ingredientEnglishName}</div>
        </>
      ),
    },
    {
      id: 'perItem',
      header: 'مقدار هر واحد',
      cell: ({ row }) => (
        <span className="ltr-text">
          {row.original.perItemQuantity} {row.original.unit}
        </span>
      ),
      meta: { className: 'ltr-text' },
    },
    {
      id: 'total',
      header: `مجموع کسر (${toPersianNumber(quantitySold || 1)} عدد)`,
      cell: ({ row }) => (
        <span className="ltr-text">
          {row.original.totalQuantity} {row.original.unit}
        </span>
      ),
      meta: { className: 'ltr-text' },
    },
  ]
}

export function buildSaleResultColumns({ toPersianNumber }) {
  return [
    { accessorKey: 'ingredientPersianName', header: 'ماده اولیه' },
    {
      id: 'deducted',
      header: 'کسر شده',
      cell: ({ row }) => (
        <span className="ltr-text">
          {row.original.amountDeducted} {row.original.unit}
        </span>
      ),
      meta: { className: 'ltr-text' },
    },
    {
      id: 'after',
      header: 'موجودی بعد از کسر',
      cell: ({ row }) => (
        <span className={`ltr-text ${row.original.stockAfter < 0 ? 'text-red' : ''}`}>
          {row.original.stockAfter} {row.original.unit}
        </span>
      ),
      meta: { className: 'ltr-text' },
    },
    {
      id: 'status',
      header: 'وضعیت',
      enableSorting: false,
      cell: ({ row }) => {
        const d = row.original
        if (d.wentNegative) return <span className="stock-badge stock-badge--negative">موجودی منفی شد</span>
        if (d.stockAfter === 0) return <span className="stock-badge stock-badge--low">تمام شد</span>
        return <span className="stock-badge stock-badge--ok">سالم</span>
      },
    },
  ]
}

function orderStatusBadge(status) {
  if (status === 'Paid') return <span className="stock-badge stock-badge--ok">پرداخت‌شده</span>
  if (status === 'PartiallyPaid') return <span className="stock-badge stock-badge--low">پرداخت جزئی</span>
  if (status === 'PendingPayment') return <span className="stock-badge stock-badge--low">در انتظار پرداخت</span>
  if (status === 'Held') return <span className="stock-badge">نگه‌داشت‌شده</span>
  if (status === 'Failed') return <span className="stock-badge stock-badge--negative">ناموفق</span>
  if (status === 'Cancelled') return <span className="stock-badge">لغوشده</span>
  return <span className="stock-badge">{status}</span>
}

function fulfillmentStatusBadge(status) {
  if (!status || status === 'None' || status === '') {
    return <span className="fulfillment-badge fulfillment-badge--registered">ثبت‌شده</span>
  }
  if (status === 'Registered') return <span className="fulfillment-badge fulfillment-badge--registered">ثبت‌شده</span>
  if (status === 'Preparing') return <span className="fulfillment-badge fulfillment-badge--preparing">در حال آماده‌سازی</span>
  if (status === 'Ready') return <span className="fulfillment-badge fulfillment-badge--ready">آماده تحویل</span>
  if (status === 'OutForDelivery') return <span className="fulfillment-badge fulfillment-badge--preparing">در مسیر پیک</span>
  if (status === 'Completed') return <span className="fulfillment-badge fulfillment-badge--completed">تحویل‌شده</span>
  return <span className="fulfillment-badge">{status}</span>
}

function orderKindBadge(order) {
  if (order.orderKind === 'InternalUse') {
    return (
      <span className="order-kind-badge order-kind-badge--internal" title={order.complimentaryReason || undefined}>
        مصرف داخلی
      </span>
    )
  }
  if (order.orderKind === 'Complimentary') {
    return (
      <span className="order-kind-badge order-kind-badge--complimentary" title={order.complimentaryReason || undefined}>
        مهمان / رایگان
      </span>
    )
  }
  return null
}

export function buildOrderColumns({ toPersianNumber, formatDateTime, openOrderEditor, updateOrderFulfillment, saving, busyAlertOrders = {}, session }) {
  const canUpdate = hasPermission(session, PERMISSIONS.orders.update)
  return [
    {
      accessorKey: 'trackingCode',
      header: 'سفارش',
      cell: ({ row }) => {
        const isPos = String(row.original.channel || '').toLowerCase() === 'pos'
        return (
          <div className="ord-cell-code">
            <div className="ord-cell-code-top">
              <span className="ord-code-chip" dir="ltr" data-latin-digits="true">
                #{row.original.trackingCode}
              </span>
              <span className={`ord-channel-chip ${isPos ? 'ord-channel-chip--pos' : 'ord-channel-chip--online'}`}>
                {isPos ? 'POS' : 'آنلاین'}
              </span>
            </div>
            <div className="order-badges-inline">
              {orderKindBadge(row.original)}
              {row.original.complimentaryLineCount > 0 && row.original.orderKind !== 'Complimentary' ? (
                <span className="order-kind-badge order-kind-badge--complimentary">
                  {toPersianNumber(row.original.complimentaryLineCount)} آیتم رایگان
                </span>
              ) : null}
              {row.original.manualDiscountAmount > 0 ? (
                <span className="order-kind-badge order-kind-badge--discount">
                  تخفیف دلخواه
                  {row.original.manualDiscountType === 'Percent' && row.original.manualDiscountValue
                    ? ` (${toPersianNumber(row.original.manualDiscountValue)}٪)`
                    : ''}
                </span>
              ) : null}
              {row.original.isExcludedFromAccounting ? (
                <span className="order-kind-badge order-kind-badge--excluded">خارج از حسابداری</span>
              ) : null}
            </div>
          </div>
        )
      },
    },
    {
      accessorKey: 'customerName',
      header: 'مشتری',
      cell: ({ row }) => {
        const hasPhone =
          Boolean(row.original.customerPhone) &&
          String(row.original.customerPhone).trim().toUpperCase() !== 'POS'
        return (
          <div className="ord-cell-customer">
            <strong>{row.original.customerName || 'مهمان'}</strong>
            {hasPhone ? (
              <span className="ord-cell-phone ltr-text" dir="ltr" style={{ unicodeBidi: 'isolate' }}>
                {formatPhoneNumber(row.original.customerPhone)}
              </span>
            ) : null}
            {row.original.complimentaryReason ? (
              <div className="table-subtext">بابت: {row.original.complimentaryReason}</div>
            ) : null}
          </div>
        )
      },
    },
    {
      id: 'amount',
      header: 'مبلغ',
      accessorFn: (row) => row.totalAmount,
      cell: ({ row }) => (
        <div className="ord-cell-amount">
          {row.original.orderKind === 'InternalUse' || row.original.orderKind === 'Complimentary' ? (
            <strong>
              ۰ <small>تومان (رایگان)</small>
            </strong>
          ) : (
            <strong>
              {formatMoney(row.original.totalAmount)} <small>تومان</small>
            </strong>
          )}
          {row.original.discountTotal > 0 ? (
            <div className="table-subtext order-discount-subtext">
              تخفیف: −{formatMoney(row.original.discountTotal)}
            </div>
          ) : null}
          {row.original.isSplitBill ? <div className="table-subtext">تسویه جداگانه</div> : null}
          {row.original.amountPaid > 0 && row.original.amountPaid < row.original.totalAmount ? (
            <div className="table-subtext">پرداخت شده: {formatMoney(row.original.amountPaid)}</div>
          ) : null}
        </div>
      ),
    },
    {
      accessorKey: 'status',
      header: 'پرداخت',
      cell: ({ getValue }) => orderStatusBadge(getValue()),
    },
    {
      accessorKey: 'fulfillmentStatus',
      header: 'آماده‌سازی',
      cell: ({ getValue }) => fulfillmentStatusBadge(getValue()),
    },
    {
      accessorKey: 'createdAt',
      header: 'تاریخ',
      cell: ({ getValue }) => formatDateTime(getValue()),
    },
    {
      accessorKey: 'lineCount',
      header: 'اقلام',
      cell: ({ getValue }) => (
        <span className="ord-cell-items-pill">{toPersianNumber(getValue())} قلم</span>
      ),
    },
    {
      id: 'actions',
      header: 'عملیات',
      enableSorting: false,
      cell: ({ row }) => {
        const isPos = String(row.original.channel || '').toLowerCase() === 'pos'
        const hasPhone =
          Boolean(row.original.customerPhone) &&
          String(row.original.customerPhone).trim().toUpperCase() !== 'POS'
        const isRegistered =
          row.original.fulfillmentStatus === 'Registered' ||
          row.original.fulfillmentStatus === 'None' ||
          !row.original.fulfillmentStatus
        const isPreparing = row.original.fulfillmentStatus === 'Preparing'
        const isReady = row.original.fulfillmentStatus === 'Ready'

        return (
          <div className="ord-tbl-actions">
            {canUpdate && row.original.status === 'Paid' && isRegistered ? (
              <button
                type="button"
                className="ord-tbl-btn ord-tbl-btn--next"
                disabled={saving}
                onClick={() => updateOrderFulfillment?.(row.original.id, 'Preparing')}
              >
                آماده‌سازی
              </button>
            ) : null}
            {canUpdate && row.original.status === 'Paid' && (isRegistered || isPreparing) ? (
              <>
                <button
                  type="button"
                  className="ord-tbl-btn ord-tbl-btn--done"
                  disabled={saving}
                  onClick={() =>
                    updateOrderFulfillment?.(row.original.id, 'Ready', {
                      sendSms: false,
                      isPosOrder: isPos,
                    })
                  }
                >
                  آماده شد
                </button>
                {hasPhone ? (
                  <button
                    type="button"
                    className="ord-tbl-btn ord-tbl-btn--sms"
                    disabled={saving}
                    title="ثبت آماده شد + ارسال پیامک اطلاع‌رسانی به مشتری"
                    onClick={() =>
                      updateOrderFulfillment?.(row.original.id, 'Ready', {
                        sendSms: true,
                        isPosOrder: isPos,
                      })
                    }
                  >
                    + پیامک
                  </button>
                ) : null}
              </>
            ) : null}
            {canUpdate && row.original.status === 'Paid' && isReady && !isPos ? (
              <button
                type="button"
                className="ord-tbl-btn ord-tbl-btn--done"
                disabled={saving}
                onClick={() => updateOrderFulfillment?.(row.original.id, 'Completed', { sendSms: false })}
              >
                تحویل دادم
              </button>
            ) : null}
            <button
              type="button"
              className="ord-tbl-btn ord-tbl-btn--manage"
              disabled={saving || Boolean(busyAlertOrders?.[String(row.original.id)])}
              onClick={() => openOrderEditor(row.original)}
            >
              {busyAlertOrders?.[String(row.original.id)]?.label || 'مدیریت'}
            </button>
          </div>
        )
      },
    },
  ]
}

export function buildInventoryPurchaseColumns({
  toPersianNumber,
  formatMoney,
  expirationBadge,
  formatShamsiDate = (value) => value ?? '—',
}) {
  return [
    {
      id: 'ingredient',
      header: 'ماده اولیه',
      accessorFn: (row) => `${row.ingredientPersianName} ${row.ingredientEnglishName}`,
      cell: ({ row }) => (
        <>
          <strong>{row.original.ingredientPersianName}</strong>
          <div className="table-subtext ltr-text">{row.original.ingredientEnglishName}</div>
        </>
      ),
    },
    {
      id: 'quantity',
      header: 'مقدار',
      cell: ({ row }) => (
        <>
          {row.original.packageCount ? (
            <div>{toPersianNumber(row.original.packageCount)} × {toPersianNumber(row.original.packageSize)} {row.original.unit}</div>
          ) : null}
          <strong>{toPersianNumber(row.original.quantity)} {row.original.unit}</strong>
          <div className="table-subtext">باقی‌مانده: {toPersianNumber(row.original.remainingQuantity)}</div>
        </>
      ),
    },
    {
      accessorKey: 'expirationDate',
      header: 'انقضا',
      cell: ({ row }) => (
        <>
          <span className="ltr-text">{formatShamsiDate(row.original.expirationDate)}</span>
          <div>{expirationBadge(row.original.expirationStatus)}</div>
        </>
      ),
    },
    {
      id: 'supplier',
      header: 'تامین‌کننده',
      accessorFn: (row) => row.supplierName ?? '',
      cell: ({ getValue }) => getValue() || '—',
    },
    {
      id: 'costs',
      header: 'هزینه کل',
      cell: ({ row }) => (
        <>
          <strong>{formatMoney(row.original.totalCost)}</strong>
          {row.original.purchaseUnitPrice ? (
            <div className="table-subtext">واحد: {formatMoney(row.original.purchaseUnitPrice)}</div>
          ) : null}
        </>
      ),
    },
    {
      accessorKey: 'description',
      header: 'توضیحات',
      cell: ({ getValue }) => getValue() || '—',
    },
    {
      id: 'document',
      header: 'سند',
      cell: ({ row }) =>
        row.original.documentImageUrl ? (
          <a className="purchase-doc-link ltr-text" href={row.original.documentImageUrl} target="_blank" rel="noreferrer">
            مشاهده
          </a>
        ) : (
          '—'
        ),
    },
  ]
}

export function buildProductionPreviewColumns({ toPersianNumber, quantityProduced }) {
  return [
    {
      id: 'name',
      header: 'ماده اولیه',
      accessorFn: (row) => `${row.ingredientPersianName} ${row.ingredientEnglishName}`,
      cell: ({ row }) => (
        <>
          <strong>{row.original.ingredientPersianName}</strong>
          <div className="table-subtext ltr-text">{row.original.ingredientEnglishName}</div>
        </>
      ),
    },
    {
      id: 'perItem',
      header: 'مقدار هر واحد',
      cell: ({ row }) => (
        <span className="ltr-text">
          {row.original.perItemQuantity} {row.original.unit}
        </span>
      ),
      meta: { className: 'ltr-text' },
    },
    {
      id: 'total',
      header: `مجموع کسر (${toPersianNumber(quantityProduced || 1)} عدد)`,
      cell: ({ row }) => (
        <span className="ltr-text">
          {row.original.totalQuantity ?? row.original.amountDeducted} {row.original.unit}
        </span>
      ),
      meta: { className: 'ltr-text' },
    },
  ]
}

export function buildProductionBatchColumns({ toPersianNumber }) {
  return [
    {
      id: 'menuItem',
      header: 'محصول',
      accessorFn: (row) => `${row.menuItemPersianName} ${row.menuItemEnglishName}`,
      cell: ({ row }) => (
        <>
          <strong>{row.original.menuItemPersianName}</strong>
          <div className="table-subtext ltr-text">{row.original.menuItemEnglishName}</div>
        </>
      ),
    },
    {
      accessorKey: 'quantityProduced',
      header: 'تعداد تولید',
      cell: ({ getValue }) => toPersianNumber(getValue()),
    },
    {
      accessorKey: 'note',
      header: 'یادداشت',
      cell: ({ getValue }) => getValue() || '—',
    },
    {
      accessorKey: 'producedAt',
      header: 'زمان تولید',
      cell: ({ getValue }) =>
        new Intl.DateTimeFormat('fa-IR', {
          dateStyle: 'medium',
          timeStyle: 'short',
          calendar: 'persian',
          numberingSystem: 'arabext',
          timeZone: 'Asia/Tehran',
        }).format(new Date(getValue())),
    },
  ]
}
