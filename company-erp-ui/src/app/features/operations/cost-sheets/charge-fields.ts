import { Component, ElementRef, Injector, afterNextRender, computed, inject, input } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { ReactiveFormsModule } from '@angular/forms';
import { Button, Card, IconButton, SegmentedControl, Select, TextInput, type SegmentedOption, type SelectOption } from '@erp/ui';
import { startWith, switchMap } from 'rxjs';
import { amountWords } from '../price-comparisons/comparison-models';
import { chargeLine, type ChargeLine, type ChargeLines } from './charge-lines';
import type { OfferedChargeTypes } from './charge-type-choices';
import { MAX_CHARGES, MAX_CHARGE_DESCRIPTION, type ChargeBasis, type CostCharge } from './cost-sheet-models';

const BASES: readonly SegmentedOption<ChargeBasis>[] = [
  { value: 'amount', label: 'Amount' },
  { value: 'percentage', label: '% of cost' },
];

/** The same lines (the very same controls, in the same order), which is when no line has to be drawn or taken away. */
const sameLines = (a: readonly ChargeLine[], b: readonly ChargeLine[]): boolean => a.length === b.length && a.every((line, position) => line === b[position]);

/**
 * The charges for the whole RFQ, or for one item, as a person fills them in: a line of fields for each, with its type, what it is, whether it is an amount or a percentage of the cost, and how much.
 * The lines are the form's own (`lines`), so that what is wrong is said beside the field it is about; one that nothing was put into is not sent. A line folds where there is less room (the window of
 * one item, a phone), so that all of it can always be seen.
 *
 * What a charge comes to is the server's to say (`amounts`). It stands under the value where that says something else: a percentage, or an amount in another currency than the cost sheet's.
 */
@Component({
  selector: 'erp-charge-fields',
  imports: [ReactiveFormsModule, Button, Card, IconButton, SegmentedControl, Select, TextInput],
  template: `
    <erp-card [heading]="heading()" [subheading]="explained()" [headingLevel]="3" variant="flat" padding="none">
      <erp-button erpCardActions size="sm" icon="plus" [disabled]="full()" (action)="add()">Add charge</erp-button>
      @for (line of rows(); track line; let index = $index) {
        <div class="charge" role="group" [attr.aria-label]="'Charge ' + (index + 1)">
          <div class="fields">
            <erp-select
              class="type"
              label="Type"
              searchable
              placeholder="Choose a type"
              [options]="types()"
              [loading]="offered() === undefined"
              [emptyText]="noTypes()"
              [formControl]="line.controls.chargeTypeId"
            />
            <erp-text-input class="description" label="Description" autocomplete="off" [maxlength]="maxDescription" [formControl]="line.controls.description" />
            <div class="value">
              <erp-segmented-control label="Basis" [options]="bases" [formControl]="line.controls.basis" />
              <erp-text-input
                class="amount"
                inputmode="decimal"
                autocomplete="off"
                [label]="isPercentage(line) ? 'Percentage' : 'Amount'"
                [hint]="comesTo(line)"
                [formControl]="line.controls.value"
              />
              @if (isPercentage(line)) {
                <!-- Its place is kept, so that the amounts of all the lines stand under one another. -->
                <span class="currency"></span>
              } @else {
                <erp-text-input class="currency" label="Currency" autocomplete="off" [maxlength]="3" [formControl]="line.controls.currency" />
              }
            </div>
          </div>
          <div class="remove"><erp-icon-button icon="trash-2" [label]="'Remove charge ' + (index + 1)" (action)="remove(index)" /></div>
        </div>
      } @empty {
        <p class="none">{{ none() }}</p>
      }
    </erp-card>
  `,
  styles: `
    /* Its edges are those of a table's cells, as the items stand in one under it. */
    .charge {
      display: flex;
      align-items: flex-start;
      gap: var(--erp-space-3);
      padding: var(--erp-space-3) var(--erp-data-table-cell-padding-x) 0;
    }

    /* The message line under the fields of one keeps it apart from the next. */
    .charge + .charge {
      border-block-start: var(--erp-border-width) solid var(--erp-color-border);
    }

    /* All in one line where there is room: else what it is over how much, and on a phone one thing over the other. */
    .fields,
    .value {
      display: flex;
      flex-wrap: wrap;
      gap: 0 var(--erp-space-3);
      min-inline-size: 0;
    }

    .fields {
      flex: 1;
    }

    /* The basis keeps no line for a message under it, as the fields do: folded, it needs the room to what is under it. */
    .value {
      flex: 1 1 calc(var(--erp-space-16) * 6);
      row-gap: var(--erp-space-3);
    }

    .type {
      flex: 1 1 calc(var(--erp-space-16) * 2.75);
    }

    .description {
      flex: 2 1 calc(var(--erp-space-16) * 2.75);
    }

    .amount {
      flex: 1 1 calc(var(--erp-space-16) * 1.75);
    }

    .currency {
      flex: 0 1 calc(var(--erp-space-16) * 1.25);
    }

    /* Level with the boxes, and not with their labels. */
    .remove {
      margin-block-start: var(--erp-field-label-offset);
    }

    .none {
      margin: 0;
      padding: var(--erp-space-3) var(--erp-data-table-cell-padding-x);
      color: var(--erp-color-text-muted);
    }
  `,
})
export class ChargeFields {
  private readonly injector = inject(Injector);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  readonly heading = input.required<string>();
  /** What becomes of the charges, under the heading. */
  readonly explained = input<string | undefined>(undefined);
  /** What stands there while there are none. */
  readonly none = input('No charges.');
  /** The lines: the form's own controls, which this adds to and takes from. */
  readonly lines = input.required<ChargeLines>();
  readonly offered = input.required<OfferedChargeTypes | undefined>();
  /** The charges that are saved: a type that is no longer offered is still there on a charge that has it, and is called by its name. */
  readonly known = input<readonly Pick<CostCharge, 'chargeTypeId' | 'chargeTypeName'>[]>([]);
  /** The currency of the cost sheet, which a new charge starts with, and how many decimals an amount of it is written with. */
  readonly currency = input.required<string | null>();
  readonly decimals = input(2);
  /** What each line comes to. Null where that is not worked out while the person types, as in the window of one item. */
  readonly amounts = input<ReadonlyMap<ChargeLine, number | null> | null>(null);

