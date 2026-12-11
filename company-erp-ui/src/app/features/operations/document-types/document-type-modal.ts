import { inject } from '@angular/core';
import { defineRecordModal } from '@erp/ui';
import { DocumentTypeForm } from './document-type-form';
import type { DocumentType } from './document-type-models';
import { DocumentTypesApi } from './document-types-api';

/** How a document type opens: added, changed or looked at (docs/adr/0015). */
export const documentTypeModal = defineRecordModal<DocumentType, DocumentType>({
  component: DocumentTypeForm,
  load: (id) => inject(DocumentTypesApi).get(id),
  header: (mode, record) => ({
    title: mode === 'create' ? 'Add document type' : mode === 'edit' ? 'Edit document type' : 'Document type',
    recordLabel: record?.name,
    status: record === null ? undefined : record.isDeleted ? { label: 'Deleted', tone: 'neutral' } : record.isActive ? undefined : { label: 'Inactive', tone: 'warning' },
  }),
  saveAndNew: true,
});
