/** A supplier category as the API sends it: a row of the list and the record itself. */
export interface SupplierCategory {
  readonly id: number;
  readonly code: string;
  readonly name: string;
  readonly remarks: string | null;
  readonly isActive: boolean;
  readonly isDeleted: boolean;
  readonly version: number;
}

export interface SupplierCategoryInput {
  readonly code: string;
  readonly name: string;
  readonly remarks: string | null;
  readonly isActive: boolean;
}
