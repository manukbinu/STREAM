/** An item as a row of the list. */
export interface ItemSummary {
  readonly id: number;
  readonly code: string;
  readonly name: string;
  readonly categoryId: number | null;
  readonly category: string | null;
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

/** An item with everything that belongs to it. */
export interface ItemDetail {
  readonly id: number;
  readonly code: string;
  readonly name: string;
  readonly specification: string | null;
  readonly categoryId: number | null;
  readonly category: string | null;
  readonly unitId: number | null;
  /** The code of the unit of measure. */
  readonly unit: string | null;
  readonly manufacturerId: number | null;
  readonly manufacturer: string | null;
  readonly manufacturerPartNumber: string | null;
  readonly isActive: boolean;
  readonly customerCodes: readonly CustomerPartNumber[];
  readonly suppliers: readonly ItemSupplier[];
  readonly isDeleted: boolean;
  readonly createdAt: string;
  readonly modifiedAt: string | null;
  readonly version: number;
}

/** What the form sends. The customers' part numbers and the suppliers are the whole lists: a row that is left out is removed. */
export interface ItemInput {
  readonly code: string;
  readonly name: string;
  readonly specification: string | null;
  readonly categoryId: number | null;
  readonly unitId: number | null;
  readonly manufacturerId: number | null;
  readonly manufacturerPartNumber: string | null;
  readonly isActive: boolean;
  readonly customerCodes: readonly { readonly customerId: number; readonly materialNumber: string }[];
  readonly supplierIds: readonly number[];
}

/** Where the suppliers an enquiry for an item goes to were found: on the item, else through its manufacturer, else through its category. */
export type SupplyBasis = 'item' | 'manufacturer' | 'category';

/** Who an enquiry for an item goes to, and where they were found. `basis` is null when nobody was. */
export interface ItemSupplierResolution {
  readonly basis: SupplyBasis | null;
  readonly suppliers: readonly ItemSupplier[];
}

/** An item category, a unit of measure, a manufacturer, a customer and a supplier as the item's form offers them. */
export interface CategoryChoice {
  readonly id: number;
  readonly name: string;
}

export interface UnitChoice {
  readonly id: number;
  readonly code: string;
  readonly name: string;
}

export interface ManufacturerChoice {
  readonly id: number;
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
