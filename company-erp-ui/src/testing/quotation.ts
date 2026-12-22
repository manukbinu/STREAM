import type {
  QuotationDetail,
  QuotationDraft,
  QuotationFile,
  QuotationLine,
  QuotationMail,
  QuotationSummary,
  QuotationVersion,
  RevisionDraft,
} from '../app/features/operations/supplier-quotations/quotation-models';

/**
 * Suppliers' quotations as the server describes them, with a made-up company, supplier and items. What a test is about is given as overrides; everything else is an ordinary quotation: the
 * original was sent, answered by nobody yet, for two items.
 */
export function quotationLine(number: number, overrides: Partial<QuotationLine> = {}): QuotationLine {
  return {
    number,
    rfqLineId: 100 + number,
    itemId: 40 + number,
    itemCode: `ITM-00${number}`,
    description: `Pump ${number}`,
    specification: null,
    manufacturerName: 'Example Works',
    partNumber: `P-${number}`,
    quantity: 10 * number,
    unitId: 7,
    unitCode: 'EA',
    requiredDate: null,
    certificates: [],
    changes: [],
    unitPrice: null,
    currency: null,
    deliveryDays: null,
    countryOfOrigin: null,
    offeredManufacturer: null,
    offeredPartNumber: null,
    remarks: null,
    previousUnitPrice: null,
    previousCurrency: null,
    ...overrides,
  };
}

/** An item with a price: 12.50 USD each, in 30 days, unless told otherwise. */
export const pricedLine = (number: number, overrides: Partial<QuotationLine> = {}): QuotationLine => quotationLine(number, { unitPrice: 12.5, currency: 'USD', deliveryDays: 30, ...overrides });

export function quotationVersion(number: number, overrides: Partial<QuotationVersion> = {}): QuotationVersion {
  return {
    number,
    subject: `Request for quotation RFQ-26-00001${number === 0 ? '' : `, Revision ${number}`}`,
    body: 'Please quote for the items in the attached sheet.',
    replyBy: null,
    currency: 'USD',
    deliveryTerms: null,
    madeByName: 'Ada Lovelace',
    madeAt: '2026-12-12T09:41:00+00:00',
    sending: 'sent',
    sentAt: '2026-12-12T09:41:00+00:00',
    sentByName: 'Ada Lovelace',
    attempts: 1,
    lastError: null,
    canSend: false,
    cannotSendBecause: null,
    canRemove: false,
    canAnswer: true,
    isAnswered: false,
    supplierReference: null,
    validUntil: null,
    remarks: null,
    answeredAt: null,
    answeredByName: null,
    pricesFromFileId: null,
    notes: [],
    askedDifferently: [],
    leftOut: [],
    warnings: [],
    lines: [quotationLine(1), quotationLine(2)],
    totals: [],
    rowVersion: 50 + number,
    ...overrides,
  };
}

/** A revision that has been made and waits to be sent. */
export const waitingRevision = (number: number, overrides: Partial<QuotationVersion> = {}): QuotationVersion =>
  quotationVersion(number, { sending: 'not_sent', sentAt: null, sentByName: null, attempts: 0, canSend: true, canRemove: true, ...overrides });

export function quotationFile(id: number, overrides: Partial<QuotationFile> = {}): QuotationFile {
  return {
    id,
    fileName: `file-${id}.pdf`,
    contentType: 'application/pdf',
    sizeBytes: 2048,
    kind: 'mail',
    versionNumber: 0,
    mailId: null,
    answersRevision: null,
    canUsePrices: false,
    fillsVersion: null,
    canRecordAsRevision: false,
    ...overrides,
  };
}

/** Our own sheet, filled in by the supplier and sent back: its prices can be put into the version it was made for, and kept as a revision. */
export const answeredSheet = (id: number, overrides: Partial<QuotationFile> = {}): QuotationFile =>
  quotationFile(id, {
    fileName: `sheet-${id}.xlsx`,
    contentType: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',
    answersRevision: 0,
    canUsePrices: true,
    fillsVersion: 0,
    canRecordAsRevision: true,
    ...overrides,
  });

