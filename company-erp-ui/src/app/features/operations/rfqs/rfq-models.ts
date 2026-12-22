import type { MadeItem, NewItemRequest } from '@erp/core';
import type { StatusTone } from '@erp/ui';
import type { NamedSupplier } from '../record-parts/supplier-name';
import type { RfqBid } from './rfq-bid-models';

/** Where an RFQ stands, as the API writes it. */
export type RfqStatus = 'draft' | 'submitted' | 'returned' | 'approved' | 'sent';

/** What a status is called on screen. */
export const RFQ_STATUS_LABELS: Readonly<Record<RfqStatus, string>> = {
  draft: 'Draft',
  submitted: 'Waiting for approval',
  returned: 'Returned',
  approved: 'Approved',
  sent: 'Sent to suppliers',
};

const RFQ_STATUS_TONES: Readonly<Record<RfqStatus, StatusTone>> = {
  draft: 'neutral',
  submitted: 'info',
  returned: 'warning',
  approved: 'success',
  sent: 'info',
};

/** What a row or a window says of where an RFQ stands: in words and a tone, never colour alone. A deleted one says so before anything else. */
export function rfqStatus(rfq: { readonly status: RfqStatus; readonly isDeleted: boolean }): { readonly label: string; readonly tone: StatusTone } {
  if (rfq.isDeleted) {
    return { label: 'Deleted', tone: 'neutral' };
  }
  // A status the application does not know yet is shown as the server wrote it, not left blank.
  return { label: RFQ_STATUS_LABELS[rfq.status] ?? `${rfq.status.charAt(0).toUpperCase()}${rfq.status.slice(1)}`, tone: RFQ_STATUS_TONES[rfq.status] ?? 'neutral' };
}

/** An RFQ can be changed and deleted only while it is a draft or has been returned. */
export const isChangeableStatus = (status: RfqStatus): boolean => status === 'draft' || status === 'returned';

/** Whether a loaded RFQ can be changed now: the server says so (`isChangeable`), and a deleted one can be restored but not changed. */
export const canChange = (rfq: { readonly isChangeable: boolean; readonly isDeleted: boolean }): boolean => rfq.isChangeable && !rfq.isDeleted;

/** An RFQ as a row of the list. */
export interface RfqSummary {
  readonly id: number;
  readonly number: string;
  readonly status: RfqStatus;
  readonly customerId: number;
  readonly customerCode: string;
  readonly customerName: string;
  readonly customerRfqNumber: string | null;
  /** `yyyy-MM-dd`. */
  readonly rfqDate: string | null;
  readonly title: string | null;
  readonly createdByName: string;
  readonly createdAt: string;
  readonly lineCount: number;
  readonly branchId: number;
  readonly branchName: string;
  readonly isDeleted: boolean;
  readonly version: number;
}

/**
 * Where the suppliers an enquiry for an item goes to were found: on the item, else through its manufacturer (the suppliers that deal in it), else through its sub group, else through
 * its main group; or, when nobody else is named, the item's own manufacturers (`manufacturer_self`: a manufacturer is a supplier of the Manufacturer category, and it is asked once it
 * has an email address).
 */
export type SupplyBasis = 'item' | 'manufacturer' | 'manufacturer_self' | 'sub_group' | 'main_group';

/** Who an enquiry for an item goes to, and where they were found. `basis` is null when nobody was. */
export interface SupplierResolution {
  readonly basis: SupplyBasis | null;
  readonly suppliers: readonly NamedSupplier[];
  /** Which of `suppliers` are the item's own manufacturers (they are asked beside the suppliers the item names), by id. The screens do not use it. */
  readonly manufacturerSupplierIds?: readonly number[];
}

/** What is said of where the suppliers were found, as a short phrase that goes after a dash: "Asked of: SED-S001 · Example Supplies LLC — through the item's manufacturer". */
export const BASIS_WORDS: Readonly<Record<SupplyBasis, string>> = {
  item: 'named on the item',
  manufacturer: "through the item's manufacturer",
  manufacturer_self: "the item's own manufacturer",
  sub_group: "through the item's sub group",
  main_group: "through the item's main group",
};

