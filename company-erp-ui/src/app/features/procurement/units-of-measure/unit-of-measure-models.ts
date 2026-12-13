/** A unit of measure as the API sends it: a row of the list and the record itself. */
export interface UnitOfMeasure {
  readonly id: number;
  readonly code: string;
  readonly name: string;
  /** The other names the unit goes by. */
  readonly aliases: readonly string[];
  readonly isActive: boolean;
  readonly isDeleted: boolean;
  readonly version: number;
}

/** What the form sends. The other names are the whole list: a name that is left out is removed. */
export interface UnitOfMeasureInput {
  readonly code: string;
  readonly name: string;
  readonly aliases: readonly string[];
  readonly isActive: boolean;
}
