import { Component, computed, input, output } from '@angular/core';
import { Alert, Button, StatusBadge } from '@erp/ui';
import { versionName } from '../supplier-quotations/quotation-models';
import { versionOnItsWay, versionStanding, type ProposalVersion } from './proposal-models';

/**
 * One version of a proposal: whether it went to the customer, when and by whom, what they had asked for, and why the last try to send it did not go through. A revision that has gone nowhere can be taken away
 * here. It keeps nothing and decides nothing: the window hears what the person asked for.
 */
@Component({
  selector: 'erp-proposal-version',
  imports: [Alert, Button, StatusBadge],
  template: `
    <div class="standing">
      <erp-status-badge [tone]="sending().tone" [label]="sending().label" />
      <span class="note">{{ standing() }}</span>
      @if (canRemove()) {
        <erp-button class="action" size="sm" icon="trash-2" [label]="'Remove ' + name()" [loading]="removing()" [disabled]="busy()" (action)="remove.emit()">Remove</erp-button>
      }
    </div>

    @if (version().changeNote; as asked) {
      <p class="asked"><span class="label">The customer asked for:</span> {{ asked }}</p>
    }

    @if (failed(); as reason) {
      <erp-alert tone="danger" [heading]="version().sending === 'undelivered' ? 'Could not be delivered' : 'The last try did not go through'">{{ reason }}</erp-alert>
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

    .action {
      margin-inline-start: auto;
    }

    .note,
    .label {
      color: var(--erp-color-text-muted);
    }

    .note,
    .asked {
      font-size: var(--erp-font-size-sm);
    }

    .asked {
      margin: 0;
      overflow-wrap: anywhere;
      white-space: pre-line;
    }
  `,
})
export class ProposalVersionStanding {
  readonly version = input.required<ProposalVersion>();
  /** There is a later version: this one is only looked at. */
  readonly isEarlier = input(false);
  /** The person may take it away: it is a revision that has gone nowhere. */
  readonly canRemove = input(false);
  /** Something else is being done: nothing here can be started. */
  readonly busy = input(false);
  readonly removing = input(false);

  readonly remove = output<void>();

  protected readonly name = computed(() => versionName(this.version().number));
  protected readonly sending = computed(() => versionOnItsWay(this.version()));
  protected readonly standing = computed(() => `${versionStanding(this.version())}${this.isEarlier() ? ' There is a later version, so it is only kept to be looked at.' : ''}`);
  protected readonly failed = computed(() => {
    const { sending, lastError } = this.version();
    return sending === 'failed' || sending === 'undelivered' ? lastError : null;
  });
}
