import { useEffect } from 'react'
import { Navigate, Route, Routes, useLocation, useNavigate } from 'react-router-dom'
import { AdminProvider, useAdmin } from './context/AdminContext'
import { AdminLayout } from './layout/AdminLayout'
import { LoginPage } from './pages/LoginPage'
import { adminRoutes, getAdminPageTitle, isKnownAdminPath, routeForPath } from './adminRoutes'
import { canViewRoute, getDefaultRoutePath } from './utils/adminPermissions'
import { DashboardPage } from './pages/DashboardPage'
import { CostDashboardPage } from './pages/CostDashboardPage'
import { SalonStatePage } from './pages/SalonStatePage'
import { CategoryPage } from './pages/CategoryPage'
import { MenuItemsPage } from './pages/MenuItemsPage'
import { MenuQuickStockPage } from './pages/MenuQuickStockPage.jsx'
import { OptionTemplatesPage } from './pages/OptionTemplatesPage.jsx'
import { AddonsPage } from './pages/AddonsPage'
import { DiscountsPage } from './pages/DiscountsPage'
import { DiscountReportsPage } from './pages/DiscountReportsPage'
import { DiscountSecurityPage } from './pages/DiscountSecurityPage'
import { ModifiersPage } from './pages/ModifiersPage'
import { DrinkBuilderPage } from './pages/DrinkBuilderPage'
import { IngredientsPage } from './pages/IngredientsPage'
import { SuppliersPage } from './pages/SuppliersPage'
import { DeliveryMethodsPage } from './pages/DeliveryMethodsPage'
import { SmartPackagingPage } from './pages/SmartPackagingPage.jsx'
import { RecipesPage } from './pages/RecipesPage'
import { ProductWikiPage } from './pages/ProductWikiPage'
import { BlogPage } from './pages/BlogPage.jsx'
import { InventoryPage } from './pages/InventoryPage'
import { MoqAlertsPage } from './pages/MoqAlertsPage.jsx'
import { InventoryPurchasesPage } from './pages/InventoryPurchasesPage'
import { WarehousesPage } from './pages/WarehousesPage'
import { WarehouseVouchersPage } from './pages/WarehouseVouchersPage.jsx'
import { ProductionPage } from './pages/ProductionPage'
import { RecordSalePage } from './pages/RecordSalePage'
import { PosPage } from './pages/PosPage'
import { ExternalOrderSourcesPage } from './pages/ExternalOrderSourcesPage.jsx'
import { AccountingPage } from './pages/AccountingPage'
import { PaymentMethodsPage } from './pages/PaymentMethodsPage.jsx'
import { OrdersPage } from './pages/OrdersPage'
import { CustomersPage } from './pages/CustomersPage'
import { WalletsPage } from './pages/WalletsPage.jsx'
import { CustomerGroupsPage } from './pages/CustomerGroupsPage'
import { SubscriptionPackagesPage } from './pages/SubscriptionPackagesPage'
import { BadgesPage } from './pages/BadgesPage'
import { ExportsPage } from './pages/ExportsPage'
import { AffiliatesPage } from './pages/AffiliatesPage.jsx'
import { HrPage } from './pages/HrPage'
import { MyHrPage } from './pages/MyHrPage'
import { MyStaffPortalPage } from './pages/MyStaffPortalPage.jsx'
import { BaristaKpiPage } from './pages/BaristaKpiPage.jsx'
import { StaffTasksPage } from './pages/StaffTasksPage.jsx'
import { AssetsPage } from './pages/AssetsPage'
import { EquipmentMaintenancePage } from './pages/EquipmentMaintenancePage'
import { ActivityLogPage } from './pages/ActivityLogPage'
import { SiteSettingsPage } from './pages/SiteSettingsPage'
import { LandingPage } from './pages/LandingPage.jsx'
import { TooltipsPage } from './pages/TooltipsPage'
import { SpecialRoutesPage } from './pages/SpecialRoutesPage'
import { SystemLogsPage } from './pages/SystemLogsPage'
import { AdminUsersPage } from './pages/AdminUsersPage'
import { SmsDashboardPage } from './pages/SmsDashboardPage'
import { SmsSendPage } from './pages/SmsSendPage'
import { SmsBulkPage } from './pages/SmsBulkPage'
import { SmsContactsPage } from './pages/SmsContactsPage'
import { SmsContactGroupsPage } from './pages/SmsContactGroupsPage'
import { SmsTemplatesPage } from './pages/SmsTemplatesPage'
import { SmsHistoryPage } from './pages/SmsHistoryPage'
import { SmsProvidersPage } from './pages/SmsProvidersPage'
import { SmsSettingsPage } from './pages/SmsSettingsPage'
import { OrderListPage } from './pages/OrderListPage.jsx'
import { IncidentsPage } from './pages/IncidentsPage.jsx'
import { CustomerDemandsPage } from './pages/CustomerDemandsPage.jsx'
import { LiveVisitorsPage } from './pages/LiveVisitorsPage.jsx'
import { SystemMonitoringPage } from './pages/SystemMonitoringPage.jsx'
import { BackupsPage } from './pages/BackupsPage.jsx'
import { ContentCalendarPage } from './pages/ContentCalendarPage.jsx'
import { AiAssistantPage } from './pages/AiAssistantPage.jsx'
import './App.css'
import './styles/toggleCheckbox.css'
import './styles/mobileAdmin.css'

