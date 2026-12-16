import { useEffect, useMemo, useState } from 'react'
import { useAdmin } from '../context/AdminContext'
import { ImageUploader } from '../components/ImageUploader.jsx'
import { apiRequest, getReadableError } from '../utils/adminApi.js'
import { PERMISSIONS, hasPermission } from '../utils/adminPermissions'
import {
  EMPTY_LANDING_FORM as EMPTY_FORM,
  MAX_LANDING_MENU_ITEMS as MAX_MENU_ITEMS,
  MAX_LANDING_NAV_LINKS as MAX_NAV_LINKS,
  buildLandingPayload,
  normalizeLandingForm as normalizeForm,
  toPreviewImageUrl as toPreviewUrl,
  toStoredImageUrl,
} from '../utils/landingForm.js'
import './LandingPage.css'

const toStoredUrl = (value) => toStoredImageUrl(value, window.location.origin)

function Field({ label, hint, children }) {
  return (
    <label className="landing-field">
      <span className="landing-field-label">{label}</span>
      {children}
      {hint ? <span className="landing-field-hint">{hint}</span> : null}
    </label>
  )
}

function Toggle({ label, hint, checked, onChange, disabled }) {
  return (
    <label className="landing-toggle">
      <input type="checkbox" checked={Boolean(checked)} onChange={onChange} disabled={disabled} />
      <span>
        <strong>{label}</strong>
        {hint ? <span className="landing-toggle-hint">{hint}</span> : null}
      </span>
    </label>
  )
}

