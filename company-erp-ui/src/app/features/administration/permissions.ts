/**
 * The permission codes of the Administration screens, as the server writes them (CompanyERP/BuildingBlocks/Contracts/Authorization). The
 * screens use them to show or hide what the person may do; the server refuses what they may not, whatever the screen shows.
 */
const records = (page: string) => ({
  view: `${page}.view`,
  create: `${page}.create`,
  edit: `${page}.edit`,
  delete: `${page}.delete`,
  restore: `${page}.restore`,
});

/**
 * A page whose records have a life cycle (a financial year or period: Draft, Open, Closed, Locked): the usual record actions, and the five
 * that move it along. Reopening has two, because a locked record takes a permission of its own to reopen (docs/adr/0017).
 */
const lifecycle = (page: string) => ({
  ...records(page),
  open: `${page}.open`,
  close: `${page}.close`,
  lock: `${page}.lock`,
  reopen: `${page}.reopen`,
  reopenLocked: `${page}.reopen-locked`,
});

export const ADMINISTRATION_PERMISSIONS = {
  company: records('administration.basic.companies.company'),
  branch: records('administration.basic.branches.branch'),
  country: records('administration.basic.countries.country'),
  user: records('administration.basic.users.user'),
  /** A person's roles, companies and branches: a permission of its own, apart from editing the person. */
  userAccess: { view: 'administration.basic.users.access.view', edit: 'administration.basic.users.access.edit' },
  role: records('administration.basic.roles.role'),
  /** What a role grants: a permission of its own, apart from editing the role, so that it can be given to centrally trusted administrators only. */
  rolePermissions: { view: 'administration.basic.roles.permissions.view', edit: 'administration.basic.roles.permissions.edit' },
  financialYear: lifecycle('administration.basic.financial-management.financial-year'),
  financialPeriod: lifecycle('administration.basic.financial-management.financial-period'),
  /** The activity log (Stage 7): reading it, and, not built yet, exporting and printing what it shows. Nothing in it is ever changed. */
  activityLog: {
    view: 'administration.activity.activity-logs.activity-log.view',
    export: 'administration.activity.activity-logs.activity-log.export',
    print: 'administration.activity.activity-logs.activity-log.print',
  },
  /** How the system sends email. */
  mailConfiguration: {
    view: 'administration.settings.mail-configuration.mail-configuration.view',
    edit: 'administration.settings.mail-configuration.mail-configuration.edit',
  },
  /** Opening the Deleted records screen; seeing and restoring a record take that record's own permissions. */
  deletedRecords: { view: 'administration.activity.deleted-records.deleted-record.view' },
} as const;
