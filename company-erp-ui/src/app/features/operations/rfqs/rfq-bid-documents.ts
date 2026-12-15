import { Component, computed, inject, input, output } from '@angular/core';
import { FileDownloads } from '@erp/core';
import { DataCell, DataColumn, DataTable, ModalService, NotificationService, RowActions, formatBytes, type RowAction } from '@erp/ui';
import { lastValueFrom, type Observable } from 'rxjs';
import { RfqBidFileDialog, type RfqBidFileDialogData } from './rfq-bid-file-dialog';
import type { BidEntry, RfqBidDocument, RfqBidDocumentKind } from './rfq-bid-models';

interface Row {
  readonly entry: BidEntry;
  readonly document: RfqBidDocument | null;
  /** What the row says is attached: the name and the weight of the file, or that nothing is. */
  readonly attachment: string;
  /** What names the row to a screen reader, whichever of its buttons is pressed. */
  readonly context: string;
  readonly actions: readonly RowAction[];
}

/**
 * The entries of the sheet that take a file (a part of the technical details, a part of the bidder ICV): one row for each, with its number in the sheet, and what is attached to it,
 * if anything. A file is attached or replaced in a small window, and a saved one is looked at from here. The documents are the whole list of the bid, so a row changes only its own
 * entry and gives the list back whole.
 */
@Component({
  selector: 'erp-rfq-bid-documents',
  imports: [DataCell, DataColumn, DataTable, RowActions],
  template: `
    <erp-data-table [label]="label()" [rows]="rows()" [rowKey]="rowKey">
      <erp-column id="number" header="No.">
        <ng-template erpCell let-row>{{ row.entry.number }}</ng-template>
      </erp-column>
      <erp-column id="document" header="Document" primary>
        <ng-template erpCell let-row>{{ row.entry.label }}</ng-template>
      </erp-column>
      <erp-column id="attachment" header="Attachment">
        <ng-template erpCell let-row>{{ row.attachment }}</ng-template>
      </erp-column>
      <erp-column id="actions" header="Actions" headerHidden width="fit" align="end">
        <ng-template erpCell let-row>
          <erp-row-actions [actions]="row.actions" [context]="row.context" [inlineCount]="3" (action)="act($event, row)" />
        </ng-template>
      </erp-column>
    </erp-data-table>
  `,
  styles: `
    :host {
      display: block;
    }
  `,
})
export class RfqBidDocuments {
  private readonly modals = inject(ModalService);
  private readonly downloads = inject(FileDownloads);
  private readonly notifications = inject(NotificationService);

  /** What the table is called to a screen reader. */
  readonly label = input('Documents to attach');
  /** The entries this table has a row for, in the order of the sheet. */
  readonly entries = input.required<readonly BidEntry[]>();
  /** All the bid's documents as the form holds them: the ones it has, and the ones just sent for it. Only the entries of this table are looked at. */
  readonly documents = input.required<readonly RfqBidDocument[]>();
  /** The documents as they were last saved: only these can be read back from the RFQ. */
  readonly saved = input<readonly RfqBidDocument[]>([]);
  /** Where a saved document is read from; null for an RFQ that has not been saved. */
  readonly fileUrl = input<((documentId: number) => string) | null>(null);
  /** Sends a chosen file ahead of the RFQ's own Save. */
  readonly upload = input.required<(kind: RfqBidDocumentKind, file: File) => Observable<RfqBidDocument>>();
  readonly editable = input(false);
  /** The whole list of documents, after one of them was attached, replaced or removed. */
  readonly documentsChange = output<readonly RfqBidDocument[]>();

  protected readonly rows = computed<readonly Row[]>(() =>
    this.entries().map((entry) => {
      const document = this.documents().find((candidate) => candidate.kind === entry.kind) ?? null;
      return {
        entry,
        document,
        attachment: document === null ? 'None' : `${document.fileName}, ${formatBytes(document.size)}`,
        context: `${entry.number} ${entry.label}`,
        actions: this.actionsOf(document),
      };
    }),
  );
  protected readonly rowKey = (row: Row): string => row.entry.kind;

  private actionsOf(document: RfqBidDocument | null): readonly RowAction[] {
    if (document === null) {
      return [{ id: 'attach', label: 'Attach', icon: 'upload', hidden: !this.editable() }];
    }

    // A document can be read back once it has been saved with the RFQ: one just sent cannot yet, because it belongs to nobody.
    const stored = this.fileUrl() !== null && this.saved().some((old) => old.id === document.id);
    return [
      { id: 'view', label: 'View', icon: 'eye', hidden: !stored },
      { id: 'replace', label: 'Replace', icon: 'upload', hidden: !this.editable() },
      { id: 'remove', label: 'Remove', icon: 'trash-2', tone: 'danger', hidden: !this.editable() },
    ];
  }

  protected act(action: string, row: Row): void {
    if (action === 'view') {
      void this.view(row.document);
    } else if (action === 'remove') {
      this.documentsChange.emit(this.documents().filter((document) => document.kind !== row.entry.kind));
    } else {
      void this.attach(row);
    }
  }

  private async attach(row: Row): Promise<void> {
    const dialog = this.modals.open<RfqBidFileDialog, RfqBidDocument, RfqBidFileDialogData>(RfqBidFileDialog, {
      title: `${row.entry.number} ${row.entry.label}`,
      mode: row.document === null ? 'create' : 'edit',
      size: 'md',
      data: { entry: row.entry, current: row.document, upload: this.upload() },
    });

    const attached = await lastValueFrom(dialog.closed, { defaultValue: undefined });
    if (attached !== undefined && attached !== null) {
      this.documentsChange.emit([...this.documents().filter((document) => document.kind !== row.entry.kind), attached]);
    }
  }

  private async view(document: RfqBidDocument | null): Promise<void> {
    const fileUrl = this.fileUrl();
    if (fileUrl === null || document === null) {
      return;
    }

    try {
      await this.downloads.view(fileUrl(document.id), document.fileName);
    } catch {
      this.notifications.error('The document could not be opened. Try again.');
    }
  }
}
