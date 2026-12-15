import { Component } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { FileUpload, FormGrid, FormModal, FormSpan, injectModal, type FormSaveResult } from '@erp/ui';
import { firstValueFrom, type Observable } from 'rxjs';
import { fileRefusal } from '../record-parts/file-refusal';
import { BID_FILE_ACCEPT, BID_FILE_HINT, type BidEntry, type RfqBidDocument, type RfqBidDocumentKind } from './rfq-bid-models';

/** What the window is opened with: the entry of the sheet it attaches a file to, the document it already has (to be replaced), and how a file is sent. */
export interface RfqBidFileDialogData {
  readonly entry: BidEntry;
  readonly current: RfqBidDocument | null;
  readonly upload: (kind: RfqBidDocumentKind, file: File) => Observable<RfqBidDocument>;
}

/**
 * The small window that attaches a file to one entry of the technical details or of the bidder ICV, or replaces the one it has. Its Save sends the file and puts the row in
 * the table; the RFQ window's own Save keeps it, and a file whose RFQ is never saved is thrown away by the server.
 */
@Component({
  selector: 'erp-rfq-bid-file-dialog',
  imports: [ReactiveFormsModule, FileUpload, FormGrid, FormModal, FormSpan],
  template: `
    <erp-form-modal [form]="form" [save]="save">
      <erp-form-grid>
        <erp-file-upload erpFormSpan="full" label="Attachment" formControlName="file" [accept]="accept" [hint]="hint" required />
      </erp-form-grid>
    </erp-form-modal>
  `,
})
export class RfqBidFileDialog {
  protected readonly data = injectModal<RfqBidFileDialogData>().data;
  protected readonly accept = BID_FILE_ACCEPT;
  protected readonly hint = this.data.current === null ? BID_FILE_HINT : `Replaces ${this.data.current.fileName}. ${BID_FILE_HINT}`;

  protected readonly form = new FormGroup({
    file: new FormControl<File | null>(null, { validators: [Validators.required] }),
  });

  protected readonly save = async (value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<RfqBidDocument>> => {
    if (value.file === null) {
      return { ok: false, fieldErrors: { file: ['Attach the document.'] } };
    }

    try {
      return { ok: true, value: await firstValueFrom(this.data.upload(this.data.entry.kind, value.file)) };
    } catch (error) {
      return { ok: false, fieldErrors: { file: [fileRefusal(error)] } };
    }
  };
}
