import { Component, inject } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { saveRecord } from '@erp/core/records';
import { FormModal, Lookup, NotificationService, type FormSaveResult } from '@erp/ui';
import type { ProposalDetail } from './proposal-models';
import { ProposalsApi } from './proposals-api';

/** Asks which RFQ the proposal is for, makes it and closes with it. Everything else is put in in the proposal itself, which opens after it. */
@Component({
  selector: 'erp-proposal-add-dialog',
  imports: [ReactiveFormsModule, FormModal, Lookup],
  template: `
    <erp-form-modal [form]="form" [save]="save" saveLabel="Prepare proposal">
      <erp-lookup
        label="RFQ"
        formControlName="rfqId"
        placeholder="Search by number or title"
        icon="scroll-text"
        [search]="find"
        [resolve]="name"
        hint="The RFQs with an approved cost sheet and no proposal yet."
      />
    </erp-form-modal>
  `,
})
export class ProposalAddDialog {
  private readonly api = inject(ProposalsApi);
  private readonly notifications = inject(NotificationService);

  protected readonly form = new FormGroup({ rfqId: new FormControl<number | null>(null, { validators: [Validators.required] }) });
  protected readonly find = this.api.findRfqs;
  protected readonly name = this.api.rfqById;

  protected readonly save = async ({ rfqId }: { rfqId: number | null }): Promise<FormSaveResult<ProposalDetail>> => {
    const made = await saveRecord(this.api.create({ rfqId: rfqId as number }));
    if (made.ok) {
      this.notifications.success(`${(made.value as ProposalDetail).number} added.`);
    }
    return made;
  };
}
