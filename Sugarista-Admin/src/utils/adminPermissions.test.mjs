import test from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import {
  PERMISSIONS,
  canManageSection,
  canSubmitPosOrder,
  canUsePosActions,
  canViewRoute,
  getAccessibleRoutes,
  getDefaultRoutePath,
  hasAnyPermission,
  hasPermission,
  viewPermissionForRoute,
} from './adminPermissions.js'

function collectPermissionValues(node, output = []) {
  for (const value of Object.values(node ?? {})) {
    if (typeof value === 'string') {
      output.push(value)
    } else if (value && typeof value === 'object') {
      collectPermissionValues(value, output)
    }
  }
  return output
}

const frontendPermissionValues = collectPermissionValues(PERMISSIONS)

test('frontend permission catalog stays exactly in sync with backend AdminPermissions constants', () => {
  const backendSource = readFileSync(
    new URL('../../../Sugarista/src/Sugarista.Domain/Constants/AdminPermissions.cs', import.meta.url),
    'utf8',
  )
  const backendValues = [...backendSource.matchAll(/public const string \w+ = "(admin\.[^"]+)"/g)].map(
    (match) => match[1],
  )

  assert.ok(backendValues.length > 100)
  assert.deepEqual([...new Set(frontendPermissionValues)].sort(), [...new Set(backendValues)].sort())
})

test('sms and uploads permission keys are exposed on PERMISSIONS', () => {
  assert.equal(PERMISSIONS.uploads.create, 'admin.uploads.create')
  assert.equal(PERMISSIONS['sms-dashboard'].view, 'admin.sms.view-dashboard')
  assert.equal(PERMISSIONS['sms-dashboard'].sendSingle, 'admin.sms.send-single')
  assert.equal(PERMISSIONS['sms-send'].view, 'admin.sms.send-single')
  assert.equal(PERMISSIONS['sms-bulk'].view, 'admin.sms.send-bulk')
  assert.equal(PERMISSIONS['sms-bulk'].cancelCampaign, 'admin.sms.cancel-campaign')
  assert.equal(PERMISSIONS['sms-bulk'].exportReports, 'admin.sms.export-reports')
  assert.equal(PERMISSIONS['sms-contacts'].view, 'admin.sms.manage-contacts')
  assert.equal(PERMISSIONS['sms-contacts'].exportReports, 'admin.sms.export-reports')
  assert.equal(PERMISSIONS['sms-groups'].view, 'admin.sms.manage-groups')
  assert.equal(PERMISSIONS['sms-templates'].view, 'admin.sms.manage-templates')
  assert.equal(PERMISSIONS['sms-templates'].sendSingle, 'admin.sms.send-single')
  assert.equal(PERMISSIONS['sms-history'].view, 'admin.sms.view-history')
  assert.equal(PERMISSIONS['sms-history'].exportReports, 'admin.sms.export-reports')
  assert.equal(PERMISSIONS['sms-history'].cancelCampaign, 'admin.sms.cancel-campaign')
  assert.equal(PERMISSIONS['sms-history'].sendSingle, 'admin.sms.send-single')
  assert.equal(PERMISSIONS['sms-providers'].view, 'admin.sms.manage-providers')
  assert.equal(PERMISSIONS['sms-settings'].view, 'admin.sms.manage-settings')
})

test('dashboard view permission is wired to the overview route and no stale PERMISSIONS keys are referenced', async () => {
  const { readFileSync, readdirSync, statSync } = await import('node:fs')
  const { join } = await import('node:path')

  assert.equal(viewPermissionForRoute('overview'), PERMISSIONS.dashboard.view)
  assert.equal(hasPermission({ token: 'jwt', permissions: ['admin.dashboard.view'] }, PERMISSIONS.dashboard.view), true)

  const srcRoot = new URL('../', import.meta.url).pathname
  const files = []
  const walk = (dir) => {
    for (const name of readdirSync(dir)) {
      const full = join(dir, name)
      if (statSync(full).isDirectory()) walk(full)
      else if (/\.(js|jsx)$/.test(name)) files.push(full)
    }
  }
  walk(srcRoot)

  const staleReferences = []
  for (const file of files) {
    const source = readFileSync(file, 'utf8')
    for (const match of source.matchAll(/PERMISSIONS\.([A-Za-z0-9_]+)/g)) {
      if (!(match[1] in PERMISSIONS)) staleReferences.push(`${file}: PERMISSIONS.${match[1]}`)
    }
    for (const match of source.matchAll(/PERMISSIONS\[['"]([^'"]+)['"]\]/g)) {
      if (!(match[1] in PERMISSIONS)) staleReferences.push(`${file}: PERMISSIONS[${match[1]}]`)
    }
  }

  assert.deepEqual(staleReferences, [])
})

test('viewer role permissions can open orders and POS without admin dashboard data leaking to others', () => {
  const viewer = {
    token: 'jwt',
    permissions: ['admin.dashboard.view', 'admin.orders.view', 'admin.pos.view'],
  }

  assert.equal(canViewRoute(viewer, 'overview'), true)
  assert.equal(canViewRoute(viewer, 'orders'), true)
  assert.equal(canViewRoute(viewer, 'pos'), true)
  assert.equal(canViewRoute(viewer, 'admin-users'), false)
  assert.equal(canManageSection(viewer, 'pos'), false)
})