/** The same as a title for the suppliers of a line: what a tooltip and a screen reader say of the suppliers beside it. */
export const BASIS_TITLES: Readonly<Record<SupplyBasis, string>> = {
  item: 'Suppliers named on the item',
  manufacturer: "Suppliers found through the item's manufacturer",
  manufacturer_self: "The item's own manufacturers",
  sub_group: "Suppliers found through the item's sub group",
  main_group: "Suppliers found through the item's main group",
};

/** The suppliers as they are kept and shown: by ID and name and nothing else, whatever more the answer carries. */
export function namesOnly(found: SupplierResolution): SupplierResolution {
  return { basis: found.basis, suppliers: found.suppliers.map(({ id, code, name }) => ({ id, code, name })) };
}

/** One more detail of a line: a label and its value (a tag number, a drawing number). */
export interface LineDetail {
  readonly label: string;
  readonly value: string;
}

/** A product certificate a line asks for, as the screens name it (docs/adr/0065). */
export interface LineCertificate {
  readonly id: number;
  readonly code: string;
  readonly name: string;
}

/** A certificate the line's window can offer, with what it certifies. */
export interface CertificateChoice extends LineCertificate {
  readonly description: string | null;
}

/** What the certificates on offer are asked for: an item, the group an item about to be made will have, or neither (every one). */
export interface CertificateScope {
  readonly itemId?: number;
  readonly productGroupId?: number;
}

/** One line of an RFQ as the API sends it. */
export interface RfqLineDetail {
  readonly id: number;
  /** Its place among the lines, from 1. */
  readonly lineNumber: number;
  readonly customerLineReference: string | null;
  readonly itemId: number | null;
  readonly itemCode: string | null;
  readonly itemName: string | null;
  readonly customerMaterialNumber: string | null;
  readonly description: string;
  readonly quantity: number;
  readonly unitId: number | null;
  readonly unitCode: string | null;
  readonly unitName: string | null;
  /** `yyyy-MM-dd`. */
  readonly requiredDate: string | null;
  readonly specification: string | null;
  readonly manufacturerName: string | null;
  readonly partNumber: string | null;
  readonly details: readonly LineDetail[];
  /** The suppliers asked about the line's item, by their IDs and names. Null when the line has no item. */
  readonly suppliers: SupplierResolution | null;
  /** The certificates the supplier is asked for with this line. */
  readonly certificates: readonly LineCertificate[];
  /** Only for a line that has no item: the company's manufacturer (a supplier of the Manufacturer category) that goes by the name the line gives (its own name or another name of it); null when none does. */
  readonly manufacturerId?: number | null;
}

/** A file kept with an RFQ (the customer's PDF or Excel sheet), or one just uploaded for it. */
export interface RfqFile {
  readonly id: number;
  readonly fileName: string;
  readonly contentType: string;
  readonly size: number;
}

