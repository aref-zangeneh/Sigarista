export const PERMISSIONS = {
  maintenance: {
    view: 'admin.maintenance.view',
    create: 'admin.maintenance.create',
    update: 'admin.maintenance.update',
    delete: 'admin.maintenance.delete',
  },
  exports: {
    view: 'admin.exports.view',
  },
  customers: {
    view: 'admin.customers.view',
    create: 'admin.customers.create',
    update: 'admin.customers.update',
    delete: 'admin.customers.delete',
    viewPhone: 'admin.customers.view-phone',
  },
  wallets: {
    view: 'admin.wallets.view',
    update: 'admin.wallets.update',
  },
  'moq-alerts': {
    view: 'admin.moq-alerts.view',
    update: 'admin.moq-alerts.update',
  },
  affiliates: {
    view: 'admin.affiliates.view',
    update: 'admin.affiliates.update',
  },
  'customer-groups': {
    view: 'admin.customers.view',
    create: 'admin.customers.create',
    update: 'admin.customers.update',
    delete: 'admin.customers.delete',
  },
  'subscription-packages': {
    view: 'admin.customers.view',
    create: 'admin.customers.create',
    update: 'admin.customers.update',
    delete: 'admin.customers.delete',
  },
  badges: {
    view: 'admin.customers.view',
    create: 'admin.customers.create',
    update: 'admin.customers.update',
    delete: 'admin.customers.delete',
  },
  'delivery-methods': {
    view: 'admin.delivery-methods.view',
    create: 'admin.delivery-methods.create',
    update: 'admin.delivery-methods.update',
    delete: 'admin.delivery-methods.delete',
  },
  assets: {
    view: 'admin.assets.view',
    create: 'admin.assets.create',
    update: 'admin.assets.update',
    delete: 'admin.assets.delete',
  },
  hr: {
    view: 'admin.hr.view',
    create: 'admin.hr.create',
    update: 'admin.hr.update',
    delete: 'admin.hr.delete',
    selfAttendance: 'admin.hr.self-attendance',
    selfView: 'admin.hr.self-view',
    myPortal: 'admin.hr.my-portal',
    kpiView: 'admin.hr.kpi-view',
    kpiManage: 'admin.hr.kpi-manage',
  },
  'my-hr': {
    view: 'admin.hr.self-view',
  },
  'my-portal': {
    view: 'admin.hr.my-portal',
  },
  'barista-kpi': {
    view: 'admin.hr.kpi-view',
    manage: 'admin.hr.kpi-manage',
  },
  'staff-tasks': {
    view: 'admin.staff-tasks.view',
    viewAll: 'admin.staff-tasks.view-all',
    create: 'admin.staff-tasks.create',
    update: 'admin.staff-tasks.update',
    delete: 'admin.staff-tasks.delete',
    viewLogs: 'admin.staff-tasks.view-logs',
  },
  suppliers: {
    view: 'admin.suppliers.view',
    create: 'admin.suppliers.create',
    update: 'admin.suppliers.update',
    delete: 'admin.suppliers.delete',
  },
  dashboard: {
    view: 'admin.dashboard.view',
  },
  'cost-dashboard': {
    view: 'admin.cost-dashboard.view',
    update: 'admin.cost-dashboard.update',
  },
  salon: {
    view: 'admin.salon.view',
    create: 'admin.salon.create',
    update: 'admin.salon.update',
    delete: 'admin.salon.delete',
  },
  categories: {
    view: 'admin.categories.view',
    create: 'admin.categories.create',
    update: 'admin.categories.update',
    delete: 'admin.categories.delete',
  },
  'menu-items': {
    view: 'admin.menu-items.view',
    create: 'admin.menu-items.create',
    update: 'admin.menu-items.update',
    delete: 'admin.menu-items.delete',
  },
  'quick-stock': {
    view: 'admin.quick-stock.view',
    create: 'admin.quick-stock.update',
    update: 'admin.quick-stock.update',
    delete: 'admin.quick-stock.update',
  },
  'order-list': {
    view: 'admin.order-list.view',
    create: 'admin.order-list.create',
    update: 'admin.order-list.update',
    delete: 'admin.order-list.delete',
  },
  incidents: {
    view: 'admin.incidents.view',
    create: 'admin.incidents.create',
    update: 'admin.incidents.update',
    delete: 'admin.incidents.delete',
  },
  'customer-demands': {
    view: 'admin.customer-demands.view',
    create: 'admin.customer-demands.create',
    update: 'admin.customer-demands.update',
    delete: 'admin.customer-demands.delete',
  },
  'live-visitors': {
    view: 'admin.dashboard.view',
  },
  'content-calendar': {
    view: 'admin.content-calendar.view',
    occasionsCreate: 'admin.content-calendar.occasions-create',
    occasionsUpdate: 'admin.content-calendar.occasions-update',
    occasionsDelete: 'admin.content-calendar.occasions-delete',
    campaignsManage: 'admin.content-calendar.campaigns-manage',
    contentCreate: 'admin.content-calendar.content-create',
    contentUpdate: 'admin.content-calendar.content-update',
    contentApprove: 'admin.content-calendar.content-approve',
    tasksManage: 'admin.content-calendar.tasks-manage',
    reportsView: 'admin.content-calendar.reports-view',
    settingsManage: 'admin.content-calendar.settings-manage',
    smsManage: 'admin.content-calendar.sms-manage',
  },
  'option-templates': {
    view: 'admin.option-templates.view',
    create: 'admin.option-templates.create',
    update: 'admin.option-templates.update',
    delete: 'admin.option-templates.delete',
  },
  addons: {
    view: 'admin.addons.view',
    create: 'admin.addons.create',
    update: 'admin.addons.update',
    delete: 'admin.addons.delete',
  },
  discounts: {
    view: 'admin.discounts.view',
    create: 'admin.discounts.create',
    update: 'admin.discounts.update',
    delete: 'admin.discounts.delete',
  },
  modifiers: {
    view: 'admin.modifiers.view',
    create: 'admin.modifiers.create',
    update: 'admin.modifiers.update',
    delete: 'admin.modifiers.delete',
  },
  'drink-builder': {
    view: 'admin.drink-builder.view',
    create: 'admin.drink-builder.create',
    update: 'admin.drink-builder.update',
    delete: 'admin.drink-builder.delete',
  },
  ingredients: {
    view: 'admin.ingredients.view',
    create: 'admin.ingredients.create',
    update: 'admin.ingredients.update',
    delete: 'admin.ingredients.delete',
  },
  recipes: {
    view: 'admin.recipes.view',
    create: 'admin.recipes.create',
    update: 'admin.recipes.update',
    delete: 'admin.recipes.delete',
  },
  'product-wiki': {
    view: 'admin.product-wiki.view',
    update: 'admin.product-wiki.update',
  },
  blog: {
    view: 'admin.blog.view',
    create: 'admin.blog.create',
    update: 'admin.blog.update',
    delete: 'admin.blog.delete',
  },
  inventory: {
    view: 'admin.inventory.view',
    create: 'admin.inventory.create',
    update: 'admin.inventory.update',
  },
  'inventory-purchases': {
    view: 'admin.inventory-purchases.view',
    create: 'admin.inventory-purchases.create',
  },
  warehouses: {
    view: 'admin.warehouses.view',
    create: 'admin.warehouses.create',
    update: 'admin.warehouses.update',
    delete: 'admin.warehouses.delete',
  },
  'warehouse-vouchers': {
    view: 'admin.warehouse-vouchers.view',
    create: 'admin.warehouse-vouchers.create',
    update: 'admin.warehouse-vouchers.update',
  },
  production: {
    view: 'admin.production.view',
    create: 'admin.production.create',
  },
  'record-sale': {
    view: 'admin.record-sale.view',
    create: 'admin.record-sale.create',
  },
  orders: {
    view: 'admin.orders.view',
    update: 'admin.orders.update',
    delete: 'admin.orders.delete',
    changePaymentMethod: 'admin.orders.change-payment-method',
  },
  pos: {
    view: 'admin.pos.view',
    create: 'admin.pos.create',
    update: 'admin.pos.update',
    delete: 'admin.pos.delete',
    pay: 'admin.pos.pay',
    applyDiscount: 'admin.pos.apply-discount',
    managerNote: 'admin.pos.manager-note',
  },
  accounting: {
    view: 'admin.accounting.view',
    create: 'admin.accounting.create',
    update: 'admin.accounting.update',
  },
  'site-settings': {
    view: 'admin.site-settings.view',
    update: 'admin.site-settings.update',
  },
  landing: {
    view: 'admin.site-settings.view',
    update: 'admin.site-settings.update',
  },
  monitoring: {
    view: 'admin.site-settings.view',
    update: 'admin.site-settings.update',
  },
  backups: {
    view: 'admin.backups.view',
    download: 'admin.backups.download',
    update: 'admin.backups.manage',
    manage: 'admin.backups.manage',
  },
  security: {
    view: 'admin.security.view',
    manage: 'admin.security.manage',
  },
  tooltips: {
    view: 'admin.tooltips.view',
    update: 'admin.tooltips.update',
  },
  'special-routes': {
    view: 'admin.special-routes.view',
    update: 'admin.special-routes.update',
  },
  'system-logs': {
    view: 'admin.system-logs.view',
    delete: 'admin.system-logs.delete',
  },
  'sms-dashboard': {
    view: 'admin.sms.view-dashboard',
    sendSingle: 'admin.sms.send-single',
    viewHistory: 'admin.sms.view-history',
  },
  'sms-send': {
    view: 'admin.sms.send-single',
  },
  'sms-bulk': {
    view: 'admin.sms.send-bulk',
    cancelCampaign: 'admin.sms.cancel-campaign',
    exportReports: 'admin.sms.export-reports',
  },
  'sms-contacts': {
    view: 'admin.sms.manage-contacts',
    exportReports: 'admin.sms.export-reports',
  },
  'sms-groups': {
    view: 'admin.sms.manage-groups',
  },
  'sms-templates': {
    view: 'admin.sms.manage-templates',
    sendSingle: 'admin.sms.send-single',
  },
  'sms-history': {
    view: 'admin.sms.view-history',
    exportReports: 'admin.sms.export-reports',
    cancelCampaign: 'admin.sms.cancel-campaign',
    sendSingle: 'admin.sms.send-single',
  },
  'sms-providers': {
    view: 'admin.sms.manage-providers',
  },
  'sms-settings': {
    view: 'admin.sms.manage-settings',
  },
  uploads: {
    create: 'admin.uploads.create',
  },
  'admin-users': {
    view: 'admin.users.view',
    create: 'admin.users.create',
    update: 'admin.users.update',
    delete: 'admin.users.delete',
    managePermissions: 'admin.users.manage-permissions',
  },
  'activity-log': {
    view: 'admin.activity-logs.view',
    delete: 'admin.activity-logs.delete',
  },
  'ai-assistant': {
    view: 'admin.ai-agent.use',
    use: 'admin.ai-agent.use',
    manage: 'admin.ai-agent.manage',
    logs: 'admin.ai-agent.logs',
  },
}

