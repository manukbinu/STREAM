import { formatInstant, toInstant, type StatusTone } from '@erp/ui';
import { supplierLabel } from '../record-parts/supplier-name';
import { formatQuantity } from '../rfqs/rfq-models';

/**
 * What suppliers quote for RFQs, as `/api/v1/operations/supplier-quotations` describes it (docs/adr/0067). A supplier has one quotation for an RFQ, in versions: the original enquiry is
 * version 0, and each revision keeps both what was asked and what was answered. A supplier is shown by its ID and name (docs/adr/0068); the address a mail came from is shown with that
 * mail and nowhere else.
 */

export type QuotationStatus = 'new' | 'checked' | 'revision_asked' | 'supplier_to_choose';

/** Where the asking of a version stands. `recorded`: nothing was, or is to be, sent for it (agreed by telephone, or new prices that came unasked). */
export type QuotationSending = 'recorded' | 'not_sent' | 'sending' | 'sent' | 'failed' | 'undelivered';

/** What the prices come to in one currency. The currency is null for prices whose currency nobody said. */
export interface QuotationTotal {
  readonly currency: string | null;
  readonly amount: number;
}

/** One quotation in the list. */
export interface QuotationSummary {
  readonly id: number;
  readonly number: string;
  readonly rfqId: number;
  readonly rfqNumber: string;
  readonly supplierId: number | null;
  readonly supplierCode: string | null;
  readonly supplierName: string | null;
  readonly status: QuotationStatus;
  /** The number of the latest version: 0 for the original. */
  readonly latestRevision: number;
  readonly receivedAt: string | null;
  readonly itemCount: number;
  /** How many of the items have a price: a total of fewer than all of them is not the whole. */
  readonly pricedCount: number;
  readonly totals: readonly QuotationTotal[];
  readonly createdAt: string;
  /** Null when the system made it from a mail. */
  readonly createdByName: string | null;
  readonly branchId: number;
  readonly branchName: string;
  readonly isDeleted: boolean;
  readonly version: number;
}

/** One item of a version: what was asked, what is asked differently from the version before, and what the supplier answers. */
export interface QuotationLine {
  /** Its number on the supplier's sheet, the same in every version. */
  readonly number: number;
  readonly rfqLineId: number | null;
  readonly itemId: number | null;
  readonly itemCode: string | null;
  readonly description: string;
  readonly specification: string | null;
  readonly manufacturerName: string | null;
  readonly partNumber: string | null;
  readonly quantity: number;
  readonly unitId: number | null;
  readonly unitCode: string | null;
  readonly requiredDate: string | null;
  readonly certificates: readonly { readonly id: number; readonly code: string; readonly name: string }[];
  /** What is asked differently from the version before, in the server's words: "Quantity was 10". */
  readonly changes: readonly string[];
  readonly unitPrice: number | null;
  readonly currency: string | null;
  readonly deliveryDays: number | null;
  readonly countryOfOrigin: string | null;
  readonly offeredManufacturer: string | null;
  readonly offeredPartNumber: string | null;
  readonly remarks: string | null;
  /** The last price the supplier gave for the item in an earlier version. */
  readonly previousUnitPrice: number | null;
  readonly previousCurrency: string | null;
}

/** Something pointed out when a sheet or a mail was read. */
export interface QuotationNote {
  readonly code: string;
  readonly message: string;
}

/** Where what would be sent names the customer. */
export interface QuotationWarning {
  readonly code: string;
  readonly where: string;
  readonly message: string;
}