/** An RFQ with everything that belongs to it. */
export interface RfqDetail {
  readonly id: number;
  readonly number: string;
  readonly status: RfqStatus;
  /** It can be changed and deleted now: only while it is a draft or has been returned. */
  readonly isChangeable: boolean;
  readonly customerId: number;
  readonly customerCode: string;
  readonly customerName: string;
  readonly customerRfqNumber: string | null;
  /** `yyyy-MM-dd`. */
  readonly rfqDate: string | null;
  readonly title: string | null;
  /** The kind of RFQ it is (an RFQ type of the company), or null; `rfqTypeName` is "code · name". */
  readonly rfqTypeId?: number | null;
  readonly rfqTypeName?: string | null;
  readonly buyerName: string | null;
  readonly buyerEmail: string | null;
  readonly currency: string | null;
  readonly incoterm: string | null;
  readonly incotermPlace: string | null;
  readonly shipTo: string | null;
  readonly remarks: string | null;
  readonly createdByName: string;
  /** The role whose members approve it, as it was when it was submitted; null for one that never was. */
  readonly approverRoleName: string | null;
  /** Why the approver sent it back; null unless it was returned. */
  readonly returnReason: string | null;
  /** When it last changed where it stands, and by whom; null for a draft that never has. */
  readonly statusChangedAt: string | null;
  readonly statusChangedByName: string | null;
  /** The person asking may approve or return it now: it is waiting, and they hold the role that approves it. The role decides, not a permission. */
  readonly canApprove: boolean;
  /** What is still missing before it can be submitted, in words to act on; empty when it is ready or cannot be changed. */
  readonly submitProblems: readonly string[];
  readonly lines: readonly RfqLineDetail[];
  readonly files: readonly RfqFile[];
  /** How it was made from the customer's files, with what the reading had to say; null for one that was typed. */
  readonly import: RfqImportDetail | null;
  /** The technical details and the bidder ICV, with their documents (docs/adr/0059). They can be changed in every status of an RFQ that is not deleted. */
  readonly bid: RfqBid;
  readonly branchId: number;
  readonly branchName: string;
  readonly isDeleted: boolean;
  readonly createdAt: string;
  readonly modifiedAt: string | null;
  readonly version: number;
}

/** Where a reading of the customer's files stands: still going, done, done by nobody because no reader knows the layout (the RFQ has the files and no lines), or failed. */
export type RfqImportStatus = 'reading' | 'ready' | 'unreadable' | 'failed';

/** `info` is what was done for the person; `check` was taken from a guess, a file name or a machine; `warning` is missing, does not agree, or could not be matched. */
export type RemarkSeverity = 'info' | 'check' | 'warning';

/** One thing the reading had to say. `line` is the line it is about, from 1, or null when it is about the RFQ or the files as a whole. */
export interface RfqImportRemark {
  readonly code: string;
  readonly severity: RemarkSeverity;
  readonly message: string;
  readonly line: number | null;
}

/** How a customer's files were read into an RFQ. The same answer comes from starting the reading and from asking for it later. */
export interface RfqImportDetail {
  readonly id: number;
  readonly status: RfqImportStatus;
  /** The draft RFQ that was made. Set once the reading is ready or unreadable. */
  readonly rfqId: number | null;
  readonly reader: string | null;
  /** Something is to be looked at and has not been: the RFQ cannot be submitted until the person says they have. */
  readonly needsCheck: boolean;
  readonly isChecked: boolean;
  readonly warnings: readonly RfqImportRemark[];
  readonly errorCode: string | null;
  readonly errorMessage: string | null;
}

/** What the import window asks before it starts: whether a file of a layout nobody knows is sent to an AI service to be read. */
export interface ImportOptions {
  readonly aiReading: boolean;
}

/** What the import window sends: the customer, and the ids of the files uploaded ahead. */
export interface ImportRfqInput {
  readonly customerId: number;
  readonly fileIds: readonly number[];
}

/** What a remark says, with its line named. A remark that already names its line in its own words ("Line 2 has no unit.") is not given the name twice. */
export function remarkText(remark: Pick<RfqImportRemark, 'message' | 'line'>): string {
  if (remark.line === null || new RegExp(`^line\\s+${remark.line}\\b`, 'i').test(remark.message.trimStart())) {
    return remark.message;
  }
  return `Line ${remark.line}: ${remark.message}`;
}

/**
 * What the reading said of the lines that had no item. It was true when the files were read; the items are made, chosen and changed after that, and the window's own
 * list of what is missing before the RFQ can be submitted always says what is true now, so the reading's words are not repeated beside it (they would still name
 * lines whose items have been made since).
 */
const ITEMS_MISSING = 'rfq_import.items_missing';

/** The remarks of a reading in the two groups the window shows: what is to be checked (warnings first, each group in the order it came) and what was done for the person. */
export function groupRemarks(reading: Pick<RfqImportDetail, 'warnings'>): { readonly toCheck: readonly RfqImportRemark[]; readonly done: readonly RfqImportRemark[] } {
  const by = (severity: RemarkSeverity) => (reading.warnings ?? []).filter((remark) => remark.severity === severity && remark.code !== ITEMS_MISSING);
  return { toCheck: [...by('warning'), ...by('check')], done: by('info') };
}

