/** A document type as the API sends it: a row of the list and the record itself. */
export interface DocumentType {
  readonly id: number;
  readonly name: string;
  readonly isActive: boolean;
  readonly isDeleted: boolean;
  readonly branchId: number;
  readonly branchName: string;
  readonly version: number;
}

export interface DocumentTypeInput {
  readonly name: string;
  readonly isActive: boolean;
}