const pageComponents = {
  overview: DashboardPage,
  'cost-dashboard': CostDashboardPage,
  salon: SalonStatePage,
  incidents: IncidentsPage,
  'customer-demands': CustomerDemandsPage,
  'live-visitors': LiveVisitorsPage,
  'content-calendar': ContentCalendarPage,
  categories: CategoryPage,
  'menu-items': MenuItemsPage,
  'quick-stock': MenuQuickStockPage,
  'order-list': OrderListPage,
  'option-templates': OptionTemplatesPage,
  addons: AddonsPage,
  discounts: DiscountsPage,
  'discount-reports': DiscountReportsPage,
  'discount-security': DiscountSecurityPage,
  modifiers: ModifiersPage,
  'drink-builder': DrinkBuilderPage,
  ingredients: IngredientsPage,
  recipes: RecipesPage,
  'product-wiki': ProductWikiPage,
  blog: BlogPage,
  inventory: InventoryPage,
  'moq-alerts': MoqAlertsPage,
  'inventory-purchases': InventoryPurchasesPage,
  warehouses: WarehousesPage,
  'warehouse-vouchers': WarehouseVouchersPage,
  suppliers: SuppliersPage,
  production: ProductionPage,
  'record-sale': RecordSalePage,
  pos: PosPage,
  'external-sources': ExternalOrderSourcesPage,
  'delivery-methods': DeliveryMethodsPage,
  'smart-packaging': SmartPackagingPage,
  accounting: AccountingPage,
  'payment-methods': PaymentMethodsPage,
  orders: OrdersPage,
  customers: CustomersPage,
  wallets: WalletsPage,
  'customer-groups': CustomerGroupsPage,
  'subscription-packages': SubscriptionPackagesPage,
  badges: BadgesPage,
  exports: ExportsPage,
  affiliates: AffiliatesPage,
  assets: AssetsPage,
  maintenance: EquipmentMaintenancePage,
  hr: HrPage,
  'barista-kpi': BaristaKpiPage,
  'my-portal': MyStaffPortalPage,
  'my-hr': MyHrPage,
  'staff-tasks': StaffTasksPage,
  'site-settings': SiteSettingsPage,
  landing: LandingPage,
  monitoring: SystemMonitoringPage,
  backups: BackupsPage,
  tooltips: TooltipsPage,
  'special-routes': SpecialRoutesPage,
  'system-logs': SystemLogsPage,
  'sms-dashboard': SmsDashboardPage,
  'sms-send': SmsSendPage,
  'sms-bulk': SmsBulkPage,
  'sms-contacts': SmsContactsPage,
  'sms-groups': SmsContactGroupsPage,
  'sms-templates': SmsTemplatesPage,
  'sms-history': SmsHistoryPage,
  'sms-providers': SmsProvidersPage,
  'sms-settings': SmsSettingsPage,
  'admin-users': AdminUsersPage,
  'activity-log': ActivityLogPage,
  'ai-assistant': AiAssistantPage,
}

