import { Component, computed, inject, input, output } from '@angular/core';
import { FileDownloads } from '@erp/core';
import { AddButton, DataCell, DataColumn, DataTable, ModalService, NotificationService, RowActions, StatusBadge, formatDate, localDate, type RowAction } from '@erp/ui';
import { lastValueFrom } from 'rxjs';
import type { CustomerDocument } from './customer-models';
import { CustomersApi, type DocumentTypeChoice } from './customers-api';
import { DocumentDialog, type DocumentDialogData } from './document-dialog';
import { expiryNotice } from './expiry';

interface Row extends CustomerDocument {
  /** Where the row is in the list, which is how a row that has no id yet is told apart. */
  readonly index: number;
  readonly expires: string;
  readonly notice: ReturnType<typeof expiryNotice>;
}

/** The documents of a customer: a table with a row for each, added and changed in a small dialog, and downloaded from here. */
@Component({
  selector: 'erp-customer-documents',
  imports: [AddButton, DataCell, DataColumn, DataTable, RowActions, StatusBadge],
  template: `
    @if (editable()) {
      <div class="actions">
        <erp-add-button label="Add document" (action)="edit(null)" />
      </div>
    }

    <erp-data-table label="Documents" [rows]="rows()" [rowKey]="rowKey" emptyTitle="No documents yet" emptyDescription="Trade licence, TRN certificate, contracts and the like.">
      <erp-column id="documentType" header="Document type" primary>
        <ng-template erpCell let-row>{{ row.documentType }}</ng-template>
      </erp-column>
      <erp-column id="expiryDate" header="Expiry date">
        <ng-template erpCell let-row>
          <span class="expiry">
            {{ row.expires }}
            @if (row.notice; as notice) {
              <erp-status-badge [tone]="notice.tone" [label]="notice.label" />
            }
          </span>
        </ng-template>
      </erp-column>
      <erp-column id="attachment" header="Attachment">
        <ng-template erpCell let-row>{{ row.file.fileName }}</ng-template>
      </erp-column>
      <erp-column id="remarks" header="Remarks">
        <ng-template erpCell let-row>{{ row.remarks }}</ng-template>
      </erp-column>
      <erp-column id="actions" header="Actions" headerHidden width="fit" align="end">
        <ng-template erpCell let-row>
          <erp-row-actions [actions]="actionsOf(row)" [context]="row.file.fileName" (action)="act($event, row)" />
        </ng-template>
      </erp-column>
    </erp-data-table>
  `,
  styles: `
    :host {
      display: grid;
      gap: var(--erp-space-3);
    }

    .actions {
      display: flex;
      justify-content: flex-end;
    }

    .expiry {
      display: inline-flex;
      flex-wrap: wrap;
      align-items: center;
      gap: var(--erp-space-2);
    }
  `,
})
export class CustomerDocuments {
  private readonly api = inject(CustomersApi);
  private readonly modals = inject(ModalService);
  private readonly downloads = inject(FileDownloads);
  private readonly notifications = inject(NotificationService);

  readonly documents = input.required<readonly CustomerDocument[]>();
  /** The customer the saved rows belong to; null for one that has not been saved. */
  readonly customerId = input<number | null>(null);
  /** The rows as they were last saved: only their files are on the server for this customer. */
  readonly saved = input<readonly CustomerDocument[]>([]);
  readonly types = input<readonly DocumentTypeChoice[]>([]);
  readonly editable = input(false);
  readonly documentsChange = output<readonly CustomerDocument[]>();

  private readonly today = localDate(new Date());
  protected readonly rows = computed<readonly Row[]>(() =>
    this.documents().map((document, index) => ({
      ...document,
      index,
      expires: document.expiryDate === null ? '' : formatDate(document.expiryDate),
      notice: expiryNotice(document.expiryDate, this.today),
    })),
  );
  protected readonly rowKey = (row: Row): number => row.index;

  protected actionsOf(row: Row): readonly RowAction[] {
    // A file can be fetched once its row has been saved with the customer: a new file, or one just swapped in, cannot yet.
    const stored = this.customerId() !== null && this.saved().some((old) => old.id === row.id && old.file.id === row.file.id);
    return [
      { id: 'download', label: 'Download', icon: 'download', hidden: !stored },
      { id: 'edit', label: 'Edit', icon: 'pencil', hidden: !this.editable() },
      { id: 'remove', label: 'Remove', icon: 'trash-2', tone: 'danger', hidden: !this.editable() },
    ];
  }

  protected act(action: string, row: Row): void {
    if (action === 'download') {
      void this.download(row);
    } else if (action === 'edit') {
      void this.edit(row.index);
    } else {
      this.documentsChange.emit(this.documents().filter((_, position) => position !== row.index));
    }
  }

  protected async edit(index: number | null): Promise<void> {
    const document = index === null ? null : this.documents()[index];
    const dialog = this.modals.open<DocumentDialog, CustomerDocument, DocumentDialogData>(DocumentDialog, {
      title: document === null ? 'Add document' : 'Edit document',
      mode: document === null ? 'create' : 'edit',
      size: 'md',
      data: { document, types: this.types() },
    });

    const saved = await lastValueFrom(dialog.closed, { defaultValue: undefined });
    if (saved !== undefined && saved !== null) {
      this.documentsChange.emit(index === null ? [...this.documents(), saved] : this.documents().map((old, position) => (position === index ? saved : old)));
    }
  }

  private async download(row: Row): Promise<void> {
    const customer = this.customerId();
    if (customer === null || row.id === null) {
      return;
    }

    try {
      await this.downloads.save(this.api.documentFileUrl(customer, row.id), row.file.fileName);
    } catch {
      this.notifications.error('The file could not be downloaded. Try again.');
    }
  }
}
