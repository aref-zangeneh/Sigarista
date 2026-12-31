import { useCallback, useEffect } from 'react'
import { DataTable } from './DataTable'
import { usePaginatedResource } from '../hooks/usePaginatedResource'
import { API_BASE_URL, buildAuthHeaders, DEFAULT_CREDENTIALS } from '../utils/adminApi'
import { toEnglishDigits } from '../utils/persianDigits'

async function fetchPaginated(path, { page, pageSize, search, status, token, extraParams }) {
  const params = new URLSearchParams({
    page: String(page),
    pageSize: String(pageSize),
  })

  if (search) {
    params.set('search', toEnglishDigits(search))
  }

  if (status) {
    params.set('status', status)
  }

  for (const [key, value] of Object.entries(extraParams ?? {})) {
    if (value === undefined || value === null || value === '') {
      continue
    }

    params.set(key, String(value))
  }

  const separator = path.includes('?') ? '&' : '?'
  const response = await fetch(`${API_BASE_URL}${path}${separator}${params.toString()}`, {
    credentials: DEFAULT_CREDENTIALS,
    headers: {
      'Content-Type': 'application/json',
      ...buildAuthHeaders(token),
    },
  })

  if (!response.ok) {
    let message = `درخواست با خطای ${response.status} مواجه شد.`
    try {
      const payload = await response.json()
      message = payload.detail || payload.title || message
    } catch {
      // keep fallback
    }

    throw new Error(message)
  }

  return response.json()
}

export function PaginatedAdminTable({
  apiPath,
  token,
  columns,
  enabled = true,
  searchPlaceholder,
  reloadToken = 0,
  emptyMessage,
  status,
  onStatusChange,
  extraParams,
  compact = false,
}) {
  const extraParamsKey = JSON.stringify(extraParams ?? {})

  const fetchPage = useCallback(
    async ({ page, pageSize, search }) => {
      const result = await fetchPaginated(apiPath, {
        page,
        pageSize,
        search,
        status,
        token,
        extraParams: JSON.parse(extraParamsKey),
      })
      return {
        items: result.items ?? [],
        totalCount: result.totalCount ?? 0,
      }
    },
    [apiPath, token, reloadToken, status, extraParamsKey],
  )

  const {
    data,
    totalCount,
    page,
    pageSize,
    search,
    loading,
    error,
    setPage,
    setPageSize,
    setSearch,
  } = usePaginatedResource(fetchPage, { enabled: enabled && Boolean(token) })

  // A new filter set always starts from the first page; otherwise the user can
  // stay on page 4 of a result set that now only has one page.
  useEffect(() => {
    setPage(1)
  }, [extraParamsKey, status, setPage])

  return (
    <div className="paginated-admin-table">
      {error ? <p className="feedback feedback-error">{error}</p> : null}
      {onStatusChange ? (
        <label className="paginated-admin-table-status">
          <span>وضعیت</span>
          <select
            value={status ?? ''}
            onChange={(event) => onStatusChange(event.target.value)}
          >
            <option value="">همه</option>
            <option value="active">فعال</option>
            <option value="scheduled">زمان‌بندی‌شده</option>
            <option value="expired">منقضی</option>
            <option value="inactive">غیرفعال</option>
          </select>
        </label>
      ) : null}
      <DataTable
      manualPagination
      compact={compact}
      data={data}
      columns={columns}
      totalCount={totalCount}
      pageIndex={page - 1}
      pageSize={pageSize}
      onPageChange={setPage}
      onPageSizeChange={setPageSize}
      onSearchChange={setSearch}
      searchValue={search}
      loading={loading}
      searchPlaceholder={searchPlaceholder}
      emptyMessage={emptyMessage}
    />
    </div>
  )
}
