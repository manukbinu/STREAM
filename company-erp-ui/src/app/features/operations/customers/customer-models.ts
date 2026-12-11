import type { ContactRow, DocumentRow, StoredFile, TermsText } from '../record-parts/record-rows';

/** A customer as a row of the list. */
export interface CustomerSummary {
  readonly id: number;
  readonly code: string;
  readonly name: string;
  readonly countryCode: string | null;
  readonly phone: string | null;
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

/** A customer with everything that belongs to it. */
export interface CustomerDetail {
  readonly id: number;
  readonly code: string;
  readonly name: string;
  readonly isActive: boolean;
  readonly inactiveReason: string | null;
  readonly taxNumber: string | null;
  readonly countryCode: string | null;
  readonly emirateCode: string | null;
  readonly paymentScheduleId: number | null;
  readonly paymentSchedule: string | null;
  readonly terms: readonly TermsText[];
  readonly accountNumber: string | null;
  readonly phone: string | null;
  readonly mobile: string | null;
  readonly fax: string | null;
  readonly email: string | null;
  readonly website: string | null;
  readonly poBox: string | null;
  readonly address: string | null;
  readonly picture: StoredFile | null;
  readonly contacts: readonly ContactRow[];
  readonly documents: readonly DocumentRow[];
  readonly branchId: number;
  readonly branchName: string;
  readonly isDeleted: boolean;
  readonly createdAt: string;
  readonly modifiedAt: string | null;
  readonly version: number;
}

/** What the form sends. The contacts, terms and documents are the whole lists: a row that is left out is removed. */
export interface CustomerInput {
  readonly code: string;
  readonly name: string;
  readonly isActive: boolean;
  readonly inactiveReason: string | null;
  readonly taxNumber: string | null;
  readonly countryCode: string | null;
  readonly emirateCode: string | null;
  readonly paymentScheduleId: number | null;
  readonly termIds: readonly number[];
  readonly accountNumber: string | null;
  readonly phone: string | null;
  readonly mobile: string | null;
  readonly fax: string | null;
  readonly email: string | null;
  readonly website: string | null;
  readonly poBox: string | null;
  readonly address: string | null;
  readonly pictureFileId: number | null;
  readonly contacts: readonly ContactRow[];
  readonly documents: readonly {
    readonly id: number | null;
    readonly documentTypeId: number;
    readonly expiryDate: string | null;
    readonly fileId: number;
    readonly remarks: string | null;
  }[];
}
