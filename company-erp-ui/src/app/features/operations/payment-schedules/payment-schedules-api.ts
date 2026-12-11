import { Service } from '@angular/core';
import { RecordsApi } from '@erp/core/records';
import type { PaymentSchedule, PaymentScheduleInput } from './payment-schedule-models';

/** The payment schedules of the company the person is working in. */
@Service()
export class PaymentSchedulesApi extends RecordsApi<PaymentSchedule, PaymentSchedule, PaymentScheduleInput> {
  constructor() {
    super('payment-schedules', 'operations');
  }
}
