import { Component } from '@angular/core';
import { FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { requiredText } from '@erp/core/records';
import { Alert, FormModal, TextInput, injectModal, type FormSaveResult } from '@erp/ui';
import { filled } from '../record-parts/form-parts';
import { MAX_SENT_WAY, type ProposalNote } from './proposal-models';

export interface ProposalSentData {
  /** What the person has to have read before the proposal goes to the customer. */
  readonly warnings: readonly ProposalNote[];
}

/** Asks how a proposal is sent that does not go by mail, such as through the customer's portal, and closes with the answer. Nothing is sent by it: the person does that. */
@Component({
  selector: 'erp-proposal-sent-dialog',
  imports: [ReactiveFormsModule, Alert, FormModal, TextInput],
  template: `
    <erp-form-modal [form]="form" [save]="save" [saveLabel]="warnings.length > 0 ? 'Mark as sent as it is' : 'Mark as sent'">
      <p class="part">No mail goes out. You send the proposal yourself: it is kept exactly as it is now, as PDF and Excel, in the Files tab. After that only a new revision can change it.</p>
      @if (warnings.length > 0) {
        <erp-alert class="part" tone="warning" heading="Look at this first">
          <ul class="points">
            @for (warning of warnings; track $index) {
              <li>{{ warning.message }}</li>
            }
          </ul>
        </erp-alert>
      }
      <erp-text-input label="How is it sent?" formControlName="way" placeholder="SAP Ariba" autocomplete="off" [maxlength]="maxWay" hint="For example the customer's portal, or by hand." />
    </erp-form-modal>
  `,
  styles: `
    .part {
      display: block;
      margin: 0 0 var(--erp-space-4);
    }

    .points {
      margin: 0;
      padding-inline-start: var(--erp-space-5);
    }
  `,
})
export class ProposalSentDialog {
  protected readonly warnings = injectModal<ProposalSentData, string>().data.warnings;
  protected readonly maxWay = MAX_SENT_WAY;
  protected readonly form = new FormGroup({ way: filled('', requiredText, Validators.maxLength(MAX_SENT_WAY)) });

  protected readonly save = ({ way }: { way: string }): Promise<FormSaveResult<string>> => Promise.resolve({ ok: true, value: way.trim() });
}
