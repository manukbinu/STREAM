import { Component, computed, inject, input, output } from '@angular/core';
import { FileDownloads } from '@erp/core';
import { AddButton, DataCell, DataColumn, DataTable, FormSection, ModalService, NotificationService, RowActions, formatBytes, type RowAction } from '@erp/ui';
import { lastValueFrom, type Observable } from 'rxjs';
import { DocumentDialog, type DocumentDialogData } from '../record-parts/document-dialog';
import type { DocumentRow, DocumentTypeChoice, SendFile } from '../record-parts/record-rows';
import { BID_FILE_ACCEPT, BID_FILE_HINT, type AdditionalDocumentKind, type RfqBidAdditionalDocument, type RfqBidDocument } from './rfq-bid-models';

interface Row extends RfqBidAdditionalDocument {
  /** Where the document is in the whole list of both tabs: how it is told apart from another, since a document that was only just sent has no number of its own to go by. */
  readonly index: number;
  /** Sl. no.: its place among the documents of this tab, from 1. */
  readonly number: number;
  /** The name and the weight of the file. */
  readonly attachment: string;
  readonly actions: readonly RowAction[];
}

/** The document as the shared documents dialog holds it: its own file, so its id is the file's. */
function dialogRowOf(document: RfqBidAdditionalDocument): DocumentRow {
  return {
    id: document.id,
    documentTypeId: document.documentTypeId,
    documentType: document.documentType,
    expiryDate: null,
    file: { id: document.id, fileName: document.fileName, contentType: document.contentType, size: document.size },
    remarks: null,
  };
}

const WHAT_IT_IS: Readonly<Record<AdditionalDocumentKind, string>> = {
  technical_additional: 'the technical details',
  icv_additional: 'the bidder ICV',
};

/**
 * Any other document that goes with the technical details or with the bidder ICV, beside the entries of the sheet that ask for one: as many as the company likes, each of a document type
 * of its own, added and changed in the small window customers and suppliers add theirs in (without a date or remarks), listed as the principal's documents are, with a number. It is shown by
 * the name of the file, as the entries of the sheet are. The documents of both tabs are one list in the window's form, in the order they were put in; this table shows and changes those
 * of its own tab and gives the list back whole.
 */
@Component({
  selector: 'erp-rfq-additional-documents',
  imports: [AddButton, DataCell, DataColumn, DataTable, FormSection, RowActions],
  template: `
    <erp-form-section heading="Additional documents" columns="1">
      @if (editable()) {
        <div class="actions">
          <erp-add-button label="Add document" (action)="edit(null)" />
        </div>
      }

      <erp-data-table
        [label]="label()"
        [rows]="rows()"
        [rowKey]="rowKey"
        emptyTitle="No additional documents yet"
        [emptyDescription]="'Any other document that goes with ' + whatItIs() + '.'"
      >
        <erp-column id="number" header="Sl. no.">
          <ng-template erpCell let-row>{{ row.number }}</ng-template>
        </erp-column>
        <erp-column id="documentType" header="Document type" primary>
          <ng-template erpCell let-row>{{ row.documentType }}</ng-template>
        </erp-column>
        <erp-column id="attachment" header="Attachment">
          <ng-template erpCell let-row>{{ row.attachment }}</ng-template>
        </erp-column>
        <erp-column id="actions" header="Actions" headerHidden width="fit" align="end">
          <ng-template erpCell let-row>
            <erp-row-actions [actions]="row.actions" [context]="row.documentType + ', no. ' + row.number" [inlineCount]="3" (action)="act($event, row)" />
          </ng-template>
        </erp-column>
      </erp-data-table>
    </erp-form-section>
  `,
  styles: `
    :host {
      display: block;
      margin-block-start: var(--erp-form-section-gap);
    }

    .actions {
      display: flex;
      justify-content: flex-end;
      margin-block-end: var(--erp-space-3);
    }
  `,
})
export class RfqAdditionalDocuments {
  private readonly modals = inject(ModalService);
  private readonly downloads = inject(FileDownloads);
  private readonly notifications = inject(NotificationService);