/** The item a line that has none would be given: its description for a name, and the ID left for the server to give when the RFQ is saved. */
export function newItemFor(line: Pick<RfqLineRow, 'description'>): NewItem {
  return {
    code: '',
    name: line.description.replace(/\s+/g, ' ').trim().slice(0, 200),
    productGroupId: null,
    manufacturerId: null,
  };
}

/** Whether a line has no item and has not asked for one. */
export const needsItem = (line: Pick<RfqLineRow, 'itemId' | 'newItem'>): boolean => line.itemId === null && line.newItem === null;

/** The lines with a new item asked for each one that has none (the ID of each is given when the RFQ is saved). The others are as they were. */
export function withNewItems(lines: readonly RfqLineRow[]): readonly RfqLineRow[] {
  return lines.map((line) => (needsItem(line) ? { ...line, newItem: newItemFor(line) } : line));
}

/** A text as the server compares the customer's numbers and the manufacturers' names: blanks squeezed, capitals. The same words written two ways are the same words. */
const sameWords = (text: string | null | undefined): string => (text ?? '').trim().replace(/\s+/g, ' ').toUpperCase();

/** One item the customer's files name that the company does not have yet, with the lines that ask for it. */
export interface MissingItem {
  /** The lines it is for, in their order. */
  readonly lines: readonly RfqLineDetail[];
}

/**
 * The items the lines of an RFQ still need, in the order the lines come: one for each thing the customer asked for. Lines that give the customer's same number
 * for the item, or the same manufacturer and part number, are one item (made once and named on both, as the server's own check asks for), so the person is asked
 * about it once. A line that has an item is not here.
 */
export function missingItems(lines: readonly RfqLineDetail[]): readonly MissingItem[] {
  const found = new Map<string, RfqLineDetail[]>();
  for (const line of lines) {
    if (line.itemId !== null) {
      continue;
    }

    const number = sameWords(line.customerMaterialNumber);
    const maker = sameWords(line.manufacturerName);
    const part = sameWords(line.partNumber);
    const key = number !== '' ? `number:${number}` : maker !== '' && part !== '' ? `part:${maker}|${part}` : `line:${line.id}`;
    const same = found.get(key);
    if (same === undefined) {
      found.set(key, [line]);
    } else {
      same.push(line);
    }
  }

  return [...found.values()].map((group) => ({ lines: group }));
}

/** Line numbers as a person says them: "line 3", "lines 3 and 7", "lines 3, 7 and 9". */
export function lineWords(numbers: readonly number[]): string {
  if (numbers.length === 1) {
    return `line ${numbers[0]}`;
  }

  return `lines ${numbers.slice(0, -1).join(', ')} and ${numbers[numbers.length - 1]}`;
}

/**
 * What the window an item is added in starts with, for one of the items an RFQ's lines still need: what the first of its lines says of it, and the number the
 * RFQ's customer calls it by. The group and the suppliers are not in a customer's file, so they are left for the person.
 */
export function newItemRequestOf(
  missing: MissingItem,
  rfq: Pick<RfqDetail, 'number' | 'customerId' | 'customerCode' | 'customerName' | 'customerRfqNumber'>,
  position: number,
  total: number,
): NewItemRequest {
  const line = missing.lines[0];
  const number = (line.customerMaterialNumber ?? '').trim();
  const from = rfq.customerRfqNumber ? `the customer's RFQ ${rfq.customerRfqNumber}` : `RFQ ${rfq.number}`;
  return {
    title: total === 1 ? 'Add item' : `Add item ${position} of ${total}`,
    description: `For ${lineWords(missing.lines.map((each) => each.lineNumber))} of ${from}. Fill in what is missing, then save.`,
    name: newItemFor({ description: line.description }).name,
    specification: line.specification,
    unitId: line.unitId,
    manufacturerId: line.manufacturerId ?? null,
    manufacturerName: line.manufacturerName,
    manufacturerPartNumber: line.partNumber,
    customerNumber: number === '' ? null : { customerId: rfq.customerId, customerCode: rfq.customerCode, customerName: rfq.customerName, materialNumber: number },
  };
}

