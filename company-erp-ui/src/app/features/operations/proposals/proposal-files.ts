import { Component, computed, effect, input, output, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { Card, DataCell, DataColumn, DataTable, FileUpload, RowActions, formatBytes, provideLiveControls, type RowAction } from '@erp/ui';
import { fileRefusal } from '../record-parts/file-refusal';
import { BID_FILE_ACCEPT, BID_FILE_HINT, fileKindOf } from '../rfqs/rfq-bid-models';
import { versionName } from '../supplier-quotations/quotation-models';
import { MAX_PROPOSAL_FILES, type ProposalFile, type ProposalFileKind } from './proposal-models';

const ORIGINS: Readonly<Record<ProposalFileKind, string>> = {
  mail: 'Came by mail',
  person: 'Attached here',
  document: 'Sent to the customer',
  order: "The customer's order",
};

interface Row extends ProposalFile {
  readonly kindText: string;
  readonly origin: string;
  readonly weight: string;
  readonly version: string;
  readonly actions: readonly RowAction[];
}

/**
 * Every file of a proposal: the document exactly as the customer got it, what came with their mails, their order, and what a person attached. What is attached here is for the company's own people and is not
 * sent to anybody. It belongs to the proposal at once, without a Save, also while the proposal is only looked at.
 */
@Component({
  selector: 'erp-proposal-files',
  imports: [ReactiveFormsModule, Card, DataCell, DataColumn, DataTable, FileUpload, RowActions],
  providers: [provideLiveControls()],
  template: `
    @if (canAttach()) {
      <erp-file-upload
        [label]="'Add a file to ' + name(latest())"
        [formControl]="chosen"
        [accept]="accept"
        [busy]="sending()"
        [error]="refusal()"
        [hint]="atLimit() ? limitNote : hint"
      />
    }

    <erp-card variant="flat" padding="none">
      <erp-data-table label="Files" [rows]="rows()" [rowKey]="rowKey" emptyTitle="No files yet" emptyDescription="The proposal as it was sent and what comes with the customer's mails are kept here, and what you attach yourself.">
        <erp-column id="fileName" header="File" primary>
          <ng-template erpCell let-row><span class="name">{{ row.fileName }}</span></ng-template>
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
          <ng-template erpCell let-row><erp-row-actions [actions]="row.actions" [context]="row.fileName" (action)="act($event, row.id)" /></ng-template>
        </erp-column>
      </erp-data-table>
    </erp-card>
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
  `,
})
export class ProposalFiles {
  /** Those of every version, as the server last said them. */
  readonly files = input.required<readonly ProposalFile[]>();
  /** The number of the latest version: what is attached belongs to it. */
  readonly latest = input.required<number>();
  /** The person may change the proposal, and it has not ended. */
  readonly canAttach = input(false);
  /** Something else is being done: nothing can be taken away. */
  readonly busy = input(false);
  /** Sends a file and puts it in with the proposal. What it is refused with is said under the box. */
  readonly attach = input.required<(file: File) => Promise<void>>();

  readonly download = output<ProposalFile>();
  readonly remove = output<ProposalFile>();

  protected readonly accept = BID_FILE_ACCEPT;
  protected readonly hint = `${BID_FILE_HINT} It is not sent to the customer.`;
  protected readonly limitNote = `At most ${MAX_PROPOSAL_FILES} files can be attached to one version.`;
  protected readonly name = versionName;
  protected readonly chosen = new FormControl<File | null>(null);
  protected readonly sending = signal(false);
  protected readonly refusal = signal<string | null>(null);

  protected readonly atLimit = computed(() => this.files().filter((file) => file.kind === 'person' && file.revision === this.latest()).length >= MAX_PROPOSAL_FILES);
  protected readonly rowKey = (row: Row): number => row.id;
  protected readonly rows = computed<readonly Row[]>(() =>
    this.files().map((file) => ({
      ...file,
      kindText: fileKindOf(file.contentType),
      origin: ORIGINS[file.kind],
      weight: formatBytes(file.sizeBytes),
      version: versionName(file.revision ?? this.latest()),
      actions: [
        { id: 'download', label: 'Download', icon: 'download' },
        { id: 'remove', label: 'Remove', icon: 'trash-2', tone: 'danger', hidden: !file.canRemove || !this.canAttach(), disabled: this.busy() },
      ],
    })),
  );

  constructor() {
    // A file chosen is sent at once; what is in the box is only ever the one on its way.
    this.chosen.valueChanges.pipe(takeUntilDestroyed()).subscribe((file) => {
      if (file !== null) {
        void this.send(file);
      }
    });

    effect(() => (this.atLimit() ? this.chosen.disable({ emitEvent: false }) : this.chosen.enable({ emitEvent: false })));
  }

  protected act(action: string, id: number): void {
    const file = this.files().find((candidate) => candidate.id === id);
    if (file !== undefined) {
      (action === 'remove' ? this.remove : this.download).emit(file);
    }
  }

  private async send(file: File): Promise<void> {
    this.refusal.set(null);
    this.sending.set(true);
    try {
      await this.attach()(file);
    } catch (error) {
      this.refusal.set(fileRefusal(error));
    } finally {
      this.sending.set(false);
      this.chosen.setValue(null);
    }
  }
}
