import { Fragment, useCallback, useEffect, useMemo, useState } from 'react'
import { useAdmin } from '../context/AdminContext'
import { PERMISSIONS, hasPermission } from '../utils/adminPermissions'
import { ShamsiDatePicker } from '../components/ShamsiDatePicker'
import { gregorianIsoToShamsiLabel } from '../utils/shamsiDate'
import './accounting.css'

const TABS = [
  { id: 'overview', label: 'نمای کلی' },
  { id: 'voucher', label: 'سند حسابداری دستی' },
  { id: 'journal', label: 'دفتر روزنامه' },
  { id: 'closing', label: 'بستن حساب ماه' },
  { id: 'partners', label: 'شرکا' },
  { id: 'reports', label: 'گزارش‌ها' },
  { id: 'profit', label: 'تقسیم سود' },
]

const SOURCE_TYPE_LABELS = {
  Manual: 'سند دستی',
  OrderPayment: 'فروش سفارش',
  InventoryPurchase: 'خرید انبار',
  PartnerCapital: 'آورده سرمایه',
  PartnerWithdrawal: 'برداشت شریک',
  ProfitDistribution: 'تقسیم سود',
  OperatingExpense: 'هزینه جاری',
  AffiliateCommission: 'پورسانت معرف',
  AffiliatePayout: 'تسویه معرف',
  InventoryWaste: 'ضایعات (Waste)',
  WalletTopUp: 'شارژ کیف پول',
  SubscriptionSale: 'فروش اشتراک',
  SubscriptionRefund: 'لغو اشتراک',
  Reversal: 'سند معکوس (اصلاحی)',
  PeriodClosing: 'سند اختتامیه دوره',
}

const VOUCHER_PRESETS = [
  { label: 'هزینه کافه از صندوق', debitCode: '5100', creditCode: '1010', desc: 'پرداخت نقدی هزینه جاری کافه' },
  { label: 'هزینه کافه از کارت‌خوان', debitCode: '5100', creditCode: '1020', desc: 'پرداخت هزینه جاری کافه از حساب کارت‌خوان' },
  { label: 'انتقال کارت‌خوان به صندوق', debitCode: '1010', creditCode: '1020', desc: 'برداشت نقدی از کارت‌خوان و واریز به صندوق' },
  { label: 'پرداخت بدهی تأمین‌کننده', debitCode: '2010', creditCode: '1010', desc: 'تسویه فاکتور تأمین‌کننده از صندوق' },
  { label: 'ثبت هزینه نسیه', debitCode: '5100', creditCode: '2010', desc: 'ثبت هزینه پرداخت‌نشده در حساب‌های پرداختنی' },
]

function emptyVoucherLine() {
  return { accountId: '', debit: '', credit: '', description: '' }
}

function MiniPager({ total, page, pageSize, onPageChange }) {
  const totalPages = Math.max(1, Math.ceil(total / pageSize))
  if (total <= pageSize) return null
  const safePage = Math.min(Math.max(1, page), totalPages)
  const start = (safePage - 1) * pageSize + 1
  const end = Math.min(total, safePage * pageSize)
  return (
    <div className="acct-pager" role="navigation" aria-label="صفحه‌بندی جدول">
      <span className="acct-pager-info">
        نمایش {start.toLocaleString('fa-IR')} تا {end.toLocaleString('fa-IR')} از {total.toLocaleString('fa-IR')} رکورد
      </span>
      <div className="acct-pager-controls">
        <button
          type="button"
          className="ghost-button"
          disabled={safePage <= 1}
          onClick={() => onPageChange(safePage - 1)}
        >
          قبلی
        </button>
        <span className="acct-pager-page">
          صفحه {safePage.toLocaleString('fa-IR')} از {totalPages.toLocaleString('fa-IR')}
        </span>
        <button
          type="button"
          className="ghost-button"
          disabled={safePage >= totalPages}
          onClick={() => onPageChange(safePage + 1)}
        >
          بعدی
        </button>
      </div>
    </div>
  )
}

function formatMoney(value) {
  const amount = Number(value ?? 0)
  return `${amount.toLocaleString('fa-IR')} تومان`
}

function todayIso() {
  return new Date().toISOString().slice(0, 10)
}

function monthStartIso() {
  const date = new Date()
  date.setDate(1)
  return date.toISOString().slice(0, 10)
}