/**
 * The RFQ as it is, saved again with the items that were made named on their lines (`made` is by the line's id). Everything else is sent as it is, the lines in their
 * order and with their ids so that each stays the line it was; the files are left out, so that the server keeps them.
 */
export function rfqUpdateWithItems(rfq: RfqDetail, made: ReadonlyMap<number, MadeItem>): RfqInput & { readonly version: number } {
  return {
    customerId: rfq.customerId,
    customerRfqNumber: rfq.customerRfqNumber,
    rfqDate: rfq.rfqDate,
    title: rfq.title,
    rfqTypeId: rfq.rfqTypeId ?? null,
    buyerName: rfq.buyerName,
    buyerEmail: rfq.buyerEmail,
    currency: rfq.currency,
    incoterm: rfq.incoterm,
    incotermPlace: rfq.incotermPlace,
    shipTo: rfq.shipTo,
    remarks: rfq.remarks,
    lines: rfq.lines.map((line) => {
      const row = lineRowOf(line);
      const item = made.get(line.id);
      return lineInputOf(item === undefined ? row : { ...row, itemId: item.id, itemCode: item.code, itemName: item.name });
    }),
    version: rfq.version,
  };
}

/** An item to be made when the RFQ is saved, for a line that has none. */
export interface NewItem {
  readonly code: string;
  readonly name: string;
  /** The sub group the item is listed under, or its main group. */
  readonly productGroupId: number | null;
  readonly manufacturerId: number | null;
}

/**
 * A line as the form holds it: what is sent, and what is only there to be shown (the item's ID and name, the unit's code, the suppliers).
 * A row that has no `id` has not been saved yet. Its place in the list is its line number: the table counts, so removing a row renumbers.
 */
export interface RfqLineRow {
  readonly id: number | null;
  readonly customerLineReference: string | null;
  readonly itemId: number | null;
  readonly itemCode: string | null;
  readonly itemName: string | null;
  /** An item that does not exist yet and is made when the RFQ is saved. Never together with `itemId`. */
  readonly newItem: NewItem | null;
  readonly customerMaterialNumber: string | null;
  readonly description: string;
  readonly quantity: number;
  readonly unitId: number | null;
  readonly unitCode: string | null;
  readonly requiredDate: string | null;
  readonly specification: string | null;
  readonly manufacturerName: string | null;
  readonly partNumber: string | null;
  readonly details: readonly LineDetail[];
  /** The certificates the supplier is asked for with this line, by code. */
  readonly certificates: readonly LineCertificate[];
  /** Who an enquiry for the item goes to, by ID and name. Null when the line has no item, or when it could not be worked out. */
  readonly suppliers: SupplierResolution | null;
}

/** The line of a saved RFQ, as the form holds it. */
export function lineRowOf(line: RfqLineDetail): RfqLineRow {
  return {
    id: line.id,
    customerLineReference: line.customerLineReference,
    itemId: line.itemId,
    itemCode: line.itemCode,
    itemName: line.itemName,
    newItem: null,
    customerMaterialNumber: line.customerMaterialNumber,
    description: line.description,
    quantity: line.quantity,
    unitId: line.unitId,
    unitCode: line.unitCode,
    requiredDate: line.requiredDate,
    specification: line.specification,
    manufacturerName: line.manufacturerName,
    partNumber: line.partNumber,
    details: (line.details ?? []).map(({ label, value }) => ({ label, value })),
    certificates: (line.certificates ?? []).map(({ id, code, name }) => ({ id, code, name })),
    // A supplier is only ever its ID and name: whatever else the answer carries is dropped here, so that nothing downstream can show it.
    suppliers: line.suppliers ? namesOnly(line.suppliers) : null,
  };
}

