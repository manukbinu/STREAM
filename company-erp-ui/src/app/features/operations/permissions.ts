/**
 * The permission codes of the Operations screens, as the server writes them (CompanyERP/BuildingBlocks/Contracts/Authorization). The
 * screens use them to show or hide what the person may do; the server refuses what they may not, whatever the screen shows.
 */
const records = (page: string) => ({
  view: `${page}.view`,
  create: `${page}.create`,
  edit: `${page}.edit`,
  delete: `${page}.delete`,
  restore: `${page}.restore`,
});

export const OPERATIONS_PERMISSIONS = {
  customer: records('operations.basic.customers.customer'),
  supplier: records('operations.basic.suppliers.supplier'),
  paymentSchedule: records('operations.basic.payment-schedules.payment-schedule'),
  terms: records('operations.basic.terms-and-conditions.terms-and-conditions'),
  documentType: records('operations.basic.document-types.document-type'),
  branchSettings: {
    view: 'operations.settings.branch-settings.branch-settings.view',
    edit: 'operations.settings.branch-settings.branch-settings.edit',
  },
} as const;