export interface QuotationVersion {
  readonly number: number;
  readonly subject: string | null;
  readonly body: string | null;
  readonly replyBy: string | null;
  readonly currency: string | null;
  readonly deliveryTerms: string | null;
  readonly madeByName: string | null;
  readonly madeAt: string;
  readonly sending: QuotationSending;
  readonly sentAt: string | null;
  readonly sentByName: string | null;
  readonly attempts: number;
  readonly lastError: string | null;
  readonly canSend: boolean;
  readonly cannotSendBecause: string | null;
  /** The latest revision, never sent and never answered: it can be taken away. */
  readonly canRemove: boolean;
  /** The answers can still be put in or changed. */
  readonly canAnswer: boolean;
  readonly isAnswered: boolean;
  readonly supplierReference: string | null;
  readonly validUntil: string | null;
  readonly remarks: string | null;
  readonly answeredAt: string | null;
  readonly answeredByName: string | null;
  /** The supplier's sheet the prices were read from; null when a person typed them. */
  readonly pricesFromFileId: number | null;
  readonly notes: readonly QuotationNote[];
  /** What is asked differently beside the items, in words. */
  readonly askedDifferently: readonly string[];
  /** The numbers of the items that are no longer asked for. */
  readonly leftOut: readonly number[];
  readonly warnings: readonly QuotationWarning[];
  readonly lines: readonly QuotationLine[];
  readonly totals: readonly QuotationTotal[];
  /** Guards the answers: it goes with a change of them. */
  readonly rowVersion: number;
}

export type QuotationFileKind = 'mail' | 'person' | 'sheet';

export interface QuotationFile {
  readonly id: number;
  readonly fileName: string;
  readonly contentType: string;
  readonly sizeBytes: number;
  /** `mail`: it came with a mail. `person`: somebody attached it. `sheet`: the sheet that was sent to the supplier. */
  readonly kind: QuotationFileKind;
  /** Null for one that has only been uploaded. */
  readonly versionNumber: number | null;
  readonly mailId: number | null;
  /** When it is our own sheet, filled in by the supplier: the version the sheet was made for. */
  readonly answersRevision: number | null;
  readonly canUsePrices: boolean;
  readonly fillsVersion: number | null;
  readonly canRecordAsRevision: boolean;
}

/** What goes with having the prices of a file put in. */
export interface UsePricesInput {
  /** Keep them as a revision of their own, instead of putting them over what the version holds. */
  readonly asNewRevision: boolean;
  /** Of the version the file answers (`fillsVersion`), as the person was shown it. */
  readonly rowVersion: number;
}

export interface QuotationMail {
  readonly id: number;
  readonly versionNumber: number;
  readonly direction: 'received' | 'sent';
  readonly at: string;
  readonly senderName: string | null;
  readonly senderAddress: string | null;
  readonly subject: string;
  readonly text: string;
  readonly textIsCut: boolean;
  /** It came from an address the company did not write to. */
  readonly senderIsUnknown: boolean;
  /** The mail service could not confirm that it is from the address it names. */
  readonly senderCheckFailed: boolean;
  readonly notes: readonly QuotationNote[];
  readonly files: readonly QuotationFile[];
}

export interface QuotationDetail {
  readonly id: number;
  readonly number: string;
  readonly rfqId: number;
  readonly rfqNumber: string;
  readonly rfqTitle: string | null;
  readonly rfqStatus: string;
  readonly supplierId: number | null;
  readonly supplierCode: string | null;
  readonly supplierName: string | null;
  readonly status: QuotationStatus;
  readonly source: 'mail' | 'person';
  readonly receivedAt: string | null;
  readonly createdByName: string | null;
  readonly createdAt: string;
  readonly checkedAt: string | null;
  readonly checkedByName: string | null;
  readonly latestRevision: number;
  /** From the original on. */
  readonly versions: readonly QuotationVersion[];
  /** Oldest first. */
  readonly mails: readonly QuotationMail[];
  readonly files: readonly QuotationFile[];
  readonly branchId: number;
  readonly branchName: string;
  readonly isDeleted: boolean;
  /** The person may send a revision to suppliers (the right to send enquiries). */
  readonly canReviseAndSend: boolean;
  readonly version: number;
}

// --- what can be chosen when one is added by hand -------------------------------------------------------------------------------------

