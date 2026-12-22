import { Component, computed, effect, input, output, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { DataCell, DataColumn, DataTable, FileUpload, RowActions, formatBytes, type RowAction } from '@erp/ui';
import { firstValueFrom, type Observable } from 'rxjs';
import { fileRefusal } from '../record-parts/file-refusal';
import { BID_FILE_ACCEPT, BID_FILE_HINT, fileKindOf } from '../rfqs/rfq-bid-models';
import { MAX_PERSON_FILES, versionName, type QuotationFile, type QuotationFileKind } from './quotation-models';

const ORIGINS: Readonly<Record<QuotationFileKind, string>> = {
  mail: 'Came by mail',
  person: 'Attached here',
  sheet: 'Sent to the supplier',
};

interface Row extends QuotationFile {
  readonly kindText: string;
  readonly origin: string;
  readonly weight: string;
  readonly version: string;
  /** What is known of the prices in it, when it is our own sheet come back. */
  readonly about: string | null;
  readonly actions: readonly RowAction[];
}

/**
 * Every file of a quotation: what came with the supplier's mails, the sheets it was sent, and what a person attached. Attaching is to the version that is shown: a file that is chosen is sent at
 * once and belongs to the quotation when it is saved, and only the files a person attached to that version can be taken away again.
 *
 * Our own sheet, filled in by the supplier, offers its prices here as it does on its mail.
 */
@Component({
  selector: 'erp-quotation-files',
  imports: [ReactiveFormsModule, DataCell, DataColumn, DataTable, FileUpload, RowActions],
  template: `
    @if (editable()) {
      <erp-file-upload
        [label]="versionNumber() === null ? 'Add a file' : 'Add a file to ' + name(versionNumber() ?? 0)"
        [formControl]="chosen"
        [accept]="accept"
        [busy]="sending()"
        [error]="refusal()"
        [hint]="atLimit() ? limitNote : hint"
      />
    }

    <erp-data-table label="Files" [rows]="rows()" [rowKey]="rowKey" emptyTitle="No files yet" emptyDescription="What comes with the supplier's mails is kept here, and what you attach yourself.">
      <erp-column id="fileName" header="File" primary>
        <ng-template erpCell let-row>
          <span class="name">{{ row.fileName }}</span>
          @if (row.about; as words) {
            <span class="note">{{ words }}</span>
          }
        </ng-template>
      </erp-column>
      <erp-column id="kind" header="Type" hideBelow="md">
        <ng-template erpCell let-row>{{ row.kindText }}</ng-template>
      </erp-column>
      <erp-column id="origin" header="Where it is from">
        <ng-template erpCell let-row>{{ row.origin }}</ng-template>
      </erp-column>
      <erp-column id="version" header="Version">
        <ng-template erpCell let-row>{{ row.version }}</ng-template>
      </erp-column>
      <erp-column id="size" header="Size" align="end" hideBelow="md">
        <ng-template erpCell let-row>{{ row.weight }}</ng-template>
      </erp-column>
      <erp-column id="actions" header="Actions" headerHidden width="fit" align="end">
        <ng-template erpCell let-row><erp-row-actions [actions]="row.actions" [context]="row.fileName" (action)="act($event, row)" /></ng-template>
      </erp-column>
    </erp-data-table>
  `,
  styles: `
    :host {
      display: grid;
      gap: var(--erp-space-3);
      min-inline-size: 0;
    }

    /* On a phone the table scrolls sideways sooner than it breaks a name into a few letters a line. */
    .name {
      display: block;
      min-inline-size: calc(var(--erp-space-16) * 2.5);
      overflow-wrap: anywhere;
    }

    .note {
      display: block;
      color: var(--erp-color-text-muted);
      font-size: var(--erp-font-size-sm);
      font-weight: var(--erp-font-weight-regular);
    }
  `,
})
export class QuotationFiles {
  /** The files the quotation has, of every version, as the server last said them. */
  readonly saved = input.required<readonly QuotationFile[]>();
  /** The files a person attached to the version that is shown, as the form holds them: saved ones and the ones just sent. */
  readonly attached = input.required<readonly QuotationFile[]>();
  /** The version that is shown; null for a quotation that is being added. */
  readonly versionNumber = input<number | null>(null);
  /** The numbers of the versions whose prices were read from a file, by the file. */
  readonly pricesOf = input<ReadonlyMap<number, number>>(new Map());
  readonly editable = input(false);
  /** The person may change the quotation: only then are the prices of a sheet offered. */
  readonly mayEdit = input(false);
  readonly busy = input(false);
  /** Sends a chosen file ahead of the quotation's own Save. */
  readonly upload = input.required<(file: File) => Observable<QuotationFile>>();

  readonly attachedChange = output<readonly QuotationFile[]>();
  readonly download = output<QuotationFile>();
  readonly usePrices = output<QuotationFile>();
  readonly recordRevision = output<QuotationFile>();

  protected readonly accept = BID_FILE_ACCEPT;
  protected readonly hint = BID_FILE_HINT;
  protected readonly limitNote = `At most ${MAX_PERSON_FILES} files can be attached to one version.`;
  protected readonly name = versionName;
  protected readonly chosen = new FormControl<File | null>(null);
  protected readonly sending = signal(false);
  /** Why the last file was not taken, in the server's own words. */
  protected readonly refusal = signal<string | null>(null);

  protected readonly atLimit = computed(() => this.attached().length >= MAX_PERSON_FILES);
  protected readonly rowKey = (row: Row): number => row.id;

  protected readonly rows = computed<readonly Row[]>(() => {
    const attached = this.attached();
    const own = (file: QuotationFile): boolean => file.kind === 'person' && file.versionNumber === this.versionNumber();
    // The form's list stands in for the saved one of the version that is shown: a file that was taken away is gone from here before the save.
    const files = [...this.saved().filter((file) => !own(file)), ...attached];
    return files.map((file) => {
      const stored = file.versionNumber !== null;
      const removable = this.editable() && attached.some((held) => held.id === file.id);
      const offered = this.mayEdit() && !this.busy();
      return {
        ...file,
        kindText: fileKindOf(file.contentType),
        origin: ORIGINS[file.kind],
        weight: formatBytes(file.sizeBytes),
        version: stored ? versionName(file.versionNumber ?? 0) : 'Not saved yet',
        about: this.aboutPrices(file),
        actions: [
          { id: 'download', label: 'Download', icon: 'download', hidden: !stored },
          { id: 'use', label: 'Use these prices', icon: 'check', hidden: !this.mayEdit() || !file.canUsePrices, disabled: !offered },
          { id: 'record', label: 'Record as a new revision', icon: 'copy-plus', hidden: !this.mayEdit() || !file.canRecordAsRevision, disabled: !offered },
          { id: 'remove', label: 'Remove', icon: 'trash-2', tone: 'danger', hidden: !removable },
        ],
      };
    });
  });

  constructor() {
    // A file chosen is sent at once; what is in the box is only ever the one on its way.
    this.chosen.valueChanges.pipe(takeUntilDestroyed()).subscribe((file) => {
      if (file !== null) {
        void this.send(file);
      }
    });

    effect(() => {
      if (this.atLimit()) {
        this.chosen.disable({ emitEvent: false });
      } else {
        this.chosen.enable({ emitEvent: false });
      }
    });
  }

  private aboutPrices(file: QuotationFile): string | null {
    const filled = this.pricesOf().get(file.id);
    if (filled !== undefined) {
      return `The prices of ${versionName(filled)} were read from it.`;
    }
    return file.answersRevision === null ? null : `Our sheet of ${versionName(file.answersRevision)}, filled in. Its prices are not in the quotation.`;
  }

  protected act(action: string, row: Row): void {
    const file = [...this.saved(), ...this.attached()].find((candidate) => candidate.id === row.id);
    if (file === undefined) {
      return;
    }

    switch (action) {
      case 'download':
        this.download.emit(file);
        break;
      case 'use':
        this.usePrices.emit(file);
        break;
      case 'record':
        this.recordRevision.emit(file);
        break;
      default:
        this.attachedChange.emit(this.attached().filter((held) => held.id !== row.id));
    }
  }

  private async send(file: File): Promise<void> {
    this.refusal.set(null);
    this.sending.set(true);
    try {
      const stored = await firstValueFrom(this.upload()(file));
      this.attachedChange.emit([...this.attached(), stored]);
    } catch (error) {
      this.refusal.set(fileRefusal(error));
    } finally {
      this.sending.set(false);
      this.chosen.setValue(null);
    }
  }
}