export function viewPermissionForRoute(routeId) {
  if (routeId === 'admin-users') {
    return PERMISSIONS['admin-users'].view
  }

  if (routeId === 'overview') {
    return PERMISSIONS.dashboard.view
  }

  if (routeId === 'discount-reports' || routeId === 'discount-security') {
    return PERMISSIONS.discounts.view
  }

  if (routeId === 'warehouse-vouchers') {
    return PERMISSIONS['warehouse-vouchers'].view
  }

  if (routeId === 'external-sources') {
    return PERMISSIONS.pos.view
  }

  if (routeId === 'smart-packaging') {
    return PERMISSIONS.pos.view
  }

  if (routeId === 'payment-methods') {
    return PERMISSIONS['site-settings'].view
  }

  return PERMISSIONS[routeId]?.view ?? null
}

export function hasPermission(session, permission) {
  if (!session?.token) {
    return false
  }

  if (session.isSuperAdmin) {
    return true
  }

  if (!permission) {
    return false
  }

  return (session.permissions ?? []).includes(permission)
}

export function hasAnyPermission(session, permissions = []) {
  return permissions.some((permission) => hasPermission(session, permission))
}

export function canViewRoute(session, routeId) {
  if (routeId === 'ai-assistant') {
    return hasAnyPermission(session, [
      PERMISSIONS['ai-assistant'].use,
      PERMISSIONS['ai-assistant'].manage,
      PERMISSIONS['ai-assistant'].logs,
    ])
  }

  if (routeId === 'sms-center') {
    return hasAnyPermission(session, [
      PERMISSIONS['sms-dashboard'].view,
      PERMISSIONS['sms-send'].view,
      PERMISSIONS['sms-bulk'].view,
      PERMISSIONS['sms-contacts'].view,
      PERMISSIONS['sms-groups'].view,
      PERMISSIONS['sms-templates'].view,
      PERMISSIONS['sms-history'].view,
      PERMISSIONS['sms-providers'].view,
      PERMISSIONS['sms-settings'].view,
    ])
  }

  return hasPermission(session, viewPermissionForRoute(routeId))
}

