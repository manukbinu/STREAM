export type TermsAudience = 'customer' | 'supplier' | 'both';

/** Who terms can be written for, in the words the screens use. */
export const TERMS_AUDIENCES: readonly { readonly value: TermsAudience; readonly label: string }[] = [
  { value: 'customer', label: 'Customer' },
  { value: 'supplier', label: 'Supplier' },
  { value: 'both', label: 'Both' },
];

export const audienceName = (value: string): string => TERMS_AUDIENCES.find((audience) => audience.value === value)?.label ?? value;

/** A set of terms and conditions as the API sends it: a row of the list and the record itself. */
export interface Terms {
  readonly id: number;
  readonly title: string;
  readonly body: string;
  readonly appliesTo: TermsAudience;
  readonly isActive: boolean;
  readonly isDeleted: boolean;
  readonly branchId: number;
  readonly branchName: string;
  readonly version: number;
}

export interface TermsInput {
  readonly title: string;
  readonly body: string;
  readonly appliesTo: TermsAudience;
  readonly isActive: boolean;
}