  protected readonly bases = BASES;
  protected readonly maxDescription = MAX_CHARGE_DESCRIPTION;

  /** Says that something in the lines changed, which is when they may be other lines, or a line another basis. */
  private readonly changed = toSignal(toObservable(this.lines).pipe(switchMap((lines) => lines.valueChanges.pipe(startWith(null)))), { initialValue: null });
  protected readonly rows = computed<readonly ChargeLine[]>(
    () => {
      this.changed();
      return [...this.lines().controls];
    },
    // What is typed into a line changes the form's value and not the lines.
    { equal: sameLines },
  );
  protected readonly full = computed(() => this.rows().length >= MAX_CHARGES);

  /** The types on offer, and after them the ones a charge here has although they are no longer offered. */
  protected readonly types = computed<readonly SelectOption<number>[]>(() => {
    const offered = (this.offered()?.types ?? []).map((type) => ({ value: type.id, label: type.name }));
    const others = new Map(this.known().filter((charge) => !offered.some((type) => type.value === charge.chargeTypeId)).map((charge) => [charge.chargeTypeId, charge.chargeTypeName]));
    return [...offered, ...[...others].map(([value, label]) => ({ value, label }))];
  });
  protected readonly noTypes = computed(() =>
    this.offered()?.failed ? 'The charge types could not be loaded. Close this window and open it again.' : 'There are no charge types yet. They are added in Operations, Basic, Charge Type.',
  );

  protected isPercentage(line: ChargeLine): boolean {
    this.changed();
    return line.controls.basis.value === 'percentage';
  }

  /** What it comes to in the currency of the cost sheet, unless that is what was typed. */
  protected comesTo(line: ChargeLine): string | undefined {
    this.changed();
    const into = this.currency();
    const amount = this.amounts()?.get(line) ?? null;
    const saysIt = line.controls.basis.value === 'amount' && line.controls.currency.value.trim().toUpperCase() === into;
    return amount === null || into === null || saysIt ? undefined : `= ${into} ${amountWords(amount, this.decimals())}`;
  }

  protected add(): void {
    const lines = this.lines();
    lines.push(chargeLine({ currency: this.currency() ?? '' }));
    lines.markAsDirty();
    this.focusLine(lines.length - 1);
  }

  protected remove(index: number): void {
    const lines = this.lines();
    lines.removeAt(index);
    lines.markAsDirty();
    this.focusLine(Math.min(index, lines.length - 1));
  }

  /** Puts the focus where the person goes on from: the type of a line, once it is drawn, or Add charge when there is no line left. The button that was pressed is gone when its line is. */
  private focusLine(index: number): void {
    afterNextRender(
      () => {
        const element = this.host.nativeElement;
        const target = index < 0 ? element.querySelector<HTMLElement>('button') : element.querySelectorAll('[role="group"]')[index]?.querySelector<HTMLElement>('[role="combobox"]');
        target?.focus();
      },
      { injector: this.injector },
    );
  }
}