function ProtectedRoute({ route, children }) {
  const { session } = useAdmin()

  if (!canViewRoute(session, route.id)) {
    const fallbackPath = getDefaultRoutePath(session, adminRoutes)
    return <Navigate to={fallbackPath ? `/${fallbackPath}` : '/login'} replace />
  }

  return children
}

function NoAccessPage() {
  const { handleLogout, session } = useAdmin()

  return (
    <main className="login-shell">
      <section className="login-card">
        <p className="eyebrow">دسترسی محدود</p>
        <h1>مجوزی برای پنل تعریف نشده</h1>
        <p className="login-copy">
          حساب {session?.displayName} فعال است اما هیچ بخشی از پنل برای آن مجاز نشده است.
          با مدیر ارشد تماس بگیرید.
        </p>
        <button type="button" onClick={handleLogout}>
          خروج
        </button>
      </section>
    </main>
  )
}

function AdminRoutes() {
  const { session } = useAdmin()
  const location = useLocation()
  const navigate = useNavigate()

  const defaultPath = session?.token ? getDefaultRoutePath(session, adminRoutes) : null
  const hasAnyAccess = Boolean(defaultPath)

  useEffect(() => {
    document.documentElement.lang = 'fa'
    document.documentElement.dir = 'rtl'
  }, [])

  useEffect(() => {
    document.title = getAdminPageTitle(location.pathname, {
      isAuthenticated: Boolean(session?.token),
      hasAnyAccess,
    })
  }, [location.pathname, session?.token, hasAnyAccess])

  useEffect(() => {
    if (!session?.token) {
      return
    }

    const normalizedPath = location.pathname.replace(/\/+$/, '') || '/'
    if (normalizedPath === '/' || normalizedPath === '') {
      const defaultPath = getDefaultRoutePath(session, adminRoutes) ?? 'dashboard'
      navigate(`/${defaultPath}`, { replace: true })
      return
    }

    if (!isKnownAdminPath(location.pathname)) {
      const defaultPath = getDefaultRoutePath(session, adminRoutes) ?? 'dashboard'
      navigate(`/${defaultPath}`, { replace: true })
      return
    }

    const route = routeForPath(location.pathname)
    if (!canViewRoute(session, route.id)) {
      const defaultPath = getDefaultRoutePath(session, adminRoutes)
      navigate(defaultPath ? `/${defaultPath}` : '/login', { replace: true })
    }
  }, [session, location.pathname, navigate])

  if (!session?.token) {
    return <LoginPage />
  }

  if (!defaultPath) {
    return <NoAccessPage />
  }

  return (
    <Routes>
      <Route element={<AdminLayout />}>
        {adminRoutes.map((route) => {
          const Page = pageComponents[route.id]
          return (
            <Route
              key={route.id}
              path={route.path}
              element={
                <ProtectedRoute route={route}>
                  <Page />
                </ProtectedRoute>
              }
            />
          )
        })}
        <Route
          path="/"
          element={<Navigate to={defaultPath ? `/${defaultPath}` : '/login'} replace />}
        />
        <Route
          path="*"
          element={<Navigate to={defaultPath ? `/${defaultPath}` : '/login'} replace />}
        />
      </Route>
    </Routes>
  )
}

function App() {
  return (
    <AdminProvider>
      <AdminRoutes />
    </AdminProvider>
  )
}

export default App
