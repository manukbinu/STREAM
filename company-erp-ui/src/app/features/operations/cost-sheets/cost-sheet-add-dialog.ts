import { Component, inject } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { saveRecord } from '@erp/core/records';
import { FormModal, Lookup, NotificationService, type FormSaveResult } from '@erp/ui';
import type { CostSheetDetail } from './cost-sheet-models';
import { CostSheetsApi } from './cost-sheets-api';

/** Asks which RFQ the cost sheet is for, makes it and closes with it. Everything else is entered in the cost sheet itself, which opens after it. */
@Component({
  selector: 'erp-cost-sheet-add-dialog',
  imports: [ReactiveFormsModule, FormModal, Lookup],
  template: `
    <erp-form-modal [form]="form" [save]="save" saveLabel="Prepare cost sheet">
      <erp-lookup
        label="RFQ"
        formControlName="rfqId"
        placeholder="Search by number or title"
        icon="scroll-text"
        [search]="find"
        [resolve]="name"
        hint="The RFQs with a completed price comparison and no cost sheet yet."
      />
    </erp-form-modal>
  `,
})
export class CostSheetAddDialog {
  private readonly api = inject(CostSheetsApi);
  private readonly notifications = inject(NotificationService);

  protected readonly form = new FormGroup({ rfqId: new FormControl<number | null>(null, { validators: [Validators.required] }) });
  protected readonly find = this.api.findRfqs;
  protected readonly name = this.api.rfqById;

  protected readonly save = async ({ rfqId }: { rfqId: number | null }): Promise<FormSaveResult<CostSheetDetail>> => {
    const made = await saveRecord(this.api.create({ rfqId: rfqId as number }));
    if (made.ok) {
      this.notifications.success(`${(made.value as CostSheetDetail).number} added.`);
    }
    return made;
  };
}
