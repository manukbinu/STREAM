/**
 * The one way a supplier is written: "SED-V921 · COMEM S.p.A.", or its ID alone when no name came with it (docs/adr/0068, 0072). The server writes the same label wherever it names one in a
 * single text. It is here, in the core, because Items and RFQs both name suppliers and a feature never reaches into another.
 */
export const supplierLabel = (supplier: { readonly code: string; readonly name?: string | null }): string =>
  supplier.name ? `${supplier.code} · ${supplier.name}` : supplier.code;