export function getAccessibleRoutes(session, routes) {
  return routes.filter((route) => canViewRoute(session, route.id))
}

export function getDefaultRoutePath(session, routes) {
  const accessible = getAccessibleRoutes(session, routes)
  return accessible[0]?.path ?? null
}

export function canManageSection(session, routeId) {
  const sectionPermissions = PERMISSIONS[routeId]
  if (!sectionPermissions || session?.isSuperAdmin) {
    return Boolean(session?.isSuperAdmin)
  }

  return Object.entries(sectionPermissions)
    .filter(([action]) => action !== 'view')
    .some(([, permission]) => hasPermission(session, permission))
}

export function canUsePosActions(session) {
  if (session?.isSuperAdmin) {
    return true
  }

  return hasAnyPermission(session, [
    PERMISSIONS.pos.create,
    PERMISSIONS.pos.update,
    PERMISSIONS.pos.pay,
    PERMISSIONS.orders.update,
  ])
}

export function canSubmitPosOrder(session, orderId) {
  if (session?.isSuperAdmin) {
    return true
  }

  if (orderId) {
    return hasAnyPermission(session, [
      PERMISSIONS.pos.update,
      PERMISSIONS.pos.create,
      PERMISSIONS.pos.pay,
      PERMISSIONS.orders.update,
    ])
  }

  return hasAnyPermission(session, [
    PERMISSIONS.pos.create,
    PERMISSIONS.pos.pay,
    PERMISSIONS.orders.update,
  ])
}
