import type { EnquiryLinePlan, EnquirySender, EnquirySupplierPlan, RfqEnquiryPlan } from '../app/features/operations/rfqs/rfq-enquiry-models';
import { of } from 'rxjs';
import { vi } from 'vitest';
import {
  EMPTY_BID,
  EMPTY_PRINCIPAL,
  type RfqBid,
  type RfqBidAdditionalDocument,
  type RfqBidDocument,
  type RfqPrincipal,
  type RfqPrincipalDocument,
} from '../app/features/operations/rfqs/rfq-bid-models';
import type { RfqDetail, RfqImportDetail, RfqLineDetail } from '../app/features/operations/rfqs/rfq-models';

/** One line of an RFQ as the API sends it: a bolt with an item, a unit and two suppliers (by ID and name), unless the test says otherwise. */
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
    certificates: [],
    suppliers: {
      basis: 'manufacturer',
      suppliers: [
        { id: 3, code: 'SED-S003', name: 'Example Supplies LLC' },
        { id: 8, code: 'SED-S008', name: 'Sample Trading FZE' },
      ],
    },
    ...overrides,
  };
}

/** The technical details and the bidder ICV of an RFQ nobody has answered yet, as the API sends them: version 0, nothing attached. */
export function rfqBid(overrides: Partial<RfqBid> = {}): RfqBid {
  return { ...EMPTY_BID, ...overrides };
}

/** A document of the bid: the technical bid details (3.3), a PDF of 3 kB, unless the test says otherwise. */
export function bidDocument(id: number, overrides: Partial<RfqBidDocument> = {}): RfqBidDocument {
  return { id, kind: 'technical_bid', fileName: 'tech-bid.pdf', contentType: 'application/pdf', size: 3072, ...overrides };
}

/** An additional document of the technical details: a price breakdown by its document type, a PDF of 51 kB called datasheet.pdf, unless the test says otherwise. */
export function additionalDocument(id: number, overrides: Partial<RfqBidAdditionalDocument> = {}): RfqBidAdditionalDocument {
  return { id, kind: 'technical_additional', documentTypeId: 5, documentType: 'Price Breakdown', fileName: 'datasheet.pdf', contentType: 'application/pdf', size: 52_224, ...overrides };
}

/** The principal's part of an RFQ nobody has filled in yet, as the API sends it: version 0, nothing attached. */
export function rfqPrincipal(overrides: Partial<RfqPrincipal> = {}): RfqPrincipal {
  return { ...EMPTY_PRINCIPAL, ...overrides };
}

/** A document of the principal: a quotation, a PDF of 240 kB. It has no file name: the server does not say one. */
export function principalDocument(id: number, overrides: Partial<RfqPrincipalDocument> = {}): RfqPrincipalDocument {
  return { id, documentTypeId: 4, documentType: 'Principal Quotation', contentType: 'application/pdf', size: 245_760, ...overrides };
}

/**
 * What the RFQ API answers about the bid, for a spec of the window: an empty principal part, two document types to choose from, and the addresses of the documents. The calls
 * that save are mocks that answer nothing: a spec that cares sets them up.
 */
export function bidApi() {
  return {
    principal: vi.fn(() => of(rfqPrincipal())),
    documentTypes: vi.fn(() =>
      of([
        { id: 4, name: 'Principal Quotation' },
        { id: 5, name: 'Price Breakdown' },
      ]),
    ),
    saveBid: vi.fn(),
    savePrincipal: vi.fn(),
    uploadBidFile: vi.fn(),
    bidDocumentUrl: (rfqId: number, documentId: number) => `/api/v1/operations/rfqs/${rfqId}/bid-documents/${documentId}/file`,
    principalDocumentUrl: (rfqId: number, documentId: number) => `/api/v1/operations/rfqs/${rfqId}/principal/documents/${documentId}/file`,
  };
}

/** A draft RFQ with two lines and a file, as the API sends it: version 41, nothing missing, nobody to approve it yet, and no answers to the bid sheet. */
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
    bid: rfqBid(),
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
    certificateCodes: [],
    ...overrides,
  };
}

/** What the suppliers of the tests are called, by id. */
const SUPPLIER_NAMES: Readonly<Record<number, string>> = { 3: 'Example Supplies LLC', 8: 'Sample Trading FZE' };

/** What the server says of an enquiry or a revision that came back: the same words wherever it is shown. */
export const CAME_BACK = "It came back from at least one of the supplier's addresses. Check them in the supplier's record before you send it again.";

/** One supplier of the Suppliers tab, by ID and name: offered, saved and not sent, with two lines. */
export function enquirySupplier(id: number, overrides: Partial<EnquirySupplierPlan> = {}): EnquirySupplierPlan {
  return {
    supplierId: id,
    supplierCode: `SED-S00${id}`,
    supplierName: SUPPLIER_NAMES[id] ?? `Supplier ${id} LLC`,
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
    quotation: null,
    ...overrides,
  };
}

/** The company's mailbox, which enquiries leave from. */
export function enquirySender(overrides: Partial<EnquirySender> = {}): EnquirySender {
  return { address: 'quotes@example.test', name: 'Example Trading', canSend: true, problem: null, ...overrides };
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
