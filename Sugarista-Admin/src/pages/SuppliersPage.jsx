import { useCallback, useEffect, useState } from 'react'
import { useAdmin } from '../context/AdminContext'
import { SupplierProposalsPanel } from '../components/SupplierProposalsPanel.jsx'
import { hasAnyPermission, PERMISSIONS } from '../utils/adminPermissions'

const emptySupplierForm = {
  id: '',
  persianName: '',
  phoneNumbers: [''],
  contactName: '',
  notes: '',
  displayOrder: 0,
  isActive: true,
}

const MAX_PHONE_NUMBERS = 10

// Edit form always keeps at least one (possibly empty) phone input row.
const phonesForEdit = (supplier) => {
  const list = supplier.phoneNumbers?.length
    ? supplier.phoneNumbers
    : (supplier.phoneNumber ? [supplier.phoneNumber] : [])
  return list.length ? list.slice(0, MAX_PHONE_NUMBERS) : ['']
}

export function SuppliersPage() {
  const { session, apiRequest, getReadableError, saving, setSaving, setMessage, setError } = useAdmin()
  const canCreate = hasAnyPermission(session, [PERMISSIONS.suppliers.create, PERMISSIONS.ingredients.create])
  const canUpdate = hasAnyPermission(session, [PERMISSIONS.suppliers.update, PERMISSIONS.ingredients.update])
  const canDelete = hasAnyPermission(session, [PERMISSIONS.suppliers.delete, PERMISSIONS.ingredients.delete])

  const [supplierForm, setSupplierForm] = useState(emptySupplierForm)
  const [suppliers, setSuppliers] = useState([])
  const [loading, setLoading] = useState(true)
  const [includeInactive, setIncludeInactive] = useState(true)
  const [activeTab, setActiveTab] = useState('active')
  const [newProposalsCount, setNewProposalsCount] = useState(0)

  const setPhoneRow = (index, value) => {
    setSupplierForm((currentForm) => ({
      ...currentForm,
      phoneNumbers: currentForm.phoneNumbers.map((phone, phoneIndex) =>
        phoneIndex === index ? value : phone),
    }))
  }

  const addPhoneRow = () => {
    setSupplierForm((currentForm) => ({
      ...currentForm,
      phoneNumbers: [...currentForm.phoneNumbers, ''],
    }))
  }

  const removePhoneRow = (index) => {
    setSupplierForm((currentForm) => ({
      ...currentForm,
      phoneNumbers: currentForm.phoneNumbers.filter((_, phoneIndex) => phoneIndex !== index),
    }))
  }

  const loadSuppliers = useCallback(async () => {
    if (!session?.token) return
    setLoading(true)
    try {
      const data = await apiRequest(`/admin/suppliers?includeInactive=${includeInactive}`, { token: session.token })
      setSuppliers(Array.isArray(data) ? data : [])
    } catch (requestError) {
      setError(getReadableError(requestError))
    } finally {
      setLoading(false)
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [session?.token, includeInactive])

  useEffect(() => {
    loadSuppliers()
  }, [loadSuppliers])

  useEffect(() => {
    if (!session?.token) return
    apiRequest('/admin/supplier-proposals?pageSize=1', { token: session.token })
      .then((res) => setNewProposalsCount(res?.counts?.New ?? 0))
      .catch(() => {})
  }, [session?.token, apiRequest])

  const handleDelete = async (supplier) => {
    if (!canDelete) {
      setError('برای حذف تامین‌کننده به دسترسی حذف تامین‌کنندگان نیاز دارید.')
      return
    }
    if (!window.confirm(`حذف تامین‌کننده «${supplier.persianName}»؟\nارتباطش با اقلام حذف می‌شود اما خریدهای ثبت‌شده حفظ می‌شوند.`)) {
      return
    }

    setSaving(true)
    setError('')
    setMessage('')
    try {
      await apiRequest(`/admin/suppliers/${supplier.id}`, { method: 'DELETE', token: session.token })
      setMessage('تامین‌کننده حذف شد.')
      loadSuppliers()
    } catch (requestError) {
      setError(getReadableError(requestError))
    } finally {
      setSaving(false)
    }
  }

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: '0.9rem' }}>
      <div
        style={{
          display: 'inline-flex',
          gap: '0.25rem',
          padding: '0.25rem',
          borderRadius: '11px',
          background: 'var(--surface-soft, rgba(0,0,0,0.035))',
          border: '1px solid var(--border, rgba(0,0,0,0.08))',
          alignSelf: 'flex-start',
        }}
      >
        <button
          type="button"
          onClick={() => setActiveTab('active')}
          style={{
            border: 'none',
            borderRadius: '8px',
            padding: '0.42rem 0.9rem',
            fontSize: '0.82rem',
            fontWeight: 600,
            cursor: 'pointer',
            background: activeTab === 'active' ? 'var(--surface, #fff)' : 'transparent',
            color: 'var(--heading, #18181b)',
            boxShadow: activeTab === 'active' ? '0 1px 3px rgba(0,0,0,0.06)' : 'none',
          }}
        >
          تأمین‌کنندگان فعال ({suppliers.length})
        </button>
        <button
          type="button"
          onClick={() => setActiveTab('proposals')}
          style={{
            border: 'none',
            borderRadius: '8px',
            padding: '0.42rem 0.9rem',
            fontSize: '0.82rem',
            fontWeight: 600,
            cursor: 'pointer',
            display: 'inline-flex',
            alignItems: 'center',
            gap: '0.4rem',
            background: activeTab === 'proposals' ? 'var(--surface, #fff)' : 'transparent',
            color: 'var(--heading, #18181b)',
            boxShadow: activeTab === 'proposals' ? '0 1px 3px rgba(0,0,0,0.06)' : 'none',
          }}
        >
          <span>بانک تأمین‌کنندگان جدید (پیشنهادها)</span>
          {newProposalsCount > 0 ? (
            <span
              style={{
                background: '#2563eb',
                color: '#fff',
                borderRadius: '999px',
                fontSize: '0.7rem',
                padding: '0.05rem 0.45rem',
              }}
            >
              {newProposalsCount}
            </span>
          ) : null}
        </button>
      </div>

      {activeTab === 'proposals' ? (
        <SupplierProposalsPanel
          session={session}
          apiRequest={apiRequest}
          getReadableError={getReadableError}
          onConvertedSupplier={loadSuppliers}
          onNewCountChange={setNewProposalsCount}
        />
      ) : (
        <section className="two-column-layout">
      <form
        className="panel form-panel"
        onSubmit={async (event) => {
          event.preventDefault()
          if (supplierForm.id ? !canUpdate : !canCreate) {
            setError('برای ذخیرهٔ تامین‌کننده دسترسی کافی ندارید.')
            return
          }
          setSaving(true)
          setError('')
          setMessage('')

          try {
            const path = supplierForm.id ? `/admin/suppliers/${supplierForm.id}` : '/admin/suppliers'
            const phoneNumbers = supplierForm.phoneNumbers
              .map((phone) => phone.trim())
              .filter(Boolean)
            await apiRequest(path, {
              method: supplierForm.id ? 'PUT' : 'POST',
              token: session.token,
              body: {
                persianName: supplierForm.persianName,
                phoneNumber: phoneNumbers[0] ?? '',
                phoneNumbers,
                contactName: supplierForm.contactName,
                notes: supplierForm.notes,
                displayOrder: Number(supplierForm.displayOrder) || 0,
                isActive: supplierForm.isActive,
              },
            })

            setSupplierForm({ ...emptySupplierForm })
            setMessage(supplierForm.id ? 'تامین‌کننده به‌روزرسانی شد.' : 'تامین‌کننده ذخیره شد.')
            loadSuppliers()
          } catch (requestError) {
            setError(getReadableError(requestError))
          } finally {
            setSaving(false)
          }
        }}
      >
        <div className="panel-head">
          <div>
            <h3>{supplierForm.id ? 'ویرایش تامین‌کننده' : 'تامین‌کننده جدید'}</h3>
            <p>تامین‌کنندگان مواد اولیه و بسته‌بندی را ثبت کنید تا در فرم فاکتور ورود سریع انتخاب شوند.</p>
          </div>
          <button type="button" className="ghost-button" onClick={() => setSupplierForm({ ...emptySupplierForm })}>
            پاک کردن فرم
          </button>
        </div>

        <div className="field-grid">
          <label>
            <span>نام شرکت / تامین‌کننده</span>
            <input
              required
              maxLength={200}
              value={supplierForm.persianName}
              onChange={(event) =>
                setSupplierForm((currentForm) => ({ ...currentForm, persianName: event.target.value }))
              }
            />
          </label>
          <label>
            <span>نام فرد رابط (اختیاری)</span>
            <input
              value={supplierForm.contactName}
              onChange={(event) =>
                setSupplierForm((currentForm) => ({ ...currentForm, contactName: event.target.value }))
              }
            />
          </label>
        </div>

        <div className="field-grid">
          <div>
            <span className="phone-rows-label">شماره‌های تماس (اختیاری — اولین شماره، شماره اصلی است)</span>
            <div className="phone-rows">
              {supplierForm.phoneNumbers.map((phone, index) => (
                <div key={index} className="phone-row">
                  <input
                    className="ltr-input"
                    maxLength={40}
                    inputMode="tel"
                    placeholder={index === 0 ? 'شماره اصلی، مثلاً ۰۹۱۲۱۲۳۴۵۶۷' : 'شماره تماس دیگر'}
                    value={phone}
                    onChange={(event) => setPhoneRow(index, event.target.value)}
                  />
                  {supplierForm.phoneNumbers.length > 1 ? (
                    <button
                      type="button"
                      className="phone-row-remove"
                      title="حذف این شماره"
                      onClick={() => removePhoneRow(index)}
                    >
                      −
                    </button>
                  ) : null}
                </div>
              ))}
              {supplierForm.phoneNumbers.length < MAX_PHONE_NUMBERS ? (
                <button
                  type="button"
                  className="phone-row-add"
                  title="افزودن شماره تماس دیگر"
                  onClick={addPhoneRow}
                >
                  + افزودن شماره
                </button>
              ) : null}
            </div>
          </div>
          <label>
            <span>ترتیب نمایش</span>
            <input
              className="ltr-input"
              type="number"
              min="0"
              value={supplierForm.displayOrder}
              onChange={(event) =>
                setSupplierForm((currentForm) => ({ ...currentForm, displayOrder: event.target.value }))
              }
            />
          </label>
        </div>

        <label>
          <span>یادداشت (اختیاری)</span>
          <input
            value={supplierForm.notes}
            onChange={(event) =>
              setSupplierForm((currentForm) => ({ ...currentForm, notes: event.target.value }))
            }
          />
        </label>

        <label className="checkbox-row">
          <input
            type="checkbox"
            checked={supplierForm.isActive}
            onChange={(event) =>
              setSupplierForm((currentForm) => ({ ...currentForm, isActive: event.target.checked }))
            }
          />
          <span>فعال (در فرم‌های خرید قابل انتخاب)</span>
        </label>

        <button type="submit" disabled={saving}>
          {saving ? 'در حال ذخیره...' : 'ذخیره تامین‌کننده'}
        </button>
      </form>

      <section className="panel list-panel">
        <div className="panel-head">
          <div>
            <h3>تامین‌کنندگان</h3>
            <p>برای افزودن تامین‌کننده به یک ماده، از صفحه‌ی مواد اولیه استفاده کنید.</p>
          </div>
          <label className="checkbox-row purchase-filter-toggle">
            <input
              type="checkbox"
              checked={includeInactive}
              onChange={(event) => setIncludeInactive(event.target.checked)}
            />
            <span>نمایش غیرفعال‌ها</span>
          </label>
        </div>

        {loading ? (
          <p className="feedback">در حال بارگذاری تامین‌کنندگان...</p>
        ) : (
          <table>
            <thead>
              <tr>
                <th>ردیف</th>
                <th>نام</th>
                <th>ترتیب نمایش</th>
                <th>تلفن</th>
                <th>اقلام متصل</th>
                <th>وضعیت</th>
                <th>عملیات</th>
              </tr>
            </thead>
            <tbody>
              {suppliers.map((supplier, index) => (
                <tr key={supplier.id}>
                  <td>{index + 1}</td>
                  <td>
                    <strong>{supplier.persianName}</strong>
                    {supplier.contactName ? <div className="table-subtext">ارتباط: {supplier.contactName}</div> : null}
                    {supplier.notes ? <div className="table-subtext">{supplier.notes}</div> : null}
                  </td>
                  <td>{new Intl.NumberFormat('fa-IR').format(supplier.displayOrder ?? 0)}</td>
                  <td className="ltr-text">
                    {(supplier.phoneNumbers?.length ? supplier.phoneNumbers : (supplier.phoneNumber ? [supplier.phoneNumber] : [])).join(' • ') || '—'}
                  </td>
                  <td>{new Intl.NumberFormat('fa-IR').format(supplier.ingredientCount ?? 0)}</td>
                  <td>{supplier.isActive ? 'فعال' : 'غیرفعال'}</td>
                  <td>
                    <div className="table-actions">
                      {canUpdate ? (
                        <button type="button" className="link-button" onClick={() => setSupplierForm({
                          id: supplier.id,
                          persianName: supplier.persianName,
                          phoneNumbers: phonesForEdit(supplier),
                          contactName: supplier.contactName ?? '',
                          notes: supplier.notes ?? '',
                          displayOrder: supplier.displayOrder ?? 0,
                          isActive: supplier.isActive,
                        })}>
                          ویرایش
                        </button>
                      ) : null}
                      {canDelete ? (
                        <button type="button" className="link-button link-danger" onClick={() => handleDelete(supplier)}>
                          حذف
                        </button>
                      ) : null}
                    </div>
                  </td>
                </tr>
              ))}
              {suppliers.length === 0 ? (
                <tr>
                  <td colSpan={7}>هنوز تامین‌کننده‌ای ثبت نشده است.</td>
                </tr>
              ) : null}
            </tbody>
          </table>
        )}
      </section>
    </section>
      )}
    </div>
  )
}
