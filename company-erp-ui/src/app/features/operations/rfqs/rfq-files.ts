import { Component, computed, effect, inject, input, output, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { FileDownloads } from '@erp/core';
import { DataCell, DataColumn, DataTable, FileUpload, NotificationService, RowActions, formatBytes, type RowAction } from '@erp/ui';
import { firstValueFrom, type Observable } from 'rxjs';
import { fileRefusal } from '../record-parts/file-refusal';
import { MAX_FILES, type RfqFile } from './rfq-models';

/** The endings of the files that can be attached: a PDF or an Excel sheet. The server reads the bytes and has the last word. */
export const RFQ_FILE_ACCEPT = '.pdf,.xls,.xlsx';

/** What a file kind is called: the customer's PDF or Excel sheet. */
export const fileKind = (contentType: string): string => (contentType === 'application/pdf' ? 'PDF' : /excel|spreadsheetml/i.test(contentType) ? 'Excel' : contentType);

interface Row extends RfqFile {
  readonly kind: string;
  readonly weight: string;
  readonly actions: readonly RowAction[];
}

/**
 * The customer's files of an RFQ (a PDF or an Excel sheet): chosen here, sent at once, and kept by the RFQ when it is saved. A file that was
 * sent and whose RFQ is never saved belongs to nobody, and the server throws it away. Reading the files to fill in the lines is a later step.
 */
@Component({
  selector: 'erp-rfq-files',
  imports: [ReactiveFormsModule, DataCell, DataColumn, DataTable, FileUpload, RowActions],
  template: `
    @if (editable()) {
      <erp-file-upload
        label="Add a file"
        [formControl]="chosen"
        [accept]="accept"
        [busy]="sending()"
        [error]="refusal()"
        [hint]="atLimit() ? limitNote : note"
      />
    } @else {
      <p class="note">{{ note }}</p>
    }

    <erp-data-table label="Files" [rows]="rows()" [rowKey]="rowKey" emptyTitle="No files yet" emptyDescription="Attach the customer's PDF or Excel sheet of this RFQ.">
      <erp-column id="fileName" header="File" primary>
        <ng-template erpCell let-row>{{ row.fileName }}</ng-template>
      </erp-column>
      <erp-column id="kind" header="Type" hideBelow="sm">
        <ng-template erpCell let-row>{{ row.kind }}</ng-template>
      </erp-column>
      <erp-column id="size" header="Size" align="end">
        <ng-template erpCell let-row>{{ row.weight }}</ng-template>
      </erp-column>
      <erp-column id="actions" header="Actions" headerHidden width="fit" align="end">
        <ng-template erpCell let-row>
          <erp-row-actions [actions]="row.actions" [context]="row.fileName" (action)="act($event, row)" />
        </ng-template>
      </erp-column>
    </erp-data-table>
  `,
  styles: `
    :host {
      display: grid;
      gap: var(--erp-space-3);
    }

    .note {
      margin: 0;
      color: var(--erp-color-text-muted);
      font-size: var(--erp-font-size-sm);
    }
  `,
})
export class RfqFiles {
  private readonly downloads = inject(FileDownloads);
  private readonly notifications = inject(NotificationService);

  /** The RFQ's files as the form holds them: the ones it has, and the ones just sent for it. */
  readonly files = input.required<readonly RfqFile[]>();
  /** The files as they were last saved: only these can be read back from the RFQ. */
  readonly saved = input<readonly RfqFile[]>([]);
  /** Where a saved file is read from; null for an RFQ that has not been saved. */
  readonly fileUrl = input<((fileId: number) => string) | null>(null);
  /** Sends a chosen file ahead of the RFQ's own Save. */
  readonly upload = input.required<(file: File) => Observable<RfqFile>>();
  readonly editable = input(false);
  readonly filesChange = output<readonly RfqFile[]>();

  protected readonly accept = RFQ_FILE_ACCEPT;
  protected readonly note = "The customer's Excel or PDF of this RFQ. Reading them to fill in the lines comes in a later step.";
  protected readonly limitNote = `An RFQ can have at most ${MAX_FILES} files.`;
  protected readonly chosen = new FormControl<File | null>(null);
  protected readonly sending = signal(false);
  /** Why the last file was not taken, in the server's own words. */
  protected readonly refusal = signal<string | null>(null);

  protected readonly atLimit = computed(() => this.files().length >= MAX_FILES);
  protected readonly rows = computed<readonly Row[]>(() =>
    this.files().map((file) => {
      // A file can be read back once it has been saved with the RFQ: one just sent cannot yet, because it belongs to nobody.
      const stored = this.fileUrl() !== null && this.saved().some((old) => old.id === file.id);
      return {
        ...file,
        kind: fileKind(file.contentType),
        weight: formatBytes(file.size),
        actions: [
          { id: 'download', label: 'Download', icon: 'download', hidden: !stored },
          { id: 'remove', label: 'Remove', icon: 'trash-2', tone: 'danger', hidden: !this.editable() },
        ],
      };
    }),
  );
  protected readonly rowKey = (row: Row): number => row.id;

  constructor() {
    // A file chosen is sent at once; what is in the box is only ever the one on its way.
    this.chosen.valueChanges.pipe(takeUntilDestroyed()).subscribe((file) => {
      if (file !== null) {
        void this.send(file);
      }
    });

    // An RFQ holds so many files: the box is shut while it holds them (a form's control is disabled, not the control's input).
    effect(() => {
      if (this.atLimit()) {
        this.chosen.disable({ emitEvent: false });
      } else {
        this.chosen.enable({ emitEvent: false });
      }
    });
  }

  protected act(action: string, row: Row): void {
    if (action === 'download') {
      void this.download(row);
    } else {
      this.filesChange.emit(this.files().filter((file) => file.id !== row.id));
    }
  }

  private async send(file: File): Promise<void> {
    this.refusal.set(null);
    this.sending.set(true);
    try {
      const stored = await firstValueFrom(this.upload()(file));
      this.filesChange.emit([...this.files(), stored]);
    } catch (error) {
      this.refusal.set(fileRefusal(error));
    } finally {
      this.sending.set(false);
      // The file is on its way to the RFQ, or was refused: either way the box is free for the next one.
      this.chosen.setValue(null);
    }
  }

  private async download(row: Row): Promise<void> {
    const fileUrl = this.fileUrl();
    if (fileUrl === null) {
      return;
    }

    try {
      await this.downloads.save(fileUrl(row.id), row.fileName);
    } catch {
      this.notifications.error('The file could not be downloaded. Try again.');
    }
  }
}
