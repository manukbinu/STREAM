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
  /**
   * The manufacturers the item may come from, each as its label ("ID · name", or the name alone when the manufacturer has no ID), sorted by label. An approved vendor list names
   * many for an item (a hundred and more), so a list never draws them all: see `makersCell`.
   */
  readonly manufacturers: readonly string[];
  readonly manufacturerPartNumber: string | null;
  readonly isActive: boolean;
  readonly isDeleted: boolean;
  readonly version: number;
}

/** How many of an item's other manufacturers the tooltip of the list names: an item may have a hundred and more, and a tooltip that named them all would not fit on the screen. */
export const MAKERS_IN_A_TOOLTIP = 10;

/** What a row of the list says of the manufacturers of its item: the first, how many more there are, and what a tooltip says of those. */
export interface MakersCell {
  /** The label of the first manufacturer; null when the item has none. */
  readonly first: string | null;
  /** How many manufacturers there are besides the first. */
  readonly more: number;
  /** The next few labels, and how many are left unnamed; empty when there are no others. */
  readonly others: string;
}

/**
 * The manufacturers of an item as one cell of the list says them: the first label, and "+19" when there are nineteen more, never all of them. The tooltip of the "+19" names the next
 * `MAKERS_IN_A_TOOLTIP` and says how many it leaves out; the whole list is in the item's window.
 */
export function makersCell(labels: readonly string[]): MakersCell {
  const rest = labels.slice(1);
  const named = rest.slice(0, MAKERS_IN_A_TOOLTIP);
  const unnamed = rest.length - named.length;
  return { first: labels[0] ?? null, more: rest.length, others: unnamed > 0 ? `${named.join('; ')}; and ${unnamed} more` : named.join('; ') };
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

/** A manufacturer the item may come from: its id and its label ("ID · name", or the name alone when it has no ID). */
export interface ItemManufacturer {
  readonly id: number;
  readonly name: string;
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
  /** The ids of the manufacturers the item may come from, in the order of their names: the whole list, which the form sends back as it is. */
  readonly manufacturerIds: readonly number[];
  /** The same manufacturers, each with the label the server wrote for it, whether or not it is still offered, so that the window can name what the item has with nothing asked. */
  readonly manufacturers: readonly ItemManufacturer[];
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

/** What the form sends. The customers' part numbers, the manufacturers and the suppliers are the whole lists: a row that is left out is removed. */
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
  /**
   * The manufacturers the item may come from: the whole list. The server leaves the item's list as it is when this is left out (null) and takes them all away when it is empty,
   * so the form always sends the list it holds (as it was loaded, when the person changed nothing there).
   */
  readonly manufacturerIds: readonly number[] | null;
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
