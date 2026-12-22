import { Component, computed, input, output } from '@angular/core';
import { Alert, RecordLink, StatusBadge, type StatusTone } from '@erp/ui';

/** One supplier a revision goes to, and where that stands. */
export interface SendingRow {
  readonly quotationId: number;
  readonly quotationNumber: string;
  /** "SED-V921 · COMEM S.p.A." */
  readonly supplier: string;
  /** "Revision 1": a supplier has its own number for it. */
  readonly version: string;
  /** `unknown`: the mail service was asked, and nobody knows yet whether the mail has gone. */
  readonly state: 'waiting' | 'sending' | 'sent' | 'unknown' | 'failed' | 'skipped';
  /** Why it did not go, or why that is not known. */
  readonly text: string | null;
}

const STATES: Readonly<Record<SendingRow['state'], { readonly label: string; readonly tone: StatusTone }>> = {
  waiting: { label: 'Waiting', tone: 'neutral' },
  sending: { label: 'Sending', tone: 'info' },
  sent: { label: 'Sent', tone: 'success' },
  unknown: { label: 'Not known yet', tone: 'warning' },
  failed: { label: 'Not sent', tone: 'danger' },
  skipped: { label: 'Not sent', tone: 'warning' },
};

/** Says how a revision went to each supplier it was made for, while it is being sent and after: one that did not go waits in that supplier's own quotation, and the row leads there. */
@Component({
  selector: 'erp-quotation-sending',
  imports: [Alert, RecordLink, StatusBadge],
  template: `
    <erp-alert [tone]="tone()" [heading]="heading()" [dismissible]="!running()" (dismissed)="dismissed.emit()">
      <ul class="rows" role="list">
        @for (row of rows(); track row.quotationId) {
          <li class="row">
            <erp-status-badge [tone]="states[row.state].tone" [label]="states[row.state].label" />
            <span>{{ row.supplier }}, {{ row.version }}</span>
            @if (row.text) {
              <span class="why">{{ row.text }}</span>
            }
            @if (!running() && linked() && row.quotationId !== ownId() && row.state !== 'sent') {
              <span>{{ row.state === 'unknown' ? 'Look again in' : 'It waits in' }} <erp-record-link [view]="row.quotationId">{{ row.quotationNumber }}</erp-record-link>.</span>
            }
          </li>
        }
      </ul>
    </erp-alert>
  `,
  styles: `
    .rows {
      display: grid;
      gap: var(--erp-space-2);
      margin: 0;
      padding: 0;
      list-style: none;
    }

    .row {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: var(--erp-space-1) var(--erp-space-2);
    }

    .why {
      color: var(--erp-color-text-muted);
      font-size: var(--erp-font-size-sm);
    }
  `,
})
export class QuotationSending {
  readonly rows = input.required<readonly SendingRow[]>();
  /** They are being sent now. */
  readonly running = input(false);
  /** The quotation the window is about: its own row needs no link. */
  readonly ownId = input<number | null>(null);
  /** Nothing in the window is unsaved, so that a link does no harm. */
  readonly linked = input(false);
  readonly dismissed = output<void>();

  protected readonly states = STATES;
  private readonly gone = computed(() => this.rows().filter((row) => row.state === 'sent').length);
  protected readonly tone = computed(() => (this.running() ? 'info' : this.gone() === this.rows().length ? 'success' : 'warning'));
  protected readonly heading = computed(() => {
    const all = this.rows().length;
    return this.running() ? 'Sending the revision' : this.gone() === all ? `Sent to ${all === 1 ? 'the supplier' : `all ${all} suppliers`}` : `Sent to ${this.gone()} of ${all} ${all === 1 ? 'supplier' : 'suppliers'}`;
  });
}
