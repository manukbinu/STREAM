/** A charge type as the API sends it: a row of the list and the record itself. */
export interface ChargeType {
  readonly id: number;
  readonly code: string;
  readonly name: string;
  readonly description: string | null;
  readonly isActive: boolean;
  readonly isDeleted: boolean;
  readonly version: number;
}

export interface ChargeTypeInput {
  readonly code: string;
  readonly name: string;
  readonly description: string | null;
  readonly isActive: boolean;
}

/** One that can be chosen for a charge: it is switched on. */
export interface ChargeTypeChoice {
  readonly id: number;
  readonly code: string;
  readonly name: string;
}
