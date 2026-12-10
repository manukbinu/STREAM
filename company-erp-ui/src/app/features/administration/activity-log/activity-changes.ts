import { Component, computed, input } from '@angular/core';
import { DiffViewer } from '@erp/ui';
import { contextChangeOf, contextComparison, diffLabelsOf, reasonOf } from './activity-context';
import type { ActivityDetail } from './activity-models';
import { entityLabel } from './activity-types';

/**
 * What an entry changed, drawn once for everywhere it is shown (the entry's own modal, and under an event of a history or of a person's activity):
 *
 *  - for a person choosing where to work, **from … to …**: the company, the branch and the financial period they were in and are in, side by side,
 *    from the names in the entry's metadata;
 *  - for anything else, the old and the new values, property by property, with the words for ids that the entry's writer gave;
 *  - and the reason, when the entry says one (reopening a closed year takes one).
 */
@Component({
  selector: 'erp-activity-changes',
  imports: [DiffViewer],
  template: `
    @if (reason(); as why) {
      <p class="reason"><span class="reason-label">Reason</span>&ngsp;<span class="reason-text">{{ why }}</span></p>
    }
    @if (comparison(); as sides) {
      <erp-diff-viewer label="Where the person worked, before and after" beforeLabel="From" afterLabel="To" [hideUnchanged]="false" [old]="sides.from" [new]="sides.to" />
    } @else {
      <erp-diff-viewer [label]="label()" [old]="entry().oldValues" [new]="entry().newValues" [labels]="labels()" />
    }
  `,
  styles: `
    :host {
      display: grid;
      gap: var(--erp-space-3);
      min-inline-size: 0;
    }

    // The label above the words, as every other fact of the entry has it.
    .reason {
      display: grid;
      gap: var(--erp-space-1);
      margin: 0;
      overflow-wrap: anywhere;
    }

    .reason-label {
      color: var(--erp-color-text-muted);
      font-size: var(--erp-font-size-sm);
    }
  `,
})
export class ActivityChanges {
  readonly entry = input.required<ActivityDetail>();

  protected readonly comparison = computed(() => {
    const change = contextChangeOf(this.entry());
    return change === null ? null : contextComparison(change);
  });
  protected readonly labels = computed(() => diffLabelsOf(this.entry()));
  protected readonly reason = computed(() => reasonOf(this.entry()));
  protected readonly label = computed(() => {
    const entity = entityLabel(this.entry().entity);
    return entity === '' ? 'What changed' : `What changed in the ${entity.toLowerCase()}`;
  });
}
