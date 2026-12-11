import { Service } from '@angular/core';
import { RecordsApi } from '@erp/core/records';
import type { DocumentType, DocumentTypeInput } from './document-type-models';

/** The document types of the company the person is working in. */
@Service()
export class DocumentTypesApi extends RecordsApi<DocumentType, DocumentType, DocumentTypeInput> {
  constructor() {
    super('document-types', 'operations');
  }
}