export function AccountingPage() {
  const { session, apiRequest, getReadableError, saving, setSaving, setMessage, setError } = useAdmin()
  const [activeTab, setActiveTab] = useState('overview')
  const [loading, setLoading] = useState(false)
  const [localError, setLocalError] = useState('')

  const [fromDate, setFromDate] = useState(monthStartIso())
  const [toDate, setToDate] = useState(todayIso())
  const [asOfDate, setAsOfDate] = useState(todayIso())

  const [overview, setOverview] = useState(null)
  const [partners, setPartners] = useState([])
  const [journal, setJournal] = useState([])
  const [trialBalance, setTrialBalance] = useState(null)
  const [incomeStatement, setIncomeStatement] = useState(null)
  const [balanceSheet, setBalanceSheet] = useState(null)
  const [profitDraft, setProfitDraft] = useState(null)

  const [partnerForm, setPartnerForm] = useState({
    id: null,
    name: '',
    ownershipPercentage: '',
    email: '',
    phone: '',
    notes: '',
    isActive: true,
  })

  const [capitalForm, setCapitalForm] = useState({
    partnerId: '',
    type: 'Contribution',
    amount: '',
    transactionDate: todayIso(),
    description: '',
  })

  const [expenseForm, setExpenseForm] = useState({
    entryDate: todayIso(),
    amount: '',
    description: '',
    paidFromCash: true,
  })

  const [accounts, setAccounts] = useState([])
  const [selectedLedgerAccountId, setSelectedLedgerAccountId] = useState('')
  const [accountLedger, setAccountLedger] = useState(null)
  const [closedPeriods, setClosedPeriods] = useState([])
  const [voucherForm, setVoucherForm] = useState({
    entryDate: todayIso(),
    description: '',
    lines: [emptyVoucherLine(), emptyVoucherLine()],
  })
  const [closingForm, setClosingForm] = useState({
    periodStart: monthStartIso(),
    periodEnd: todayIso(),
    description: '',
  })

  // Pagination & filtering state for clean minimal tables
  const [journalSearch, setJournalSearch] = useState('')
  const [journalSourceFilter, setJournalSourceFilter] = useState('ALL')
  const [journalPage, setJournalPage] = useState(1)
  const [expandedJournalIds, setExpandedJournalIds] = useState({})
  const [ledgerPage, setLedgerPage] = useState(1)
  const [closingPage, setClosingPage] = useState(1)
  const [partnersPage, setPartnersPage] = useState(1)
  const JOURNAL_PAGE_SIZE = 15
  const LEDGER_PAGE_SIZE = 15
  const SIMPLE_PAGE_SIZE = 10

  const canCreate = hasPermission(session, PERMISSIONS.accounting?.create)
  const canUpdate = hasPermission(session, PERMISSIONS.accounting?.update)

  const authRequest = useCallback(
    (path, options = {}) => apiRequest(path, { ...options, token: session?.token }),
    [apiRequest, session?.token],
  )

  const loadOverview = useCallback(async () => {
    const data = await authRequest(`/admin/accounting/overview?fromDate=${fromDate}&toDate=${toDate}`)
    setOverview(data)
  }, [authRequest, fromDate, toDate])

  const loadPartners = useCallback(async () => {
    const data = await authRequest('/admin/accounting/partners')
    setPartners(data ?? [])
  }, [authRequest])

  const loadJournal = useCallback(async () => {
    const data = await authRequest(`/admin/accounting/journal?fromDate=${fromDate}&toDate=${toDate}&limit=500`)
    setJournal(data ?? [])
    setJournalPage(1)
  }, [authRequest, fromDate, toDate])

  const loadAccounts = useCallback(async () => {
    const data = await authRequest(`/admin/accounting/accounts?asOfDate=${asOfDate}`)
    setAccounts(data ?? [])
  }, [authRequest, asOfDate])

  const loadAccountLedger = useCallback(async (accountId) => {
    if (!accountId) {
      setAccountLedger(null)
      return
    }
    const data = await authRequest(`/admin/accounting/accounts/${accountId}/ledger?fromDate=${fromDate}&toDate=${toDate}`)
    setAccountLedger(data)
  }, [authRequest, fromDate, toDate])

  const loadClosedPeriods = useCallback(async () => {
    const data = await authRequest('/admin/accounting/periods')
    setClosedPeriods(data ?? [])
  }, [authRequest])

  const loadReports = useCallback(async () => {
    const [trial, income, balance] = await Promise.all([
      authRequest(`/admin/accounting/reports/trial-balance?asOfDate=${asOfDate}`),
      authRequest(`/admin/accounting/reports/income-statement?fromDate=${fromDate}&toDate=${toDate}`),
      authRequest(`/admin/accounting/reports/balance-sheet?asOfDate=${asOfDate}`),
    ])
    setTrialBalance(trial)
    setIncomeStatement(income)
    setBalanceSheet(balance)
  }, [authRequest, asOfDate, fromDate, toDate])

  const refreshActiveTab = useCallback(async () => {
    setLoading(true)
    setLocalError('')
    try {
      if (activeTab === 'overview') {
        await loadOverview()
      } else if (activeTab === 'voucher') {
        await loadAccounts()
        if (selectedLedgerAccountId) {
          await loadAccountLedger(selectedLedgerAccountId)
        }
      } else if (activeTab === 'closing') {
        await loadClosedPeriods()
      } else if (activeTab === 'partners') {
        await loadPartners()
      } else if (activeTab === 'journal') {
        await loadJournal()
      } else if (activeTab === 'reports') {
        await loadReports()
      } else if (activeTab === 'profit') {
        await loadPartners()
        const draft = await authRequest('/admin/accounting/profit-distribution/draft', {
          method: 'POST',
          body: { periodStart: fromDate, periodEnd: toDate },
        })
        setProfitDraft(draft)
      }
    } catch (error) {
      setLocalError(getReadableError(error))
    } finally {
      setLoading(false)
    }
  }, [activeTab, fromDate, getReadableError, loadAccountLedger, loadAccounts, loadClosedPeriods, loadJournal, loadOverview, loadPartners, loadReports, selectedLedgerAccountId, toDate, authRequest])

  useEffect(() => {
    refreshActiveTab()
  }, [refreshActiveTab])

  const partnerOptions = useMemo(
    () => partners.filter((partner) => partner.isActive),
    [partners],
  )

  const filteredJournal = useMemo(() => {
    const q = journalSearch.trim().toLowerCase()
    return journal.filter((entry) => {
      if (journalSourceFilter !== 'ALL' && entry.sourceType !== journalSourceFilter) {
        return false
      }
      if (!q) return true
      const refMatch = String(entry.referenceNumber ?? '').toLowerCase().includes(q)
      const descMatch = String(entry.description ?? '').toLowerCase().includes(q)
      const lineMatch = (entry.lines ?? []).some(
        (l) =>
          String(l.accountNamePersian ?? '').toLowerCase().includes(q) ||
          String(l.accountCode ?? '').toLowerCase().includes(q),
      )
      return refMatch || descMatch || lineMatch
    })
  }, [journal, journalSearch, journalSourceFilter])

  const pagedJournal = useMemo(() => {
    const start = (journalPage - 1) * JOURNAL_PAGE_SIZE
    return filteredJournal.slice(start, start + JOURNAL_PAGE_SIZE)
  }, [filteredJournal, journalPage])

  const pagedLedgerLines = useMemo(() => {
    const lines = accountLedger?.lines ?? []
    const start = (ledgerPage - 1) * LEDGER_PAGE_SIZE
    return lines.slice(start, start + LEDGER_PAGE_SIZE)
  }, [accountLedger, ledgerPage])

  const pagedClosedPeriods = useMemo(() => {
    const start = (closingPage - 1) * SIMPLE_PAGE_SIZE
    return closedPeriods.slice(start, start + SIMPLE_PAGE_SIZE)
  }, [closedPeriods, closingPage])

  const pagedPartners = useMemo(() => {
    const start = (partnersPage - 1) * SIMPLE_PAGE_SIZE
    return partners.slice(start, start + SIMPLE_PAGE_SIZE)
  }, [partners, partnersPage])

  async function handlePartnerSubmit(event) {
    event.preventDefault()
    if (!canCreate && !canUpdate) {
      return
    }

    setSaving(true)
    setError('')
    try {
      const payload = {
        name: partnerForm.name.trim(),
        ownershipPercentage: Number(partnerForm.ownershipPercentage),
        email: partnerForm.email.trim() || null,
        phone: partnerForm.phone.trim() || null,
        notes: partnerForm.notes.trim() || null,
        isActive: partnerForm.isActive,
      }

      if (partnerForm.id) {
        await authRequest(`/admin/accounting/partners/${partnerForm.id}`, {
          method: 'PUT',
          body: payload,
        })
        setMessage('اطلاعات شریک به‌روزرسانی شد.')
      } else {
        await authRequest('/admin/accounting/partners', {
          method: 'POST',
          body: payload,
        })
        setMessage('شریک جدید ثبت شد.')
      }

      setPartnerForm({
        id: null,
        name: '',
        ownershipPercentage: '',
        email: '',
        phone: '',
        notes: '',
        isActive: true,
      })
      await loadPartners()
      if (activeTab === 'overview') {
        await loadOverview()
      }
    } catch (error) {
      setError(getReadableError(error))
    } finally {
      setSaving(false)
    }
  }

  function editPartner(partner) {
    setPartnerForm({
      id: partner.id,
      name: partner.name,
      ownershipPercentage: String(partner.ownershipPercentage),
      email: partner.email ?? '',
      phone: partner.phone ?? '',
      notes: partner.notes ?? '',
      isActive: partner.isActive,
    })
  }

  async function handleCapitalSubmit(event) {
    event.preventDefault()
    if (!canCreate) {
      return
    }

    setSaving(true)
    setError('')
    try {
      await authRequest('/admin/accounting/partner-capital', {
        method: 'POST',
        body: {
          partnerId: capitalForm.partnerId,
          type: capitalForm.type,
          amount: Number(capitalForm.amount),
          transactionDate: capitalForm.transactionDate,
          description: capitalForm.description.trim() || null,
        },
      })
      setMessage('تراکنش سرمایه ثبت و سند حسابداری صادر شد.')
      setCapitalForm((current) => ({ ...current, amount: '', description: '' }))
      await Promise.all([loadPartners(), loadOverview(), loadJournal()])
    } catch (error) {
      setError(getReadableError(error))
    } finally {
      setSaving(false)
    }
  }

  async function handleExpenseSubmit(event) {
    event.preventDefault()
    if (!canCreate) {
      return
    }

    setSaving(true)
    setError('')
    try {
      await authRequest('/admin/accounting/expenses', {
        method: 'POST',
        body: {
          entryDate: expenseForm.entryDate,
          amount: Number(expenseForm.amount),
          description: expenseForm.description.trim(),
          paidFromCash: expenseForm.paidFromCash,
        },
      })
      setMessage('هزینه جاری ثبت شد.')
      setExpenseForm((current) => ({ ...current, amount: '', description: '' }))
      await Promise.all([loadOverview(), loadJournal(), loadReports()])
    } catch (error) {
      setError(getReadableError(error))
    } finally {
      setSaving(false)
    }
  }

  const voucherTotals = useMemo(() => {
    const debit = voucherForm.lines.reduce((sum, l) => sum + (Number(l.debit) || 0), 0)
    const credit = voucherForm.lines.reduce((sum, l) => sum + (Number(l.credit) || 0), 0)
    const diff = Math.round((debit - credit) * 100) / 100
    return { debit, credit, diff, balanced: debit > 0 && diff === 0 }
  }, [voucherForm.lines])

  function applyVoucherPreset(preset) {
    const debitAcc = accounts.find((a) => a.code === preset.debitCode)
    const creditAcc = accounts.find((a) => a.code === preset.creditCode)
    setVoucherForm((current) => ({
      ...current,
      description: preset.desc,
      lines: [
        { accountId: debitAcc?.id ?? '', debit: current.lines[0]?.debit || '', credit: '', description: preset.desc },
        { accountId: creditAcc?.id ?? '', debit: '', credit: current.lines[0]?.debit || '', description: preset.desc },
      ],
    }))
  }

  function updateVoucherLine(index, patch) {
    setVoucherForm((current) => ({
      ...current,
      lines: current.lines.map((line, i) => (i === index ? { ...line, ...patch } : line)),
    }))
  }

  async function handleVoucherSubmit(event) {
    event.preventDefault()
    if (!canCreate || !voucherTotals.balanced) return

    const lines = voucherForm.lines
      .filter((l) => l.accountId && ((Number(l.debit) || 0) > 0 || (Number(l.credit) || 0) > 0))
      .map((l) => ({
        accountId: l.accountId,
        debit: Number(l.debit) || 0,
        credit: Number(l.credit) || 0,
        description: l.description.trim() || null,
      }))

    if (lines.length < 2) {
      setError('حداقل دو ردیف معتبر (بدهکار و بستانکار) وارد کنید.')
      return
    }

    setSaving(true)
    setError('')
    try {
      await authRequest('/admin/accounting/journal', {
        method: 'POST',
        body: {
          entryDate: voucherForm.entryDate,
          description: voucherForm.description.trim(),
          lines,
        },
      })
      setMessage('سند حسابداری دستی با موفقیت ثبت شد و روی مانده حساب‌ها اعمال گردید.')
      setVoucherForm((current) => ({
        ...current,
        description: '',
        lines: [emptyVoucherLine(), emptyVoucherLine()],
      }))
      await Promise.all([loadAccounts(), loadOverview(), loadJournal()])
      if (selectedLedgerAccountId) {
        await loadAccountLedger(selectedLedgerAccountId)
      }
    } catch (error) {
      setError(getReadableError(error))
    } finally {
      setSaving(false)
    }
  }

  async function handleReverseEntry(entry, label) {
    if (!canUpdate) return
    const reason = window.prompt(`علت صدور سند معکوس برای ${label}:`, 'اصلاح سند')
    if (reason === null) return

    setSaving(true)
    setError('')
    try {
      await authRequest(`/admin/accounting/journal/${entry.id ?? entry.journalEntryId}/reverse`, {
        method: 'POST',
        body: {
          reversalDate: entry.entryDate ?? entry.closingDate ?? todayIso(),
          reason: reason.trim() || null,
        },
      })
      setMessage(`سند معکوس برای ${label} با موفقیت صادر شد.`)
      await Promise.all([loadJournal(), loadOverview(), loadClosedPeriods(), loadAccounts()])
    } catch (error) {
      setError(getReadableError(error))
    } finally {
      setSaving(false)
    }
  }

  async function handleClosePeriodSubmit(event) {
    event.preventDefault()
    if (!canUpdate) return
    const ok = window.confirm(
      `آیا از بستن حساب دوره ${gregorianIsoToShamsiLabel(closingForm.periodStart)} تا ${gregorianIsoToShamsiLabel(closingForm.periodEnd)} مطمئن هستید؟\nپس از بستن دوره، ثبت سند جدید در این بازه قفل می‌شود.`,
    )
    if (!ok) return

    setSaving(true)
    setError('')
    try {
      const res = await authRequest('/admin/accounting/periods/close', {
        method: 'POST',
        body: {
          periodStart: closingForm.periodStart,
          periodEnd: closingForm.periodEnd,
          description: closingForm.description.trim() || null,
        },
      })
      setMessage(
        `دوره بسته شد (سند ${res.referenceNumber}) — سود/زیان خالص منتقل‌شده به سود انباشته: ${formatMoney(res.netProfit)}`,
      )
      setClosingForm((current) => ({ ...current, description: '' }))
      await Promise.all([loadClosedPeriods(), loadOverview(), loadJournal()])
    } catch (error) {
      setError(getReadableError(error))
    } finally {
      setSaving(false)
    }
  }

  async function handleFinalizeProfit() {
    if (!canUpdate || !profitDraft) {
      return
    }

    setSaving(true)
    setError('')
    try {
      await authRequest('/admin/accounting/profit-distribution/finalize', {
        method: 'POST',
        body: {
          periodStart: profitDraft.periodStart,
          periodEnd: profitDraft.periodEnd,
          lines: profitDraft.lines.map((line) => ({
            partnerId: line.partnerId,
            allocatedAmount: line.allocatedAmount,
          })),
        },
      })
      setMessage('تقسیم سود نهایی شد و سند حسابداری ثبت گردید.')
      await Promise.all([loadOverview(), loadPartners(), loadJournal()])
    } catch (error) {
      setError(getReadableError(error))
    } finally {
      setSaving(false)
    }
  }

  return (
    <section className="accounting-shell">
      <header className="panel-head">
        <div>
          <p className="eyebrow">Accounting</p>
          <h2>حسابداری حرفه‌ای</h2>
          <p>ثبت دوطرفه، سرمایه شرکا، گزارش‌های مالی و تقسیم سود — یکپارچه با POS و انبار</p>
        </div>
        <div className="form-panel" style={{ minWidth: 280 }}>
          <label>
            از تاریخ
            <ShamsiDatePicker value={fromDate} onChange={setFromDate} showHint={false} />
          </label>
          <label>
            تا تاریخ
            <ShamsiDatePicker value={toDate} onChange={setToDate} showHint={false} />
          </label>
          <label>
            گزارش تا تاریخ
            <ShamsiDatePicker value={asOfDate} onChange={setAsOfDate} showHint={false} />
          </label>
          <button type="button" onClick={refreshActiveTab} disabled={loading || saving}>
            {loading ? 'در حال بارگذاری…' : 'بروزرسانی'}
          </button>
        </div>
      </header>

      {localError ? <p className="feedback error">{localError}</p> : null}

      <div className="accounting-tabs">
        {TABS.map((tab) => (
          <button
            key={tab.id}
            type="button"
            className={activeTab === tab.id ? 'active' : ''}
            onClick={() => setActiveTab(tab.id)}
          >
            {tab.label}
          </button>
        ))}
      </div>

      {activeTab === 'overview' && overview ? (
        <>
          <div className="accounting-metrics">
            <div className="metric-card">
              <span>موجودی صندوق</span>
              <strong>{formatMoney(overview.cashBalance)}</strong>
            </div>
            <div className="metric-card">
              <span>دریافتنی کارت</span>
              <strong>{formatMoney(overview.cardReceivable)}</strong>
            </div>
            <div className="metric-card">
              <span>بدهی به تأمین‌کنندگان</span>
              <strong>{formatMoney(overview.accountsPayable)}</strong>
            </div>
            <div className="metric-card">
              <span>ارزش موجودی کالا</span>
              <strong>{formatMoney(overview.inventoryValue)}</strong>
            </div>
            <div className="metric-card">
              <span>درآمد دوره</span>
              <strong className="amount-positive">{formatMoney(overview.periodRevenue)}</strong>
            </div>
            <div className="metric-card">
              <span>هزینه دوره</span>
              <strong className="amount-negative">{formatMoney(overview.periodExpenses)}</strong>
            </div>
            <div className="metric-card">
              <span>سود خالص دوره</span>
              <strong>{formatMoney(overview.periodNetProfit)}</strong>
            </div>
            <div className="metric-card">
              <span>سرمایه شرکا</span>
              <strong>{formatMoney(overview.totalPartnerCapital)}</strong>
            </div>
          </div>

          <article className="panel">
            <div className="panel-head">
              <h3>وضعیت شرکا</h3>
              <p>{overview.activePartnerCount} شریک فعال — {overview.journalEntryCount} سند در دوره</p>
            </div>
            <div className="accounting-table-wrap">
              <table className="accounting-table">
                <thead>
                  <tr>
                    <th>نام</th>
                    <th>سهم (%)</th>
                    <th>سرمایه‌گذاری</th>
                    <th>برداشت</th>
                    <th>حقوق فعلی</th>
                    <th>سهم سود دوره</th>
                  </tr>
                </thead>
                <tbody>
                  {overview.partners.map((partner) => (
                    <tr key={partner.id}>
                      <td>{partner.name}</td>
                      <td>{partner.ownershipPercentage.toLocaleString('fa-IR')}</td>
                      <td>{formatMoney(partner.contributedCapital)}</td>
                      <td>{formatMoney(partner.withdrawals)}</td>
                      <td>{formatMoney(partner.equityBalance)}</td>
                      <td>{formatMoney(partner.expectedProfitShare)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </article>
        </>
      ) : null}

      {activeTab === 'partners' ? (
        <div className="accounting-grid">
          <article className="panel form-panel">
            <h3>{partnerForm.id ? 'ویرایش شریک' : 'ثبت شریک'}</h3>
            <form onSubmit={handlePartnerSubmit}>
              <label>
                نام
                <input
                  required
                  value={partnerForm.name}
                  onChange={(event) => setPartnerForm({ ...partnerForm, name: event.target.value })}
                />
              </label>
              <label>
                درصد مالکیت
                <input
                  required
                  type="number"
                  min="0"
                  max="100"
                  step="0.01"
                  value={partnerForm.ownershipPercentage}
                  onChange={(event) => setPartnerForm({ ...partnerForm, ownershipPercentage: event.target.value })}
                />
              </label>
              <label>
                ایمیل
                <input
                  type="email"
                  value={partnerForm.email}
                  onChange={(event) => setPartnerForm({ ...partnerForm, email: event.target.value })}
                />
              </label>
              <label>
                تلفن
                <input
                  value={partnerForm.phone}
                  onChange={(event) => setPartnerForm({ ...partnerForm, phone: event.target.value })}
                />
              </label>
              <label>
                یادداشت
                <textarea
                  rows={3}
                  value={partnerForm.notes}
                  onChange={(event) => setPartnerForm({ ...partnerForm, notes: event.target.value })}
                />
              </label>
              <label className="checkbox-row">
                <input
                  type="checkbox"
                  checked={partnerForm.isActive}
                  onChange={(event) => setPartnerForm({ ...partnerForm, isActive: event.target.checked })}
                />
                فعال
              </label>
              {(canCreate || canUpdate) && (
                <button type="submit" disabled={saving}>
                  {partnerForm.id ? 'ذخیره تغییرات' : 'ثبت شریک'}
                </button>
              )}
            </form>

            <hr />

            <h3>سرمایه / برداشت</h3>
            <form onSubmit={handleCapitalSubmit}>
              <label>
                شریک
                <select
                  required
                  value={capitalForm.partnerId}
                  onChange={(event) => setCapitalForm({ ...capitalForm, partnerId: event.target.value })}
                >
                  <option value="">انتخاب کنید</option>
                  {partnerOptions.map((partner) => (
                    <option key={partner.id} value={partner.id}>
                      {partner.name}
                    </option>
                  ))}
                </select>
              </label>
              <label>
                نوع
                <select
                  value={capitalForm.type}
                  onChange={(event) => setCapitalForm({ ...capitalForm, type: event.target.value })}
                >
                  <option value="Contribution">آورده سرمایه</option>
                  <option value="Withdrawal">برداشت</option>
                </select>
              </label>
              <label>
                مبلغ
                <input
                  required
                  type="number"
                  min="1"
                  value={capitalForm.amount}
                  onChange={(event) => setCapitalForm({ ...capitalForm, amount: event.target.value })}
                />
              </label>
              <label>
                تاریخ
                <ShamsiDatePicker
                  required
                  value={capitalForm.transactionDate}
                  onChange={(transactionDate) => setCapitalForm({ ...capitalForm, transactionDate })}
                  showHint={false}
                />
              </label>
              <label>
                توضیح
                <input
                  value={capitalForm.description}
                  onChange={(event) => setCapitalForm({ ...capitalForm, description: event.target.value })}
                />
              </label>
              {canCreate && (
                <button type="submit" disabled={saving}>
                  ثبت تراکنش
                </button>
              )}
            </form>

            <hr />

            <h3>هزینه جاری</h3>
            <form onSubmit={handleExpenseSubmit}>
              <label>
                تاریخ
                <ShamsiDatePicker
                  required
                  value={expenseForm.entryDate}
                  onChange={(entryDate) => setExpenseForm({ ...expenseForm, entryDate })}
                  showHint={false}
                />
              </label>
              <label>
                مبلغ
                <input
                  required
                  type="number"
                  min="1"
                  value={expenseForm.amount}
                  onChange={(event) => setExpenseForm({ ...expenseForm, amount: event.target.value })}
                />
              </label>
              <label>
                شرح
                <input
                  required
                  value={expenseForm.description}
                  onChange={(event) => setExpenseForm({ ...expenseForm, description: event.target.value })}
                />
              </label>
              <label className="checkbox-row">
                <input
                  type="checkbox"
                  checked={expenseForm.paidFromCash}
                  onChange={(event) => setExpenseForm({ ...expenseForm, paidFromCash: event.target.checked })}
                />
                پرداخت از صندوق (در غیر این صورت حساب پرداختنی)
              </label>
              {canCreate && (
                <button type="submit" disabled={saving}>
                  ثبت هزینه
                </button>
              )}
            </form>
          </article>

          <article className="panel">
            <div className="panel-head">
              <h3>لیست شرکا</h3>
            </div>
            <div className="accounting-table-wrap">
              <table className="accounting-table">
                <thead>
                  <tr>
                    <th>نام</th>
                    <th>سهم</th>
                    <th>آورده</th>
                    <th>برداشت</th>
                    <th>حقوق</th>
                    <th>وضعیت</th>
                    <th />
                  </tr>
                </thead>
                <tbody>
                  {pagedPartners.map((partner) => (
                    <tr key={partner.id}>
                      <td>{partner.name}</td>
                      <td>{partner.ownershipPercentage.toLocaleString('fa-IR')}%</td>
                      <td>{formatMoney(partner.totalContributions)}</td>
                      <td>{formatMoney(partner.totalWithdrawals)}</td>
                      <td>{formatMoney(partner.equityBalance)}</td>
                      <td>{partner.isActive ? 'فعال' : 'غیرفعال'}</td>
                      <td>
                        {canUpdate ? (
                          <button type="button" onClick={() => editPartner(partner)}>
                            ویرایش
                          </button>
                        ) : null}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <MiniPager
              total={partners.length}
              page={partnersPage}
              pageSize={SIMPLE_PAGE_SIZE}
              onPageChange={setPartnersPage}
            />
          </article>
        </div>
      ) : null}

      {activeTab === 'voucher' ? (
        <div className="panel-stack">
          <article className="panel">
            <div className="panel-head">
              <h3>ثبت سند حسابداری دستی (دوبل)</h3>
              <p>مبالغ مستقیماً روی موجودی نقد، کارت‌خوان، هزینه‌ها و ترازنامه اعمال می‌شوند.</p>
            </div>

            <div className="acct-presets">
              {VOUCHER_PRESETS.map((preset) => (
                <button
                  key={preset.label}
                  type="button"
                  className="ghost-button"
                  onClick={() => applyVoucherPreset(preset)}
                >
                  {preset.label}
                </button>
              ))}
            </div>

            <form onSubmit={handleVoucherSubmit} className="acct-voucher-form">
              <div className="acct-voucher-meta">
                <label>
                  تاریخ سند
                  <ShamsiDatePicker
                    required
                    value={voucherForm.entryDate}
                    onChange={(entryDate) => setVoucherForm((c) => ({ ...c, entryDate }))}
                    showHint={false}
                  />
                </label>
                <label>
                  شرح کلی سند
                  <input
                    required
                    placeholder="مثلاً: پرداخت اجاره دی‌ماه، خرید لیوان و لوازم مصرفی..."
                    value={voucherForm.description}
                    onChange={(e) => setVoucherForm((c) => ({ ...c, description: e.target.value }))}
                  />
                </label>
              </div>

              <div className="accounting-table-wrap">
                <table className="accounting-table">
                  <thead>
                    <tr>
                      <th style={{ minWidth: 210 }}>حساب</th>
                      <th style={{ width: 150 }}>بدهکار (تومان)</th>
                      <th style={{ width: 150 }}>بستانکار (تومان)</th>
                      <th>شرح ردیف</th>
                      <th style={{ width: 52 }} />
                    </tr>
                  </thead>
                  <tbody>
                    {voucherForm.lines.map((line, index) => (
                      <tr key={index}>
                        <td>
                          <select
                            required
                            value={line.accountId}
                            onChange={(e) => updateVoucherLine(index, { accountId: e.target.value })}
                          >
                            <option value="">انتخاب حساب...</option>
                            {accounts.map((acc) => (
                              <option key={acc.id} value={acc.id}>
                                {acc.code} — {acc.namePersian}
                              </option>
                            ))}
                          </select>
                        </td>
                        <td>
                          <input
                            type="number"
                            min="0"
                            step="any"
                            placeholder="۰"
                            value={line.debit}
                            onChange={(e) =>
                              updateVoucherLine(index, {
                                debit: e.target.value,
                                credit: Number(e.target.value) > 0 ? '' : line.credit,
                              })
                            }
                          />
                        </td>
                        <td>
                          <input
                            type="number"
                            min="0"
                            step="any"
                            placeholder="۰"
                            value={line.credit}
                            onChange={(e) =>
                              updateVoucherLine(index, {
                                credit: e.target.value,
                                debit: Number(e.target.value) > 0 ? '' : line.debit,
                              })
                            }
                          />
                        </td>
                        <td>
                          <input
                            placeholder="توضیح اختیاری..."
                            value={line.description}
                            onChange={(e) => updateVoucherLine(index, { description: e.target.value })}
                          />
                        </td>
                        <td>
                          {voucherForm.lines.length > 2 ? (
                            <button
                              type="button"
                              className="ghost-button"
                              onClick={() =>
                                setVoucherForm((c) => ({
                                  ...c,
                                  lines: c.lines.filter((_, i) => i !== index),
                                }))
                              }
                              title="حذف ردیف"
                            >
                              ×
                            </button>
                          ) : null}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>

              <div className="acct-voucher-footer">
                <button
                  type="button"
                  className="ghost-button"
                  onClick={() => setVoucherForm((c) => ({ ...c, lines: [...c.lines, emptyVoucherLine()] }))}
                >
                  + افزودن ردیف
                </button>
                <div className="acct-balance-summary">
                  <span>جمع بدهکار: <strong>{formatMoney(voucherTotals.debit)}</strong></span>
                  <span>جمع بستانکار: <strong>{formatMoney(voucherTotals.credit)}</strong></span>
                  <span className={`acct-balance-badge ${voucherTotals.balanced ? 'is-ok' : 'is-warn'}`}>
                    {voucherTotals.balanced
                      ? '✓ تراز است'
                      : `اختلاف: ${formatMoney(Math.abs(voucherTotals.diff))}`}
                  </span>
                </div>
                {canCreate ? (
                  <button type="submit" disabled={saving || !voucherTotals.balanced}>
                    ثبت نهایی سند
                  </button>
                ) : null}
              </div>
            </form>
          </article>

          <article className="panel">
            <div className="panel-head">
              <h3>مانده زنده حساب‌ها و دفتر کل</h3>
              <p>برای مشاهده گردش و مانده در گردش هر حساب (مثلاً صندوق)، روی آن کلیک کنید.</p>
            </div>
            <div className="accounting-table-wrap">
              <table className="accounting-table">
                <thead>
                  <tr>
                    <th>کد</th>
                    <th>نام حساب</th>
                    <th>نوع</th>
                    <th>مانده فعلی</th>
                  </tr>
                </thead>
                <tbody>
                  {accounts.map((acc) => (
                    <tr
                      key={acc.id}
                      onClick={() => {
                        setSelectedLedgerAccountId(acc.id)
                        setLedgerPage(1)
                        loadAccountLedger(acc.id)
                      }}
                      style={{
                        cursor: 'pointer',
                        background: selectedLedgerAccountId === acc.id ? 'rgba(170, 49, 113, 0.08)' : undefined,
                      }}
                    >
                      <td dir="ltr">{acc.code}</td>
                      <td><strong>{acc.namePersian}</strong></td>
                      <td>{acc.type}</td>
                      <td><strong>{formatMoney(acc.balance)}</strong></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>

            {accountLedger ? (
              <div style={{ marginTop: 16 }}>
                <h4>
                  دفتر کل: {accountLedger.code} — {accountLedger.namePersian}
                  <small style={{ marginRight: 8, opacity: 0.75 }}>
                    (مانده اول دوره: {formatMoney(accountLedger.openingBalance)} | مانده پایان: {formatMoney(accountLedger.closingBalance)})
                  </small>
                </h4>
                <div className="accounting-table-wrap">
                  <table className="accounting-table">
                    <thead>
                      <tr>
                        <th>سند</th>
                        <th>تاریخ</th>
                        <th>شرح</th>
                        <th>بدهکار</th>
                        <th>بستانکار</th>
                        <th>مانده در گردش</th>
                      </tr>
                    </thead>
                    <tbody>
                      {pagedLedgerLines.map((line, i) => (
                        <tr key={`${line.journalEntryId}-${i}`}>
                          <td dir="ltr">{line.referenceNumber}</td>
                          <td>{gregorianIsoToShamsiLabel(line.entryDate)}</td>
                          <td>{line.description}</td>
                          <td>{line.debit ? formatMoney(line.debit) : '—'}</td>
                          <td>{line.credit ? formatMoney(line.credit) : '—'}</td>
                          <td><strong>{formatMoney(line.runningBalance)}</strong></td>
                        </tr>
                      ))}
                      {accountLedger.lines.length === 0 ? (
                        <tr>
                          <td colSpan={6} style={{ textAlign: 'center', opacity: 0.7 }}>
                            گردشی در این بازه ثبت نشده است.
                          </td>
                        </tr>
                      ) : null}
                    </tbody>
                  </table>
                </div>
                <MiniPager
                  total={accountLedger.lines.length}
                  page={ledgerPage}
                  pageSize={LEDGER_PAGE_SIZE}
                  onPageChange={setLedgerPage}
                />
              </div>
            ) : null}
          </article>
        </div>
      ) : null}

      {activeTab === 'closing' ? (
        <div className="panel-stack">
          <article className="panel">
            <div className="panel-head">
              <h3>بستن حساب ماه / دوره مالی</h3>
              <p>با بستن دوره، سود یا زیان خالص به حساب «سود انباشته (3200)» منتقل شده و ثبت سند جدید در این بازه قفل می‌شود.</p>
            </div>
            <form onSubmit={handleClosePeriodSubmit} className="acct-voucher-meta">
              <label>
                شروع دوره
                <ShamsiDatePicker
                  required
                  value={closingForm.periodStart}
                  onChange={(periodStart) => setClosingForm((c) => ({ ...c, periodStart }))}
                  showHint={false}
                />
              </label>
              <label>
                پایان دوره
                <ShamsiDatePicker
                  required
                  value={closingForm.periodEnd}
                  onChange={(periodEnd) => setClosingForm((c) => ({ ...c, periodEnd }))}
                  showHint={false}
                />
              </label>
              <label>
                توضیحات (اختیاری)
                <input
                  placeholder="مثلاً: بستن حساب آذرماه ۱۴۰۵"
                  value={closingForm.description}
                  onChange={(e) => setClosingForm((c) => ({ ...c, description: e.target.value }))}
                />
              </label>
              {canUpdate ? (
                <button type="submit" disabled={saving}>
                  بستن حساب و صدور سند اختتامیه
                </button>
              ) : null}
            </form>
          </article>

          <article className="panel">
            <div className="panel-head">
              <h3>دوره‌های بسته‌شده</h3>
            </div>
            <div className="accounting-table-wrap">
              <table className="accounting-table">
                <thead>
                  <tr>
                    <th>شماره سند</th>
                    <th>تاریخ اختتامیه</th>
                    <th>شرح</th>
                    <th>سود/زیان منتقل‌شده</th>
                    <th>وضعیت</th>
                    <th />
                  </tr>
                </thead>
                <tbody>
                  {pagedClosedPeriods.map((period) => (
                    <tr key={period.journalEntryId}>
                      <td dir="ltr">{period.referenceNumber}</td>
                      <td>{gregorianIsoToShamsiLabel(period.closingDate)}</td>
                      <td>{period.description}</td>
                      <td><strong>{formatMoney(period.netProfitTransferred)}</strong></td>
                      <td>{period.isReversed ? 'بازگشایی‌شده' : 'بسته (قفل)'}</td>
                      <td>
                        {canUpdate && !period.isReversed ? (
                          <button
                            type="button"
                            className="ghost-button"
                            disabled={saving}
                            onClick={() => handleReverseEntry(period, period.referenceNumber)}
                          >
                            بازگشایی (سند معکوس)
                          </button>
                        ) : null}
                      </td>
                    </tr>
                  ))}
                  {closedPeriods.length === 0 && !loading ? (
                    <tr>
                      <td colSpan={6} style={{ textAlign: 'center', opacity: 0.7 }}>
                        هنوز هیچ دوره‌ای بسته نشده است.
                      </td>
                    </tr>
                  ) : null}
                </tbody>
              </table>
            </div>
            <MiniPager
              total={closedPeriods.length}
              page={closingPage}
              pageSize={SIMPLE_PAGE_SIZE}
              onPageChange={setClosingPage}
            />
          </article>
        </div>
      ) : null}

      {activeTab === 'journal' ? (
        <article className="panel">
          <div className="panel-head">
            <h3>دفتر روزنامه</h3>
            <p>برای مشاهده ردیف‌های بدهکار/بستانکار هر سند، روی آن کلیک کنید.</p>
          </div>

          <div className="acct-toolbar">
            <input
              type="search"
              className="acct-search-input"
              placeholder="جستجو بر اساس شماره سند، شرح یا نام حساب..."
              value={journalSearch}
              onChange={(e) => {
                setJournalSearch(e.target.value)
                setJournalPage(1)
              }}
            />
            <select
              className="acct-filter-select"
              value={journalSourceFilter}
              onChange={(e) => {
                setJournalSourceFilter(e.target.value)
                setJournalPage(1)
              }}
            >
              <option value="ALL">همه نوع اسناد</option>
              {Object.entries(SOURCE_TYPE_LABELS).map(([key, label]) => (
                <option key={key} value={key}>{label}</option>
              ))}
            </select>
            <span className="acct-count-pill">
              {filteredJournal.length.toLocaleString('fa-IR')} سند
            </span>
          </div>

          <div className="accounting-table-wrap">
            <table className="accounting-table acct-journal-table">
              <thead>
                <tr>
                  <th style={{ width: 34 }} />
                  <th>شماره سند</th>
                  <th>تاریخ</th>
                  <th>نوع</th>
                  <th>شرح</th>
                  <th>مبلغ کل</th>
                  <th style={{ width: 110 }}>عملیات</th>
                </tr>
              </thead>
              <tbody>
                {pagedJournal.map((entry) => {
                  const isExpanded = Boolean(expandedJournalIds[entry.id])
                  const toggle = () =>
                    setExpandedJournalIds((prev) => ({ ...prev, [entry.id]: !prev[entry.id] }))
                  return (
                    <Fragment key={entry.id}>
                      <tr
                        className={`acct-journal-row ${isExpanded ? 'is-expanded' : ''}`}
                        onClick={toggle}
                      >
                        <td className="acct-expand-cell">{isExpanded ? '▾' : '▸'}</td>
                        <td dir="ltr" className="acct-ref-cell">{entry.referenceNumber}</td>
                        <td className="acct-nowrap">{gregorianIsoToShamsiLabel(entry.entryDate)}</td>
                        <td>
                          <span className="partner-chip acct-type-chip">
                            {SOURCE_TYPE_LABELS[entry.sourceType] ?? entry.sourceType}
                          </span>
                        </td>
                        <td className="acct-desc-cell">{entry.description}</td>
                        <td className="acct-nowrap"><strong>{formatMoney(entry.totalDebit)}</strong></td>
                        <td className="acct-nowrap" onClick={(e) => e.stopPropagation()}>
                          {canUpdate && entry.sourceType !== 'Reversal' ? (
                            <button
                              type="button"
                              className="ghost-button acct-row-btn"
                              disabled={saving}
                              onClick={() => handleReverseEntry(entry, entry.referenceNumber)}
                              title="صدور سند معکوس بدون حذف سابقه حسابداری"
                            >
                              سند معکوس
                            </button>
                          ) : (
                            <span style={{ opacity: 0.45 }}>—</span>
                          )}
                        </td>
                      </tr>
                      {isExpanded ? (
                        <tr key={`${entry.id}-lines`} className="acct-journal-detail-row">
                          <td colSpan={7}>
                            <div className="acct-journal-detail-box">
                              <table className="accounting-table acct-inner-table">
                                <thead>
                                  <tr>
                                    <th>حساب</th>
                                    <th>بدهکار</th>
                                    <th>بستانکار</th>
                                    <th>شریک</th>
                                    <th>توضیح</th>
                                  </tr>
                                </thead>
                                <tbody>
                                  {(entry.lines ?? []).map((line) => (
                                    <tr key={line.id}>
                                      <td>
                                        <span className="acct-code-tag" dir="ltr">{line.accountCode}</span>{' '}
                                        {line.accountNamePersian}
                                      </td>
                                      <td className="acct-nowrap">{line.debit ? formatMoney(line.debit) : '—'}</td>
                                      <td className="acct-nowrap">{line.credit ? formatMoney(line.credit) : '—'}</td>
                                      <td>{line.partnerName ?? '—'}</td>
                                      <td>{line.description ?? '—'}</td>
                                    </tr>
                                  ))}
                                </tbody>
                              </table>
                            </div>
                          </td>
                        </tr>
                      ) : null}
                    </Fragment>
                  )
                })}
                {pagedJournal.length === 0 && !loading ? (
                  <tr>
                    <td colSpan={7} style={{ textAlign: 'center', opacity: 0.7, padding: '24px 0' }}>
                      سندی مطابق فیلتر در این بازه ثبت نشده است.
                    </td>
                  </tr>
                ) : null}
              </tbody>
            </table>
          </div>

          <MiniPager
            total={filteredJournal.length}
            page={journalPage}
            pageSize={JOURNAL_PAGE_SIZE}
            onPageChange={setJournalPage}
          />
        </article>
      ) : null}

      {activeTab === 'reports' ? (
        <div className="panel-stack">
          {trialBalance ? (
            <article className="panel">
              <div className="panel-head">
                <h3>تراز آزمایشی — {gregorianIsoToShamsiLabel(trialBalance.asOfDate)}</h3>
                <p>
                  جمع بدهکار: {formatMoney(trialBalance.totalDebit)} — جمع بستانکار:{' '}
                  {formatMoney(trialBalance.totalCredit)}
                </p>
              </div>
              <div className="accounting-table-wrap">
                <table className="accounting-table">
                  <thead>
                    <tr>
                      <th>کد</th>
                      <th>حساب</th>
                      <th>بدهکار</th>
                      <th>بستانکار</th>
                    </tr>
                  </thead>
                  <tbody>
                    {trialBalance.lines.map((line) => (
                      <tr key={line.accountCode}>
                        <td>{line.accountCode}</td>
                        <td>{line.accountNamePersian}</td>
                        <td>{line.debit ? formatMoney(line.debit) : '—'}</td>
                        <td>{line.credit ? formatMoney(line.credit) : '—'}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </article>
          ) : null}

          {incomeStatement ? (
            <article className="panel">
              <div className="panel-head">
                <h3>صورت سود و زیان</h3>
                <p>
                  درآمد: {formatMoney(incomeStatement.totalRevenue)} — هزینه:{' '}
                  {formatMoney(incomeStatement.totalExpenses)} — سود خالص:{' '}
                  {formatMoney(incomeStatement.netProfit)}
                </p>
              </div>
              <div className="accounting-grid">
                <div>
                  <h4>درآمدها</h4>
                  <ul>
                    {incomeStatement.revenueLines.map((line) => (
                      <li key={line.accountCode}>
                        {line.accountNamePersian}: {formatMoney(line.amount)}
                      </li>
                    ))}
                  </ul>
                </div>
                <div>
                  <h4>هزینه‌ها</h4>
                  <ul>
                    {incomeStatement.expenseLines.map((line) => (
                      <li key={line.accountCode}>
                        {line.accountNamePersian}: {formatMoney(line.amount)}
                      </li>
                    ))}
                  </ul>
                </div>
              </div>
            </article>
          ) : null}

          {balanceSheet ? (
            <article className="panel">
              <div className="panel-head">
                <h3>ترازنامه — {gregorianIsoToShamsiLabel(balanceSheet.asOfDate)}</h3>
                <p>
                  دارایی: {formatMoney(balanceSheet.totalAssets)} — بدهی:{' '}
                  {formatMoney(balanceSheet.totalLiabilities)} — حقوق: {formatMoney(balanceSheet.totalEquity)}
                </p>
              </div>
              <div className="accounting-grid">
                <div>
                  <h4>دارایی‌ها</h4>
                  <ul>
                    {balanceSheet.assets.map((line) => (
                      <li key={line.accountCode}>
                        {line.accountNamePersian}: {formatMoney(line.amount)}
                      </li>
                    ))}
                  </ul>
                </div>
                <div>
                  <h4>بدهی‌ها</h4>
                  <ul>
                    {balanceSheet.liabilities.map((line) => (
                      <li key={line.accountCode}>
                        {line.accountNamePersian}: {formatMoney(line.amount)}
                      </li>
                    ))}
                  </ul>
                  <h4>حقوق صاحبان سهام</h4>
                  <ul>
                    {balanceSheet.equity.map((line) => (
                      <li key={line.accountCode}>
                        {line.accountNamePersian}: {formatMoney(line.amount)}
                      </li>
                    ))}
                  </ul>
                </div>
              </div>
            </article>
          ) : null}
        </div>
      ) : null}

      {activeTab === 'profit' && profitDraft ? (
        <article className="panel">
          <div className="panel-head">
            <h3>پیش‌نویس تقسیم سود</h3>
            <p>
              دوره {gregorianIsoToShamsiLabel(profitDraft.periodStart)} تا{' '}
              {gregorianIsoToShamsiLabel(profitDraft.periodEnd)} — سود خالص:{' '}
              {formatMoney(profitDraft.totalNetProfit)}
            </p>
          </div>
          <div className="accounting-table-wrap">
            <table className="accounting-table">
              <thead>
                <tr>
                  <th>شریک</th>
                  <th>درصد</th>
                  <th>مبلغ تخصیص</th>
                </tr>
              </thead>
              <tbody>
                {profitDraft.lines.map((line) => (
                  <tr key={line.partnerId}>
                    <td>{line.partnerName}</td>
                    <td>{line.ownershipPercentage.toLocaleString('fa-IR')}%</td>
                    <td>{formatMoney(line.allocatedAmount)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          {canUpdate ? (
            <button type="button" onClick={handleFinalizeProfit} disabled={saving || profitDraft.lines.length === 0}>
              نهایی‌سازی و ثبت سند
            </button>
          ) : null}
        </article>
      ) : null}
    </section>
  )
}
