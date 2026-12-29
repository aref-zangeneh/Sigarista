import { normalizePayloadDigits, normalizeUrlQueryDigits } from './persianDigits'
import { COOKIE_AUTH_SENTINEL } from './session'

export const API_BASE_URL = import.meta.env.VITE_API_BASE_URL ?? '/api'

export const DEFAULT_CREDENTIALS = API_BASE_URL.startsWith('/') ? 'same-origin' : 'include'

/**
 * Returns an Authorization header only when a real Bearer JWT is supplied.
 * For cookie-backed admin sessions (COOKIE_AUTH_SENTINEL), the browser sends
 * the HttpOnly cookie automatically via credentials.
 */
export function buildAuthHeaders(token) {
  if (!token || token === COOKIE_AUTH_SENTINEL) {
    return {}
  }
  return { Authorization: `Bearer ${token}` }
}

export function getReadableError(error) {
  const message = error instanceof Error ? error.message : 'خطای ناشناخته'

  if (message === 'Unauthorized.' || message.includes('401')) {
    return 'نشست شما منقضی شده یا دسترسی ندارید. دوباره وارد شوید.'
  }

  if (message.includes('403') || message.toLowerCase().includes('forbidden')) {
    return 'شما دسترسی لازم برای این عملیات را ندارید.'
  }

  if (message === 'Invalid username or password.') {
    return 'نام کاربری یا رمز عبور نادرست است.'
  }

  if (message === 'Resource not found.') {
    return 'آیتم موردنظر پیدا نشد.'
  }

  return message
}

export async function apiRequest(
  path,
  { method = 'GET', body, token, credentials = DEFAULT_CREDENTIALS, normalizeDigits = true } = {},
) {
  const normalizedPath = normalizeUrlQueryDigits(path)
  const normalizedBody = body !== undefined
    ? (normalizeDigits ? normalizePayloadDigits(body) : body)
    : undefined

  const response = await fetch(`${API_BASE_URL}${normalizedPath}`, {
    method,
    credentials,
    headers: {
      'Content-Type': 'application/json',
      ...buildAuthHeaders(token),
    },
    body: normalizedBody ? JSON.stringify(normalizedBody) : undefined,
  })

  if (!response.ok) {
    let message = `درخواست با خطای ${response.status} مواجه شد.`

    try {
      const payload = await response.json()
      const fieldErrors = payload.errors ? Object.values(payload.errors).flat().join('، ') : ''
      message = fieldErrors || payload.detail || payload.message || payload.title || message
    } catch {
      // Ignore invalid JSON payloads and keep the fallback message.
    }

    throw new Error(message)
  }

  if (response.status === 204) {
    return null
  }

  return response.json()
}

export function normalizeRecipeResponse(payload) {
  if (Array.isArray(payload)) {
    return { description: '', lines: payload }
  }

  return {
    description: payload?.description ?? '',
    lines: payload?.lines ?? [],
  }
}
