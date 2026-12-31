import { useState } from 'react'

function FilterField({ label, children, hint }) {
  return (
    <label className="mi-filter-field">
      <span className="mi-filter-label">{label}</span>
      {children}
      {hint ? <span className="mi-filter-hint">{hint}</span> : null}
    </label>
  )
}

function SelectField({ label, value, onChange, children, hint }) {
  return (
    <FilterField label={label} hint={hint}>
      <select className="mi-filter-input" value={value} onChange={(event) => onChange(event.target.value)}>
        {children}
      </select>
    </FilterField>
  )
}

function RangeField({ label, minValue, maxValue, onMinChange, onMaxChange, suffix, placeholderMin = 'از', placeholderMax = 'تا' }) {
  return (
    <div className="mi-filter-field">
      <span className="mi-filter-label">{label}</span>
      <div className="mi-filter-range">
        <input
          className="mi-filter-input"
          type="text"
          inputMode="decimal"
          value={minValue}
          onChange={(event) => onMinChange(event.target.value)}
          placeholder={placeholderMin}
          aria-label={`${label} — حداقل`}
        />
        <span className="mi-filter-range-sep" aria-hidden="true">—</span>
        <input
          className="mi-filter-input"
          type="text"
          inputMode="decimal"
          value={maxValue}
          onChange={(event) => onMaxChange(event.target.value)}
          placeholder={placeholderMax}
          aria-label={`${label} — حداکثر`}
        />
        {suffix ? <span className="mi-filter-suffix">{suffix}</span> : null}
      </div>
    </div>
  )
}

function TextField({ label, value, onChange, placeholder, listId, options }) {
  return (
    <FilterField label={label}>
      <input
        className="mi-filter-input"
        type="text"
        value={value}
        onChange={(event) => onChange(event.target.value)}
        placeholder={placeholder}
        list={listId}
      />
      {listId && options?.length ? (
        <datalist id={listId}>
          {options.map((option) => (
            <option key={option} value={option} />
          ))}
        </datalist>
      ) : null}
    </FilterField>
  )
}

/**
 * Complete, server-backed filter panel for the menu-items table. Every field
 * maps to a GET /admin/menu-items query parameter; the parent debounces the
 * state before refetching so typing in numeric fields stays smooth.
 */
