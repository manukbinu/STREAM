import type { ApprovalDetail } from '@erp/core';
import type { ContactRow, DocumentRow, StoredFile, TermsText } from '../record-parts/record-rows';

/** A supplier as a row of the list. */
export interface SupplierSummary {
  readonly id: number;
  readonly code: string;
  readonly name: string;
  readonly countryCode: string | null;
  readonly mobile: string | null;
  readonly taxNumber: string | null;
  readonly paymentScheduleId: number | null;
  readonly paymentSchedule: string | null;
  /** The kind of supplier it is (a supplier category of the company), by its name alone; null for none. A manufacturer is a supplier of the Manufacturer category. */
  readonly supplierCategoryId: number | null;
  readonly supplierCategory: string | null;
  readonly branchId: number;
  readonly branchName: string;
  readonly isActive: boolean;
  readonly isDeleted: boolean;
  readonly version: number;
}

/** A bank account the supplier is paid on. A row without an id has not been saved yet. */
export interface BankAccount {
  readonly id: number | null;
  readonly accountName: string;
  readonly accountNumber: string | null;
  /** Without spaces and in capitals. */
  readonly iban: string | null;
  readonly bankName: string;
  readonly bankBranch: string | null;
  readonly swiftCode: string | null;
  readonly currencyCode: string | null;
  readonly countryCode: string | null;
  readonly emirateCode: string | null;
  readonly bankAddress: string | null;
  readonly isDefault: boolean;
}

/**
 * A manufacturer (a supplier of the Manufacturer category, named "ID · name"), or a main group or sub group of the product groups (named by its number and description), as the Supplies
 * tab offers it, or as a supplier already has it. Procurement keeps the groups.
 */
export interface SupplyChoice {
  readonly id: number;
  readonly name: string;
}

/**
 * An item a supplier is named for, by its ID and name, whether or not it is still offered (an item that is switched off is still named), and what the supplier is approved
 * for on it: the manufacturers it makes the item through, or local manufacture. That is shown here and changed in the item's own window, so the supplier's Save never sends it.
 */
export interface SupplierItem {
  readonly id: number;
  readonly code: string;
  readonly name: string;
  readonly isActive: boolean;
  readonly approvals: readonly ApprovalDetail[];
}

/**
 * An item that lists a manufacturer (a supplier of the Manufacturer category) among its own manufacturers, with the part number that item's line for the manufacturer gives. It is
 * what the manufacturer's Supplies tab says it makes; it is read from the items and never written from here (the lines are added and changed in the Item window, on its
 * Manufacturer part numbers tab).
 */
export interface SupplierMadeItem {
  readonly id: number;
  readonly code: string;
  readonly name: string;
  readonly isActive: boolean;
  readonly partNumber: string | null;
}

/** An item the Supplies tab can add, found by searching for its ID, its name or its part number. */
export interface ItemChoice {
  readonly id: number;
  readonly code: string;
  readonly name: string;
}

/** A supplier with everything that belongs to it. */
export interface SupplierDetail {
  readonly id: number;
  readonly code: string;
  readonly name: string;
  readonly isActive: boolean;
  readonly inactiveReason: string | null;
  /** `yyyy-MM-dd`. */
  readonly activeFrom: string;
  readonly taxNumber: string | null;
  readonly tradeLicenceNumber: string | null;
  readonly countryCode: string | null;
  readonly emirateCode: string | null;
  readonly paymentScheduleId: number | null;
  readonly paymentSchedule: string | null;
  /** The kind of supplier it is (a supplier category of the company), or null; `supplierCategory` is "code · name". */
  readonly supplierCategoryId?: number | null;
  readonly supplierCategory?: string | null;
  /** Whether its category is Manufacturer: a manufacturer is a supplier of that category, and nothing else tells it from any other supplier. */
  readonly isManufacturer: boolean;
  /** The other names a manufacturer goes by (how a customer's RFQ text finds it); none for a supplier that is not a manufacturer. */
  readonly aliases: readonly string[];
  readonly location: string | null;
  readonly poBox: string | null;
  readonly mobile: string | null;
  readonly phone: string | null;
  readonly email: string | null;
  readonly website: string | null;
  readonly fax: string | null;
  readonly address: string | null;
  readonly picture: StoredFile | null;
  readonly bankAccounts: readonly BankAccount[];
  readonly terms: readonly TermsText[];
  readonly contacts: readonly ContactRow[];
  readonly documents: readonly DocumentRow[];
  /**
   * The manufacturers (other suppliers, of the Manufacturer category) and the product groups (main groups and sub groups, which Procurement keeps) the supplier deals in. For a
   * manufacturer the manufacturers are the OTHER makes it also deals in: its own make needs no entry, and the supplier itself is never among them.
   */
  readonly manufacturerIds: readonly number[];
  readonly productGroupIds: readonly number[];
  /** The same, by name (a manufacturer by "ID · name"), whether or not each is still offered: one a supplier deals in is switched off, never deleted. */
  readonly manufacturers: readonly SupplyChoice[];
  readonly productGroups: readonly SupplyChoice[];
  /** For a manufacturer, the items that list it as one of their manufacturers, by item ID: read-only, and none for a supplier that is not a manufacturer. */
  readonly madeItems: readonly SupplierMadeItem[];
  /** The items the supplier is named for: the same list as the suppliers named in each item's own window, read from this side. */
  readonly itemIds: readonly number[];
  readonly items: readonly SupplierItem[];
  readonly branchId: number;
  readonly branchName: string;
  readonly isDeleted: boolean;
  readonly createdAt: string;
  readonly modifiedAt: string | null;
  readonly version: number;
}

