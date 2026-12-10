/** A country as the list shows it and as one record (`/api/v1/administration/countries`). */
export interface Country {
  readonly id: number;
  readonly code: string;
  readonly name: string;
  readonly alpha3Code: string | null;
  readonly dialingCode: string | null;
  readonly currencyCode: string | null;
  readonly isActive: boolean;
  readonly isDeleted: boolean;
  /** The row version: sent back with an update so that a change made in the meantime is noticed, not overwritten. */
  readonly version: number;
}

/** What is sent to create or change a country. An update also carries the `version` of the record it was made from. */
export interface CountryInput {
  readonly code: string;
  readonly name: string;
  readonly alpha3Code: string | null;
  readonly dialingCode: string | null;
  readonly currencyCode: string | null;
  readonly isActive: boolean;
}
