import { Component, computed } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { textOrNull } from '@erp/core/records';
import { DatePicker, FileUpload, FormGrid, FormModal, FormSpan, Select, Textarea, injectModal, type FormSaveResult, type SelectOption } from '@erp/ui';
import { firstValueFrom } from 'rxjs';
import { fileRefusal } from './file-refusal';
import type { DocumentRow, DocumentTypeChoice, SendFile } from './record-rows';

/**
 * What a record that keeps documents differently asks of the dialog. A customer and a supplier ask for none of it: a document there has a type, an expiry date, a file and a remark,
 * and takes a PDF, a picture or an Office file. An RFQ's principal documents have no date and no remark, take a .zip too, and are never shown by the name of the file.
 */
export interface DocumentDialogOptions {
  /** Asks for the expiry date. Default: yes. */
  readonly expiry?: boolean;
  /** Asks for remarks. Default: yes. */
  readonly remarks?: boolean;
  /** The endings of the files it takes, as the file box reads them. Default: a PDF, a picture or an Office file. */
  readonly accept?: string;
  /** What is said under the file box. Default: what a customer's or supplier's document takes. */
  readonly fileHint?: string;
  /** Never says what a stored file is called: its name is not for the screen to show. Default: it is shown. */
  readonly hideFileName?: boolean;
}

/** What the dialog is opened with: the document to change, or null for a new one, the types that can be chosen, and how a file is sent. */
export interface DocumentDialogData extends DocumentDialogOptions {
  readonly document: DocumentRow | null;
  readonly types: readonly DocumentTypeChoice[];
  readonly upload: SendFile;
}

const ACCEPT = '.pdf,.png,.jpg,.jpeg,.webp,.doc,.docx,.xls,.xlsx,.ppt,.pptx';
const FILE_HINT = 'PDF, an image, or a Word, Excel or PowerPoint file.';

/**
 * One row of the documents table. Its Save sends the file and puts the row in the table; the record's own Save keeps it, and a file whose
 * record is never saved is thrown away by the server.
 */
@Component({
  selector: 'erp-document-dialog',
  imports: [ReactiveFormsModule, DatePicker, FileUpload, FormGrid, FormModal, FormSpan, Select, Textarea],
  template: `
    <erp-form-modal [form]="form" [save]="save">
      <erp-form-grid>
        <erp-select label="Document type" formControlName="documentTypeId" [options]="types()" required />
        @if (showExpiry) {
          <erp-date-picker label="Expiry date" formControlName="expiryDate" />
        }
        <erp-file-upload
          erpFormSpan="full"
          label="Attachment"
          formControlName="file"
          [accept]="accept"
          [currentName]="currentName"
          [required]="data.document === null"
          [hint]="fileHint"
        />
        @if (showRemarks) {
          <erp-textarea erpFormSpan="full" label="Remarks" formControlName="remarks" [rows]="2" [maxlength]="500" />
        }
      </erp-form-grid>
    </erp-form-modal>
  `,
})
export class DocumentDialog {
  protected readonly data = injectModal<DocumentDialogData>().data;
  protected readonly accept = this.data.accept ?? ACCEPT;
  protected readonly fileHint = this.data.fileHint ?? FILE_HINT;
  protected readonly showExpiry = this.data.expiry ?? true;
  protected readonly showRemarks = this.data.remarks ?? true;
  /** The name of the file that is attached already, shown while no other is chosen: not for a record that does not say what its files are called. */
  protected readonly currentName = this.data.hideFileName === true ? undefined : this.data.document?.file?.fileName;

  /** The types offered, and the one the row already has even if it is no longer offered. */
  protected readonly types = computed<readonly SelectOption<number>[]>(() => {
    const offered = this.data.types.map((type) => ({ value: type.id, label: type.name }));
    const held = this.data.document;
    return held !== null && !offered.some((option) => option.value === held.documentTypeId) ? [...offered, { value: held.documentTypeId, label: held.documentType }] : offered;
  });

  protected readonly form = new FormGroup({
    documentTypeId: new FormControl<number | null>(this.data.document?.documentTypeId ?? null, { validators: [Validators.required] }),
    expiryDate: new FormControl<string | null>(this.data.document?.expiryDate ?? null),
    file: new FormControl<File | null>(null, { validators: this.data.document === null ? [Validators.required] : [] }),
    remarks: new FormControl(this.data.document?.remarks ?? '', { nonNullable: true, validators: [Validators.maxLength(500)] }),
  });

  protected readonly save = async (value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<DocumentRow>> => {
    let file = this.data.document?.file ?? null;
    if (value.file !== null) {
      try {
        file = await firstValueFrom(this.data.upload(value.file));
      } catch (error) {
        return { ok: false, fieldErrors: { file: [fileRefusal(error)] } };
      }
    }

    if (file === null || value.documentTypeId === null) {
      return { ok: false, fieldErrors: { file: ['Attach the document.'] } };
    }

    return {
      ok: true,
      value: {
        id: this.data.document?.id ?? null,
        documentTypeId: value.documentTypeId,
        documentType: this.types().find((type) => type.value === value.documentTypeId)?.label ?? '',
        expiryDate: value.expiryDate,
        file,
        remarks: textOrNull(value.remarks),
      },
    };
  };
}
