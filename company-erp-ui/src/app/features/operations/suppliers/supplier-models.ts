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

/** An item a supplier is named for, by its ID and name, whether or not it is still offered (an item that is switched off is still named). */
export interface SupplierItem {
  readonly id: number;
  readonly code: string;
  readonly name: string;
  readonly isActive: boolean;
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
