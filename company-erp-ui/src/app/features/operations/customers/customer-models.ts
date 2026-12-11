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

/** A point of contact. A row without an id has not been saved yet. */
export interface CustomerContact {
  readonly id: number | null;
  readonly name: string;
  readonly number: string | null;
  readonly designation: string | null;
  readonly email: string | null;
}

export interface CustomerFile {
  readonly id: number;
  readonly fileName: string;
  readonly contentType: string;
  readonly size: number;
}

/** A document kept with a customer. A row without an id has not been saved yet. */
export interface CustomerDocument {
  readonly id: number | null;
  readonly documentTypeId: number;
  readonly documentType: string;
  /** `yyyy-MM-dd`, or null when it does not expire. */
  readonly expiryDate: string | null;
  readonly file: CustomerFile;
  readonly remarks: string | null;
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
  readonly terms: readonly { readonly id: number; readonly title: string }[];
  readonly accountNumber: string | null;
  readonly phone: string | null;
  readonly mobile: string | null;
  readonly fax: string | null;
  readonly email: string | null;
  readonly website: string | null;
  readonly poBox: string | null;
  readonly address: string | null;
  readonly picture: CustomerFile | null;
  readonly contacts: readonly CustomerContact[];
  readonly documents: readonly CustomerDocument[];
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
  readonly contacts: readonly CustomerContact[];
  readonly documents: readonly {
    readonly id: number | null;
    readonly documentTypeId: number;
    readonly expiryDate: string | null;
    readonly fileId: number;
    readonly remarks: string | null;
  }[];
}
