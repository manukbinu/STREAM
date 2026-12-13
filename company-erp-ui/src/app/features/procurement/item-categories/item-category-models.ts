/** An item category as the API sends it: a row of the list and the record itself. */
export interface ItemCategory {
  readonly id: number;
  readonly name: string;
  readonly isActive: boolean;
  readonly isDeleted: boolean;
  readonly version: number;
}

export interface ItemCategoryInput {
  readonly name: string;
  readonly isActive: boolean;
}
