/**
 * A supplier as an RFQ and its quotations show it: its ID and its name, and nothing else of it (docs/adr/0068). An e-mail address, a telephone number, an address and the people who
 * work there belong to the Supplier window. (The Item window goes on showing a supplier by its ID alone.)
 */
export interface NamedSupplier {
  readonly id: number;
  readonly code: string;
  readonly name: string;
}

/** The one way a supplier is written: "SED-V921 · COMEM S.p.A.", or its ID alone when no name came with it. The server writes the same label wherever it names one in a single text. */
export const supplierLabel = (supplier: { readonly code: string; readonly name?: string | null }): string =>
  supplier.name ? `${supplier.code} · ${supplier.name}` : supplier.code;

/** Several of them in a sentence: "S-001 · Example", "S-001 · Example and S-002 · Sample", "S-001 · Example; S-002 · Sample and S-003 · Third" (a name may hold a comma). */
export function joinNames(names: readonly string[]): string {
  return names.length <= 1 ? (names[0] ?? '') : `${names.slice(0, -1).join('; ')} and ${names[names.length - 1]}`;
}

/** A sentence that ends in a name. When the name ends in a full stop of its own ("COMEM S.p.A."), that one is enough. */
export const sentence = (words: string): string => (words.endsWith('.') ? words : `${words}.`);