export function LandingPage() {
  const { session, setError, setMessage } = useAdmin()
  const token = session?.token
  const canEdit = hasPermission(session, PERMISSIONS.landing.update)

  const [form, setForm] = useState(EMPTY_FORM)
  const [enabled, setEnabled] = useState(true)
  const [loading, setLoading] = useState(true)
  const [saving, setSaving] = useState(false)
  const [resetting, setResetting] = useState(false)
  const [visibilitySaving, setVisibilitySaving] = useState(false)

  useEffect(() => {
    if (!token) return undefined
    let cancelled = false
    setLoading(true)
    apiRequest('/admin/landing', { token })
      .then((data) => {
        if (cancelled) return
        setEnabled(data?.enabled !== false)
        setForm(normalizeForm(data?.settings))
      })
      .catch((requestError) => {
        if (!cancelled) setError(getReadableError(requestError))
      })
      .finally(() => {
        if (!cancelled) setLoading(false)
      })
    return () => {
      cancelled = true
    }
  }, [token, setError])

  const updateField = (key, value) => {
    setForm((current) => ({ ...current, [key]: value }))
  }

  const updateListItem = (listKey, index, key, value) => {
    setForm((current) => {
      const next = [...current[listKey]]
      next[index] = { ...next[index], [key]: value }
      return { ...current, [listKey]: next }
    })
  }

  const addListItem = (listKey, item) => {
    setForm((current) => ({ ...current, [listKey]: [...current[listKey], item] }))
  }

  const removeListItem = (listKey, index) => {
    setForm((current) => ({
      ...current,
      [listKey]: current[listKey].filter((_, position) => position !== index),
    }))
  }

  const moveListItem = (listKey, index, direction) => {
    setForm((current) => {
      const next = [...current[listKey]]
      const target = index + direction
      if (target < 0 || target >= next.length) return current
      ;[next[index], next[target]] = [next[target], next[index]]
      return { ...current, [listKey]: next }
    })
  }

  const payload = useMemo(() => buildLandingPayload(form), [form])

  const handleSave = async () => {
    if (!canEdit) return
    setSaving(true)
    setError('')
    setMessage('')
    try {
      const result = await apiRequest('/admin/landing', {
        method: 'PUT',
        token,
        body: payload,
        // Copy may legitimately contain Persian digits ("از ساعت ۸ صبح");
        // the global numeric normaliser would turn them into ASCII.
        normalizeDigits: false,
      })
      setEnabled(result?.enabled !== false)
      setForm(normalizeForm(result?.settings))
      setMessage('صفحهٔ فرود ذخیره شد؛ تغییرات همین حالا روی سایت اعمال شد.')
    } catch (requestError) {
      setError(getReadableError(requestError))
    } finally {
      setSaving(false)
    }
  }

  const handleReset = async () => {
    if (!canEdit) return
    if (!window.confirm('همهٔ متن‌ها، تصاویر و رنگ‌ها به نسخهٔ پیش‌فرض شوگریستا برگردند؟')) {
      return
    }
    setResetting(true)
    setError('')
    setMessage('')
    try {
      const result = await apiRequest('/admin/landing/reset', {
        method: 'POST',
        token,
        normalizeDigits: false,
      })
      setEnabled(result?.enabled !== false)
      setForm(normalizeForm(result?.settings))
      setMessage('صفحهٔ فرود به پیش‌فرض شوگریستا بازگشت.')
    } catch (requestError) {
      setError(getReadableError(requestError))
    } finally {
      setResetting(false)
    }
  }

  const handleToggleVisibility = async () => {
    if (!canEdit) return
    const nextEnabled = !enabled
    setVisibilitySaving(true)
    setError('')
    setMessage('')
    try {
      const result = await apiRequest('/admin/landing/visibility', {
        method: 'PATCH',
        token,
        body: { enabled: nextEnabled },
        normalizeDigits: false,
      })
      const persisted = result?.enabled !== false
      setEnabled(persisted)
      setMessage(
        persisted
          ? 'صفحهٔ فرود روشن شد؛ بازدیدکننده‌های «/» ابتدا لندینگ را می‌بینند و منو در «/menu» است.'
          : 'صفحهٔ فرود خاموش شد؛ «/» حالا مستقیماً منوی دیجیتال را نشان می‌دهد و لندینگ از سایت حذف شده است.',
      )
    } catch (requestError) {
      setError(getReadableError(requestError))
    } finally {
      setVisibilitySaving(false)
    }
  }

  if (loading) {
    return (
      <div className="landing-page" dir="rtl">
        <p className="landing-loading">در حال بارگذاری تنظیمات صفحهٔ فرود…</p>
      </div>
    )
  }

  return (
    <div className="landing-page" dir="rtl">
      <header className="landing-header">
        <div>
          <p className="landing-eyebrow">سایت عمومی</p>
          <h1>صفحهٔ فرود (صفحهٔ اول سایت)</h1>
          <p className="landing-subtitle">
            تمام متن‌ها، تصاویر، لینک‌ها، کارت‌های صبحانه و رنگ‌های صفحهٔ اول از همین‌جا کنترل می‌شوند.
            هر تغییر پس از ذخیره بلافاصله روی «/» دیده می‌شود.
          </p>
        </div>
        <div className="landing-header-actions">
          <a className="landing-btn ghost" href="/" target="_blank" rel="noreferrer">
            مشاهدهٔ صفحه
          </a>
          <a className="landing-btn ghost" href="/menu" target="_blank" rel="noreferrer">
            مشاهدهٔ منو
          </a>
        </div>
      </header>

      <section className={`landing-switch ${enabled ? 'is-on' : 'is-off'}`}>
        <div>
          <p className="landing-switch-kicker">کلید اصلی صفحهٔ فرود</p>
          <h2>{enabled ? 'روشن — لندینگ روی «/» نمایش داده می‌شود' : 'خاموش — «/» مستقیماً منوی دیجیتال است'}</h2>
          <p>
            {enabled
              ? 'بازدیدکننده‌ها ابتدا صفحهٔ طراحی‌شده را می‌بینند و از دکمه‌ها به منوی دیجیتال «/menu» می‌روند.'
              : 'صفحهٔ فرود کاملاً از دسترس خارج است؛ آدرس «/» و «/index.html» منوی دیجیتال را برمی‌گردانند.'}
          </p>
        </div>
        <button
          type="button"
          className={`landing-switch-btn ${enabled ? 'on' : 'off'}`}
          onClick={handleToggleVisibility}
          disabled={!canEdit || visibilitySaving}
        >
          {visibilitySaving ? 'در حال اعمال…' : enabled ? 'خاموش کردن لندینگ' : 'روشن کردن لندینگ'}
        </button>
      </section>

      <Section title="عنوان و توضیح مرورگر (SEO)" hint="در تب مرورگر، نتیجهٔ گوگل و اشتراک‌گذاری لینک دیده می‌شود.">
        <div className="landing-grid two">
          <Field label="عنوان صفحه" hint="حداکثر ۱۶۰ نویسه">
            <input
              type="text"
              value={form.metaTitle}
              onChange={(event) => updateField('metaTitle', event.target.value)}
              disabled={!canEdit}
            />
          </Field>
          <Field label="رنگ نوار مرورگر" hint="کد رنگ شش‌رقمی، مثل #FEFDF1">
            <input
              type="text"
              dir="ltr"
              value={form.themeColor}
              onChange={(event) => updateField('themeColor', event.target.value)}
              disabled={!canEdit}
            />
          </Field>
        </div>
        <Field label="توضیح متا" hint="حداکثر ۳۲۰ نویسه">
          <textarea
            rows={3}
            value={form.metaDescription}
            onChange={(event) => updateField('metaDescription', event.target.value)}
            disabled={!canEdit}
          />
        </Field>
      </Section>

      <Section title="لوگو و سربرگ" hint="لوگوی گوشهٔ صفحه، نام برند، منوی بالای صفحه و دکمهٔ سربرگ.">
        <div className="landing-grid two">
          <div className="landing-logo-picker">
            <ImageUploader
              token={token}
              label="لوگو"
              hint="PNG، WebP یا JPG — ترجیحاً مربع"
              value={toPreviewUrl(form.logoImageUrl)}
              onChange={(url) => updateField('logoImageUrl', toStoredUrl(url))}
            />
          </div>
          <div className="landing-stack">
            <Field label="متن جایگزین لوگو (alt)" hint="برای خواننده‌های صفحه و سئو">
              <input
                type="text"
                value={form.logoAlt}
                onChange={(event) => updateField('logoAlt', event.target.value)}
                disabled={!canEdit}
              />
            </Field>
            <Field label="نام برند (لاتین)">
              <input
                type="text"
                dir="ltr"
                value={form.brandTitleEn}
                onChange={(event) => updateField('brandTitleEn', event.target.value)}
                disabled={!canEdit}
              />
            </Field>
            <Field label="زیرعنوان برند">
              <input
                type="text"
                value={form.brandSubtitle}
                onChange={(event) => updateField('brandSubtitle', event.target.value)}
                disabled={!canEdit}
              />
            </Field>
          </div>
        </div>

        <div className="landing-grid two">
          <Field label="متن دکمهٔ سربرگ">
            <input
              type="text"
              value={form.headerCtaLabel}
              onChange={(event) => updateField('headerCtaLabel', event.target.value)}
              disabled={!canEdit}
            />
          </Field>
          <Field label="لینک دکمهٔ سربرگ" hint="مثل /menu یا #menu">
            <input
              type="text"
              dir="ltr"
              value={form.headerCtaUrl}
              onChange={(event) => updateField('headerCtaUrl', event.target.value)}
              disabled={!canEdit}
            />
          </Field>
        </div>

        <Toggle
          label="نمایش منوی لینک‌های سربرگ"
          hint="اگر خاموش شود فقط لوگو و دکمهٔ سربرگ می‌مانند."
          checked={form.showHeaderNav}
          onChange={(event) => updateField('showHeaderNav', event.target.checked)}
          disabled={!canEdit}
        />

        <div className="landing-list">
          <div className="landing-list-head">
            <h3>لینک‌های منوی سربرگ</h3>
            <button
              type="button"
              className="landing-btn small"
              onClick={() => addListItem('navLinks', { label: '', url: '#menu', visible: true, displayOrder: 0 })}
              disabled={!canEdit || form.navLinks.length >= MAX_NAV_LINKS}
            >
              + افزودن لینک
            </button>
          </div>
          {form.navLinks.length === 0 ? (
            <p className="landing-empty">هنوز لینکی ثبت نشده است.</p>
          ) : (
            form.navLinks.map((link, index) => (
              <div className="landing-row" key={`nav-${index}`}>
                <input
                  type="text"
                  aria-label="متن لینک"
                  placeholder="متن لینک"
                  value={link.label}
                  onChange={(event) => updateListItem('navLinks', index, 'label', event.target.value)}
                  disabled={!canEdit}
                />
                <input
                  type="text"
                  dir="ltr"
                  aria-label="آدرس لینک"
                  placeholder="#menu"
                  value={link.url}
                  onChange={(event) => updateListItem('navLinks', index, 'url', event.target.value)}
                  disabled={!canEdit}
                />
                <Toggle
                  label="نمایش"
                  checked={link.visible !== false}
                  onChange={(event) => updateListItem('navLinks', index, 'visible', event.target.checked)}
                  disabled={!canEdit}
                />
                <div className="landing-row-actions">
                  <button type="button" onClick={() => moveListItem('navLinks', index, -1)} disabled={!canEdit || index === 0} aria-label="بالا">
                    ↑
                  </button>
                  <button
                    type="button"
                    onClick={() => moveListItem('navLinks', index, 1)}
                    disabled={!canEdit || index === form.navLinks.length - 1}
                    aria-label="پایین"
                  >
                    ↓
                  </button>
                  <button type="button" className="danger" onClick={() => removeListItem('navLinks', index)} disabled={!canEdit} aria-label="حذف">
                    ×
                  </button>
                </div>
              </div>
            ))
          )}
        </div>
      </Section>

      <Section title="بخش هیرو (بالای صفحه)" hint="ایبرو، وردمارک لاتین، زیرعنوان و عنوان فارسی.">
        <Field label="متن بالای عنوان (ایبرو)">
          <input
            type="text"
            value={form.eyebrowText}
            onChange={(event) => updateField('eyebrowText', event.target.value)}
            disabled={!canEdit}
          />
        </Field>
        <div className="landing-grid three">
          <Field label="وردمارک لاتین">
            <input
              type="text"
              dir="ltr"
              value={form.wordmark}
              onChange={(event) => updateField('wordmark', event.target.value)}
              disabled={!canEdit}
            />
          </Field>
          <Field label="زیرعنوان لاتین">
            <input
              type="text"
              dir="ltr"
              value={form.subtitleEn}
              onChange={(event) => updateField('subtitleEn', event.target.value)}
              disabled={!canEdit}
            />
          </Field>
          <Field label="عنوان فارسی">
            <input
              type="text"
              value={form.titleFa}
              onChange={(event) => updateField('titleFa', event.target.value)}
              disabled={!canEdit}
            />
          </Field>
        </div>
        <Toggle
          label="نمایش ریبون"
          checked={form.showRibbon}
          onChange={(event) => updateField('showRibbon', event.target.checked)}
          disabled={!canEdit}
        />
        <Field label="متن ریبون">
          <input
            type="text"
            value={form.ribbonText}
            onChange={(event) => updateField('ribbonText', event.target.value)}
            disabled={!canEdit}
          />
        </Field>
      </Section>

      <Section title="بخش ریشهٔ نام" hint="کیکر، عنوان، سه بخش واژه، معنی و توضیح.">
        <Toggle
          label="نمایش بخش ریشهٔ نام"
          checked={form.showEtymology}
          onChange={(event) => updateField('showEtymology', event.target.checked)}
          disabled={!canEdit}
        />
        <div className="landing-grid two">
          <Field label="کیکر بخش">
            <input
              type="text"
              value={form.etymologyKicker}
              onChange={(event) => updateField('etymologyKicker', event.target.value)}
              disabled={!canEdit}
            />
          </Field>
          <Field label="عنوان بخش">
            <input
              type="text"
              value={form.etymologyTitle}
              onChange={(event) => updateField('etymologyTitle', event.target.value)}
              disabled={!canEdit}
            />
          </Field>
        </div>
        <div className="landing-grid four">
          <Field label="واژهٔ اول">
            <input
              type="text"
              value={form.etymologyWordOne}
              onChange={(event) => updateField('etymologyWordOne', event.target.value)}
              disabled={!canEdit}
            />
          </Field>
          <Field label="واژهٔ دوم">
            <input
              type="text"
              value={form.etymologyWordTwo}
              onChange={(event) => updateField('etymologyWordTwo', event.target.value)}
              disabled={!canEdit}
            />
          </Field>
          <Field label="واژهٔ سوم">
            <input
              type="text"
              value={form.etymologyWordThree}
              onChange={(event) => updateField('etymologyWordThree', event.target.value)}
              disabled={!canEdit}
            />
          </Field>
          <Field label="معنی">
            <input
              type="text"
              value={form.etymologyMeaning}
              onChange={(event) => updateField('etymologyMeaning', event.target.value)}
              disabled={!canEdit}
            />
          </Field>
        </div>
        <Field label="توضیح ریشهٔ نام">
          <textarea
            rows={3}
            value={form.etymologyDescription}
            onChange={(event) => updateField('etymologyDescription', event.target.value)}
            disabled={!canEdit}
          />
        </Field>
      </Section>

      <Section title="بخش منوی صبحانه" hint="عنوان بخش و کارت‌های صبحانه با عکس، نام فارسی/لاتین و واریانت‌ها.">
        <Toggle
          label="نمایش بخش منوی صبحانه"
          checked={form.showMenuSection}
          onChange={(event) => updateField('showMenuSection', event.target.checked)}
          disabled={!canEdit}
        />
        <div className="landing-grid two">
          <Field label="کیکر بخش">
            <input
              type="text"
              value={form.menuKicker}
              onChange={(event) => updateField('menuKicker', event.target.value)}
              disabled={!canEdit}
            />
          </Field>
          <Field label="عنوان بخش">
            <input
              type="text"
              value={form.menuTitle}
              onChange={(event) => updateField('menuTitle', event.target.value)}
              disabled={!canEdit}
            />
          </Field>
        </div>
        <Field label="توضیح بخش">
          <textarea
            rows={3}
            value={form.menuDescription}
            onChange={(event) => updateField('menuDescription', event.target.value)}
            disabled={!canEdit}
          />
        </Field>

        <div className="landing-list">
          <div className="landing-list-head">
            <h3>کارت‌های صبحانه</h3>
            <button
              type="button"
              className="landing-btn small"
              onClick={() =>
                addListItem('menuItems', {
                  titleFa: '',
                  titleEn: '',
                  variants: '',
                  imageUrl: '',
                  visible: true,
                  displayOrder: 0,
                })
              }
              disabled={!canEdit || form.menuItems.length >= MAX_MENU_ITEMS}
            >
              + افزودن کارت
            </button>
          </div>
          {form.menuItems.length === 0 ? (
            <p className="landing-empty">هنوز کارتی ثبت نشده است.</p>
          ) : (
            form.menuItems.map((item, index) => (
              <article className="landing-card-editor" key={`item-${index}`}>
                <header>
                  <h4>کارت {index + 1}</h4>
                  <div className="landing-row-actions">
                    <button type="button" onClick={() => moveListItem('menuItems', index, -1)} disabled={!canEdit || index === 0} aria-label="بالا">
                      ↑
                    </button>
                    <button
                      type="button"
                      onClick={() => moveListItem('menuItems', index, 1)}
                      disabled={!canEdit || index === form.menuItems.length - 1}
                      aria-label="پایین"
                    >
                      ↓
                    </button>
                    <button type="button" className="danger" onClick={() => removeListItem('menuItems', index)} disabled={!canEdit} aria-label="حذف">
                      ×
                    </button>
                  </div>
                </header>
                <div className="landing-grid three">
                  <Field label="نام فارسی">
                    <input
                      type="text"
                      value={item.titleFa}
                      onChange={(event) => updateListItem('menuItems', index, 'titleFa', event.target.value)}
                      disabled={!canEdit}
                    />
                  </Field>
                  <Field label="نام لاتین">
                    <input
                      type="text"
                      dir="ltr"
                      value={item.titleEn}
                      onChange={(event) => updateListItem('menuItems', index, 'titleEn', event.target.value)}
                      disabled={!canEdit}
                    />
                  </Field>
                  <Field label="واریانت‌ها" hint="با نقطه‌ویرگول یا «·» جدا کنید">
                    <input
                      type="text"
                      value={item.variants}
                      onChange={(event) => updateListItem('menuItems', index, 'variants', event.target.value)}
                      disabled={!canEdit}
                    />
                  </Field>
                </div>
                <div className="landing-grid two">
                  <ImageUploader
                    token={token}
                    compact
                    label="عکس کارت"
                    value={toPreviewUrl(item.imageUrl)}
                    onChange={(url) => updateListItem('menuItems', index, 'imageUrl', toStoredUrl(url))}
                  />
                  <Toggle
                    label="نمایش این کارت"
                    checked={item.visible !== false}
                    onChange={(event) => updateListItem('menuItems', index, 'visible', event.target.checked)}
                    disabled={!canEdit}
                  />
                </div>
              </article>
            ))
          )}
        </div>
      </Section>

      <Section title="دعوت به اقدام (CTA)" hint="دکمهٔ پایانی و یادداشت زیر آن.">
        <Toggle
          label="نمایش بخش دعوت به اقدام"
          checked={form.showCta}
          onChange={(event) => updateField('showCta', event.target.checked)}
          disabled={!canEdit}
        />
        <div className="landing-grid two">
          <Field label="متن دکمه">
            <input
              type="text"
              value={form.ctaLabel}
              onChange={(event) => updateField('ctaLabel', event.target.value)}
              disabled={!canEdit}
            />
          </Field>
          <Field label="لینک دکمه">
            <input
              type="text"
              dir="ltr"
              value={form.ctaUrl}
              onChange={(event) => updateField('ctaUrl', event.target.value)}
              disabled={!canEdit}
            />
          </Field>
        </div>
        <Field label="یادداشت زیر دکمه">
          <input
            type="text"
            value={form.ctaNote}
            onChange={(event) => updateField('ctaNote', event.target.value)}
            disabled={!canEdit}
          />
        </Field>
      </Section>

      <Section title="فوتر" hint="نام برند و شعار پایین صفحه.">
        <Toggle
          label="نمایش فوتر"
          checked={form.showFooter}
          onChange={(event) => updateField('showFooter', event.target.checked)}
          disabled={!canEdit}
        />
        <div className="landing-grid two">
          <Field label="نام برند در فوتر">
            <input
              type="text"
              value={form.footerBrand}
              onChange={(event) => updateField('footerBrand', event.target.value)}
              disabled={!canEdit}
            />
          </Field>
          <Field label="شعار فوتر">
            <input
              type="text"
              value={form.footerTagline}
              onChange={(event) => updateField('footerTagline', event.target.value)}
              disabled={!canEdit}
            />
          </Field>
        </div>
      </Section>

      <Section title="پالت رنگ" hint="چهار رنگ اصلی صفحه؛ مقدارها باید شش‌رقمی هگز باشند.">
        <div className="landing-grid four">
          <Field label="سرمه‌ای (متن اصلی)">
            <input
              type="text"
              dir="ltr"
              value={form.primaryColor}
              onChange={(event) => updateField('primaryColor', event.target.value)}
              disabled={!canEdit}
            />
          </Field>
          <Field label="بری (تأکید)">
            <input
              type="text"
              dir="ltr"
              value={form.accentColor}
              onChange={(event) => updateField('accentColor', event.target.value)}
              disabled={!canEdit}
            />
          </Field>
          <Field label="طلایی">
            <input
              type="text"
              dir="ltr"
              value={form.goldColor}
              onChange={(event) => updateField('goldColor', event.target.value)}
              disabled={!canEdit}
            />
          </Field>
          <Field label="کرم پس‌زمینه">
            <input
              type="text"
              dir="ltr"
              value={form.backgroundColor}
              onChange={(event) => updateField('backgroundColor', event.target.value)}
              disabled={!canEdit}
            />
          </Field>
        </div>
      </Section>

      <footer className="landing-savebar">
        <div>
          <strong>پیش‌نمایش:</strong>{' '}
          <a href="/" target="_blank" rel="noreferrer">
            /
          </a>
          <span className="landing-savebar-sep">•</span>
          <a href="/menu" target="_blank" rel="noreferrer">
            /menu
          </a>
        </div>
        <div className="landing-savebar-actions">
          <button type="button" className="landing-btn ghost" onClick={handleReset} disabled={!canEdit || resetting || saving}>
            {resetting ? 'در حال بازنشانی…' : 'بازگشت به پیش‌فرض'}
          </button>
          <button type="button" className="landing-btn primary" onClick={handleSave} disabled={!canEdit || saving || resetting}>
            {saving ? 'در حال ذخیره…' : 'ذخیرهٔ تغییرات'}
          </button>
        </div>
      </footer>
    </div>
  )
}

function Section({ title, hint, children }) {
  return (
    <section className="landing-section">
      <header className="landing-section-head">
        <h2>{title}</h2>
        {hint ? <p>{hint}</p> : null}
      </header>
      <div className="landing-section-body">{children}</div>
    </section>
  )
}
