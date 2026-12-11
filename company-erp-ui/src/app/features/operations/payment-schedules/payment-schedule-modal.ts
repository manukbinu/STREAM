import { inject } from '@angular/core';
import { defineRecordModal } from '@erp/ui';
import { PaymentScheduleForm } from './payment-schedule-form';
import type { PaymentSchedule } from './payment-schedule-models';
import { PaymentSchedulesApi } from './payment-schedules-api';

/** How a payment schedule opens: added, changed or looked at (docs/adr/0015). */
export const paymentScheduleModal = defineRecordModal<PaymentSchedule, PaymentSchedule>({
  component: PaymentScheduleForm,
  load: (id) => inject(PaymentSchedulesApi).get(id),
  header: (mode, record) => ({
    title: mode === 'create' ? 'Add payment schedule' : mode === 'edit' ? 'Edit payment schedule' : 'Payment schedule',
    recordLabel: record?.shortName,
    status: record === null ? undefined : record.isDeleted ? { label: 'Deleted', tone: 'neutral' } : record.isActive ? undefined : { label: 'Inactive', tone: 'warning' },
  }),
  saveAndNew: true,
});
