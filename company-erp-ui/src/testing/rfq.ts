import type { EnquiryLinePlan, EnquirySupplierPlan, RfqEnquiryPlan } from '../app/features/operations/rfqs/rfq-enquiry-models';
import type { RfqDetail, RfqImportDetail, RfqLineDetail } from '../app/features/operations/rfqs/rfq-models';

/** One line of an RFQ as the API sends it: a bolt with an item, a unit and two suppliers (by ID), unless the test says otherwise. */
export function rfqLineDetail(id: number, overrides: Partial<RfqLineDetail> = {}): RfqLineDetail {
  return {
    id: 30 + id,
    lineNumber: id,
    customerLineReference: `${id}0`,
    itemId: 4,
    itemCode: 'SED-I004',
    itemName: 'Hex bolt M8',
    customerMaterialNumber: 'AE-100',
    description: `Hex bolt M8 x ${id}0`,
    quantity: 12.5,
    unitId: 2,
    unitCode: 'PCS',
    unitName: 'Pieces',
    requiredDate: '2026-12-15',
    specification: 'Stainless steel.',
    manufacturerName: 'Acme Fasteners',
    partNumber: 'AF-100',
    details: [{ label: 'Tag no.', value: 'P-101' }],
    suppliers: {
      basis: 'manufacturer',
      suppliers: [
        { id: 3, code: 'SED-S003' },
        { id: 8, code: 'SED-S008' },
      ],
    },
    ...overrides,
  };
}

/** A draft RFQ with two lines and a file, as the API sends it: version 41, nothing missing, nobody to approve it yet. */
export function rfqDetail(overrides: Partial<RfqDetail> = {}): RfqDetail {
  return {
    id: 7,
    number: 'RFQ-26-00001',
    status: 'draft',
    isChangeable: true,
    customerId: 11,
    customerCode: 'SED-C001',
    customerName: 'Acme Energy LLC',
    customerRfqNumber: '6000158172',
    rfqDate: '2026-12-01',
    title: 'Pumps for the plant',
    buyerName: 'Aisha',
    buyerEmail: 'aisha@acme.test',
    currency: 'USD',
    incoterm: 'DAP',
    incotermPlace: 'Abu Dhabi',
    shipTo: 'Mussafah yard',
    remarks: 'Urgent',
    createdByName: 'Aisha Khan',
    approverRoleName: null,
    returnReason: null,
    statusChangedAt: null,
    statusChangedByName: null,
    canApprove: false,
    submitProblems: [],
    lines: [rfqLineDetail(1), rfqLineDetail(2)],
    files: [{ id: 9, fileName: 'enquiry.pdf', contentType: 'application/pdf', size: 2048 }],
    import: null,
    branchId: 5,
    branchName: 'Stream Energy',
    isDeleted: false,
    createdAt: '2026-12-01T09:00:00Z',
    modifiedAt: null,
    version: 41,
    ...overrides,
  };
}

/** The RFQ once it has been submitted to the role "Buyers" by Aisha Khan: it cannot be changed, and the person asking may approve it when `canApprove`. */
export function submittedRfq(overrides: Partial<RfqDetail> = {}): RfqDetail {
  return rfqDetail({
    status: 'submitted',
    isChangeable: false,
    approverRoleName: 'Buyers',
    statusChangedAt: '2026-12-12T09:30:00Z',
    statusChangedByName: 'Aisha Khan',
    version: 42,
    ...overrides,
  });
}

/** How a reading of the customer's files went: ready, with something to check. */
export function rfqReading(overrides: Partial<RfqImportDetail> = {}): RfqImportDetail {
  return {
    id: 5,
    status: 'ready',
    rfqId: 7,
    reader: 'SAP RFQ form',
    needsCheck: true,
    isChecked: false,
    warnings: [
      { code: 'rfq_read.title_from_name', severity: 'check', message: 'The title of the RFQ was taken from the name of a file. Check it.', line: null },
      { code: 'rfq_import.unit_missing', severity: 'warning', message: 'Line 2 has no unit. Choose one.', line: 2 },
      { code: 'rfq_import.matched', severity: 'info', message: 'The customer is Acme Energy LLC.', line: null },
    ],
    errorCode: null,
    errorMessage: null,
    ...overrides,
  };
}

/** One line of the Suppliers tab: asked about by default, found through the item. */
export function enquiryLine(id: number, overrides: Partial<EnquiryLinePlan> = {}): EnquiryLinePlan {
  return {
    rfqLineId: 30 + id,
    lineNumber: id,
    itemCode: `SED-I00${id}`,
    description: `Hex bolt M8 x ${id}0`,
    quantity: 12.5,
    unitCode: 'PCS',
    included: true,
    basis: 'item',
    ...overrides,
  };
}

/** One supplier of the Suppliers tab, by ID only: offered, saved and not sent, with two lines. */
export function enquirySupplier(id: number, overrides: Partial<EnquirySupplierPlan> = {}): EnquirySupplierPlan {
  return {
    supplierId: id,
    supplierCode: `SED-S00${id}`,
    enquiryId: 60 + id,
    status: 'not_sent',
    canBeSent: true,
    cannotBeSentBecause: null,
    sentAt: null,
    sentByName: null,
    attempts: 0,
    lastError: null,
    subject: 'Request for quotation RFQ-26-00001',
    body: 'Please quote for the items in the attached sheet.',
    hasOwnText: false,
    hasSheet: false,
    lines: [enquiryLine(1), enquiryLine(2)],
    warnings: [],
    ...overrides,
  };
}

/** The Suppliers tab of an approved RFQ numbered RFQ-26-00001: two suppliers, one line nobody can be asked about. */
export function enquiryPlan(overrides: Partial<RfqEnquiryPlan> = {}): RfqEnquiryPlan {
  return {
    rfqStatus: 'approved',
    isOpen: true,
    canSend: true,
    subject: 'Request for quotation RFQ-26-00001',
    body: 'Please quote for the items in the attached sheet.',
    replyBy: '2027-01-15',
    hasSavedText: false,
    defaultSubject: 'Request for quotation RFQ-26-00001',
    defaultBody: 'Please quote for the items in the attached sheet.',
    suppliers: [enquirySupplier(3), enquirySupplier(8)],
    uncovered: [{ rfqLineId: 39, lineNumber: 3, description: 'Gasket 40 mm', reason: 'no_supplier' }],
    version: 6,
    ...overrides,
  };
}