export function MenuItemsFilterPanel({
  filters,
  onChange,
  onReset,
  categories = [],
  facets,
  activeCount = 0,
  resultCount,
  loading = false,
  chips = [],
  onRemoveFilter,
  toolbarExtra = null,
}) {
  const [open, setOpen] = useState(false)

  const update = (key, value) => {
    onChange({ ...filters, [key]: value })
  }

  const tags = facets?.tags ?? []
  const allergens = facets?.allergens ?? []
  const badges = facets?.badges ?? []
  const volumes = facets?.volumes ?? []

  return (
    <section className={`mi-filter-panel ${open ? 'is-open' : ''}`} aria-label="فیلتر آیتم‌های منو">
      <div className="mi-filter-bar">
        <div className="mi-filter-bar-start">
          <button
            type="button"
            className={`mi-filter-trigger ${open ? 'is-open' : ''} ${activeCount > 0 ? 'has-active' : ''}`}
            aria-expanded={open}
            onClick={() => setOpen((current) => !current)}
          >
            <svg viewBox="0 0 20 20" width="15" height="15" fill="none" stroke="currentColor" strokeWidth="1.7" strokeLinecap="round" aria-hidden="true">
              <path d="M3 5h14M6 10h8M8.5 15h3" />
            </svg>
            <span>فیلتر پیشرفته</span>
            {activeCount > 0 ? (
              <span className="mi-filter-badge">{new Intl.NumberFormat('fa-IR').format(activeCount)}</span>
            ) : null}
            <svg className={`mi-filter-chevron ${open ? 'is-open' : ''}`} viewBox="0 0 16 16" width="13" height="13" aria-hidden="true">
              <path d="M4 6l4 4 4-4" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round" />
            </svg>
          </button>

          <select
            className="mi-quick-select"
            aria-label="فیلتر سریع دسته‌بندی"
            value={filters.categoryId}
            onChange={(event) => update('categoryId', event.target.value)}
          >
            <option value="">همهٔ دسته‌بندی‌ها</option>
            {categories.map((category) => (
              <option key={category.id} value={category.id}>
                {category.label ?? category.name}
              </option>
            ))}
          </select>

          <select
            className="mi-quick-select"
            aria-label="فیلتر سریع وضعیت"
            value={filters.status}
            onChange={(event) => update('status', event.target.value)}
          >
            <option value="">همهٔ وضعیت‌ها</option>
            <option value="public">نمایش در منو و POS</option>
            <option value="pos-only">فقط در POS</option>
            <option value="inactive">مخفی / غیرفعال</option>
          </select>

          {activeCount > 0 ? (
            <button type="button" className="mi-filter-reset" onClick={onReset}>
              پاک کردن ({new Intl.NumberFormat('fa-IR').format(activeCount)})
            </button>
          ) : null}
        </div>

        <div className="mi-filter-bar-end">
          {typeof resultCount === 'number' ? (
            <span className="mi-filter-result">{loading ? 'در حال بروزرسانی…' : `${new Intl.NumberFormat('fa-IR').format(resultCount)} مورد`}</span>
          ) : null}
          {toolbarExtra}
        </div>
      </div>

      {chips.length > 0 ? (
        <div className="mi-filter-chips" aria-label="فیلترهای فعال">
          {chips.map((chip) => (
            <span key={chip.key} className="mi-filter-chip">
              <span>{chip.label}</span>
              <button
                type="button"
                className="mi-filter-chip-remove"
                aria-label={`حذف فیلتر ${chip.label}`}
                onClick={() => onRemoveFilter?.(chip.key)}
              >
                ×
              </button>
            </span>
          ))}
        </div>
      ) : null}

      {open ? (
        <div className="mi-filter-body">
          <div className="mi-filter-group">
            <h4 className="mi-filter-group-title">دسته‌بندی و وضعیت</h4>
            <div className="mi-filter-grid">
              <SelectField label="دسته‌بندی" value={filters.categoryId} onChange={(value) => update('categoryId', value)}>
                <option value="">همهٔ دسته‌ها</option>
                {categories.map((category) => (
                  <option key={category.id} value={category.id}>
                    {category.label ?? category.name}
                  </option>
                ))}
              </SelectField>

              <SelectField label="وضعیت نمایش" value={filters.status} onChange={(value) => update('status', value)}>
                <option value="">همه</option>
                <option value="public">نمایش در منو و POS</option>
                <option value="pos-only">فعال، فقط POS</option>
                <option value="inactive">غیرفعال / مخفی</option>
              </SelectField>

              <SelectField label="قابل سفارش" value={filters.orderable} onChange={(value) => update('orderable', value)}>
                <option value="">همه</option>
                <option value="true">قابل سفارش</option>
                <option value="false">غیرقابل سفارش</option>
              </SelectField>

              <SelectField label="موجودی" value={filters.stockState} onChange={(value) => update('stockState', value)}>
                <option value="">همه</option>
                <option value="tracked">دارای موجودی</option>
                <option value="untracked">بدون موجودی</option>
                <option value="ok">موجودی سالم</option>
                <option value="low">کم‌موجود</option>
                <option value="out">ناموجود</option>
              </SelectField>

              <SelectField label="آیتم ویژه" value={filters.featured} onChange={(value) => update('featured', value)}>
                <option value="">همه</option>
                <option value="true">ویژه</option>
                <option value="false">عادی</option>
              </SelectField>

              <SelectField label="نوع آیتم" value={filters.bundle} onChange={(value) => update('bundle', value)}>
                <option value="">همه</option>
                <option value="true">باندل / ترکیبی</option>
                <option value="false">آیتم ساده</option>
              </SelectField>
            </div>
          </div>

          <div className="mi-filter-group">
            <h4 className="mi-filter-group-title">قیمت، خرید و مالیات</h4>
            <div className="mi-filter-grid">
              <RangeField
                label="قیمت پایه (تومان)"
                minValue={filters.minPrice}
                maxValue={filters.maxPrice}
                onMinChange={(value) => update('minPrice', value)}
                onMaxChange={(value) => update('maxPrice', value)}
              />
              <RangeField
                label="قیمت خرید (تومان)"
                minValue={filters.minPurchasePrice}
                maxValue={filters.maxPurchasePrice}
                onMinChange={(value) => update('minPurchasePrice', value)}
                onMaxChange={(value) => update('maxPurchasePrice', value)}
              />
              <RangeField
                label="مالیات"
                minValue={filters.minTaxPercent}
                maxValue={filters.maxTaxPercent}
                onMinChange={(value) => update('minTaxPercent', value)}
                onMaxChange={(value) => update('maxTaxPercent', value)}
                suffix="٪"
              />
              <SelectField label="قیمت پیشنهادی / تخفیف" value={filters.hasSpecialOffer} onChange={(value) => update('hasSpecialOffer', value)}>
                <option value="">همه</option>
                <option value="true">دارد</option>
                <option value="false">ندارد</option>
              </SelectField>
            </div>
          </div>

          <div className="mi-filter-group">
            <h4 className="mi-filter-group-title">مشخصات آیتم</h4>
            <div className="mi-filter-grid">
              <TextField
                label="برچسب"
                value={filters.tag}
                onChange={(value) => update('tag', value)}
                placeholder="مثلاً پرفروش"
                listId="mi-filter-tags"
                options={tags}
              />
              <TextField
                label="آلرژن"
                value={filters.allergen}
                onChange={(value) => update('allergen', value)}
                placeholder="مثلاً گلوتن"
                listId="mi-filter-allergens"
                options={allergens}
              />
              <TextField
                label="نشان (Badge)"
                value={filters.badge}
                onChange={(value) => update('badge', value)}
                placeholder="مثلاً پیشنهاد باریستا"
                listId="mi-filter-badges"
                options={badges}
              />
              <TextField
                label="حجم"
                value={filters.volume}
                onChange={(value) => update('volume', value)}
                placeholder="مثلاً ۳۵۰ میلی‌لیتر"
                listId="mi-filter-volumes"
                options={volumes}
              />
              <RangeField
                label="کالری"
                minValue={filters.minCalories}
                maxValue={filters.maxCalories}
                onMinChange={(value) => update('minCalories', value)}
                onMaxChange={(value) => update('maxCalories', value)}
              />
              <RangeField
                label="زمان آماده‌سازی"
                minValue={filters.minPreparingMinutes}
                maxValue={filters.maxPreparingMinutes}
                onMinChange={(value) => update('minPreparingMinutes', value)}
                onMaxChange={(value) => update('maxPreparingMinutes', value)}
                suffix="دقیقه"
              />
            </div>
          </div>

          <div className="mi-filter-group">
            <h4 className="mi-filter-group-title">رسانه، ترتیب و تاریخچه</h4>
            <div className="mi-filter-grid">
              <RangeField
                label="ترتیب نمایش"
                minValue={filters.minDisplayOrder}
                maxValue={filters.maxDisplayOrder}
                onMinChange={(value) => update('minDisplayOrder', value)}
                onMaxChange={(value) => update('maxDisplayOrder', value)}
              />
              <SelectField label="تصویر اصلی" value={filters.hasImage} onChange={(value) => update('hasImage', value)}>
                <option value="">همه</option>
                <option value="true">دارد</option>
                <option value="false">ندارد</option>
              </SelectField>
              <SelectField label="گالری تصاویر" value={filters.hasGallery} onChange={(value) => update('hasGallery', value)}>
                <option value="">همه</option>
                <option value="true">دارد</option>
                <option value="false">ندارد</option>
              </SelectField>
              <SelectField label="تاریخچه قیمت" value={filters.hasPriceHistory} onChange={(value) => update('hasPriceHistory', value)}>
                <option value="">همه</option>
                <option value="true">دارد</option>
                <option value="false">ندارد</option>
              </SelectField>
            </div>
          </div>
        </div>
      ) : null}
    </section>
  )
}
