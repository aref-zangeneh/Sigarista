import { useCallback, useEffect, useState } from 'react'
import { API_BASE_URL, buildAuthHeaders, DEFAULT_CREDENTIALS } from '../utils/adminApi'
import { formatDateTime, toPersianNumber } from '../utils/adminFormatters'
import { hasPermission, PERMISSIONS } from '../utils/adminPermissions'
import './PrintAgentDownloadPanel.css'

export function PrintAgentDownloadPanel({ session, apiRequest, getReadableError }) {
  const canDownload = hasPermission(session, PERMISSIONS['site-settings'].update)

  const [info, setInfo] = useState(null)
  const [loading, setLoading] = useState(true)
  const [downloading, setDownloading] = useState(false)
  const [error, setError] = useState('')
  const [success, setSuccess] = useState('')

  const [printerName, setPrinterName] = useState('GA-E200I')
  const [serverUrl, setServerUrl] = useState(() =>
    typeof window !== 'undefined' && window.location?.origin ? window.location.origin : 'https://sugarista.ir',
  )
  const [pollSeconds, setPollSeconds] = useState(1)
  const [initializedForm, setInitializedForm] = useState(false)

  const loadInfo = useCallback(async () => {
    setLoading(true)
    setError('')
    try {
      const data = await apiRequest('/admin/print-agent/info', { token: session?.token })
      setInfo(data)
      if (!initializedForm && data) {
        if (data.defaultPrinterName) setPrinterName(data.defaultPrinterName)
        if (data.defaultServerUrl) {
          const fallbackOrigin =
            typeof window !== 'undefined' && window.location?.origin ? window.location.origin : ''
          const resolved =
            data.defaultServerUrl.includes('localhost') && fallbackOrigin && !fallbackOrigin.includes('localhost')
              ? fallbackOrigin
              : data.defaultServerUrl
          setServerUrl(resolved)
        }
        if (data.defaultPollSeconds) setPollSeconds(data.defaultPollSeconds)
        setInitializedForm(true)
      }
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setLoading(false)
    }
  }, [apiRequest, getReadableError, initializedForm, session?.token])

  useEffect(() => {
    loadInfo()
  }, [loadInfo])

  async function handleDownload(event) {
    event.preventDefault()
    if (!canDownload || downloading) return
    setDownloading(true)
    setError('')
    setSuccess('')

    try {
      const response = await fetch(`${API_BASE_URL}/admin/print-agent/download-bundle`, {
        method: 'POST',
        credentials: DEFAULT_CREDENTIALS,
        headers: {
          'Content-Type': 'application/json',
          ...buildAuthHeaders(session?.token),
        },
        body: JSON.stringify({
          printerName: printerName.trim() || 'GA-E200I',
          serverUrl: serverUrl.trim(),
          pollSeconds: Number(pollSeconds) || 1,
        }),
      })

      if (!response.ok) {
        const text = await response.text()
        let msg = 'دانلود بستهٔ ایجنت چاپگر ناموفق بود.'
        try {
          const parsed = JSON.parse(text)
          if (parsed?.message) msg = parsed.message
        } catch {
          if (text) msg = text
        }
        throw new Error(msg)
      }

      const blob = await response.blob()
      const objectUrl = window.URL.createObjectURL(blob)
      const link = document.createElement('a')
      link.href = objectUrl
      link.download = 'Sugarista-PrintAgent-macOS.zip'
      document.body.appendChild(link)
      link.click()
      link.remove()
      window.URL.revokeObjectURL(objectUrl)

      setSuccess(
        'بستهٔ آمادهٔ «Sugarista-PrintAgent-macOS.zip» دانلود شد. اکنون فایل را باز کرده و روی 1-Install-and-Start-Printer.command راست‌کلیک → Open بزنید.',
      )
    } catch (err) {
      setError(getReadableError(err))
    } finally {
      setDownloading(false)
    }
  }

  const isOnline = Boolean(info?.agentOnline)

  return (
    <section id="settings-print-agent" className="panel settings-section pa-panel">
      <div className="panel-head pa-head">
        <div className="settings-section-head">
          <span className="settings-section-badge" aria-hidden="true">
            🖨
          </span>
          <div>
            <h2>
              چاپگر حرارتی و ایجنت چاپ مستقیم (macOS)
              <span className={`settings-pill ${isOnline ? 'is-on' : 'is-off'}`}>
                {loading && !info ? 'در حال بررسی…' : isOnline ? 'متصل و آماده' : 'آفلاین'}
              </span>
            </h2>
            <p>
              بستهٔ آمادهٔ نصب چاپگر را با تنظیمات از پیش پرشده دانلود کنید تا روی هر مک جدیدی بدون دستور ترمینال و در کمتر از یک دقیقه فعال شود.
            </p>
          </div>
        </div>
        <button
          type="button"
          className="ghost-button pa-refresh-btn"
          onClick={loadInfo}
          disabled={loading}
          title="بروزرسانی وضعیت زنده چاپگر"
        >
          {loading ? 'در حال بررسی…' : '↻ بررسی وضعیت'}
        </button>
      </div>

      {/* Live status summary strip */}
      <div className="pa-status-strip">
        <div className="pa-stat">
          <span className="pa-stat-label">وضعیت ایجنت کافه</span>
          <strong className={isOnline ? 'pa-text-ok' : 'pa-text-muted'}>
            {isOnline ? `آنلاین (${info?.activePrinterName || printerName})` : 'متصل نیست'}
          </strong>
        </div>
        <div className="pa-stat">
          <span className="pa-stat-label">آخرین ارتباط</span>
          <strong>{info?.lastSeenAt ? formatDateTime(info.lastSeenAt) : '—'}</strong>
        </div>
        <div className="pa-stat">
          <span className="pa-stat-label">صف چاپ در انتظار</span>
          <strong>{toPersianNumber(info?.pendingCount ?? 0)} فیش</strong>
        </div>
        <div className="pa-stat">
          <span className="pa-stat-label">فیش‌های ناموفق</span>
          <strong className={(info?.failedCount ?? 0) > 0 ? 'pa-text-warn' : ''}>
            {toPersianNumber(info?.failedCount ?? 0)} مورد
          </strong>
        </div>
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
      {info && !info.apiKeyConfigured ? (
        <p className="feedback feedback-error" role="status">
          کلید اتصال ایجنت (`PRINT_AGENT_KEY`) روی سرور تنظیم نشده است. پس از تنظیم متغیر محیطی سرور، دانلود بسته فعال می‌شود.
        </p>
      ) : null}

      {/* Config + Download CTA */}
      <form className="pa-config-card" onSubmit={handleDownload}>
        <div className="pa-form-grid">
          <label className="pa-field">
            <span>نام چاپگر در مک (CUPS)</span>
            <input
              type="text"
              className="ltr-input"
              data-latin-digits="true"
              value={printerName}
              onChange={(e) => setPrinterName(e.target.value)}
              placeholder="GA-E200I"
              maxLength={80}
              disabled={!canDownload || downloading}
            />
            <small>اگر نام چاپگر روی مک متفاوت باشد، نصاب خودکار لیست چاپگرها را نشان می‌دهد تا انتخاب کنید.</small>
          </label>

          <label className="pa-field">
            <span>آدرس سرور شوگریستا</span>
            <input
              type="url"
              className="ltr-input"
              data-latin-digits="true"
              value={serverUrl}
              onChange={(e) => setServerUrl(e.target.value)}
              placeholder="https://sugarista.ir"
              required
              disabled={!canDownload || downloading}
            />
            <small>آدرسی که ایجنت برای دریافت خودکار فیش‌های POS به آن وصل می‌شود.</small>
          </label>

          <label className="pa-field pa-field-narrow">
            <span>سرعت بررسی صف (ثانیه)</span>
            <select
              value={pollSeconds}
              onChange={(e) => setPollSeconds(Number(e.target.value))}
              disabled={!canDownload || downloading}
            >
              <option value={1}>هر ۱ ثانیه (پیشنهادی — فوری)</option>
              <option value={2}>هر ۲ ثانیه</option>
              <option value={3}>هر ۳ ثانیه</option>
              <option value={5}>هر ۵ ثانیه</option>
            </select>
            <small>هرچه کمتر باشد فیش سریع‌تر چاپ می‌شود.</small>
          </label>
        </div>

        <div className="pa-download-row">
          <div className="pa-security-note">
            <strong>🔐 تنظیمات خودکار و امن:</strong> کلید اتصال سرور، فونت فارسی وزیرمتن و فایل‌های دابل‌کلیکی macOS به‌صورت خودکار داخل زیپ قرار می‌گیرند. این فایل را فقط روی مک متصل به چاپگر کافه نگه دارید.
          </div>

          {canDownload ? (
            <button
              type="submit"
              className="primary-button pa-download-btn"
              disabled={downloading || (info && (!info.apiKeyConfigured || !info.bundleAvailable))}
            >
              {downloading ? 'در حال ساخت بستهٔ آماده…' : '📦 دانلود بستهٔ آمادهٔ ایجنت چاپگر (macOS)'}
            </button>
          ) : (
            <span className="pa-permission-note">
              برای دانلود بستهٔ حاوی کلید اتصال، دسترسی «ویرایش تنظیمات سایت» لازم است.
            </span>
          )}
        </div>
      </form>

      {/* Step-by-step Persian guide */}
      <div className="pa-guide">
        <div className="pa-guide-head">
          <h3>راهنمای نصب روی مک جدید (بدون نیاز به کدنویسی)</h3>
          <span>فقط یک‌بار روی لپ‌تاپ متصل به چاپگر انجام می‌شود</span>
        </div>

        <ol className="pa-steps">
          <li className="pa-step">
            <span className="pa-step-num">۱</span>
            <div>
              <strong>بسته را دانلود و باز کنید</strong>
              <p>
                روی فایل دانلودشده <code dir="ltr">Sugarista-PrintAgent-macOS.zip</code> دابل‌کلیک کنید تا پوشه{' '}
                <code dir="ltr">Sugarista-PrintAgent</code> باز شود. پوشه را در جای ثابتی (مثل <code dir="ltr">Desktop</code> یا{' '}
                <code dir="ltr">Applications</code>) بگذارید و بعداً پاک نکنید.
              </p>
            </div>
          </li>

          <li className="pa-step">
            <span className="pa-step-num">۲</span>
            <div>
              <strong>چاپگر حرارتی را با کابل USB وصل کنید</strong>
              <p>
                مطمئن شوید چاپگر در <strong>System Settings → Printers &amp; Scanners</strong> اضافه شده و روشن است.
              </p>
            </div>
          </li>

          <li className="pa-step">
            <span className="pa-step-num">۳</span>
            <div>
              <strong>روی فایل نصب راست‌کلیک → Open بزنید</strong>
              <p>
                داخل پوشه، روی فایل <code dir="ltr">1-Install-and-Start-Printer.command</code>{' '}
                <strong>راست‌کلیک کرده و Open (باز کردن)</strong> را بزنید (فقط بار اول به دلیل امنیت macOS). حدود ۱۵ تا ۲۰ ثانیه صبر کنید تا پیام سبز{' '}
                <strong>«ایجنت چاپگر با موفقیت نصب و فعال شد»</strong> نمایش داده شود.
              </p>
            </div>
          </li>

          <li className="pa-step">
            <span className="pa-step-num">۴</span>
            <div>
              <strong>تمام! چاپ مستقیم از همه دستگاه‌ها فعال است</strong>
              <p>
                بالای همین کارت وضعیت به <strong>«متصل و آماده»</strong> تغییر می‌کند. از این لحظه به بعد حتی پس از ری‌استارت کردن مک، سرویس خودکار بالا می‌آید و از هر لپ‌تاپ، تبلت یا موبایلی در POS مستقیم چاپ انجام می‌شود.
              </p>
            </div>
          </li>
        </ol>

        <details className="pa-troubleshoot">
          <summary>نکات کمکی و عیب‌یابی سریع (کلیک کنید)</summary>
          <div className="pa-troubleshoot-body">
            <ul>
              <li>
                <strong>اگر macOS اجازه باز کردن فایل را نداد (Unidentified Developer):</strong> به جای دابل‌کلیک، روی{' '}
                <code dir="ltr">1-Install-and-Start-Printer.command</code> <strong>راست‌کلیک → Open</strong> بزنید؛ یا از{' '}
                <strong>System Settings → Privacy &amp; Security</strong> دکمه <strong>Open Anyway</strong> را کلیک کنید.
              </li>
              <li>
                <strong>اگر روی مک جدید Node.js نصب نباشد:</strong> نصاب به‌صورت خودکار با Homebrew آن را نصب می‌کند؛ اگر Homebrew هم نبود، یک‌بار نسخه LTS را از{' '}
                <code dir="ltr">nodejs.org</code> نصب کنید و دوباره فایل نصب را باز کنید.
              </li>
              <li>
                <strong>بررسی وضعیت یا دیدن لاگ‌ها در آینده:</strong> روی{' '}
                <code dir="ltr">2-Check-Printer-Status.command</code> دابل‌کلیک کنید.
              </li>
              <li>
                <strong>توقف یا حذف کامل سرویس از مک:</strong> روی{' '}
                <code dir="ltr">3-Stop-and-Uninstall.command</code> دابل‌کلیک کنید.
              </li>
            </ul>
          </div>
        </details>
      </div>
    </section>
  )
}
