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

const RFQ = 'operations.activity.rfqs.rfq';

export const OPERATIONS_PERMISSIONS = {
  /** An RFQ has the actions of a record and three more: sending its enquiries, and making it (and the list of RFQs) into a file to print or to keep. */
  rfq: { ...records(RFQ), send: `${RFQ}.send`, export: `${RFQ}.export`, print: `${RFQ}.print` },
  customer: records('operations.basic.customers.customer'),
  supplier: records('operations.basic.suppliers.supplier'),
  paymentSchedule: records('operations.basic.payment-schedules.payment-schedule'),
  terms: records('operations.basic.terms-and-conditions.terms-and-conditions'),
  documentType: records('operations.basic.document-types.document-type'),
  branchSettings: {
    view: 'operations.settings.branch-settings.branch-settings.view',
    edit: 'operations.settings.branch-settings.branch-settings.edit',
  },
  /** Who approves RFQs: the page that holds the choice. (Whether a person may approve one is decided by the role, never by a permission.) */
  rfqSettings: {
    view: 'operations.settings.rfq-settings.rfq-settings.view',
    edit: 'operations.settings.rfq-settings.rfq-settings.edit',
  },
  /** Each person's own mail (docs/adr/0054): a page to find it from here. What it saves is the person's own, so there is nothing to grant but seeing the page. */
  mailConfiguration: {
    view: 'operations.settings.mail-configuration.mail-configuration.view',
  },
} as const;
