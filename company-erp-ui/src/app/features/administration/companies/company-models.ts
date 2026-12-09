/** A company as a list shows it (`GET /api/v1/administration/companies`). */
export interface CompanySummary {
  readonly id: number;
  readonly code: string;
  readonly name: string;
  readonly legalName: string | null;
  readonly email: string | null;
  readonly phone: string | null;
  readonly countryCode: string | null;
  readonly timeZone: string | null;
  readonly isActive: boolean;
  readonly isDeleted: boolean;
  /** The row version: sent back with an update so that a change made in the meantime is noticed, not overwritten. */
  readonly version: number;
}

export interface CompanyDetail extends CompanySummary {
  readonly registrationNumber: string | null;
  readonly taxNumber: string | null;
  readonly website: string | null;
  readonly addressLine1: string | null;
  readonly addressLine2: string | null;
  readonly city: string | null;
  readonly state: string | null;
  readonly postalCode: string | null;
  readonly branchCount: number;
  readonly createdAt: string;
  readonly modifiedAt: string | null;
}

/** What is sent to create or change a company. An update also carries the `version` of the record it was made from. */
export interface CompanyInput {
  readonly code: string;
  readonly name: string;
  readonly legalName: string | null;
  readonly registrationNumber: string | null;
  readonly taxNumber: string | null;
  readonly email: string | null;
  readonly phone: string | null;
  readonly website: string | null;
  readonly addressLine1: string | null;
  readonly addressLine2: string | null;
  readonly city: string | null;
  readonly state: string | null;
  readonly postalCode: string | null;
  readonly countryCode: string | null;
  readonly timeZone: string | null;
  readonly isActive: boolean;
}