/** One line of what the form sends. A row without an `id` is new; a line names an existing item, or asks for a new one, or has none yet. */
export interface RfqLineInput {
  readonly id?: number;
  readonly customerLineReference: string | null;
  readonly itemId?: number;
  readonly newItem?: NewItem;
  readonly customerMaterialNumber: string | null;
  readonly description: string;
  readonly quantity: number;
  readonly unitId: number | null;
  readonly requiredDate: string | null;
  readonly specification: string | null;
  readonly manufacturerName: string | null;
  readonly partNumber: string | null;
  readonly details: readonly LineDetail[];
  /** Left out, the server keeps what the line asks for; the form always sends the whole list. */
  readonly certificateIds?: readonly number[];
}

/** What a row sends: only what the server takes. The item's ID and name, the unit's code and the suppliers are for the screen. */
export function lineInputOf(row: RfqLineRow): RfqLineInput {
  return {
    ...(row.id === null ? {} : { id: row.id }),
    customerLineReference: row.customerLineReference,
    ...(row.itemId === null || row.newItem !== null ? {} : { itemId: row.itemId }),
    ...(row.newItem === null ? {} : { newItem: row.newItem }),
    customerMaterialNumber: row.customerMaterialNumber,
    description: row.description,
    quantity: row.quantity,
    unitId: row.unitId,
    requiredDate: row.requiredDate,
    specification: row.specification,
    manufacturerName: row.manufacturerName,
    partNumber: row.partNumber,
    details: row.details.map(({ label, value }) => ({ label, value })),
    certificateIds: row.certificates.map((certificate) => certificate.id),
  };
}

/**
 * What the form sends. The lines and the files are the whole lists: a row or a file that is left out is removed; a list that is left out
 * altogether is kept as it is. The form always sends both. The RFQ's number is given by the server when it is first saved and is never sent.
 */
export interface RfqInput {
  readonly customerId: number;
  readonly customerRfqNumber: string | null;
  readonly rfqDate: string | null;
  readonly title: string | null;
  /** The RFQ type, from the company's active ones; null for none. */
  readonly rfqTypeId?: number | null;
  readonly buyerName: string | null;
  readonly buyerEmail: string | null;
  readonly currency: string | null;
  readonly incoterm: string | null;
  readonly incotermPlace: string | null;
  readonly shipTo: string | null;
  readonly remarks: string | null;
  readonly lines?: readonly RfqLineInput[];
  readonly fileIds?: readonly number[];
}

/** An item as the lookup of a line offers it. */
export interface ItemChoice {
  readonly id: number;
  readonly code: string;
  readonly name: string;
  readonly unitId: number | null;
  readonly unitCode: string | null;
}

/** A customer, a unit of measure, a group of the product groups and a manufacturer as the forms offer them. */
export interface CustomerChoice {
  readonly id: number;
  readonly code: string;
  readonly name: string;
}

/** An RFQ type as a dropdown needs it. */
export interface RfqTypeChoice {
  readonly id: number;
  readonly code: string;
  readonly name: string;
}

export interface UnitChoice {
  readonly id: number;
  readonly code: string;
  readonly name: string;
}

/** A main group or a sub group a new item can be listed under. A sub group says which main group it belongs to. */
export interface ProductGroupChoice {
  readonly id: number;
  readonly level: 'main' | 'sub';
  readonly number: string;
  readonly description: string;
  readonly mainGroup: {
    readonly id: number;
    readonly number: string;
    readonly description: string;
  } | null;
}

/** Most lines an RFQ can have, and most files: the limits the server holds it to. */
export const MAX_LINES = 500;
export const MAX_FILES = 20;
export const MAX_DETAILS = 30;

/** The sort keys of the list, as the server spells them. The customer and the number of lines are not among them. */
export const RFQ_SORT_KEYS = ['number', 'title', 'status', 'createdby', 'createdat'] as const;

/** A quantity for a person to read: up to three decimals and nothing after them that is not there. */
export function formatQuantity(quantity: number, locale = 'en'): string {
  try {
    return new Intl.NumberFormat(locale, { maximumFractionDigits: 3 }).format(quantity);
  } catch {
    return String(quantity);
  }
}
