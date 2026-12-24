import { Component, computed, input } from '@angular/core';
import { Icon, RecordLink, StatusBadge, type StatusTone } from '@erp/ui';
import { costSheetStatus, type CostSheetStatus } from '../cost-sheets/cost-sheet-models';
import { comparisonStatus, type ComparisonStatus } from '../price-comparisons/comparison-models';
import { proposalStatus, type ProposalStatus } from '../proposals/proposal-models';
import { rfqStatus, type RfqStatus } from '../rfqs/rfq-models';

/** The records that belong together, in the order the work runs. */
export type RecordKind = 'rfq' | 'price_comparison' | 'cost_sheet' | 'proposal';

/** One of them: an RFQ, or what was made from it. The server names only those the person may see. */
export interface RecordStep {
  readonly kind: RecordKind;
  readonly id: number;
  readonly number: string;
  /** Where it stands, as its own list spells it. */
  readonly status: string;
}

interface Kind {
  readonly label: string;
  readonly list: string;
  readonly status: (status: string) => { readonly label: string; readonly tone: StatusTone };
}

const KINDS: Readonly<Record<RecordKind, Kind>> = {
  rfq: { label: 'RFQ', list: '/operations/rfqs', status: (status) => rfqStatus({ status: status as RfqStatus, isDeleted: false }) },
  price_comparison: { label: 'Price comparison', list: '/operations/price-comparisons', status: (status) => comparisonStatus({ status: status as ComparisonStatus, isDeleted: false }) },
  cost_sheet: { label: 'Cost sheet', list: '/operations/cost-sheets', status: (status) => costSheetStatus({ status: status as CostSheetStatus, isDeleted: false }) },
  proposal: { label: 'Proposal', list: '/operations/proposals', status: (status) => proposalStatus({ status: status as ProposalStatus, isDeleted: false }) },
};

/** The one of a chain that is of this kind; null while there is none, or while the person may not see it. */
export const stepOf = (steps: readonly RecordStep[] | null | undefined, kind: RecordKind): RecordStep | null => steps?.find((step) => step.kind === kind) ?? null;

/**
 * The RFQ and what was made from it, one after another: "RFQ › Price comparison › Cost sheet › Proposal", each with where it stands. The record whose window it is in is marked, and the others lead to their own
 * windows, for as long as nothing would be lost by leaving (`linked`). Nothing is drawn while there is nothing to tell.
 */
@Component({
  selector: 'erp-record-chain',
  host: { '[style.display]': "shown().length === 0 ? 'none' : null" },
  imports: [Icon, RecordLink, StatusBadge],
  template: `
    @if (shown().length > 0) {
      <ol class="chain" role="list" aria-label="From the RFQ on">
        @for (step of shown(); track step.kind) {
          <li class="step" [attr.aria-current]="step.isCurrent ? 'step' : null">
            @if (!$first) {
              <erp-icon class="arrow" name="chevron-right" size="sm" />
            }
            <span class="what">
              <span class="kind">{{ step.label }}</span>
              <span class="which">
                @if (step.isCurrent || !linked()) {
                  <span class="number">{{ step.number }}</span>
                } @else {
                  <erp-record-link [list]="step.list" [view]="step.id">{{ step.number }}</erp-record-link>
                }
                <erp-status-badge [tone]="step.status.tone" [label]="step.status.label" />
              </span>
            </span>
          </li>
        }
      </ol>
    }
  `,
  styles: `
    :host {
      display: block;
    }

    .chain {
      display: flex;
      flex-wrap: wrap;
      gap: var(--erp-space-3) var(--erp-space-4);
      margin: 0;
      padding: 0;
      list-style: none;
    }

    .step {
      display: flex;
      align-items: center;
      gap: var(--erp-space-4);
      min-inline-size: 0;
    }

    .arrow {
      flex: none;
      color: var(--erp-color-text-muted);
    }

    .what {
      display: grid;
      gap: var(--erp-space-1);
      min-inline-size: 0;
    }

    .kind {
      color: var(--erp-color-text-muted);
      font-size: var(--erp-font-size-sm);
    }

    .which {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: var(--erp-space-1) var(--erp-space-2);
    }

    .step[aria-current] .number {
      font-weight: var(--erp-font-weight-semibold);
    }
  `,
})
export class RecordChain {
  readonly steps = input.required<readonly RecordStep[] | null | undefined>();
  /** The record whose window this is in. */
  readonly current = input.required<{ readonly kind: RecordKind; readonly id: number }>();
  /** Another page can be gone to: nothing is unsaved, and nothing is being done. */
  readonly linked = input(false);

  protected readonly shown = computed(() => {
    const current = this.current();
    return (this.steps() ?? [])
      .filter((step) => step.kind in KINDS)
      .map(({ kind, id, number, status }) => {
        const { label, list, status: words } = KINDS[kind];
        return { kind, id, number, label, list, status: words(status), isCurrent: kind === current.kind && id === current.id };
      });
  });
}
