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

/** A supplier with everything that belongs to it. */
/** A manufacturer, or a main group or sub group of the product groups (named by its number and description), as the Supplies tab offers it, or as a supplier already has it. Procurement keeps them. */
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

/** An item the Supplies tab can add, found by searching for its ID, its name or its part number. */
export interface ItemChoice {
  readonly id: number;
  readonly code: string;
  readonly name: string;
}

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
  /** The manufacturers and the product groups (main groups and sub groups) the supplier deals in, which Procurement keeps. */
  readonly manufacturerIds: readonly number[];
  readonly productGroupIds: readonly number[];
  /** The same, by name, whether or not each is still offered: one a supplier deals in is switched off, never deleted. */
  readonly manufacturers: readonly SupplyChoice[];
  readonly productGroups: readonly SupplyChoice[];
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

