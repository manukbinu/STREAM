import { inject } from '@angular/core';
import { defineRecordModal } from '@erp/ui';
import { ProductCertificateForm } from './product-certificate-form';
import type { ProductCertificate } from './product-certificate-models';
import { ProductCertificatesApi } from './product-certificates-api';

/** How a product certificate opens: added, changed or looked at (docs/adr/0015). */
export const productCertificateModal = defineRecordModal<ProductCertificate, ProductCertificate>({
  component: ProductCertificateForm,
  load: (id) => inject(ProductCertificatesApi).get(id),
  header: (mode, record) => ({
    title: mode === 'create' ? 'Add product certificate' : mode === 'edit' ? 'Edit product certificate' : 'Product certificate',
    recordLabel: record?.code,
    status: record === null ? undefined : record.isDeleted ? { label: 'Deleted', tone: 'neutral' } : record.isActive ? undefined : { label: 'Inactive', tone: 'warning' },
  }),
  saveAndNew: true,
});
