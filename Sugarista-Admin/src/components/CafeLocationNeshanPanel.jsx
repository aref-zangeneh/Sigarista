import { useCallback, useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { hasPermission, PERMISSIONS } from '../utils/adminPermissions'
import { NeshanMapPicker } from './NeshanMapPicker.jsx'
import './CafeLocationNeshanPanel.css'

export function CafeLocationNeshanPanel({ session, apiRequest, getReadableError }) {
  const canUpdate = hasPermission(session, PERMISSIONS['site-settings'].update)

  const [loading, setLoading] = useState(true)
  const [saving, setSaving] = useState(false)
  const [testing, setTesting] = useState(false)
  const [error, setError] = useState('')
  const [success, setSuccess] = useState('')
  const [testResult, setTestResult] = useState(null)

  const [form, setForm] = useState({
    cafeLatitude: '',
    cafeLongitude: '',
    address: '',
    neshanWebMapKey: '',
    neshanServiceApiKey: '',
    hasNeshanServiceApiKey: false,
    neshanServiceApiKeyMasked: '',
    clearServiceApiKey: false,
    showMapRoutingInFooter: true,
    deliveryDistanceCalculationMode: 'NeshanWithFallback',
    deliveryVehicleType: 'motorcycle',
    defaultDeliveryRadiusKm: 4,
    deliveryRestrictionModel: 'Hybrid',
    neshanNavigationUrl: '',
    googleMapsNavigationUrl: '',
  })

  const loadSettings = useCallback(async () => {
    setLoading(true)
    setError('')
    try {
      const data = await apiRequest('/admin/site-settings/location', { token: session?.token })
      if (data) {
        setForm({
          cafeLatitude: data.cafeLatitude ?? '',
          cafeLongitude: data.cafeLongitude ?? '',
          address: data.address ?? '',
          neshanWebMapKey: data.neshanWebMapKey ?? '',
          neshanServiceApiKey: '',
          hasNeshanServiceApiKey: Boolean(data.hasNeshanServiceApiKey),
          neshanServiceApiKeyMasked: data.neshanServiceApiKeyMasked ?? '',
          clearServiceApiKey: false,
          showMapRoutingInFooter: data.showMapRoutingInFooter !== false,
          deliveryDistanceCalculationMode: data.deliveryDistanceCalculationMode || 'NeshanWithFallback',
          deliveryVehicleType: data.deliveryVehicleType || 'motorcycle',
          defaultDeliveryRadiusKm: data.defaultDeliveryRadiusKm ?? 4,
          deliveryRestrictionModel: data.deliveryRestrictionModel || 'Hybrid',
          neshanNavigationUrl: data.neshanNavigationUrl ?? '',
          googleMapsNavigationUrl: data.googleMapsNavigationUrl ?? '',
        })
      }
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setLoading(false)
    }
  }, [apiRequest, getReadableError, session?.token])

  useEffect(() => {
    loadSettings()
  }, [loadSettings])

  async function handleSave(event) {
    event.preventDefault()
    if (!canUpdate || saving) return
    setSaving(true)
    setError('')
    setSuccess('')

    const latVal = form.cafeLatitude === '' ? null : Number(form.cafeLatitude)
    const lngVal = form.cafeLongitude === '' ? null : Number(form.cafeLongitude)

    try {
      const updated = await apiRequest('/admin/site-settings/location', {
        method: 'PUT',
        token: session?.token,
        body: {
          cafeLatitude: Number.isFinite(latVal) ? latVal : null,
          cafeLongitude: Number.isFinite(lngVal) ? lngVal : null,
          address: form.address,
          neshanWebMapKey: form.neshanWebMapKey,
          neshanServiceApiKey: form.neshanServiceApiKey.trim() || null,
          clearServiceApiKey: form.clearServiceApiKey,
          showMapRoutingInFooter: form.showMapRoutingInFooter,
          deliveryDistanceCalculationMode: form.deliveryDistanceCalculationMode,
          deliveryVehicleType: form.deliveryVehicleType,
          defaultDeliveryRadiusKm: Number(form.defaultDeliveryRadiusKm) || 4,
          deliveryRestrictionModel: form.deliveryRestrictionModel,
        },
      })
      setForm((prev) => ({
        ...prev,
        neshanServiceApiKey: '',
        clearServiceApiKey: false,
        hasNeshanServiceApiKey: Boolean(updated?.hasNeshanServiceApiKey),
        neshanServiceApiKeyMasked: updated?.neshanServiceApiKeyMasked ?? '',
        neshanNavigationUrl: updated?.neshanNavigationUrl ?? '',
        googleMapsNavigationUrl: updated?.googleMapsNavigationUrl ?? '',
      }))
      setSuccess('موقعیت کافه و تنظیمات نقشه نشان با موفقیت ذخیره شد.')
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setSaving(false)
    }
  }

  async function handleTestNeshan() {
    if (!canUpdate || testing) return
    setTesting(true)
    setError('')
    setTestResult(null)
    try {
      const res = await apiRequest('/admin/site-settings/location/test-neshan', {
        method: 'POST',
        token: session?.token,
      })
      setTestResult(res)
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setTesting(false)
    }
  }

  const hasCoords = form.cafeLatitude !== '' && form.cafeLongitude !== ''
  const previewNeshanUrl = hasCoords
    ? `https://nshn.ir/maps?destination=${form.cafeLatitude},${form.cafeLongitude}&type=drive`
    : form.neshanNavigationUrl
  const previewGoogleUrl = hasCoords
    ? `https://www.google.com/maps/dir/?api=1&destination=${form.cafeLatitude},${form.cafeLongitude}&travelmode=driving`
    : form.googleMapsNavigationUrl

  return (
    <section id="settings-cafe-location" className="panel settings-section loc-panel">
      <div className="panel-head loc-head">
        <div className="settings-section-head">
          <span className="settings-section-badge" aria-hidden="true">
            📍
          </span>
          <div>
            <h2>
              موقعیت کافه، نقشه نشان و محدوده ارسال تهران
              <span className={`settings-pill ${hasCoords ? 'is-on' : 'is-off'}`}>
                {loading ? 'در حال بارگذاری…' : hasCoords ? 'موقعیت ثبت شده' : 'نیاز به پین روی نقشه'}
              </span>
            </h2>
            <p>
              موقعیت دقیق کافه را روی نقشه ثبت کنید تا مسیریابی نشان و گوگل‌مپ در فوتر منو فعال شود و محدودیت شعاع و مناطق ۲۲گانه تهران به‌دقت محاسبه گردد.
            </p>
          </div>
        </div>
        <Link to="/delivery-methods" className="ghost-button loc-methods-link">
          مدیریت روش‌های ارسال و مناطق تهران ←
        </Link>
      </div>

      {error ? (
        <p className="feedback feedback-error" role="alert">
          {error}
        </p>
      ) : null}
      {success ? (
        <p className="feedback feedback-success" role="status">
          ✅ {success}
        </p>
      ) : null}

      <form className="loc-form" onSubmit={handleSave}>
        {/* 1. Interactive Cafe Location Map */}
        <div className="loc-card">
          <div className="loc-card-head">
            <h3>۱. انتخاب موقعیت دقیق کافه روی نقشه</h3>
            {hasCoords ? (
              <div className="loc-nav-preview">
                <a href={previewNeshanUrl} target="_blank" rel="noreferrer" className="loc-nav-chip is-neshan">
                  🧭 تست مسیریابی نشان
                </a>
                <a href={previewGoogleUrl} target="_blank" rel="noreferrer" className="loc-nav-chip is-google">
                  🗺 تست گوگل‌مپ
                </a>
              </div>
            ) : null}
          </div>

          <NeshanMapPicker
            webMapKey={form.neshanWebMapKey}
            latitude={form.cafeLatitude === '' ? null : Number(form.cafeLatitude)}
            longitude={form.cafeLongitude === '' ? null : Number(form.cafeLongitude)}
            radiusKm={Number(form.defaultDeliveryRadiusKm) > 0 ? Number(form.defaultDeliveryRadiusKm) : null}
            mode="pin"
            height={320}
            showSearch
            apiRequest={apiRequest}
            token={session?.token}
            onSelectLocation={(lat, lng) =>
              setForm((prev) => ({
                ...prev,
                cafeLatitude: lat,
                cafeLongitude: lng,
              }))
            }
            onReverseAddress={(rev) => {
              if (rev?.success && rev.formattedAddress) {
                setForm((prev) => ({
                  ...prev,
                  address: prev.address?.trim() ? prev.address : rev.formattedAddress,
                }))
              }
            }}
          />

          <div className="loc-grid-3">
            <label>
              <span>عرض جغرافیایی (Latitude)</span>
              <input
                type="number"
                step="0.000001"
                className="ltr-input"
                data-latin-digits="true"
                value={form.cafeLatitude}
                onChange={(e) => setForm((p) => ({ ...p, cafeLatitude: e.target.value }))}
                placeholder="35.721900"
                disabled={!canUpdate}
              />
            </label>
            <label>
              <span>طول جغرافیایی (Longitude)</span>
              <input
                type="number"
                step="0.000001"
                className="ltr-input"
                data-latin-digits="true"
                value={form.cafeLongitude}
                onChange={(e) => setForm((p) => ({ ...p, cafeLongitude: e.target.value }))}
                placeholder="51.334700"
                disabled={!canUpdate}
              />
            </label>
            <label>
              <span>شعاع پیش‌فرض ارسال (کیلومتر)</span>
              <input
                type="number"
                step="0.5"
                min="0.5"
                max="100"
                className="ltr-input"
                data-latin-digits="true"
                value={form.defaultDeliveryRadiusKm}
                onChange={(e) => setForm((p) => ({ ...p, defaultDeliveryRadiusKm: e.target.value }))}
                disabled={!canUpdate}
              />
            </label>
          </div>

          <label className="loc-full">
            <span>آدرس متنی کافه (نمایش در فوتر و صفحه تسویه حساب)</span>
            <input
              type="text"
              value={form.address}
              onChange={(e) => setForm((p) => ({ ...p, address: e.target.value }))}
              placeholder="تهران، ..."
              maxLength={500}
              disabled={!canUpdate}
            />
          </label>

          <label className="settings-switch-row">
            <div className="settings-switch-text">
              <strong>نمایش دکمه‌های مسیریابی نشان و گوگل‌مپ در فوتر منو و صفحه اصلی</strong>
              <p>مشتریان می‌توانند با یک کلیک مستقیم در اپلیکیشن نشان یا گوگل‌مپ به سمت کافه مسیریابی کنند.</p>
            </div>
            <span className={`switch ${form.showMapRoutingInFooter ? 'switch-on' : ''}`}>
              <input
                type="checkbox"
                checked={form.showMapRoutingInFooter}
                onChange={(e) => setForm((p) => ({ ...p, showMapRoutingInFooter: e.target.checked }))}
                disabled={!canUpdate}
              />
              <span className="switch-track">
                <span className="switch-thumb" />
              </span>
            </span>
          </label>
        </div>

        {/* 2. Neshan API Keys + Distance Calculation Engine */}
        <div className="loc-card">
          <div className="loc-card-head">
            <h3>۲. کلیدهای پلتفرم نشان (`platform.neshan.org`) و الگوریتم فاصله</h3>
            <button
              type="button"
              className="ghost-button"
              onClick={handleTestNeshan}
              disabled={!canUpdate || testing}
            >
              {testing ? 'در حال تست اتصال…' : '⚡ تست اتصال نشان'}
            </button>
          </div>

          {testResult ? (
            <div className={`feedback ${testResult.ok ? 'feedback-success' : 'feedback-error'}`} role="status">
              <strong>{testResult.ok ? '✅ ' : '⚠ '}{testResult.message}</strong>
              {testResult.sampleAddress ? (
                <div style={{ marginTop: 4, fontSize: '0.82rem' }}>
                  آدرس نمونه: {testResult.sampleAddress}
                  {testResult.sampleTehranZone ? ` (منطقه ${testResult.sampleTehranZone} تهران)` : ''}
                </div>
              ) : null}
            </div>
          ) : null}

          <div className="loc-grid-2">
            <label>
              <span>کلید نقشه وب نشان (Web Map Key — با پیشوند web.)</span>
              <input
                type="text"
                className="ltr-input"
                data-latin-digits="true"
                value={form.neshanWebMapKey}
                onChange={(e) => setForm((p) => ({ ...p, neshanWebMapKey: e.target.value }))}
                placeholder="web.xxxxxxxxxxxxxxxxxxxx"
                disabled={!canUpdate}
              />
              <small>در پنل نشان دامنه `sugarista.ir` را برای این کلید مجاز کنید. برای نمایش نقشه فارسی نشان در مرورگر استفاده می‌شود.</small>
            </label>

            <label>
              <span>
                کلید وب‌سرویس نشان (Service API Key — با پیشوند service.)
                {form.hasNeshanServiceApiKey ? (
                  <em className="loc-key-pill">ثبت‌شده: {form.neshanServiceApiKeyMasked}</em>
                ) : null}
              </span>
              <input
                type="password"
                className="ltr-input"
                data-latin-digits="true"
                autoComplete="new-password"
                value={form.neshanServiceApiKey}
                onChange={(e) => setForm((p) => ({ ...p, neshanServiceApiKey: e.target.value, clearServiceApiKey: false }))}
                placeholder={form.hasNeshanServiceApiKey ? 'برای تغییر کلید جدید وارد کنید…' : 'service.xxxxxxxxxxxxxxxxxxxx'}
                disabled={!canUpdate}
              />
              <small>فقط سمت سرور نگهداری می‌شود (Reverse Geocode منطقه تهران، جستجو و مسافت جاده‌ای).</small>
            </label>
          </div>

          <div className="loc-grid-3">
            <label>
              <span>الگوریتم محاسبه فاصله مشتری تا کافه</span>
              <select
                value={form.deliveryDistanceCalculationMode}
                onChange={(e) => setForm((p) => ({ ...p, deliveryDistanceCalculationMode: e.target.value }))}
                disabled={!canUpdate}
              >
                <option value="NeshanWithFallback">مسیر واقعی جاده‌ای نشان + Fallback خط مستقیم (پیشنهادی)</option>
                <option value="Haversine">فقط شعاع مستقیم روی نقشه (Haversine — بدون مصرف سهمیه)</option>
                <option value="NeshanStrict">مسیر جاده‌ای نشان (اولویت کامل)</option>
              </select>
            </label>

            <label>
              <span>وسیله نقلیه پیش‌فرض مسیریابی</span>
              <select
                value={form.deliveryVehicleType}
                onChange={(e) => setForm((p) => ({ ...p, deliveryVehicleType: e.target.value }))}
                disabled={!canUpdate}
              >
                <option value="motorcycle">موتورسیکلت (پیک موتوری)</option>
                <option value="car">خودرو (وانت / اسنپ‌باکس خودرو)</option>
              </select>
            </label>

            <label>
              <span>مدل پیش‌فرض محدودیت ارسال</span>
              <select
                value={form.deliveryRestrictionModel}
                onChange={(e) => setForm((p) => ({ ...p, deliveryRestrictionModel: e.target.value }))}
                disabled={!canUpdate}
              >
                <option value="Hybrid">تلفیقی (شعاع کیلومتری + مناطق ۲۲گانه تهران)</option>
                <option value="Radius">شعاع کیلومتری</option>
                <option value="TehranZones">مناطق ۲۲گانه تهران</option>
              </select>
            </label>
          </div>

          <div className="loc-save-row">
            {form.hasNeshanServiceApiKey && canUpdate ? (
              <label className="loc-clear-check">
                <input
                  type="checkbox"
                  checked={form.clearServiceApiKey}
                  onChange={(e) => setForm((p) => ({ ...p, clearServiceApiKey: e.target.checked, neshanServiceApiKey: '' }))}
                />
                <span>حذف کلید وب‌سرویس ذخیره‌شده</span>
              </label>
            ) : <span />}

            {canUpdate ? (
              <button type="submit" className="primary-button" disabled={saving}>
                {saving ? 'در حال ذخیره…' : 'ذخیره موقعیت کافه و تنظیمات نشان'}
              </button>
            ) : null}
          </div>
        </div>
      </form>
    </section>
  )
}
