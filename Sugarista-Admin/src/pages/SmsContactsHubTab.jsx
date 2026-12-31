import { useCallback, useEffect, useState } from 'react'
import { apiRequest, getReadableError } from '../utils/adminApi'
import { useAdmin } from '../context/AdminContext'
import { hasPermission, PERMISSIONS } from '../utils/adminPermissions'
import { SmsContactsPage } from './SmsContactsPage'
import { SmsContactGroupsPage } from './SmsContactGroupsPage'
import { formatSmsDateTime, toPersian, toPersianNumberString } from '../utils/smsHelpers'
import './sms.css'

function SmsOptOutsPanel() {
  const { session } = useAdmin()
  const [rows, setRows] = useState({ items: [], total: 0 })
  const [mobile, setMobile] = useState('')
  const [reason, setReason] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [flash, setFlash] = useState('')

  const load = useCallback(async () => {
    setError('')
    try {
      const data = await apiRequest('/admin/sms/opt-outs?page=1&pageSize=100', { token: session.token })
      setRows({ items: data?.items ?? [], total: data?.total ?? 0 })
    } catch (requestError) {
      setError(getReadableError(requestError))
    }
  }, [session.token])

  useEffect(() => {
    if (session?.token) load()
  }, [session?.token, load])

  const add = async (event) => {
    event.preventDefault()
    if (!mobile.trim()) return
    setBusy(true)
    setError('')
    setFlash('')
    try {
      await apiRequest('/admin/sms/opt-outs', {
        method: 'POST',
        token: session.token,
        body: { mobile: mobile.trim(), reason: reason.trim() || null },
      })
      setMobile('')
      setReason('')
      setFlash('شماره به لیست لغو اشتراک (عدم دریافت پیامک) اضافه شد.')
      await load()
    } catch (requestError) {
      setError(getReadableError(requestError))
    } finally {
      setBusy(false)
      setTimeout(() => setFlash(''), 5000)
    }
  }

  const remove = async (id) => {
    setBusy(true)
    setError('')
    try {
      await apiRequest(`/admin/sms/opt-outs/${id}`, { method: 'DELETE', token: session.token })
      await load()
    } catch (requestError) {
      setError(getReadableError(requestError))
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className="sms-page" dir="rtl">
      {error ? <div className="sms-error">{error}</div> : null}
      {flash ? <div className="sms-flash">{flash}</div> : null}

      <div className="sms-card">
        <h2>افزودن شماره به لیست لغو اشتراک (Opt-Out)</h2>
        <p style={{ margin: '0 0 12px', fontSize: 13, color: 'var(--muted)' }}>
          شماره‌های این لیست پیامک‌های تبلیغاتی، گروهی و خودکار دریافت نمی‌کنند (کد ورود OTP همچنان ارسال می‌شود).
        </p>
        <form className="sms-row" onSubmit={add}>
          <input
            dir="ltr"
            placeholder="09123456789"
            value={mobile}
            onChange={(e) => setMobile(e.target.value)}
            required
          />
          <input
            placeholder="دلیل (اختیاری — مثلاً درخواست مشتری)"
            value={reason}
            onChange={(e) => setReason(e.target.value)}
          />
          <button type="submit" className="sms-btn" style={{ flex: 'initial' }} disabled={busy}>
            افزودن به لیست
          </button>
        </form>
      </div>

      <div className="sms-card">
        <div className="sms-table-meta">
          <strong>شماره‌های لغو اشتراک‌شده ({toPersian(rows.total)})</strong>
        </div>
        <div className="sms-table-scroll">
          <table className="sms-table">
            <thead>
              <tr>
                <th>شماره موبایل</th>
                <th>دلیل</th>
                <th>تاریخ ثبت</th>
                <th>عملیات</th>
              </tr>
            </thead>
            <tbody>
              {rows.items.map((item) => (
                <tr key={item.id}>
                  <td dir="ltr" className="sms-mono">{toPersianNumberString(item.displayMobile ?? item.mobile)}</td>
                  <td>{item.reason || '—'}</td>
                  <td>{formatSmsDateTime(item.createdAt)}</td>
                  <td>
                    <button
                      type="button"
                      className="sms-inline-btn sms-inline-btn--danger"
                      disabled={busy}
                      onClick={() => remove(item.id)}
                    >
                      حذف از لیست
                    </button>
                  </td>
                </tr>
              ))}
              {!rows.items.length ? (
                <tr>
                  <td colSpan={4} style={{ textAlign: 'center', color: 'var(--muted)' }}>
                    هیچ شماره‌ای در لیست لغو اشتراک ثبت نشده است.
                  </td>
                </tr>
              ) : null}
            </tbody>
          </table>
        </div>
      </div>
    </div>
  )
}

export function SmsContactsHubTab({ initialSubTab = 'contacts' }) {
  const { session } = useAdmin()
  const canContacts = hasPermission(session, PERMISSIONS['sms-contacts'].view)
  const canGroups = hasPermission(session, PERMISSIONS['sms-groups'].view)

  const [subTab, setSubTab] = useState(() => {
    if (initialSubTab === 'groups' && canGroups) return 'groups'
    if (canContacts) return 'contacts'
    if (canGroups) return 'groups'
    return 'contacts'
  })

  useEffect(() => {
    if (initialSubTab === 'groups' && canGroups) setSubTab('groups')
    else if (initialSubTab === 'contacts' && canContacts) setSubTab('contacts')
  }, [initialSubTab, canContacts, canGroups])

  return (
    <div className="sms-subtab-shell">
      <div className="sms-subtabs" role="tablist">
        {canContacts ? (
          <button
            type="button"
            role="tab"
            aria-selected={subTab === 'contacts'}
            className={`sms-subtab-btn ${subTab === 'contacts' ? 'is-active' : ''}`}
            onClick={() => setSubTab('contacts')}
          >
            دفترچه مخاطبین
          </button>
        ) : null}
        {canGroups ? (
          <button
            type="button"
            role="tab"
            aria-selected={subTab === 'groups'}
            className={`sms-subtab-btn ${subTab === 'groups' ? 'is-active' : ''}`}
            onClick={() => setSubTab('groups')}
          >
            گروه‌های مخاطبین
          </button>
        ) : null}
        {canContacts ? (
          <button
            type="button"
            role="tab"
            aria-selected={subTab === 'optouts'}
            className={`sms-subtab-btn ${subTab === 'optouts' ? 'is-active' : ''}`}
            onClick={() => setSubTab('optouts')}
          >
            لیست لغو اشتراک (Opt-Out)
          </button>
        ) : null}
      </div>

      {subTab === 'contacts' && canContacts ? <SmsContactsPage /> : null}
      {subTab === 'groups' && canGroups ? <SmsContactGroupsPage /> : null}
      {subTab === 'optouts' && canContacts ? <SmsOptOutsPanel /> : null}
    </div>
  )
}
