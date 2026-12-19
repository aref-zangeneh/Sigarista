import { useEffect, useMemo, useState } from 'react'
import { useAdmin } from '../context/AdminContext'
import { ImageUploader } from '../components/ImageUploader.jsx'
import { apiRequest, getReadableError } from '../utils/adminApi.js'
import { PERMISSIONS, hasPermission } from '../utils/adminPermissions'
import {
  EMPTY_LANDING_FORM as EMPTY_FORM,
  MAX_LANDING_ARTICLE_SECTIONS as MAX_ARTICLE_SECTIONS,
  MAX_LANDING_FORMULA_TERMS as MAX_FORMULA_TERMS,
  MAX_LANDING_MENU_ITEMS as MAX_MENU_ITEMS,
  MAX_LANDING_NAV_LINKS as MAX_NAV_LINKS,
  MAX_LANDING_REFERENCE_ITEMS as MAX_REFERENCE_ITEMS,
  MAX_LANDING_REFERENCE_LINKS as MAX_REFERENCE_LINKS,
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

function RowActions({ disabled, index, length, onMove, onRemove, removeLabel = 'حذف' }) {
  return (
    <div className="landing-row-actions">
      <button type="button" onClick={() => onMove(index, -1)} disabled={disabled || index === 0} aria-label="بالا">
        ↑
      </button>
      <button type="button" onClick={() => onMove(index, 1)} disabled={disabled || index === length - 1} aria-label="پایین">
        ↓
      </button>
      <button type="button" className="danger" onClick={() => onRemove(index)} disabled={disabled} aria-label={removeLabel}>
        ×
      </button>
    </div>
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

  /* Reference rows carry a nested list of links. */
  const updateReferenceLink = (itemIndex, linkIndex, key, value) => {
    setForm((current) => {
      const references = [...current.articleReferences]
      const item = { ...references[itemIndex] }
      const links = [...(item.links || [])]
      links[linkIndex] = { ...links[linkIndex], [key]: value }
      item.links = links
      references[itemIndex] = item
      return { ...current, articleReferences: references }
    })
  }

  const addReferenceLink = (itemIndex) => {
    setForm((current) => {
      const references = [...current.articleReferences]
      const item = { ...references[itemIndex] }
      const links = [...(item.links || [])]
      if (links.length >= MAX_REFERENCE_LINKS) return current
      links.push({ label: '', url: 'https://' })
      item.links = links
      references[itemIndex] = item
      return { ...current, articleReferences: references }
    })
  }

  const removeReferenceLink = (itemIndex, linkIndex) => {
    setForm((current) => {
      const references = [...current.articleReferences]
      const item = { ...references[itemIndex] }
      item.links = (item.links || []).filter((_, position) => position !== linkIndex)
      references[itemIndex] = item
      return { ...current, articleReferences: references }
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
            تمام متن‌ها، تصاویر، لینک‌ها، کارت‌های صبحانه، رنگ‌ها و پنجرهٔ «داستان نام شوگریستا» از همین‌جا کنترل می‌شوند.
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

      <Section
        title="داستان نام شوگریستا (پنجرهٔ مقاله)"
        hint="دکمهٔ بازکردن مقاله روی بخش ریشهٔ نام و محتوای کامل پنجرهٔ داستان: نشان، عنوان، لید، بخش‌ها، فرمول، جمع‌بندی و منابع."
      >
        <div className="landing-grid three">
          <Toggle
            label="نمایش دکمهٔ داستان"
            checked={form.showStory}
            onChange={(event) => updateField('showStory', event.target.checked)}
            disabled={!canEdit}
          />
          <Field label="متن دکمهٔ داستان">
            <input
              type="text"
              value={form.storyButtonLabel}
              onChange={(event) => updateField('storyButtonLabel', event.target.value)}
              disabled={!canEdit}
            />
          </Field>
          <Field label="متن دکمهٔ بستن پنجره">
            <input
              type="text"
              value={form.storyModalCloseLabel}
              onChange={(event) => updateField('storyModalCloseLabel', event.target.value)}
              disabled={!canEdit}
            />
          </Field>
        </div>

        <Field label="نشان بالای مقاله (Badge)">
          <input
            type="text"
            value={form.articleBadge}
            onChange={(event) => updateField('articleBadge', event.target.value)}
            disabled={!canEdit}
          />
        </Field>

        <div className="landing-grid three">
          <Field label="بخش اول عنوان (پیشوند)">
            <input
              type="text"
              value={form.articleTitlePrefix}
              onChange={(event) => updateField('articleTitlePrefix', event.target.value)}
              disabled={!canEdit}
            />
          </Field>
          <Field label="واژهٔ لاتین در عنوان">
            <input
              type="text"
              dir="ltr"
              value={form.articleTitleLatin}
              onChange={(event) => updateField('articleTitleLatin', event.target.value)}
              disabled={!canEdit}
            />
          </Field>
          <Field label="بخش آخر عنوان (پسوند)">
            <input
              type="text"
              value={form.articleTitleSuffix}
              onChange={(event) => updateField('articleTitleSuffix', event.target.value)}
              disabled={!canEdit}
            />
          </Field>
        </div>

        <Field
          label="پاراگراف لید (زیر عنوان)"
          hint="قواعد نگارشی: **پررنگ**، *مورب*، `واژهٔ لاتین` و [متن لینک](آدرس). برای پاراگراف جدید خط تازه بدهید."
        >
          <textarea
            rows={5}
            value={form.articleLead}
            onChange={(event) => updateField('articleLead', event.target.value)}
            disabled={!canEdit}
          />
        </Field>

        <Field
          label="مقدمهٔ مقاله (پاراگراف اول بدنه)"
          hint="همان قواعد نگارشی؛ هر خط یک پاراگراف است."
        >
          <textarea
            rows={5}
            value={form.articleIntro}
            onChange={(event) => updateField('articleIntro', event.target.value)}
            disabled={!canEdit}
          />
        </Field>

        <div className="landing-list">
          <div className="landing-list-head">
            <h3>بخش‌های مقاله (عنوان و متن)</h3>
            <button
              type="button"
              className="landing-btn small"
              onClick={() => addListItem('articleSections', { heading: '', body: '' })}
              disabled={!canEdit || form.articleSections.length >= MAX_ARTICLE_SECTIONS}
            >
              + افزودن بخش
            </button>
          </div>
          {form.articleSections.length === 0 ? (
            <p className="landing-empty">هنوز بخشی ثبت نشده است.</p>
          ) : (
            form.articleSections.map((section, index) => (
              <article className="landing-card-editor" key={`section-${index}`}>
                <header>
                  <h4>بخش {index + 1}</h4>
                  <RowActions
                    disabled={!canEdit}
                    index={index}
                    length={form.articleSections.length}
                    onMove={(position, direction) => moveListItem('articleSections', position, direction)}
                    onRemove={(position) => removeListItem('articleSections', position)}
                  />
                </header>
                <Field label="عنوان بخش (H2)">
                  <input
                    type="text"
                    value={section.heading}
                    onChange={(event) => updateListItem('articleSections', index, 'heading', event.target.value)}
                    disabled={!canEdit}
                  />
                </Field>
                <Field label="متن بخش" hint="هر خط یک پاراگراف؛ **پررنگ**، *مورب*، `لاتین` و [لینک](آدرس) پشتیبانی می‌شود.">
                  <textarea
                    rows={6}
                    value={section.body}
                    onChange={(event) => updateListItem('articleSections', index, 'body', event.target.value)}
                    disabled={!canEdit}
                  />
                </Field>
              </article>
            ))
          )}
        </div>
      </Section>

      <Section title="کارت فرمول ریشه‌شناسی" hint="ترکیب «واژه (معنی) + واژه (معنی) = نتیجه» و زیرنویس کارت.">
        <Toggle
          label="نمایش کارت فرمول"
          checked={form.showArticleFormula}
          onChange={(event) => updateField('showArticleFormula', event.target.checked)}
          disabled={!canEdit}
        />

        <div className="landing-list">
          <div className="landing-list-head">
            <h3>اجزای فرمول</h3>
            <button
              type="button"
              className="landing-btn small"
              onClick={() => addListItem('articleFormulaTerms', { word: '', gloss: '' })}
              disabled={!canEdit || form.articleFormulaTerms.length >= MAX_FORMULA_TERMS}
            >
              + افزودن واژه
            </button>
          </div>
          {form.articleFormulaTerms.length === 0 ? (
            <p className="landing-empty">هنوز واژه‌ای ثبت نشده است.</p>
          ) : (
            form.articleFormulaTerms.map((term, index) => (
              <div className="landing-row" key={`term-${index}`}>
                <input
                  type="text"
                  aria-label="واژه"
                  placeholder="واژه"
                  value={term.word}
                  onChange={(event) => updateListItem('articleFormulaTerms', index, 'word', event.target.value)}
                  disabled={!canEdit}
                />
                <input
                  type="text"
                  aria-label="معنی واژه"
                  placeholder="معنی"
                  value={term.gloss}
                  onChange={(event) => updateListItem('articleFormulaTerms', index, 'gloss', event.target.value)}
                  disabled={!canEdit}
                />
                <RowActions
                  disabled={!canEdit}
                  index={index}
                  length={form.articleFormulaTerms.length}
                  onMove={(position, direction) => moveListItem('articleFormulaTerms', position, direction)}
                  onRemove={(position) => removeListItem('articleFormulaTerms', position)}
                />
              </div>
            ))
          )}
        </div>

        <div className="landing-grid two">
          <Field label="نتیجهٔ فرمول (پس از =)">
            <input
              type="text"
              value={form.articleFormulaResult}
              onChange={(event) => updateField('articleFormulaResult', event.target.value)}
              disabled={!canEdit}
            />
          </Field>
          <Field label="زیرنویس کارت فرمول">
            <input
              type="text"
              value={form.articleFormulaSub}
              onChange={(event) => updateField('articleFormulaSub', event.target.value)}
              disabled={!canEdit}
            />
          </Field>
        </div>
      </Section>

      <Section title="بخش جمع‌بندی مقاله" hint="تیتر بری‌رنگ و پاراگراف پایانی قبل از منابع.">
        <Toggle
          label="نمایش بخش جمع‌بندی"
          checked={form.showArticleClosing}
          onChange={(event) => updateField('showArticleClosing', event.target.checked)}
          disabled={!canEdit}
        />
        <Field label="عنوان جمع‌بندی (H3)">
          <input
            type="text"
            value={form.articleClosingHeading}
            onChange={(event) => updateField('articleClosingHeading', event.target.value)}
            disabled={!canEdit}
          />
        </Field>
        <Field label="متن جمع‌بندی" hint="هر خط یک پاراگراف؛ قواعد نگارشی مثل بخش‌های مقاله.">
          <textarea
            rows={5}
            value={form.articleClosingBody}
            onChange={(event) => updateField('articleClosingBody', event.target.value)}
            disabled={!canEdit}
          />
        </Field>
      </Section>

      <Section title="منابع و یادداشت شفافیت" hint="کادر منابع، لینک‌های هر منبع و یادداشت ویرایشی.">
        <Toggle
          label="نمایش کادر منابع"
          checked={form.showArticleReferences}
          onChange={(event) => updateField('showArticleReferences', event.target.checked)}
          disabled={!canEdit}
        />
        <Field label="عنوان کادر منابع">
          <input
            type="text"
            value={form.articleReferencesTitle}
            onChange={(event) => updateField('articleReferencesTitle', event.target.value)}
            disabled={!canEdit}
          />
        </Field>

        <div className="landing-list">
          <div className="landing-list-head">
            <h3>ردیف‌های منابع</h3>
            <button
              type="button"
              className="landing-btn small"
              onClick={() => addListItem('articleReferences', { label: '', links: [{ label: '', url: 'https://' }] })}
              disabled={!canEdit || form.articleReferences.length >= MAX_REFERENCE_ITEMS}
            >
              + افزودن منبع
            </button>
          </div>
          {form.articleReferences.length === 0 ? (
            <p className="landing-empty">هنوز منبعی ثبت نشده است.</p>
          ) : (
            form.articleReferences.map((item, index) => (
              <article className="landing-card-editor" key={`reference-${index}`}>
                <header>
                  <h4>منبع {index + 1}</h4>
                  <RowActions
                    disabled={!canEdit}
                    index={index}
                    length={form.articleReferences.length}
                    onMove={(position, direction) => moveListItem('articleReferences', position, direction)}
                    onRemove={(position) => removeListItem('articleReferences', position)}
                  />
                </header>
                <Field label="عنوان / نام منبع">
                  <input
                    type="text"
                    value={item.label}
                    onChange={(event) => updateListItem('articleReferences', index, 'label', event.target.value)}
                    disabled={!canEdit}
                  />
                </Field>

                <div className="landing-list nested">
                  <div className="landing-list-head">
                    <h4>لینک‌های این منبع</h4>
                    <button
                      type="button"
                      className="landing-btn small"
                      onClick={() => addReferenceLink(index)}
                      disabled={!canEdit || (item.links || []).length >= MAX_REFERENCE_LINKS}
                    >
                      + افزودن لینک
                    </button>
                  </div>
                  {(item.links || []).map((link, linkIndex) => (
                    <div className="landing-row" key={`reference-${index}-link-${linkIndex}`}>
                      <input
                        type="text"
                        aria-label="متن لینک"
                        placeholder="متن لینک"
                        value={link.label}
                        onChange={(event) => updateReferenceLink(index, linkIndex, 'label', event.target.value)}
                        disabled={!canEdit}
                      />
                      <input
                        type="text"
                        dir="ltr"
                        aria-label="آدرس لینک"
                        placeholder="https://example.com"
                        value={link.url}
                        onChange={(event) => updateReferenceLink(index, linkIndex, 'url', event.target.value)}
                        disabled={!canEdit}
                      />
                      <div className="landing-row-actions">
                        <button
                          type="button"
                          className="danger"
                          onClick={() => removeReferenceLink(index, linkIndex)}
                          disabled={!canEdit}
                          aria-label="حذف لینک"
                        >
                          ×
                        </button>
                      </div>
                    </div>
                  ))}
                </div>
              </article>
            ))
          )}
        </div>

        <Toggle
          label="نمایش یادداشت شفافیت"
          checked={form.showArticleEditorialNote}
          onChange={(event) => updateField('showArticleEditorialNote', event.target.checked)}
          disabled={!canEdit}
        />
        <Field label="عنوان یادداشت">
          <input
            type="text"
            value={form.articleEditorialNoteTitle}
            onChange={(event) => updateField('articleEditorialNoteTitle', event.target.value)}
            disabled={!canEdit}
          />
        </Field>
        <Field label="متن یادداشت" hint="**پررنگ**، *مورب* و `لاتین` پشتیبانی می‌شود.">
          <textarea
            rows={4}
            value={form.articleEditorialNoteText}
            onChange={(event) => updateField('articleEditorialNoteText', event.target.value)}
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
