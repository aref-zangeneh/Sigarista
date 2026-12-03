import { useEffect, useState } from 'react'
import { createPortal } from 'react-dom'
import { apiRequest, getReadableError } from '../utils/adminApi'
import { toPersianNumber } from '../utils/adminFormatters'
import { normalizeImageUrl } from '../utils/imageUrl'
import './RecipeQuickModal.css'

const recipeCardCache = new Map()

function formatQuantity(value) {
  const num = Number(value)
  if (!Number.isFinite(num)) return '۰'
  const rounded = Math.round(num * 100) / 100
  return toPersianNumber(rounded)
}

function RecipeSparkIcon() {
  return (
    <svg viewBox="0 0 20 20" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
      <path d="M4.5 3.5h8.5a2 2 0 0 1 2 2v11l-3.5-2-3.5 2-3.5-2v-11a2 2 0 0 1 2-2Z" />
      <path d="M7.5 7.5h4.5M7.5 10.5h3" />
    </svg>
  )
}

export function RecipeQuickBadge({ onClick, title = 'مشاهده رسپی این آیتم' }) {
  return (
    <button
      type="button"
      className="rq-badge-btn"
      title={title}
      aria-label={title}
      onClick={(event) => {
        event.stopPropagation()
        onClick?.(event)
      }}
    >
      <RecipeSparkIcon />
      <span>رسپی</span>
    </button>
  )
}

