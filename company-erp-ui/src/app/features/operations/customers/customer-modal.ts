import { inject } from '@angular/core';
import { defineRecordModal } from '@erp/ui';
import { CustomerForm } from './customer-form';
import type { CustomerDetail } from './customer-models';
import { CustomersApi } from './customers-api';

/** How a customer opens: added, changed or looked at (docs/adr/0015). */
export const customerModal = defineRecordModal<CustomerDetail, CustomerDetail>({
  component: CustomerForm,
  load: (id) => inject(CustomersApi).get(id),
  header: (mode, customer) => ({
    title: mode === 'create' ? 'Add customer' : mode === 'edit' ? 'Edit customer' : 'Customer',
    recordLabel: customer?.code,
    status: customer === null ? undefined : customer.isDeleted ? { label: 'Deleted', tone: 'neutral' } : customer.isActive ? undefined : { label: 'Inactive', tone: 'warning' },
  }),
  size: 'xl',
  saveAndNew: true,
});
