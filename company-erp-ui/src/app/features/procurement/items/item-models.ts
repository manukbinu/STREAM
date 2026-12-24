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
  /**
   * The manufacturer part numbers the item has, each once and none empty (every manufacturer gives the item a number of its own, so an item has as many as it has manufacturers with one). The
   * list does not draw them, nor the other numbers a manufacturer gives the item: they are what a search finds the item by, and a deleted item says its part numbers.
   */
  readonly partNumbers: readonly string[];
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

/** A supplier as the item's window shows it: its ID and its name, and nothing else of it (docs/adr/0072). */
export interface ItemSupplier {
  readonly id: number;
  readonly code: string;
  readonly name: string | null;
}

/**
 * A supplier named for an item, with what it is approved for there: one manufacturer, or local manufacture, each with a remark. Nothing at all is "not stated". The item's window
 * changes this list with the item's own Save.
 */
export interface ItemSupplierDetail extends ItemSupplier {
  readonly approvals: readonly ApprovalDetail[];
}

/**
 * The numbers a manufacturer gives an item, each a cell of its line in the Manufacturer part numbers table. They are defined here, once: the table draws a column for each, in this
 * order and with these words, a line is empty when none of them has anything in it, and the form sends each by its key (which is what the server calls it, and what it names a field
 * of a line by). Each is text of at most `max` characters, and the server takes a blank for none. Adding one, or calling one something else, is a line of this list, and of the server.
 */
export const MANUFACTURER_NUMBERS = [
  { key: 'partNumber', label: 'Part number', max: 100 },
  { key: 'modelNumber', label: 'Model number', max: 100 },
  { key: 'serialNumber', label: 'Serial number', max: 100 },
  { key: 'drawingNumber', label: 'Drawing number', max: 100 },
  { key: 'positionNumber', label: 'Position number', max: 100 },
  { key: 'tagNumber', label: 'Tag number', max: 100 },
  { key: 'assemblyNumber', label: 'Assembly number', max: 100 },
] as const satisfies readonly { readonly key: string; readonly label: string; readonly max: number }[];

/** What a number of a manufacturer is called in what is sent and received. */
export type ManufacturerNumberKey = (typeof MANUFACTURER_NUMBERS)[number]['key'];

/** The seven numbers of one line, each held as `T`: text or none as the server says them, text alone in the form, which holds nothing as the empty text. */
export type ManufacturerNumberValues<T = string | null> = Readonly<Record<ManufacturerNumberKey, T>>;

/**
 * A manufacturer the item may come from, with the numbers it gives the item: its id, its label ("ID · name", or the name alone when it has no ID) and each of its numbers, which are its
 * own (null when the item has none of that kind for it). An item has one line for each of its manufacturers.
 */
export interface ItemManufacturer extends ManufacturerNumberValues {
  readonly id: number;
  readonly name: string;
}

/** The most manufacturers an item has: the server refuses more, so the window does not offer another line past it. */
export const MAX_MANUFACTURERS_PER_ITEM = 500;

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
  /**
   * The manufacturers the item may come from, one line each, in the order of their labels: each with its id, the label the server wrote for it (whether or not it is still offered, so that
   * the window can name what the item has with nothing asked) and the part number it gives the item. The whole list, which the form sends back as it is.
   */
  readonly manufacturers: readonly ItemManufacturer[];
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

/** What the form sends for one line of the manufacturers: the manufacturer, and each number it gives the item (none when the person typed none of that kind). */
export interface ItemManufacturerInput extends ManufacturerNumberValues {
  readonly manufacturerId: number | null;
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
   * The manufacturers the item may come from, each with its numbers: the whole list, one line for each manufacturer. The server leaves the item's lines as they are when this is
   * left out (null) and takes them all away when it is empty, so the form always sends the list it holds (as it was loaded, when the person changed nothing there).
   */
  readonly manufacturers: readonly ItemManufacturerInput[] | null;
  readonly isActive: boolean;
  readonly customerCodes: readonly { readonly customerId: number; readonly materialNumber: string }[];
  /** The suppliers named for the item, each with what it is approved for: the whole list, always sent. (The plain list of ids, `supplierIds`, is not sent any more: `suppliers` would win over it.) */
  readonly suppliers: readonly ItemSupplierInput[];
}

/**
 * Where the suppliers an enquiry for an item goes to were found: on the item, else through its manufacturer (the suppliers that deal in it), else through its sub group, else through its
 * main group; or, when nobody else is named, the item's own manufacturers (`manufacturer_self`: a manufacturer is a supplier of the Manufacturer category, and it is asked once it has
 * an email address).
 */
export type SupplyBasis = 'item' | 'manufacturer' | 'manufacturer_self' | 'sub_group' | 'main_group';

/** Who an enquiry for an item goes to, and where they were found. `basis` is null when nobody was. */
export interface ItemSupplierResolution {
  readonly basis: SupplyBasis | null;
  readonly suppliers: readonly ItemSupplier[];
  /** Which of `suppliers` are the item's own manufacturers (they are asked beside the suppliers the item names), by id. The screens do not use it. */
  readonly manufacturerSupplierIds?: readonly number[];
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
  readonly name: string | null;
}
