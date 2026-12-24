/** An item of an RFQ, as far as it is known by more than its description. */
export interface IdentifiedItem {
  readonly itemCode: string | null;
  readonly customerLineReference: string | null;
  readonly customerMaterialNumber: string | null;
  readonly manufacturerName: string | null;
  readonly partNumber: string | null;
}

/** What an item is known by besides its description: the company's ID, the customer's own numbers, and the make that was asked for. */
export const itemIdentity = (item: IdentifiedItem): string =>
  [
    item.itemCode,
    item.customerLineReference && `Customer line ${item.customerLineReference}`,
    item.customerMaterialNumber && `Material ${item.customerMaterialNumber}`,
    [item.manufacturerName, item.partNumber].filter(Boolean).join(' '),
  ]
    .filter(Boolean)
    .join(' · ');