export function quotationMail(id: number, overrides: Partial<QuotationMail> = {}): QuotationMail {
  return {
    id,
    versionNumber: 0,
    direction: 'received',
    at: '2026-12-14T08:15:00+00:00',
    senderName: 'Sam Seller',
    senderAddress: 'sam@example-supplies.test',
    subject: `RE: Request for quotation RFQ-26-00001 [Ref ${id}]`,
    text: 'Please find our offer attached.',
    textIsCut: false,
    senderIsUnknown: false,
    senderCheckFailed: false,
    notes: [],
    files: [],
    ...overrides,
  };
}

export function quotationDetail(overrides: Partial<QuotationDetail> = {}): QuotationDetail {
  const versions = overrides.versions ?? [quotationVersion(0)];
  return {
    id: 5,
    number: 'SQ-26-00001',
    rfqId: 7,
    rfqNumber: 'RFQ-26-00001',
    rfqTitle: 'Pumps',
    rfqStatus: 'sent',
    supplierId: 3,
    supplierCode: 'SED-S003',
    supplierName: 'Example Supplies LLC',
    status: 'new',
    source: 'mail',
    receivedAt: '2026-12-14T08:15:00+00:00',
    createdByName: null,
    createdAt: '2026-12-14T08:16:00+00:00',
    checkedAt: null,
    checkedByName: null,
    latestRevision: versions[versions.length - 1].number,
    versions,
    mails: [],
    files: [],
    branchId: 5,
    branchName: 'Example Branch',
    isDeleted: false,
    canReviseAndSend: true,
    version: 9,
    ...overrides,
  };
}

/** One that came by mail, from somebody nobody could tell. */
export const unknownSupplier = (overrides: Partial<QuotationDetail> = {}): QuotationDetail =>
  quotationDetail({
    supplierId: null,
    supplierCode: null,
    supplierName: null,
    status: 'supplier_to_choose',
    versions: [quotationVersion(0, { canAnswer: false, sending: 'recorded', sentAt: null, sentByName: null })],
    mails: [quotationMail(1, { senderIsUnknown: true })],
    ...overrides,
  });

export function quotationSummary(id: number, overrides: Partial<QuotationSummary> = {}): QuotationSummary {
  return {
    id,
    number: `SQ-26-0000${id}`,
    rfqId: 7,
    rfqNumber: 'RFQ-26-00001',
    supplierId: 3,
    supplierCode: 'SED-S003',
    supplierName: 'Example Supplies LLC',
    status: 'new',
    latestRevision: 0,
    receivedAt: '2026-12-14T08:15:00+00:00',
    itemCount: 2,
    pricedCount: 2,
    totals: [{ currency: 'USD', amount: 1250.5 }],
    createdAt: '2026-12-14T08:16:00+00:00',
    createdByName: null,
    branchId: 5,
    branchName: 'Example Branch',
    isDeleted: false,
    version: 1,
    ...overrides,
  };
}

/** What the window for a new quotation starts from: what this supplier was asked. */
export function quotationDraft(overrides: Partial<QuotationDraft> = {}): QuotationDraft {
  return {
    rfqId: 7,
    rfqNumber: 'RFQ-26-00001',
    supplierId: 3,
    supplierCode: 'SED-S003',
    supplierName: 'Example Supplies LLC',
    wasAsked: true,
    currency: 'USD',
    replyBy: null,
    deliveryTerms: null,
    lines: [quotationLine(1), quotationLine(2)],
    existingId: null,
    existingNumber: null,
    ...overrides,
  };
}

/** What the window for a new revision starts from: the original, and another supplier that was asked. */
export function revisionDraft(overrides: Partial<RevisionDraft> = {}): RevisionDraft {
  return {
    quotationId: 5,
    number: 1,
    subject: 'RFQ-26-00001, Revision 1',
    body: 'Please quote again. Reply by 12 January 2027.',
    replyBy: '2027-01-12',
    currency: 'USD',
    deliveryTerms: 'FCA',
    lines: [quotationLine(1), quotationLine(2)],
    canSend: true,
    cannotSendBecause: null,
    others: [
      { supplierId: 8, code: 'SED-S008', name: 'Sample Trading FZE', quotationId: null, quotationNumber: null, nextNumber: 1, cannotSendBecause: null },
      { supplierId: 9, code: 'SED-S009', name: 'Silent Supplier LLC', quotationId: null, quotationNumber: null, nextNumber: 1, cannotSendBecause: 'This supplier has no email address on record.' },
    ],
    ...overrides,
  };
}