export interface QuotationRfqChoice {
  readonly id: number;
  readonly number: string;
  readonly title: string | null;
  readonly status: string;
}

export interface QuotationSupplierChoice {
  readonly id: number;
  readonly code: string;
  readonly name: string;
  /** An enquiry of this RFQ went to it. */
  readonly wasAsked: boolean;
  /** The quotation it already has for this RFQ: a supplier has one for an RFQ. */
  readonly quotationId: number | null;
  readonly quotationNumber: string | null;
}

/** What the form for a new quotation starts from: what this supplier was asked, or everything the RFQ asks for when it was not asked. */
export interface QuotationDraft {
  readonly rfqId: number;
  readonly rfqNumber: string;
  readonly supplierId: number;
  readonly supplierCode: string;
  readonly supplierName: string;
  readonly wasAsked: boolean;
  readonly currency: string | null;
  readonly replyBy: string | null;
  readonly deliveryTerms: string | null;
  readonly lines: readonly QuotationLine[];
  readonly existingId: number | null;
  readonly existingNumber: string | null;
}

/** What the supplier answers about one item. A new quotation names the item by the RFQ's line, an answer to a version by its number. */
export interface QuotationAnswerInput {
  readonly number?: number;
  readonly rfqLineId?: number | null;
  readonly unitPrice: number | null;
  readonly currency: string | null;
  readonly deliveryDays: number | null;
  readonly countryOfOrigin: string | null;
  readonly offeredManufacturer: string | null;
  readonly offeredPartNumber: string | null;
  readonly remarks: string | null;
}

interface QuotationAnswersInput {
  readonly supplierReference: string | null;
  readonly validUntil: string | null;
  readonly remarks: string | null;
}

export interface AddQuotationInput extends QuotationAnswersInput {
  readonly rfqId: number;
  readonly supplierId: number;
  readonly lines: readonly QuotationAnswerInput[];
  readonly fileIds: readonly number[];
}

/** The answers of one version. Files that are left out (null) stay as they are; an empty list takes away the ones a person attached. */
export interface SaveQuotationInput extends QuotationAnswersInput {
  readonly versionNumber: number;
  readonly rowVersion: number;
  readonly lines: readonly QuotationAnswerInput[] | null;
  readonly fileIds: readonly number[] | null;
}

// --- revisions ------------------------------------------------------------------------------------------------------------------------

/** What the window for a new revision starts from: the latest version, words to start with, and who else can get the same changes. */
export interface RevisionDraft {
  readonly quotationId: number;
  readonly number: number;
  readonly subject: string;
  readonly body: string;
  readonly replyBy: string | null;
  readonly currency: string | null;
  readonly deliveryTerms: string | null;
  readonly lines: readonly QuotationLine[];
  /** It can be sent to this supplier, by this person. */
  readonly canSend: boolean;
  readonly cannotSendBecause: string | null;
  readonly others: readonly RevisionOther[];
}

/** Another supplier that was asked for this RFQ, and could be sent the same changes. */
export interface RevisionOther {
  readonly supplierId: number;
  readonly code: string;
  readonly name: string;
  readonly quotationId: number | null;
  readonly quotationNumber: string | null;
  /** The number the revision would have for this supplier. */
  readonly nextNumber: number;
  readonly cannotSendBecause: string | null;
}

export interface RevisionLineInput {
  /** The number of an item of the version before; left out for an item that is added. */
  readonly number: number | null;
  readonly itemId: number | null;
  readonly description: string;
  readonly specification: string | null;
  readonly manufacturerName: string | null;
  readonly partNumber: string | null;
  readonly quantity: number;
  readonly unitId: number | null;
  readonly requiredDate: string | null;
}

export interface AddRevisionInput {
  /** The number of the latest version the person was looking at. */
  readonly after: number;
  readonly send: boolean;
  readonly subject: string | null;
  readonly body: string | null;
  readonly replyBy: string | null;
  readonly currency: string | null;
  readonly deliveryTerms: string | null;
  readonly lines: readonly RevisionLineInput[];
  readonly alsoSupplierIds: readonly number[];
  readonly acknowledgeWarnings: boolean;
}

