import { Component, computed, input, output } from '@angular/core';
import { Alert, Button, Icon, MenuButton, RecordLink, StatusBadge, type MenuItem } from '@erp/ui';
import { moment, versionName, versionSending, type QuotationDetail, type QuotationVersion } from './quotation-models';

const FORMATS: readonly MenuItem[] = [
  { id: 'xlsx', label: 'Excel (.xlsx)', icon: 'table' },
  { id: 'pdf', label: 'PDF', icon: 'file-text' },
];

const by = (name: string | null): string => (name === null ? '' : ` by ${name}`);

/** Where the asking of a version stands, in a sentence. */
export function versionStanding(version: QuotationVersion): string {
  const sent = version.sentAt === null ? '' : ` on ${moment(version.sentAt)}`;
  const made = `${moment(version.madeAt)}${by(version.madeByName)}`;
  switch (version.sending) {
    case 'sent':
      return `Sent${sent}${by(version.sentByName)}.`;
    case 'sending':
      return version.canSend
        ? 'It was given to the mail service, which has not said whether it went. Send it again to find out: one that has gone does not go twice.'
        : 'On its way to the supplier. Look again in a moment.';
    case 'not_sent':
      return `Made on ${made}. It has not been sent to the supplier yet.`;
    case 'failed':
      return `Made on ${made}. It could not be sent${version.attempts > 1 ? ` (tried ${version.attempts} times)` : ''}.`;
    case 'undelivered':
      return `Sent${sent}${by(version.sentByName)}, and it came back.`;
    default:
      return version.number === 0 ? 'This supplier was not sent an enquiry from here.' : `Recorded on ${made}. Nothing was sent to the supplier.`;
  }
}

/**
 * One version of a quotation, as it was asked: whether it went to the supplier and when, what stands in the way of sending it, and what can be done with it (send it, take it away while it has
 * gone nowhere, look at the sheet). The original goes out from the RFQ, so it is never sent from here.
 *
 * It keeps nothing and decides nothing: the window hears what the person asked for.
 */
@Component({
  selector: 'erp-quotation-version',
  imports: [Alert, Button, Icon, MenuButton, RecordLink, StatusBadge],
  template: `
    <div class="standing">
      <erp-status-badge [tone]="sending().tone" [label]="sending().label" />
      <span class="note">{{ standing() }}</span>
      <span class="actions">
        @if (hasSheet()) {
          <erp-menu-button variant="ghost" size="sm" [label]="'The sheet of ' + name()" [items]="formats" (itemSelected)="onSheet($event)">
            <erp-icon name="download" size="sm" />
            {{ working() === 'sheet' ? 'Making the sheet…' : 'Sheet' }}
            <erp-icon name="chevron-down" size="sm" />
          </erp-menu-button>
        }
        @if (version().canRemove && mayRemove()) {
          <erp-button size="sm" icon="trash-2" [label]="'Remove ' + name()" [loading]="working() === 'remove'" [disabled]="busy()" (action)="remove.emit()">Remove</erp-button>
        }
        @if (sendable()) {
          <erp-button size="sm" icon="mail" [label]="sendLabel() + ', ' + name()" [loading]="working() === 'send'" [disabled]="busy() || !version().canSend" (action)="send.emit()">
            {{ sendLabel() }}
          </erp-button>
        }
      </span>
    </div>

    @if (version().lastError; as reason) {
      @if (version().sending === 'failed' || version().sending === 'undelivered') {
        <erp-alert tone="danger" [heading]="version().sending === 'undelivered' ? 'Could not be delivered' : 'The last try did not go through'">
          {{ reason }}
          @if (version().number === 0) {
            <span class="line">
              Send it again from the Suppliers tab of
              @if (linked()) {
                <erp-record-link list="/operations/rfqs" [view]="quotation().rfqId">{{ quotation().rfqNumber }}</erp-record-link>.
              } @else {
                {{ quotation().rfqNumber }}.
              }
            </span>
          }
        </erp-alert>
      }
    }

    @if (version().cannotSendBecause; as why) {
      <erp-alert tone="warning">{{ why }}</erp-alert>
    }

    @if (version().warnings.length > 0) {
      <erp-alert tone="warning" [heading]="name() + ' names the customer'">
        <ul class="list">
          @for (warning of version().warnings; track $index) {
            <li>{{ warning.message }}</li>
          }
        </ul>
        <span class="line">You are asked to confirm it when you send it. To change the words, remove it and make it again.</span>
      </erp-alert>
    }
  `,
  styles: `
    :host {
      display: grid;
      gap: var(--erp-space-3);
      min-inline-size: 0;
    }

    /* As tall as the choice of the version it stands beside, so that both are on one line. */
    .standing {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: var(--erp-space-2) var(--erp-space-3);
      min-block-size: var(--erp-control-height-md);
    }

    .actions {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: var(--erp-space-2);
      margin-inline-start: auto;
    }

    .note {
      color: var(--erp-color-text-muted);
      font-size: var(--erp-font-size-sm);
    }

    .line {
      display: block;
      margin-block-start: var(--erp-space-1);
    }

    .list {
      margin: 0;
      padding-inline-start: var(--erp-space-4);
    }
  `,
})
export class QuotationVersionStanding {
  readonly quotation = input.required<QuotationDetail>();
  readonly version = input.required<QuotationVersion>();
  /** The person may take away a revision that went nowhere. */
  readonly mayRemove = input(false);
  /** The person may open the RFQ, and nothing in the window is unsaved, so that a link does no harm. */
  readonly linked = input(false);
  /** Something else is being done: nothing here can be started. */
  readonly busy = input(false);
  readonly working = input<'send' | 'remove' | 'sheet' | null>(null);

  readonly send = output<void>();
  readonly remove = output<void>();
  readonly sheet = output<'xlsx' | 'pdf'>();

  protected readonly formats = FORMATS;
  protected readonly name = computed(() => versionName(this.version().number));
  protected readonly sending = computed(() => versionSending(this.version()));
  protected readonly standing = computed(() => versionStanding(this.version()));
  /** The sheet is made for a supplier, so there is none until it is known which one it is. */
  protected readonly hasSheet = computed(() => this.quotation().supplierId !== null);
  /**
   * It waits to go, or to go again, and the person may send to suppliers. Why it cannot go now is said under it. One that is on its way is asked about again only once the server says so: until then
   * the answer may still come.
   */
  protected readonly sendable = computed(() => {
    const { number, sending, canSend, cannotSendBecause } = this.version();
    return this.quotation().canReviseAndSend && number > 0 && (canSend || (cannotSendBecause !== null && ['not_sent', 'failed', 'undelivered'].includes(sending)));
  });
  protected readonly sendLabel = computed(() => (this.version().sending === 'not_sent' ? 'Send' : 'Send again'));

  protected onSheet(format: string): void {
    this.sheet.emit(format === 'pdf' ? 'pdf' : 'xlsx');
  }
}
