import { Component, computed, inject, input, output } from '@angular/core';
import { FormGroup, ReactiveFormsModule } from '@angular/forms';
import { FileDownloads } from '@erp/core';
import {
  AddButton,
  Alert,
  Button,
  DataCell,
  DataColumn,
  DataTable,
  FormSection,
  ModalService,
  NotificationService,
  RowActions,
  Select,
  Skeleton,
  TextInput,
  formatBytes,
  type RowAction,
} from '@erp/ui';
import { lastValueFrom } from 'rxjs';
import { DocumentDialog, type DocumentDialogData } from '../record-parts/document-dialog';
import type { DocumentRow, DocumentTypeChoice, SendFile } from '../record-parts/record-rows';
import { BID_FILE_ACCEPT, BID_FILE_HINT, ICV_TYPE_OPTIONS, STRUCTURE_OPTIONS, fileKindOf, type RfqPrincipalDocument } from './rfq-bid-models';

/** Whether the principal's part has come from the server yet: it is asked for when the window opens, apart from the RFQ. */
export type PrincipalStatus = 'loading' | 'ready' | 'failed';

interface Row extends RfqPrincipalDocument {
  /** Where the row is in the list, which is how a document that was only just sent is told apart (its id is the file's). */
  readonly index: number;
  /** Sl. no.: its place in the list, from 1. */
  readonly number: number;
  /** What kind of file it is and how large: never what it was called. */
  readonly attachment: string;
  readonly actions: readonly RowAction[];
}

/** The document as the shared documents dialog holds it: the document is its own file, so its id is the file's, and the file has no name to show. */
function dialogRowOf(document: RfqPrincipalDocument): DocumentRow {
  return {
    id: document.id,
    documentTypeId: document.documentTypeId,
    documentType: document.documentType,
    expiryDate: null,
    file: { id: document.id, fileName: '', contentType: document.contentType, size: document.size },
    remarks: null,
  };
}

function principalDocumentOf(row: DocumentRow): RfqPrincipalDocument {
  return { id: row.file.id, documentTypeId: row.documentTypeId, documentType: row.documentType, contentType: row.file.contentType, size: row.file.size };
}

/**
 * The Principal documents tab: the principal's ICV (3.12.4: its type, whether it is a consortium or a joint venture, and its percentage) above a table of its documents
 * (3.12.1 to 3.12.3 and any others: a quotation, a price breakdown, an agency agreement certificate), each of a document type of the company's own. A document is added and
 * changed in the small window customers and suppliers add theirs in, without a date or remarks. **A document is shown by its type, its kind and its size, and never by the name of
 * the file**: that name usually names the supplier, and nothing of an RFQ may. The tab exists only for a person who may see the documents.
 */
@Component({
  selector: 'erp-rfq-principal-documents',
  imports: [ReactiveFormsModule, AddButton, Alert, Button, DataCell, DataColumn, DataTable, FormSection, RowActions, Select, Skeleton, TextInput],
  template: `
    @switch (status()) {
      @case ('loading') {
        <div class="loading" aria-busy="true">
          <span class="visually-hidden">Loading the principal documents</span>
          <erp-skeleton height="3rem" shape="block" />
          <erp-skeleton height="8rem" shape="block" />
        </div>
      }
      @case ('failed') {
        <erp-alert tone="danger" heading="The principal documents could not be loaded">
          {{ failure() }}
          <erp-button size="sm" icon="refresh-cw" (action)="retry.emit()">Try again</erp-button>
        </erp-alert>
      }
      @default {
        <ng-container [formGroup]="group()">
          <erp-form-section heading="Principal ICV">
            <erp-select label="3.12.4.1 Type" formControlName="icvType" [options]="icvTypes" clearable [placeholder]="placeholder()" [readonly]="!editable()" />
            <erp-select
              label="3.12.4.2 Consortium or Joint Venture or Not Applicable"
              formControlName="structure"
              [options]="structures"
              clearable
              [placeholder]="placeholder()"
              [readonly]="!editable()"
            />
            <erp-text-input
              label="3.12.4.3 ICV percentage in latest/valid certificate"
              formControlName="icvScore"
              inputmode="decimal"
              maxlength="6"
              autocomplete="off"
              [readonly]="!editable()"
            />
          </erp-form-section>
        </ng-container>

        <erp-form-section heading="Documents" columns="1">
          @if (editable()) {
            <div class="actions">
              <erp-add-button label="Add document" (action)="edit(null)" />
            </div>
          }

          <erp-data-table
            label="Principal documents"
            [rows]="rows()"
            [rowKey]="rowKey"
            emptyTitle="No principal documents yet"
            emptyDescription="The principal's quotation, price breakdown and agency agreement certificate."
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
      }
    }
  `,
  styles: `
    :host {
      display: block;
    }

    .loading {
      display: flex;
      flex-direction: column;
      gap: var(--erp-space-3);
    }

    .actions {
      display: flex;
      justify-content: flex-end;
      margin-block-end: var(--erp-space-3);
    }

    .visually-hidden {
      position: absolute;
      inline-size: 1px;
      block-size: 1px;
      margin: -1px;
      padding: 0;
      overflow: hidden;
      border: 0;
      white-space: nowrap;
      clip-path: inset(50%);
    }
  `,
})
export class RfqPrincipalDocuments {
  private readonly modals = inject(ModalService);
  private readonly downloads = inject(FileDownloads);
  private readonly notifications = inject(NotificationService);

