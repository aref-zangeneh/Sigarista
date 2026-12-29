export const SESSION_STORAGE_KEY = 'sugarista.admin.session'
export const COOKIE_AUTH_SENTINEL = '__cookie__'
export const ADMIN_SESSION_TTL_HOURS = 12
export const ADMIN_SESSION_TTL_MS = ADMIN_SESSION_TTL_HOURS * 60 * 60 * 1000

function parseJwtExpirationMs(token) {
  if (typeof token !== 'string' || token === COOKIE_AUTH_SENTINEL) {
    return null
  }

  const parts = token.split('.')
  if (parts.length !== 3) {
    return null
  }

  try {
    const base64 = parts[1].replace(/-/g, '+').replace(/_/g, '/')
    const padded = base64.padEnd(base64.length + ((4 - (base64.length % 4)) % 4), '=')
    const payload = JSON.parse(window.atob(padded))
    if (typeof payload?.exp === 'number' && Number.isFinite(payload.exp)) {
      return payload.exp * 1000
    }
  } catch {
    // Ignore malformed JWT payloads and fall back to explicit expiresAt.
  }

  return null
}

export function isSessionExpired(session, nowMs = Date.now()) {
  if (!session?.token) {
    return true
  }

  const jwtExpMs = parseJwtExpirationMs(session.token)
  if (jwtExpMs !== null) {
    return jwtExpMs <= nowMs
  }

  if (typeof session.expiresAt === 'number' && Number.isFinite(session.expiresAt)) {
    return session.expiresAt <= nowMs
  }

  return false
}

export function normalizeSession(raw, { cookieBacked = false } = {}) {
  if (!raw) {
    return null
  }

  const rawToken = raw.token ?? raw.Token
  if (!rawToken) {
    return null
  }

  const permissions = raw.permissions ?? raw.Permissions ?? []
  const jwtExpMs = parseJwtExpirationMs(rawToken)
  const rawExpiresAt = raw.expiresAt ?? raw.ExpiresAt
  const parsedExpiresAt =
    typeof rawExpiresAt === 'number'
      ? rawExpiresAt
      : typeof rawExpiresAt === 'string'
        ? Date.parse(rawExpiresAt)
        : null

  const expiresAt =
    jwtExpMs ??
    (Number.isFinite(parsedExpiresAt) ? parsedExpiresAt : Date.now() + ADMIN_SESSION_TTL_MS)

  // When authenticated via HttpOnly cookie, replace the raw JWT with a sentinel
  // so no secret token is ever persisted in localStorage or exposed to JS.
  const storedToken = cookieBacked ? COOKIE_AUTH_SENTINEL : rawToken

  return {
    token: storedToken,
    userId: raw.userId ?? raw.UserId,
    username: raw.username ?? raw.Username,
    displayName: raw.displayName ?? raw.DisplayName,
    role: raw.role ?? raw.Role,
    isSuperAdmin: Boolean(raw.isSuperAdmin ?? raw.IsSuperAdmin),
    permissions: Array.isArray(permissions) ? permissions : [],
    expiresAt,
  }
}

export function loadStoredSession() {
  try {
    const rawValue = window.localStorage.getItem(SESSION_STORAGE_KEY)
    if (!rawValue) {
      return null
    }

    const parsed = normalizeSession(JSON.parse(rawValue))
    if (!parsed || isSessionExpired(parsed)) {
      window.localStorage.removeItem(SESSION_STORAGE_KEY)
      return null
    }

    return parsed
  } catch {
    return null
  }
}
