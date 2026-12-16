/** An RFQ type as the API sends it: a row of the list and the record itself. */
export interface RfqType {
  readonly id: number;
  readonly code: string;
  readonly name: string;
  readonly description: string | null;
  readonly isActive: boolean;
  readonly isDeleted: boolean;
  readonly version: number;
}

export interface RfqTypeInput {
  readonly code: string;
  readonly name: string;
  readonly description: string | null;
  readonly isActive: boolean;
}