  /** The window's `principal` group: icvType, structure and icvScore are the controls this tab binds. */
  readonly group = input.required<FormGroup>();
  readonly status = input<PrincipalStatus>('ready');
  /** Why the principal's part could not be read, in the server's words. */
  readonly failure = input<string | null>(null);
  /** The documents as the form holds them: the ones the RFQ has, and the ones just sent for it. */
  readonly documents = input.required<readonly RfqPrincipalDocument[]>();
  /** The documents as they were last saved: only these can be read back from the RFQ. */
  readonly saved = input<readonly RfqPrincipalDocument[]>([]);
  /** Where a saved document is read from; null for an RFQ that has not been saved. */
  readonly fileUrl = input<((documentId: number) => string) | null>(null);
  /** The document types a document can be of. */
  readonly documentTypes = input<readonly DocumentTypeChoice[]>([]);
  /** Sends a chosen file ahead of the RFQ's own Save, as a principal's document. What it answers is the file, with no name worth showing. */
  readonly upload = input.required<SendFile>();
  readonly editable = input(false);
  readonly documentsChange = output<readonly RfqPrincipalDocument[]>();
  /** Asked to read the principal's part again. */
  readonly retry = output<void>();

  /** What an empty choice says: the library's own "Select" is for a choice that can be made, and a choice that cannot says that nothing was answered. */
  protected readonly placeholder = computed(() => (this.editable() ? undefined : 'Not answered'));
  protected readonly icvTypes = ICV_TYPE_OPTIONS;
  protected readonly structures = STRUCTURE_OPTIONS;

  protected readonly rows = computed<readonly Row[]>(() =>
    this.documents().map((document, index) => {
      // A document can be read back once it has been saved with the RFQ: one just sent cannot yet, because it belongs to nobody.
      const stored = this.fileUrl() !== null && this.saved().some((old) => old.id === document.id);
      return {
        ...document,
        index,
        number: index + 1,
        attachment: `${fileKindOf(document.contentType)}, ${formatBytes(document.size)}`,
        actions: [
          { id: 'view', label: 'View', icon: 'eye', hidden: !stored },
          { id: 'edit', label: 'Edit', icon: 'pencil', hidden: !this.editable() },
          { id: 'remove', label: 'Delete', icon: 'trash-2', tone: 'danger', hidden: !this.editable() },
        ],
      };
    }),
  );
  protected readonly rowKey = (row: Row): number => row.index;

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
      title: held === null ? 'Add principal document' : 'Edit principal document',
      mode: held === null ? 'create' : 'edit',
      size: 'md',
      data: {
        document: held === null ? null : dialogRowOf(held),
        types: this.documentTypes(),
        upload: this.upload(),
        expiry: false,
        remarks: false,
        hideFileName: true,
        accept: BID_FILE_ACCEPT,
        fileHint: held === null ? BID_FILE_HINT : `A document is attached already. Leave this empty to keep it, or choose a file to replace it. ${BID_FILE_HINT}`,
      },
    });

    const saved = await lastValueFrom(dialog.closed, { defaultValue: undefined });
    if (saved !== undefined && saved !== null) {
      const document = principalDocumentOf(saved);
      this.documentsChange.emit(index === null ? [...this.documents(), document] : this.documents().map((old, position) => (position === index ? document : old)));
    }
  }

  private async view(row: Row): Promise<void> {
    const fileUrl = this.fileUrl();
    if (fileUrl === null) {
      return;
    }

    try {
      // The server names what is saved (the RFQ's number and the document type): the name the file was uploaded under is not kept.
      await this.downloads.view(fileUrl(row.id), 'Principal document');
    } catch {
      this.notifications.error('The document could not be opened. Try again.');
    }
  }
}
