import { Component, input, output } from '@angular/core';
import { Button } from '@erp/ui';
import { RecordMails } from '../record-parts/record-mails';
import type { QuotationFile, QuotationMail } from './quotation-models';

/** The mails of a quotation: what the supplier wrote and what it was sent. Our own sheet that came back filled in offers its prices, to be put in the quotation or to be kept as a revision of their own. */
@Component({
  selector: 'erp-quotation-mails',
  imports: [Button, RecordMails],
  template: `
    <erp-record-mails with="supplier" [mails]="mails()" [fileActions]="prices" (download)="download.emit($event)" />

    <ng-template #prices let-file>
      @if (mayEdit() && file.canUsePrices) {
        <erp-button size="sm" icon="check" [label]="'Use the prices of ' + file.fileName" [disabled]="busy()" (action)="usePrices.emit(file)">Use these prices</erp-button>
      }
      @if (mayEdit() && file.canRecordAsRevision) {
        <erp-button size="sm" icon="copy-plus" [label]="'Record the prices of ' + file.fileName + ' as a new revision'" [disabled]="busy()" (action)="recordRevision.emit(file)">
          Record as a new revision
        </erp-button>
      }
    </ng-template>
  `,
  styles: `
    :host {
      display: block;
      min-inline-size: 0;
    }
  `,
})
export class QuotationMails {
  /** The mails, oldest first, as the server gives them. */
  readonly mails = input.required<readonly QuotationMail[]>();
  /** The person may change the quotation: only then are the prices of a sheet offered. */
  readonly mayEdit = input(false);
  readonly busy = input(false);

  readonly download = output<QuotationFile>();
  readonly usePrices = output<QuotationFile>();
  readonly recordRevision = output<QuotationFile>();
}