  /** Which tab's documents this table shows and adds to. */
  readonly kind = input.required<AdditionalDocumentKind>();
  /** All the additional documents as the form holds them, those of both tabs: the ones the RFQ has, and the ones just sent for it. */
  readonly documents = input.required<readonly RfqBidAdditionalDocument[]>();
  /** The documents as they were last saved: only these can be read back from the RFQ. */
  readonly saved = input<readonly RfqBidAdditionalDocument[]>([]);
  /** Where a saved document is read from; null for an RFQ that has not been saved. */
  readonly fileUrl = input<((documentId: number) => string) | null>(null);
  /** The document types a document can be of. */
  readonly documentTypes = input<readonly DocumentTypeChoice[]>([]);
  /** Sends a chosen file ahead of the RFQ's own Save, as one of this kind. */
  readonly upload = input.required<(kind: AdditionalDocumentKind, file: File) => Observable<RfqBidDocument>>();
  readonly editable = input(false);
  /** The whole list, after a document of this tab was added, changed or taken away. */
  readonly documentsChange = output<readonly RfqBidAdditionalDocument[]>();

  protected readonly whatItIs = computed(() => WHAT_IT_IS[this.kind()]);
  /** What the table is called to a screen reader. */
  protected readonly label = computed(() => `Additional documents of ${this.whatItIs()}`);

  protected readonly rows = computed<readonly Row[]>(() => {
    let number = 0;
    return this.documents().flatMap((document, index) => {
      if (document.kind !== this.kind()) {
        return [];
      }

      number += 1;
      // A document can be read back once it has been saved with the RFQ: one just sent cannot yet, because it belongs to nobody.
      const stored = this.fileUrl() !== null && this.saved().some((old) => old.id === document.id);
      return [
        {
          ...document,
          index,
          number,
          attachment: `${document.fileName}, ${formatBytes(document.size)}`,
          actions: [
            { id: 'view', label: 'View', icon: 'eye', hidden: !stored },
            { id: 'edit', label: 'Edit', icon: 'pencil', hidden: !this.editable() },
            { id: 'remove', label: 'Delete', icon: 'trash-2', tone: 'danger', hidden: !this.editable() },
          ] satisfies readonly RowAction[],
        },
      ];
    });
  });
  protected readonly rowKey = (row: Row): number => row.index;

  private readonly send: SendFile = (file) => this.upload()(this.kind(), file);

  protected act(action: string, row: Row): void {
    if (action === 'view') {
      void this.view(row);
    } else if (action === 'edit') {
      void this.edit(row.index);
    } else {
      this.documentsChange.emit(this.documents().filter((_, position) => position !== row.index));
    }
  }

  protected async edit(index: number | null): Promise<void> {
    const held = index === null ? null : this.documents()[index];
    const dialog = this.modals.open<DocumentDialog, DocumentRow, DocumentDialogData>(DocumentDialog, {
      title: held === null ? 'Add additional document' : 'Edit additional document',
      mode: held === null ? 'create' : 'edit',
      size: 'md',
      data: {
        document: held === null ? null : dialogRowOf(held),
        types: this.documentTypes(),
        upload: this.send,
        expiry: false,
        remarks: false,
        accept: BID_FILE_ACCEPT,
        fileHint: held === null ? BID_FILE_HINT : `A document is attached already. Leave this empty to keep it, or choose a file to replace it. ${BID_FILE_HINT}`,
      },
    });

    const saved = await lastValueFrom(dialog.closed, { defaultValue: undefined });
    if (saved !== undefined && saved !== null) {
      const document: RfqBidAdditionalDocument = {
        id: saved.file.id,
        kind: this.kind(),
        documentTypeId: saved.documentTypeId,
        documentType: saved.documentType,
        fileName: saved.file.fileName,
        contentType: saved.file.contentType,
        size: saved.file.size,
      };
      this.documentsChange.emit(index === null ? [...this.documents(), document] : this.documents().map((old, position) => (position === index ? document : old)));
    }
  }

  private async view(row: Row): Promise<void> {
    const fileUrl = this.fileUrl();
    if (fileUrl === null) {
      return;
    }

    try {
      await this.downloads.view(fileUrl(row.id), row.fileName);
    } catch {
      this.notifications.error('The document could not be opened. Try again.');
    }
  }
}
