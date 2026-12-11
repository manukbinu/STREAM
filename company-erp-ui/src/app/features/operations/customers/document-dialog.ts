import { Component, computed, inject } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { ApiError } from '@erp/core';
import { textOrNull } from '@erp/core/records';
import { DatePicker, FileUpload, FormGrid, FormModal, FormSpan, Select, Textarea, injectModal, type FormSaveResult, type SelectOption } from '@erp/ui';
import { firstValueFrom } from 'rxjs';
import type { CustomerDocument } from './customer-models';
import { CustomersApi, type DocumentTypeChoice } from './customers-api';

/** What the dialog is opened with: the document to change, or null for a new one, and the types that can be chosen. */
export interface DocumentDialogData {
  readonly document: CustomerDocument | null;
  readonly types: readonly DocumentTypeChoice[];
}

const ACCEPT = '.pdf,.png,.jpg,.jpeg,.webp,.doc,.docx,.xls,.xlsx,.ppt,.pptx';

/**
 * One row of the documents table. Its Save sends the file and puts the row in the table; the customer's own Save keeps it, and a file whose
 * customer is never saved is thrown away by the server.
 */
@Component({
  selector: 'erp-document-dialog',
  imports: [ReactiveFormsModule, DatePicker, FileUpload, FormGrid, FormModal, FormSpan, Select, Textarea],
  template: `
    <erp-form-modal [form]="form" [save]="save">
      <erp-form-grid>
        <erp-select label="Document type" formControlName="documentTypeId" [options]="types()" required />
        <erp-date-picker label="Expiry date" formControlName="expiryDate" />
        <erp-file-upload
          erpFormSpan="full"
          label="Attachment"
          formControlName="file"
          [accept]="accept"
          [currentName]="data.document?.file?.fileName"
          [required]="data.document === null"
          hint="PDF, an image, or a Word, Excel or PowerPoint file."
        />
        <erp-textarea erpFormSpan="full" label="Remarks" formControlName="remarks" [rows]="2" [maxlength]="500" />
      </erp-form-grid>
    </erp-form-modal>
  `,
})
export class DocumentDialog {
  private readonly api = inject(CustomersApi);
  protected readonly data = injectModal<DocumentDialogData>().data;
  protected readonly accept = ACCEPT;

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

  protected readonly save = async (value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<CustomerDocument>> => {
    let file = this.data.document?.file ?? null;
    if (value.file !== null) {
      try {
        file = await firstValueFrom(this.api.upload('document', value.file));
      } catch (error) {
        const failure = ApiError.from(error);
        return { ok: false, fieldErrors: { file: [failure.fieldErrors['file']?.[0] ?? failure.message] } };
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