export function RecipeQuickModal({
  menuItemId,
  itemName = '',
  sizeLabel = '',
  orderQuantity = 1,
  token,
  onClose,
}) {
  const [card, setCard] = useState(() => (menuItemId ? recipeCardCache.get(menuItemId) ?? null : null))
  const [loading, setLoading] = useState(() => Boolean(menuItemId && !recipeCardCache.has(menuItemId)))
  const [error, setError] = useState('')
  const [scaleByOrderQty, setScaleByOrderQty] = useState(false)

  useEffect(() => {
    if (!menuItemId) return undefined
    setScaleByOrderQty(false)

    function onKeyDown(event) {
      if (event.key === 'Escape') {
        event.stopPropagation()
        onClose?.()
      }
    }
    window.addEventListener('keydown', onKeyDown, true)
    return () => window.removeEventListener('keydown', onKeyDown, true)
  }, [menuItemId, onClose])

  useEffect(() => {
    if (!menuItemId || !token) return undefined
    let cancelled = false

    const cached = recipeCardCache.get(menuItemId)
    if (cached) {
      setCard(cached)
      setLoading(false)
      setError('')
    } else {
      setCard(null)
      setLoading(true)
      setError('')
    }

    apiRequest(`/admin/recipes/${menuItemId}/card`, { token })
      .then((data) => {
        if (cancelled) return
        recipeCardCache.set(menuItemId, data)
        setCard(data)
        setError('')
      })
      .catch((err) => {
        if (cancelled) return
        if (!cached) {
          setError(getReadableError(err))
        }
      })
      .finally(() => {
        if (!cancelled) {
          setLoading(false)
        }
      })

    return () => {
      cancelled = true
    }
  }, [menuItemId, token])

  if (!menuItemId) return null

  const qty = Math.max(1, Number(orderQuantity) || 1)
  const multiplier = scaleByOrderQty ? qty : 1
  const imageUrl = card?.effectiveImageUrl ? normalizeImageUrl(card.effectiveImageUrl) : ''
  const ingredients = Array.isArray(card?.ingredients) ? card.ingredients : []
  const bullets = Array.isArray(card?.bulletPoints) ? card.bulletPoints.filter(Boolean) : []
  const hasContent =
    ingredients.length > 0 ||
    bullets.length > 0 ||
    Boolean(card?.recipeDescription?.trim()) ||
    Boolean(card?.baristaTip?.trim()) ||
    Boolean(card?.servingTemp) ||
    Boolean(card?.glasswareOrPlate)

  const modalContent = (
    <div
      className="rq-backdrop"
      role="dialog"
      aria-modal="true"
      aria-label={`رسپی ${card?.persianName || itemName}`}
      onClick={(event) => {
        if (event.target === event.currentTarget) {
          onClose?.()
        }
      }}
    >
      <div className="rq-dialog" onClick={(event) => event.stopPropagation()}>
        <div className="rq-header">
          <div className="rq-header-main">
            {imageUrl ? (
              <img className="rq-thumb" src={imageUrl} alt={card?.persianName || itemName} />
            ) : (
              <span className="rq-thumb-placeholder">
                <RecipeSparkIcon />
              </span>
            )}
            <div className="rq-title-wrap">
              <div className="rq-eyebrow">
                <span>کارت رسپی باریستا</span>
                {card?.categoryName ? <span>· {card.categoryName}</span> : null}
              </div>
              <h3 className="rq-title">{card?.persianName || itemName || 'رسپی آیتم'}</h3>
              {card?.englishName ? <p className="rq-subtitle" dir="ltr">{card.englishName}</p> : null}
            </div>
          </div>

          <button
            type="button"
            className="rq-close-btn"
            onClick={onClose}
            aria-label="بستن رسپی"
            title="بستن (Esc)"
          >
            ×
          </button>
        </div>

        <div className="rq-body">
          {(qty > 1 || sizeLabel) ? (
            <div className="rq-context-bar">
              <span>
                در این سفارش: <strong>{toPersianNumber(qty)} عدد</strong>
                {sizeLabel ? ` (${sizeLabel})` : ''}
              </span>
              {qty > 1 && ingredients.length > 0 ? (
                <div className="rq-scale-toggle" role="group" aria-label="مقیاس مقدار مواد">
                  <button
                    type="button"
                    className={!scaleByOrderQty ? 'is-active' : ''}
                    onClick={() => setScaleByOrderQty(false)}
                  >
                    برای ۱ عدد
                  </button>
                  <button
                    type="button"
                    className={scaleByOrderQty ? 'is-active' : ''}
                    onClick={() => setScaleByOrderQty(true)}
                  >
                    برای {toPersianNumber(qty)} عدد
                  </button>
                </div>
              ) : null}
            </div>
          ) : null}

          {loading ? (
            <div className="rq-state-box">در حال دریافت رسپی...</div>
          ) : error ? (
            <div className="rq-state-box rq-state-box--error">{error}</div>
          ) : !hasContent ? (
            <div className="rq-state-box">
              هنوز رسپی یا مواد اولیه‌ای برای این آیتم ثبت نشده است. می‌توانید در بخش «رسپی‌ها» آن را تکمیل کنید.
            </div>
          ) : (
            <>
              {(card?.servingTemp || card?.glasswareOrPlate || card?.prepSeconds > 0) ? (
                <div className="rq-specs-strip">
                  {card.servingTemp ? <span className="rq-spec-pill">🌡️ {card.servingTemp}</span> : null}
                  {card.glasswareOrPlate ? <span className="rq-spec-pill">🥛 {card.glasswareOrPlate}</span> : null}
                  {card.prepSeconds > 0 ? (
                    <span className="rq-spec-pill">⏱️ {toPersianNumber(card.prepSeconds)} ثانیه</span>
                  ) : null}
                </div>
              ) : null}

              {ingredients.length > 0 ? (
                <div>
                  <h4 className="rq-section-title">
                    <span>مواد اولیه</span>
                    {scaleByOrderQty && qty > 1 ? <span>(ضرب در {toPersianNumber(qty)})</span> : null}
                  </h4>
                  <div className="rq-ingredients-grid">
                    {ingredients.map((ing) => (
                      <div key={ing.id || ing.ingredientId} className="rq-ingredient-row">
                        <span className="rq-ingredient-name">{ing.ingredientName}</span>
                        <span className="rq-ingredient-qty">
                          {formatQuantity(Number(ing.quantity) * multiplier)} {ing.unit}
                        </span>
                      </div>
                    ))}
                  </div>
                </div>
              ) : null}

              {bullets.length > 0 ? (
                <div>
                  <h4 className="rq-section-title">مراحل آماده‌سازی</h4>
                  <ol className="rq-steps-list">
                    {bullets.map((step, index) => (
                      <li key={index}>
                        <span className="rq-step-num">{toPersianNumber(index + 1)}</span>
                        <span>{step}</span>
                      </li>
                    ))}
                  </ol>
                </div>
              ) : null}

              {card?.recipeDescription?.trim() ? (
                <div>
                  <h4 className="rq-section-title">توضیحات رسپی</h4>
                  <div className="rq-desc-box">{card.recipeDescription.trim()}</div>
                </div>
              ) : null}

              {card?.baristaTip?.trim() ? (
                <div className="rq-tip-box">
                  <strong>💡 نکته طلایی باریستا</strong>
                  {card.baristaTip.trim()}
                </div>
              ) : null}
            </>
          )}
        </div>
      </div>
    </div>
  )

  return createPortal(modalContent, document.body)
}
