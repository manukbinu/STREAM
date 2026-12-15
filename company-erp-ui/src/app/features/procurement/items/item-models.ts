import type { ApprovalDetail } from '@erp/core';
import type { GroupReference } from '../product-groups/product-group-models';

/** An item as a row of the list. */
export interface ItemSummary {
  readonly id: number;
  readonly code: string;
  /** The product group ID the customer's list gave the item. Not the item ID. */
  readonly productGroupCode: string | null;
  /** ADNOC's material number for the item, as a plain text field. */
  readonly adnocMaterialNumber: string | null;
  readonly name: string;
  /** The group the item is listed under: its sub group, or its main group when it has none. */
  readonly productGroupId: number | null;
  /** The main group the item is listed under, whether it is listed under it or under one of its sub groups. */
  readonly mainGroup: GroupReference | null;
  readonly subGroup: GroupReference | null;
  readonly unitId: number | null;
  /** The code of the unit of measure. */
  readonly unit: string | null;
  readonly manufacturerId: number | null;
  readonly manufacturer: string | null;
  readonly manufacturerPartNumber: string | null;
  readonly isActive: boolean;
  readonly isDeleted: boolean;
  readonly version: number;
}

/** The number a customer calls the item by. A row without an id has not been saved yet. */
export interface CustomerPartNumber {
  readonly id: number | null;
  readonly customerId: number;
  readonly customerCode: string;
  readonly customerName: string;
  readonly materialNumber: string;
}

/** A supplier, by its ID and nothing else: whoever works with items sees a supplier only so. */
export interface ItemSupplier {
  readonly id: number;
  readonly code: string;
}

/**
 * A supplier named for an item, with what it is approved for there: one manufacturer, or local manufacture, each with a remark. Nothing at all is "not stated". The item's window
 * changes this list with the item's own Save.
 */
export interface ItemSupplierDetail extends ItemSupplier {
  readonly approvals: readonly ApprovalDetail[];
}

/** An item with everything that belongs to it. */
export interface ItemDetail {
  readonly id: number;
  readonly code: string;
  /** The product group ID the customer's list gave the item. Not the item ID. */
  readonly productGroupCode: string | null;
  /** ADNOC's material number for the item, as a plain text field. */
  readonly adnocMaterialNumber: string | null;
  readonly name: string;
  readonly specification: string | null;
  readonly productGroupId: number | null;
  readonly mainGroup: GroupReference | null;
  readonly subGroup: GroupReference | null;
  readonly unitId: number | null;
  /** The code of the unit of measure. */
  readonly unit: string | null;
  readonly manufacturerId: number | null;
  readonly manufacturer: string | null;
  readonly manufacturerPartNumber: string | null;
  readonly isActive: boolean;
  readonly customerCodes: readonly CustomerPartNumber[];
  readonly suppliers: readonly ItemSupplierDetail[];
  readonly isDeleted: boolean;
  readonly createdAt: string;
  readonly modifiedAt: string | null;
  readonly version: number;
}

/** What the form sends for what a supplier is approved for: the manufacturer (none is local manufacture) and the remark (none when there is nothing to say). */
export interface ItemApprovalInput {
  readonly manufacturerId: number | null;
  readonly remarks: string | null;
}

/** What the form sends for a supplier named for the item, with the whole list of what it is approved for there (an empty one says it is not stated for any). */
export interface ItemSupplierInput {
  readonly supplierId: number;
  readonly approvals: readonly ItemApprovalInput[];
}

/** What the form sends. The customers' part numbers and the suppliers are the whole lists: a row that is left out is removed. */
export interface ItemInput {
  readonly code: string;
  readonly productGroupCode: string | null;
  /** ADNOC's material number for the item, as a plain text field. */
  readonly adnocMaterialNumber: string | null;
  readonly name: string;
  readonly specification: string | null;
  /** The sub group the item is listed under, or its main group when the person chose no sub group. */
  readonly productGroupId: number | null;
  readonly unitId: number | null;
  readonly manufacturerId: number | null;
  readonly manufacturerPartNumber: string | null;
  readonly isActive: boolean;
  readonly customerCodes: readonly { readonly customerId: number; readonly materialNumber: string }[];
  /** The suppliers named for the item, each with what it is approved for: the whole list, always sent. (The plain list of ids, `supplierIds`, is not sent any more: `suppliers` would win over it.) */
  readonly suppliers: readonly ItemSupplierInput[];
}

/** Where the suppliers an enquiry for an item goes to were found: on the item, else through its manufacturer, else through its sub group, else through its main group. */
export type SupplyBasis = 'item' | 'manufacturer' | 'sub_group' | 'main_group';

/** Who an enquiry for an item goes to, and where they were found. `basis` is null when nobody was. */
export interface ItemSupplierResolution {
  readonly basis: SupplyBasis | null;
  readonly suppliers: readonly ItemSupplier[];
}

/** A unit of measure, a customer and a supplier as the item's form offers them. (The groups are the product groups' own options, and a manufacturer is asked of the server as the person types.) */
export interface UnitChoice {
  readonly id: number;
  readonly code: string;
  readonly name: string;
}

export interface CustomerChoice {
  readonly id: number;
  readonly code: string;
  readonly name: string;
}

export interface SupplierIdChoice {
  readonly id: number;
  readonly code: string;
}
