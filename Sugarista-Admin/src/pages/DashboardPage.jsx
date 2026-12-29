import { useAdmin } from '../context/AdminContext'
import { DashboardOverview } from '../components/DashboardOverview'
import { PunchWidget } from '../components/PunchWidget'

export function DashboardPage() {
  const {
    session,
    dashboard,
    dashboardLoading,
    dashboardError,
    tableReloadToken,
    navigateToTab,
    loadDashboard,
  } = useAdmin()

  return (
    <>
      <PunchWidget />
      <DashboardOverview
        session={session}
        dashboard={dashboard}
        loading={dashboardLoading}
        error={dashboardError}
        reloadToken={tableReloadToken}
        onNavigate={navigateToTab}
        onRefresh={() => loadDashboard()}
      />
    </>
  )
}
