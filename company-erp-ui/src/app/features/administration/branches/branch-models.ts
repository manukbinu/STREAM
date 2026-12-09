/** A branch as a list shows it (`GET /api/v1/administration/branches`): a branch of the company the person is working in. */
export interface BranchSummary {
  readonly id: number;
  readonly companyId: number;
  readonly code: string;
  readonly name: string;
  readonly email: string | null;
  readonly phone: string | null;
  readonly city: string | null;
  readonly countryCode: string | null;
  readonly isActive: boolean;
  readonly isDeleted: boolean;
  readonly version: number;
}

export interface BranchDetail extends BranchSummary {
  readonly addressLine1: string | null;
  readonly addressLine2: string | null;
  readonly state: string | null;
  readonly postalCode: string | null;
  readonly createdAt: string;
  readonly modifiedAt: string | null;
}

export interface BranchInput {
  readonly code: string;
  readonly name: string;
  readonly email: string | null;
  readonly phone: string | null;
  readonly addressLine1: string | null;
  readonly addressLine2: string | null;
  readonly city: string | null;
  readonly state: string | null;
  readonly postalCode: string | null;
  readonly countryCode: string | null;
  readonly isActive: boolean;
}
