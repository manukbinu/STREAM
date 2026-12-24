import { Component, inject } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { saveRecord } from '@erp/core/records';
import { FormModal, Lookup, NotificationService, type FormSaveResult } from '@erp/ui';
import type { ComparisonDetail } from './comparison-models';
import { ComparisonsApi } from './comparisons-api';

/** Asks which RFQ's prices are to be compared, makes the comparison and closes with it. Everything else is decided in the comparison itself, which opens after it. */
@Component({
  selector: 'erp-comparison-add-dialog',
  imports: [ReactiveFormsModule, FormModal, Lookup],
  template: `
    <erp-form-modal [form]="form" [save]="save" saveLabel="Compare prices">
      <erp-lookup
        label="RFQ"
        formControlName="rfqId"
        placeholder="Search by number or title"
        icon="scroll-text"
        [search]="find"
        [resolve]="name"
        hint="The RFQs with a price from at least one supplier and no price comparison yet."
      />
    </erp-form-modal>
  `,
})
export class ComparisonAddDialog {
  private readonly api = inject(ComparisonsApi);
  private readonly notifications = inject(NotificationService);

  protected readonly form = new FormGroup({ rfqId: new FormControl<number | null>(null, { validators: [Validators.required] }) });
  protected readonly find = this.api.findRfqs;
  protected readonly name = this.api.rfqById;

  protected readonly save = async ({ rfqId }: { rfqId: number | null }): Promise<FormSaveResult<ComparisonDetail>> => {
    const made = await saveRecord(this.api.create({ rfqId: rfqId as number }));
    if (made.ok) {
      this.notifications.success(`${(made.value as ComparisonDetail).number} added.`);
    }
    return made;
  };
}
