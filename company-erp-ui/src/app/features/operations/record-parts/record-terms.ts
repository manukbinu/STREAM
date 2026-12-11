import { Component, computed, input, model } from '@angular/core';
import { Checkbox, DataCell, DataColumn, DataTable, StatusBadge } from '@erp/ui';
import type { TermsText } from './record-rows';

interface Row extends TermsText {
  readonly offered: boolean;
  readonly chosen: boolean;
}

/**
 * The terms and conditions a customer or a supplier can be given, as a table: a tick box, then the terms themselves. Terms the record already has stay
 * in the table after they stop being offered, so that they can be seen and unticked.
 */
@Component({
  selector: 'erp-record-terms',
  imports: [Checkbox, DataCell, DataColumn, DataTable, StatusBadge],
  template: `
    <erp-data-table label="Terms and conditions" [rows]="rows()" [rowKey]="rowKey" [emptyTitle]="emptyTitle()" [emptyDescription]="emptyDescription()">
      <erp-column id="chosen" header="Select" width="fit">
        <ng-template erpCell let-row>
          <erp-checkbox [ariaLabel]="row.title" [value]="row.chosen" [readonly]="!editable()" (valueChange)="choose(row.id, $event)" />
        </ng-template>
      </erp-column>
      <erp-column id="description" header="Description" primary>
        <ng-template erpCell let-row>
          <span class="terms">
            <span class="title">{{ row.title }}</span>
            @if (!row.offered) {
              <erp-status-badge tone="neutral" label="No longer offered" />
            }
            <span class="wording">{{ row.body }}</span>
          </span>
        </ng-template>
      </erp-column>
    </erp-data-table>
  `,
  styles: `
    .terms {
      display: grid;
      justify-items: start;
      gap: var(--erp-space-1);
    }

    .title {
      font-weight: var(--erp-font-weight-semibold);
    }

    .wording {
      color: var(--erp-color-text-muted);
      font-weight: var(--erp-font-weight-regular);
      white-space: pre-line;
    }
  `,
})
export class RecordTerms {
  /** The terms that can be chosen. */
  readonly offered = input.required<readonly TermsText[]>();
  /** The ones the saved record has, whether or not they are still offered. */
  readonly held = input<readonly TermsText[]>([]);
  /** The ids that are ticked. A model, so that a second tick made before the screen has redrawn builds on the first. */
  readonly chosen = model.required<readonly number[]>();
  readonly editable = input(false);
  readonly emptyTitle = input.required<string>();
  readonly emptyDescription = input.required<string>();

  protected readonly rows = computed<readonly Row[]>(() => {
    const offered = this.offered();
    const kept = this.held().filter((held) => !offered.some((terms) => terms.id === held.id));
    const chosen = new Set(this.chosen());
    return [...offered.map((terms) => ({ ...terms, offered: true })), ...kept.map((terms) => ({ ...terms, offered: false }))].map((terms) => ({
      ...terms,
      chosen: chosen.has(terms.id),
    }));
  });
  protected readonly rowKey = (row: Row): number => row.id;

  protected choose(id: number, on: boolean | null): void {
    this.chosen.update((chosen) => {
      const others = chosen.filter((other) => other !== id);
      return on ? [...others, id] : others;
    });
  }
}
