import { Component, computed, inject, input, output } from '@angular/core';
import { Button, Card, DataCell, DataColumn, DataTable, ModalService, RowActions, type RowAction } from '@erp/ui';
import { lastValueFrom } from 'rxjs';
import { MAX_PROPOSAL_TERMS, type ProposalTerms } from './proposal-models';
import { ProposalTermsChoice, ProposalTermsDialog, type ProposalTermsChoiceData, type ProposalTermsData } from './proposal-terms-dialogs';

interface Row extends ProposalTerms {
  /** Its place, from 1: how a set is told apart, and what the customer reads before it. */
  readonly place: number;
  readonly actions: readonly RowAction[];
}

/**
 * The terms and conditions of a proposal, in the order the customer reads them. They start as a copy of the ones the customer has with the company, and are this proposal's own from then on: others can be added,
 * from the company's terms or written here, and each can be changed, moved or taken out.
 */
@Component({
  selector: 'erp-proposal-terms',
  imports: [Button, Card, DataCell, DataColumn, DataTable, RowActions],
  template: `
    @if (editable()) {
      <div class="actions">
        <erp-button icon="pencil" [disabled]="full()" (action)="write(null)">Write new terms</erp-button>
        <erp-button icon="plus" [disabled]="full()" (action)="choose()">Add your company's terms</erp-button>
      </div>
    }

    <erp-card variant="flat" padding="none">
      <erp-data-table label="Terms and conditions" cellsFrom="top" [rows]="rows()" [rowKey]="rowKey" emptyTitle="No terms and conditions" [emptyDescription]="none()">
        <erp-column id="terms" header="Terms and conditions" primary>
          <ng-template erpCell let-row>
            <span class="terms">
              <span class="title">{{ row.place }}. {{ row.title }}</span>
              <span class="wording">{{ row.body }}</span>
            </span>
          </ng-template>
        </erp-column>
        @if (editable()) {
          <erp-column id="actions" header="Actions" headerHidden width="fit" align="end">
            <ng-template erpCell let-row><erp-row-actions [actions]="row.actions" [inlineCount]="1" [context]="row.title" (action)="act($event, row.place)" /></ng-template>
          </erp-column>
        }
      </erp-data-table>
    </erp-card>
  `,
  styles: `
    :host {
      display: grid;
      gap: var(--erp-space-3);
      min-inline-size: 0;
    }

    .actions {
      display: flex;
      flex-wrap: wrap;
      justify-content: flex-end;
      gap: var(--erp-space-2);
    }

    .terms {
      display: grid;
      gap: var(--erp-space-1);
    }

    .title {
      font-weight: var(--erp-font-weight-semibold);
      overflow-wrap: anywhere;
    }

    .wording {
      color: var(--erp-color-text-muted);
      font-weight: var(--erp-font-weight-regular);
      overflow-wrap: anywhere;
      white-space: pre-line;
    }
  `,
})
export class ProposalTermsList {
  private readonly modals = inject(ModalService);

  readonly terms = input.required<readonly ProposalTerms[]>();
  readonly editable = input(false);
  readonly termsChange = output<readonly ProposalTerms[]>();

  protected readonly full = computed(() => this.terms().length >= MAX_PROPOSAL_TERMS);
  protected readonly none = computed(() => (this.editable() ? 'Add those of your company, or write what holds for this proposal.' : 'The proposal has none.'));
  protected readonly rowKey = (row: Row): number => row.place;
  protected readonly rows = computed<readonly Row[]>(() => {
    const terms = this.terms();
    return terms.map((one, index) => ({
      ...one,
      place: index + 1,
      actions: [
        { id: 'edit', label: 'Edit', icon: 'pencil' },
        { id: 'up', label: 'Move up', icon: 'arrow-up', hidden: index === 0 },
        { id: 'down', label: 'Move down', icon: 'arrow-down', hidden: index === terms.length - 1 },
        { id: 'remove', label: 'Remove', icon: 'trash-2', tone: 'danger' },
      ],
    }));
  });

  protected act(action: string, place: number): void {
    const terms = this.terms();
    const index = place - 1;
    switch (action) {
      case 'edit':
        void this.write(index);
        break;
      case 'up':
        this.termsChange.emit(moved(terms, index, index - 1));
        break;
      case 'down':
        this.termsChange.emit(moved(terms, index, index + 1));
        break;
      default:
        this.termsChange.emit(terms.filter((_, position) => position !== index));
    }
  }

  /** Changes a set, or writes a new one at the end (`null`). */
  protected async write(index: number | null): Promise<void> {
    const terms = index === null ? null : this.terms()[index];
    const dialog = this.modals.open<ProposalTermsDialog, ProposalTerms, ProposalTermsData>(ProposalTermsDialog, {
      title: terms === null ? 'Write new terms' : 'Change the terms',
      mode: terms === null ? 'create' : 'edit',
      size: 'lg',
      data: { terms },
    });
    const written = await lastValueFrom(dialog.closed, { defaultValue: undefined });
    if (written !== undefined) {
      this.termsChange.emit(index === null ? [...this.terms(), written] : this.terms().map((old, position) => (position === index ? written : old)));
    }
  }

  protected async choose(): Promise<void> {
    const dialog = this.modals.open<ProposalTermsChoice, readonly ProposalTerms[], ProposalTermsChoiceData>(ProposalTermsChoice, {
      title: "Add your company's terms",
      mode: 'create',
      size: 'lg',
      data: { held: this.terms().map((terms) => terms.title) },
    });
    const chosen = await lastValueFrom(dialog.closed, { defaultValue: undefined });
    if (chosen !== undefined && chosen.length > 0) {
      this.termsChange.emit([...this.terms(), ...chosen].slice(0, MAX_PROPOSAL_TERMS));
    }
  }
}

/** The list with one of its members in another place. */
function moved<T>(list: readonly T[], from: number, to: number): readonly T[] {
  const others = list.filter((_, index) => index !== from);
  return [...others.slice(0, to), list[from], ...others.slice(to)];
}
