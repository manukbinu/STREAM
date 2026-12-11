import { Component, computed, inject } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { requiredText, saveRecord, trimmed } from '@erp/core/records';
import { FormModal, FormSection, PERMISSION_CHECKER, Switch, TextInput, injectRecordModal, type FormSaveResult } from '@erp/ui';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import type { PaymentSchedule } from './payment-schedule-models';
import { PaymentSchedulesApi } from './payment-schedules-api';

const WHOLE_NUMBER = /^\d{1,3}$/;
const MAX_DAYS = 365;

/** A payment schedule: its name, the short name documents show, and how many days a customer has to pay. */
@Component({
  selector: 'erp-payment-schedule-form',
  imports: [ReactiveFormsModule, FormModal, FormSection, Switch, TextInput],
  templateUrl: './payment-schedule-form.html',
})
export class PaymentScheduleForm {
  private readonly api = inject(PaymentSchedulesApi);
  private readonly permissions = inject(PERMISSION_CHECKER);
  protected readonly context = injectRecordModal<PaymentSchedule, PaymentSchedule>();

  protected readonly canEdit = computed(() => this.permissions.can(OPERATIONS_PERMISSIONS.paymentSchedule.edit));
  protected readonly successMessage = this.context.mode === 'create' ? 'Payment schedule added.' : 'Payment schedule saved.';

  protected readonly form = new FormGroup({
    name: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(100)] }),
    shortName: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(20)] }),
    days: new FormControl('', { nonNullable: true, validators: [requiredText, trimmed(Validators.pattern(WHOLE_NUMBER)), trimmed(Validators.max(MAX_DAYS))] }),
    isActive: new FormControl(true, { nonNullable: true }),
  });

  constructor() {
    const record = this.context.record;
    if (record !== null) {
      this.form.patchValue({ name: record.name, shortName: record.shortName, days: String(record.days), isActive: record.isActive });
    }
  }

  protected readonly save = (value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<PaymentSchedule>> => {
    const input = { name: value.name.trim(), shortName: value.shortName.trim(), days: Number(value.days.trim()), isActive: value.isActive };

    const record = this.context.record;
    return saveRecord(record === null ? this.api.create(input) : this.api.update(record.id, { ...input, version: record.version }), {
      'payment_schedule.name_taken': 'name',
      'payment_schedule.short_name_taken': 'shortName',
    });
  };
}
