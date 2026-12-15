/** What the item window and the supplier window both say of what a supplier is approved for on an item, in the same words. */

/**
 * What a supplier is approved for on an item, as the server sends it: one manufacturer (`manufacturer` is its label, "ID · name") or local manufacture (`manufacturerId` and
 * `manufacturer` both null), with what the approved vendor list says about it. The Item window changes it; the Supplier window shows it.
 */
export interface ApprovalDetail {
  readonly manufacturerId: number | null;
  readonly manufacturer: string | null;
  readonly remarks: string | null;
}

/** What local manufacture is called, where a manufacturer would be. */
export const LOCAL_MANUFACTURE = 'Local manufacture';

/** Who a supplier is approved for an item as: the manufacturer's label, or "Local manufacture". */
export const approvalName = (approval: Pick<ApprovalDetail, 'manufacturer'>): string => approval.manufacturer ?? LOCAL_MANUFACTURE;