test('viewPermissionForRoute resolves special route mappings', () => {
  assert.equal(viewPermissionForRoute('overview'), 'admin.dashboard.view')
  assert.equal(viewPermissionForRoute('discount-reports'), 'admin.discounts.view')
  assert.equal(viewPermissionForRoute('discount-security'), 'admin.discounts.view')
  assert.equal(viewPermissionForRoute('warehouse-vouchers'), 'admin.warehouse-vouchers.view')
  assert.equal(viewPermissionForRoute('external-sources'), 'admin.pos.view')
  assert.equal(viewPermissionForRoute('smart-packaging'), 'admin.pos.view')
  assert.equal(viewPermissionForRoute('admin-users'), 'admin.users.view')
  assert.equal(viewPermissionForRoute('pos'), 'admin.pos.view')
  assert.equal(viewPermissionForRoute('does-not-exist'), null)
})

test('hasPermission requires a token, trusts super admin and matches exact permissions', () => {
  assert.equal(hasPermission(null, 'admin.pos.view'), false)
  assert.equal(hasPermission({ permissions: ['admin.pos.view'] }, 'admin.pos.view'), false)
  assert.equal(
    hasPermission({ token: 'jwt', isSuperAdmin: true, permissions: [] }, 'admin.anything'),
    true,
  )
  assert.equal(
    hasPermission({ token: 'jwt', permissions: ['admin.pos.view'] }, 'admin.pos.view'),
    true,
  )
  assert.equal(
    hasPermission({ token: 'jwt', permissions: ['admin.pos.view'] }, 'admin.pos.create'),
    false,
  )
  assert.equal(hasAnyPermission({ token: 'jwt', permissions: ['admin.pos.view'] }, []), false)
  assert.equal(
    hasAnyPermission({ token: 'jwt', permissions: ['admin.pos.view'] }, [
      'admin.pos.create',
      'admin.pos.view',
    ]),
    true,
  )
})

test('route visibility and defaults follow view permissions', () => {
  const routes = [
    { id: 'overview', path: '/overview' },
    { id: 'pos', path: '/pos' },
    { id: 'admin-users', path: '/admin-users' },
  ]

  const posOnly = { token: 'jwt', permissions: ['admin.pos.view'] }
  assert.equal(canViewRoute(posOnly, 'pos'), true)
  assert.equal(canViewRoute(posOnly, 'admin-users'), false)
  assert.equal(canViewRoute({ permissions: ['admin.pos.view'] }, 'pos'), false)
  assert.deepEqual(
    getAccessibleRoutes(posOnly, routes).map((route) => route.id),
    ['pos'],
  )
  assert.equal(getDefaultRoutePath(posOnly, routes), '/pos')
  assert.equal(
    getDefaultRoutePath({ token: 'jwt', isSuperAdmin: true, permissions: [] }, routes),
    '/overview',
  )
  assert.equal(getDefaultRoutePath({ token: 'jwt', permissions: [] }, routes), null)
})

test('canManageSection distinguishes view-only from write access', () => {
  assert.equal(
    canManageSection({ token: 'jwt', permissions: ['admin.pos.view'] }, 'pos'),
    false,
  )
  assert.equal(
    canManageSection({ token: 'jwt', permissions: ['admin.pos.create'] }, 'pos'),
    true,
  )
  assert.equal(
    canManageSection({ token: 'jwt', permissions: ['admin.orders.view'] }, 'pos'),
    false,
  )
  assert.equal(
    canManageSection({ token: 'jwt', isSuperAdmin: true, permissions: [] }, 'pos'),
    true,
  )
  assert.equal(canManageSection({ token: 'jwt', permissions: [] }, 'unknown'), false)
})

test('POS action helpers require write/pay/order permissions for new and existing orders', () => {
  const viewOnly = { token: 'jwt', permissions: ['admin.pos.view'] }
  const createOnly = { token: 'jwt', permissions: ['admin.pos.create'] }
  const updateOnly = { token: 'jwt', permissions: ['admin.pos.update'] }

  assert.equal(canUsePosActions(viewOnly), false)
  assert.equal(canUsePosActions(createOnly), true)
  assert.equal(canUsePosActions(updateOnly), true)
  assert.equal(canUsePosActions({ token: 'jwt', isSuperAdmin: true, permissions: [] }), true)

  assert.equal(canSubmitPosOrder(viewOnly, null), false)
  assert.equal(canSubmitPosOrder(createOnly, null), true)
  assert.equal(canSubmitPosOrder(viewOnly, 'order-1'), false)
  assert.equal(canSubmitPosOrder(updateOnly, 'order-1'), true)
  assert.equal(canSubmitPosOrder({ token: 'jwt', isSuperAdmin: true, permissions: [] }, 'order-1'), true)
})