/** One revision that was made. The first is of the quotation the person was in. */
export interface MadeRevision {
  readonly quotationId: number;
  readonly quotationNumber: string;
  readonly supplierId: number;
  readonly supplierCode: string;
  readonly supplierName: string;
  readonly number: number;
  readonly toBeSent: boolean;
  readonly warningCount: number;
}

export interface MadeRevisions {
  readonly made: readonly MadeRevision[];
  readonly quotation: QuotationDetail;
}

export interface RemovedRevision {
  /** A quotation that was only made to hold the revision went with it. */
  readonly quotationRemoved: boolean;
  readonly quotation: QuotationDetail | null;
}

// --- the limits the server holds it to -------------------------------------------------------------------------------------------------

export const MAX_SUPPLIER_REFERENCE = 100;
export const MAX_REMARKS = 2000;
export const MAX_DELIVERY_DAYS = 3650;
export const MAX_COUNTRY = 100;
export const MAX_MANUFACTURER = 200;
export const MAX_PART_NUMBER = 100;
/** The files a person can attach to one version. The ones that came by mail are not counted. */
export const MAX_PERSON_FILES = 20;
export const MAX_REVISION_SUBJECT = 300;
export const MAX_REVISION_BODY = 10_000;
export const MAX_DELIVERY_TERMS = 100;
export const MAX_DESCRIPTION = 300;
export const MAX_SPECIFICATION = 4000;
/** The most items one version can ask for: the server's own limit. */
export const MAX_REVISION_ITEMS = 2000;

// --- how it is said --------------------------------------------------------------------------------------------------------------------

export interface Said {
  readonly label: string;
  readonly tone: StatusTone;
}

export const QUOTATION_STATUSES: Readonly<Record<QuotationStatus, Said>> = {
  new: { label: 'New', tone: 'info' },
  checked: { label: 'Checked', tone: 'success' },
  revision_asked: { label: 'Revision asked', tone: 'neutral' },
  supplier_to_choose: { label: 'Supplier to choose', tone: 'warning' },
};

/** What a badge says of where a quotation stands: in words and a tone, never colour alone. */
export function quotationStatus(quotation: { readonly status: QuotationStatus; readonly isDeleted: boolean }): Said {
  return quotation.isDeleted ? { label: 'Deleted', tone: 'neutral' } : (QUOTATION_STATUSES[quotation.status] ?? { label: quotation.status, tone: 'neutral' });
}

const SENDINGS: Readonly<Record<QuotationSending, Said>> = {
  recorded: { label: 'Recorded, not sent', tone: 'neutral' },
  not_sent: { label: 'Not sent yet', tone: 'warning' },
  sending: { label: 'Sending', tone: 'info' },
  sent: { label: 'Sent', tone: 'success' },
  failed: { label: 'Not sent: it failed', tone: 'danger' },
  undelivered: { label: 'Could not be delivered', tone: 'danger' },
};

/** Where the asking of a version stands. The original of a supplier nobody wrote to was asked in some other way. */
export function versionSending(version: Pick<QuotationVersion, 'number' | 'sending'>): Said {
  return version.number === 0 && version.sending === 'recorded' ? { label: 'Not sent from here', tone: 'neutral' } : SENDINGS[version.sending];
}

/** "Original", "Revision 2": the one way a version is named. */
export const versionName = (number: number): string => (number === 0 ? 'Original' : `Revision ${number}`);

/** A moment as the person reads it, in their own time: "14 Dec 2026, 12:15". */
export function moment(value: string): string {
  const instant = toInstant(value);
  return instant === null ? value : formatInstant(instant);
}

