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
const PRINCIPAL_DOCUMENTS = 'operations.activity.rfqs.principal-documents';
const SUPPLIER_QUOTATION = 'operations.activity.supplier-quotations.supplier-quotation';
const PRICE_COMPARISON = 'operations.activity.price-comparisons.price-comparison';
const COST_SHEET = 'operations.activity.cost-sheets.cost-sheet';
const PROPOSAL = 'operations.activity.proposals.proposal';

export const OPERATIONS_PERMISSIONS = {
  /** An RFQ has the actions of a record and three more: sending its enquiries, and making it (and the list of RFQs) into a file to print or to keep. */
  rfq: { ...records(RFQ), send: `${RFQ}.send`, export: `${RFQ}.export`, print: `${RFQ}.print` },
  /**
   * The principal's documents of an RFQ (docs/adr/0059): a right of its own, because they say who the principal is and what it quoted. It is the right to see the tab and to
   * change what is in it; the screen still opens an RFQ for changing only for a person who may edit RFQs.
   */
  principalDocuments: { view: `${PRINCIPAL_DOCUMENTS}.view`, edit: `${PRINCIPAL_DOCUMENTS}.edit` },
  /**
   * What suppliers quote (docs/adr/0067): the actions of a record, and making the list into a file to print or to keep. It is the right to see prices, mails and files; sending a revision to a
   * supplier is the RFQ's `send`, whichever window it is done from.
   */
  supplierQuotation: { ...records(SUPPLIER_QUOTATION), export: `${SUPPLIER_QUOTATION}.export`, print: `${SUPPLIER_QUOTATION}.print` },
  /**
   * The suppliers' prices side by side (docs/adr/0069): the actions of a record, and making the list or one of them into a file to print or to keep. Completing one and changing it again are changes,
   * so they go with `edit`.
   */
  priceComparison: { ...records(PRICE_COMPARISON), export: `${PRICE_COMPARISON}.export`, print: `${PRICE_COMPARISON}.print` },
  /**
   * What the customer is asked, and what is earned on it (docs/adr/0070): the actions of a record, and making the list or one of them into a file. It is the right to see the profit. Submitting one and
   * taking it back are changes, so they go with `edit`; who approves one is decided by the role the company has chosen, never by a permission.
   */
  costSheet: { ...records(COST_SHEET), export: `${COST_SHEET}.export`, print: `${COST_SHEET}.print` },
  /**
   * What the customer is offered (docs/adr/0071): the actions of a record, making the list into a file, and three more. `send` covers sending it by mail and saying that it was sent another way,
   * `finalise` both ways it can end (finalised, or not accepted), and `reopen` opening it again after that. A revision is a change, so it goes with `edit`.
   */
  proposal: {
    ...records(PROPOSAL),
    send: `${PROPOSAL}.send`,
    finalise: `${PROPOSAL}.finalise`,
    reopen: `${PROPOSAL}.reopen`,
    export: `${PROPOSAL}.export`,
    print: `${PROPOSAL}.print`,
  },
  customer: records('operations.basic.customers.customer'),
  supplier: { ...records('operations.basic.suppliers.supplier'), export: 'operations.basic.suppliers.supplier.export', print: 'operations.basic.suppliers.supplier.print' },
  paymentSchedule: records('operations.basic.payment-schedules.payment-schedule'),
  terms: records('operations.basic.terms-and-conditions.terms-and-conditions'),
  documentType: records('operations.basic.document-types.document-type'),
  supplierCategory: records('operations.basic.supplier-categories.supplier-category'),
  rfqType: records('operations.basic.rfq-types.rfq-type'),
  chargeType: records('operations.basic.charge-types.charge-type'),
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