/** What the form sends. The bank accounts, terms, contacts and documents are the whole lists: a row that is left out is removed. */
export interface SupplierInput {
  readonly code: string;
  readonly name: string;
  readonly isActive: boolean;
  readonly inactiveReason: string | null;
  readonly activeFrom: string | null;
  readonly taxNumber: string | null;
  readonly tradeLicenceNumber: string | null;
  readonly countryCode: string | null;
  readonly emirateCode: string | null;
  readonly paymentScheduleId: number | null;
  /** The supplier category, from the company's active ones; null for none. */
  readonly supplierCategoryId?: number | null;
  readonly location: string | null;
  readonly poBox: string | null;
  readonly mobile: string | null;
  readonly phone: string | null;
  readonly email: string | null;
  readonly website: string | null;
  readonly fax: string | null;
  readonly address: string | null;
  readonly pictureFileId: number | null;
  readonly bankAccounts: readonly BankAccount[];
  readonly termIds: readonly number[];
  readonly contacts: readonly ContactRow[];
  readonly documents: readonly {
    readonly id: number | null;
    readonly documentTypeId: number;
    readonly expiryDate: string | null;
    readonly fileId: number;
    readonly remarks: string | null;
  }[];
  /**
   * The manufacturers and the product groups the supplier deals in: the whole lists. Left out, the server keeps the ones the supplier has; an
   * empty list takes them all away. The form always sends both.
   */
  readonly manufacturerIds?: readonly number[];
  readonly productGroupIds?: readonly number[];
  /**
   * The other names of a manufacturer: the whole list (an empty one takes them all away). Null leaves them as they are, and is what a supplier whose category is not Manufacturer
   * sends: the server refuses names for a supplier whose category is not Manufacturer.
   */
  readonly aliases?: readonly string[] | null;
  /**
   * The items the supplier is named for: the whole list, which is the items' own (it changes what those items are asked of). Left out, the server keeps it; the form leaves it
   * out for a person who may not change items, because the server refuses a change to it.
   */
  readonly itemIds?: readonly number[];
}

/** Another supplier with the same TRN or trade licence number. */
export interface SupplierDuplicate {
  readonly id: number;
  readonly code: string;
  readonly name: string;
  readonly sameTaxNumber: boolean;
  readonly sameTradeLicenceNumber: boolean;
}

/** How much a remark of the import matters: a row that cannot be loaded is a warning, one that was loaded on a guess is to be checked, and the rest is only said. */
export type ImportSeverity = 'info' | 'check' | 'warning';

export interface SupplierImportRemark {
  /** The row of the sheet it is about, counting the heading as row 1. */
  readonly row: number;
  /** The number it is about: a vendor's, a manufacturer's or an item's. */
  readonly number: string | null;
  readonly code: string;
  readonly severity: ImportSeverity;
  readonly message: string;
}

/** How many of one kind the file holds that the company lacks (`added`: what importing it adds) and that it has already (`existing`). */
export interface ImportCount {
  readonly added: number;
  readonly existing: number;
}

/** What reading an Excel approved vendor list found, and, once it is imported, what was done. Nothing a company has is ever changed or taken away. */
export interface SupplierImportResult {
  /** False for a check, which saves nothing; true once the list is saved. */
  readonly committed: boolean;
  readonly rowsRead: number;
  /** Rows of the vendors that were asked to be left out. */
  readonly rowsLeftOut: number;
  /** Rows that cannot be loaded. */
  readonly rowsRefused: number;
  readonly suppliers: ImportCount;
  /** The manufacturers added: suppliers of the Manufacturer category, whose ID is the manufacturer's number. */
  readonly manufacturers: ImportCount;
  readonly items: ImportCount;
  /** Which supplier is named for which item. */
  readonly itemSuppliers: ImportCount;
  /** Which manufacturers a supplier deals in. */
  readonly supplierManufacturers: ImportCount;
  /** What a supplier is approved for on an item. */
  readonly approvals: ImportCount;
  /** Which manufacturers an item may come from. */
  readonly itemManufacturers: ImportCount;
  /** Which main groups and sub groups a supplier deals in. */
  readonly supplierGroups: ImportCount;
  /** The first of the remarks, as many as the server sends. */
  readonly remarks: readonly SupplierImportRemark[];
  /** All the remarks there are, which is more than `remarks` holds when the server sent only the first of them. */
  readonly remarksTotal: number;
}

/** The vendor numbers the company left out the last time it imported a list, which the window offers again. */
export interface LeftOutVendors {
  readonly vendors: readonly string[];
}

