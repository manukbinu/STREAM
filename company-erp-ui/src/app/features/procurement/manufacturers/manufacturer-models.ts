/** A manufacturer as the API sends it: a row of the list and the record itself. */
export interface Manufacturer {
  readonly id: number;
  /** Its ID, which is usually the customer's own number for it. A manufacturer need not have one. */
  readonly code: string | null;
  readonly name: string;
  readonly countryCode: string | null;
  /** The emirate it is in; only a manufacturer in the United Arab Emirates has one. */
  readonly emirateCode: string | null;
  /** The other names the manufacturer goes by. */
  readonly aliases: readonly string[];
  readonly isActive: boolean;
  readonly isDeleted: boolean;
  readonly version: number;
}

/** What the form sends. The other names are the whole list: a name that is left out is removed. */
export interface ManufacturerInput {
  /**
   * The ID, as typed and trimmed: always sent. An empty text says the manufacturer has none, and takes the one it has away; leaving it out would say "leave it as it is", which a
   * window that was opened before the IDs were added must never be taken to mean.
   */
  readonly code: string;
  readonly name: string;
  readonly countryCode: string | null;
  /** Sent only with the United Arab Emirates; for any other country it is none. */
  readonly emirateCode: string | null;
  readonly aliases: readonly string[];
  readonly isActive: boolean;
}