/** "SED-V921 · COMEM S.p.A.", or null while the supplier is still to be chosen. */
export function supplierOf(quotation: { readonly supplierCode: string | null; readonly supplierName: string | null }): string | null {
  return quotation.supplierCode === null ? null : supplierLabel({ code: quotation.supplierCode, name: quotation.supplierName });
}

/** An amount with a comma for every thousand and as many decimals as it has, at least two and at most four: as a printed list writes it. */
export function formatAmount(amount: number): string {
  return new Intl.NumberFormat('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 4 }).format(amount);
}

/** "1,250.00 USD", or the amount alone when nobody said the currency. */
export const money = (amount: number, currency: string | null | undefined): string => (currency ? `${formatAmount(amount)} ${currency}` : formatAmount(amount));

export const totalWords = (totals: readonly QuotationTotal[]): readonly string[] => totals.map((total) => money(total.amount, total.currency));

/** "10 EA". */
export const quantityOf = (line: Pick<QuotationLine, 'quantity' | 'unitCode'>): string => `${formatQuantity(line.quantity)}${line.unitCode === null ? '' : ` ${line.unitCode}`}`;

/** The items by number, in words: "item 3", "items 3 and 5". */
export function itemWords(numbers: readonly number[]): string {
  const said = numbers.length <= 1 ? numbers.join('') : `${numbers.slice(0, -1).join(', ')} and ${numbers[numbers.length - 1]}`;
  return `${numbers.length === 1 ? 'item' : 'items'} ${said}`;
}

/** The versions of a quotation, latest first, and the one to open on. */
export const latestVersion = (quotation: Pick<QuotationDetail, 'versions'>): QuotationVersion => quotation.versions[quotation.versions.length - 1];

export const versionOf = (quotation: Pick<QuotationDetail, 'versions'>, number: number): QuotationVersion =>
  quotation.versions.find((version) => version.number === number) ?? latestVersion(quotation);

// --- numbers as they are typed ------------------------------------------------------------------------------------------------------------

const PLAIN_PRICE = /^\d{1,12}(\.\d{1,4})?$/;
const GROUPED_PRICE = /^\d{1,3}(,\d{3}){1,3}(\.\d{1,4})?$/;

/**
 * A price as a person types or pastes it: digits with at most four decimals after a point, with or without a comma for every thousand ("1250.5", "1,250.50"). Null for anything else, a
 * decimal comma included: it is said beside the field and never guessed.
 */
export function parsePrice(text: string): number | null {
  const typed = text.trim();
  return PLAIN_PRICE.test(typed) ? Number(typed) : GROUPED_PRICE.test(typed) ? Number(typed.replaceAll(',', '')) : null;
}

/** A whole number of days, from 0 to the most the server takes. */
export function parseDays(text: string): number | null {
  const typed = text.trim();
  return /^\d{1,4}$/.test(typed) && Number(typed) <= MAX_DELIVERY_DAYS ? Number(typed) : null;
}

/** A quantity as it is typed: a number with at most three decimals, above zero. */
export function parseQuantity(text: string): number | null {
  const typed = text.trim();
  return /^\d{1,12}(\.\d{1,3})?$/.test(typed) && Number(typed) > 0 ? Number(typed) : null;
}

/** A price times a quantity, as an amount of money: cut to the four decimals an amount is written with, so that what a computer makes of 0.1 is not shown. */
export const amountOf = (price: number, quantity: number): number => Math.round(price * quantity * 10_000) / 10_000;

/** What typed prices come to, by currency, in the order the currencies are first met. */
export function totalsOf(prices: readonly { readonly price: number | null; readonly currency: string | null; readonly quantity: number }[]): readonly QuotationTotal[] {
  const sums = new Map<string | null, number>();
  for (const { price, currency, quantity } of prices) {
    if (price !== null) {
      sums.set(currency, (sums.get(currency) ?? 0) + amountOf(price, quantity));
    }
  }
  return [...sums].map(([currency, amount]) => ({ currency, amount: Math.round(amount * 10_000) / 10_000 }));
}
