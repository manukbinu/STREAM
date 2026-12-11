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
}

/** Another supplier with the same TRN or trade licence number. */
export interface SupplierDuplicate {
  readonly id: number;
  readonly code: string;
  readonly name: string;
  readonly sameTaxNumber: boolean;
  readonly sameTradeLicenceNumber: boolean;
}
