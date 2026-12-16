import { Component, ElementRef, Injector, afterNextRender, computed, inject, input, viewChildren } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { ReactiveFormsModule } from '@angular/forms';
import { ManufacturerSearch } from '@erp/core';
import {
  AddButton,
  DataCell,
  DataColumn,
  DataTable,
  Lookup,
  RowActions,
  TextInput,
  provideValidationMessages,
  type LookupResolve,
  type LookupSearch,
  type RowAction,
} from '@erp/ui';
import { of, startWith, switchMap, tap } from 'rxjs';
import { MANUFACTURER_NUMBERS, MAX_MANUFACTURERS_PER_ITEM, type ItemManufacturer } from './item-models';
import { MANUFACTURER_NEEDED, MANUFACTURER_REPEATED, manufacturerLine, type ManufacturerLine, type ManufacturerLines } from './manufacturer-lines';

/** The same lines (the very same controls, in the same order), which is when nothing in the table has to be drawn again. */
const sameLines = (a: readonly ManufacturerLine[], b: readonly ManufacturerLine[]): boolean => a.length === b.length && a.every((line, position) => line === b[position]);

/**
 * The manufacturers of an item and the numbers each gives it: a table with a line for each manufacturer, as the customers' part numbers are one, and the twin of that table
 * (`erp-customer-numbers`) in how it looks. The difference is that the person works in the table itself: the Manufacturer cell is a search (a company has thousands of manufacturers,
 * so the server is asked as the person types), each number (`MANUFACTURER_NUMBERS`: part, model, serial and the rest, each a column of its own) is typed, and Add line puts another
 * empty line at the end, with the focus in its search.
 *
 * The lines are the form's own (`lines`), and every cell is one of its controls, so that what is wrong with a line is said beside it, a Save that finds it moves the focus to it,
 * and what the server says of it lands on it. A saved line is named by the label the server wrote with the item (`known`): nothing is asked of the server for a manufacturer the item
 * has, however many it has. A line that has nothing in it is not sent, and one that has a number and no manufacturer, or a manufacturer an earlier line has, cannot be saved.
 *
 * The table is as wide as its columns need and scrolls inside its own box (the data table's), so that it never makes the window or the page wider; every column has the room to type in.
 * Each row is told from the others by a number of its own and not by its place, so that adding a line, or taking one away, or typing into a cell draws no other row again.
 *
 * Only looked at (`editable` is off), it is the words alone: no search to type in, no number to change, no Add line, nothing to remove.
 */
@Component({
  selector: 'erp-manufacturer-numbers',
  imports: [ReactiveFormsModule, AddButton, DataCell, DataColumn, DataTable, Lookup, RowActions, TextInput],
  providers: [
    provideValidationMessages({
      [MANUFACTURER_NEEDED]: () => 'Choose the manufacturer.',
      [MANUFACTURER_REPEATED]: (error) => {
        const line = (error as { readonly line?: number } | null)?.line;
        return line === undefined ? 'This manufacturer is already on another line.' : `This manufacturer is already on line ${line}.`;
      },
    }),
  ],
  template: `
    @if (editable()) {
      <div class="actions">
        @if (full()) {
          <p class="note">An item has at most {{ most }} manufacturers.</p>
        }
        <erp-add-button label="Add line" [disabled]="full()" (action)="add()" />
      </div>
    }

    <erp-data-table
      label="Manufacturer part numbers"
      [rows]="rows()"
      [rowKey]="rowKey"
      emptyTitle="No manufacturers yet"
      emptyDescription="The manufacturers this item may come from, each with the numbers it gives the item."
    >
      <erp-column id="line" header="Sl. no." primary align="end" width="fit">
        <ng-template erpCell let-index="index">
          <span [class.level]="editable()">{{ index + 1 }}</span>
        </ng-template>
      </erp-column>
      <erp-column id="manufacturer" header="Manufacturer">
        <ng-template erpCell let-line let-index="index">
          @if (editable()) {
            <erp-lookup
              class="maker"
              size="sm"
              placeholder="Search by ID, name or other name"
              [ariaLabel]="'Manufacturer of line ' + (index + 1)"
              [clearable]="false"
              [search]="find"
              [resolve]="name"
              [formControl]="line.controls.manufacturerId"
            />
          } @else {
            {{ labelOf(line.controls.manufacturerId.value) }}
          }
        </ng-template>
      </erp-column>
      @for (field of fields; track field.key) {
        <erp-column [id]="field.key" [header]="field.label">
          <ng-template erpCell let-line let-index="index">
            @if (editable()) {
              <erp-text-input
                class="number"
                size="sm"
                autocomplete="off"
                [ariaLabel]="field.label + ' of line ' + (index + 1)"
                [maxlength]="field.max"
                [formControl]="line.controls[field.key]"
              />
            } @else {
              {{ line.controls[field.key].value }}
            }
          </ng-template>
        </erp-column>
      }
      @if (editable()) {
        <erp-column id="actions" header="Actions" headerHidden width="fit" align="end">
          <ng-template erpCell let-index="index">
            <span class="level"><erp-row-actions [actions]="removal(index + 1)" (action)="remove(index)" /></span>
          </ng-template>
        </erp-column>
      }
    </erp-data-table>
  `,
  styles: `
    :host {
      display: grid;
      gap: var(--erp-space-3);
      min-width: 0;
    }

    .actions {
      display: flex;
      align-items: center;
      justify-content: flex-end;
      gap: var(--erp-space-3);
    }

    .note {
      margin: 0;
      color: var(--erp-color-text-muted);
      font-size: var(--erp-font-size-sm);
    }

    /* A cell is as wide as what is typed into it needs: the search as wide as the search of a list's filter bar, a number as wide as two of the widest steps of the spacing scale. The table scrolls. */
    .maker {
      min-inline-size: var(--erp-filter-bar-search-basis);
    }

    .number {
      min-inline-size: calc(var(--erp-space-16) * 2);
    }

    /* A cell with a field in it is taller than the field, by the line the field keeps for what is wrong with it: what is not a field (the place of the line, the button that takes it away) is put level with the fields. */
    .level {
      display: block;
      padding-block-end: calc(var(--erp-field-gap) + var(--erp-field-message-min-height));
    }
  `,
})
export class ManufacturerNumbers {
  private readonly manufacturers = inject(ManufacturerSearch);
  private readonly injector = inject(Injector);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  /** The lines of the item: the form's own controls, which this table adds to and takes from. */
  readonly lines = input.required<ManufacturerLines>();
  /** The manufacturers the item has, each with the label the server wrote for it, so that a saved line is named with nothing asked. */
  readonly known = input<readonly ItemManufacturer[]>([]);
  readonly editable = input(false);

  protected readonly most = MAX_MANUFACTURERS_PER_ITEM;
  /** The numbers a manufacturer gives the item: a column for each, in this order. */
  protected readonly fields = MANUFACTURER_NUMBERS;

  private readonly searches = viewChildren(Lookup);
  private readonly typedFields = viewChildren(TextInput);

  /**
   * Whether any cell of the table is saying what is wrong with it: the tab the table is on says so too (an error mark), and it is the cells that know, since a cell says it only once
   * the person has been to it or has asked to save.
   */
  readonly marked = computed(() => this.searches().some((search) => search.showErrors()) || this.typedFields().some((field) => field.showErrors()));

  /** Says that something in the lines changed, which is when the lines may be other lines: a line is added or taken away. */
  private readonly changed = toSignal(toObservable(this.lines).pipe(switchMap((lines) => lines.valueChanges.pipe(startWith(null)))), { initialValue: null });
  protected readonly rows = computed<readonly ManufacturerLine[]>(
    () => {
      this.changed();
      return [...this.lines().controls];
    },
    // What is typed into a line changes the form's value and not the lines: the table is not drawn again for it.
    { equal: sameLines },
  );
  protected readonly full = computed(() => this.rows().length >= MAX_MANUFACTURERS_PER_ITEM);

  /** Tells one line from another, and keeps it as itself when the ones before it are taken away: a number of its own, not its place. */
  private readonly keys = new WeakMap<ManufacturerLine, number>();
  private nextKey = 0;
  protected readonly rowKey = (line: ManufacturerLine): number => {
    let key = this.keys.get(line);
    if (key === undefined) {
      key = this.nextKey++;
      this.keys.set(line, key);
    }
    return key;
  };

  /** What the item's own manufacturers are called: the label the server wrote for each. */
  private readonly knownLabels = computed(() => new Map(this.known().map((maker) => [maker.id, maker.name] as const)));
  /** What the manufacturers the person was offered are called, so that a line they chose is named again with nothing asked. */
  private readonly offeredLabels = new Map<number, string>();

  /** A company has thousands of manufacturers, so the Manufacturer cell asks the server as the person types (by ID, name or other name). */
  protected readonly find: LookupSearch<number> = (term) =>
    this.manufacturers.lookupSearch(term).pipe(tap((options) => options.forEach((option) => this.offeredLabels.set(option.value, option.label))));

  /**
   * What a manufacturer a line holds is called. The item's own are named by the labels the server wrote with it, and the ones the person has chosen by the labels they were offered
   * under; any other (the manufacturer a customer's file started the window with) is asked of the server by its id, once.
   */
  protected readonly name: LookupResolve<number> = (id) => {
    const label = this.labelFor(id);
    return label === undefined
      ? this.manufacturers.lookupResolve(id).pipe(
          tap((option) => {
            if (option !== null) {
              this.offeredLabels.set(id, option.label);
            }
          }),
        )
      : of({ value: id, label });
  };

  /** What the removal of a line is called, which says which line: kept for each number, because a row is told its actions again whenever they are a new list. */
  private readonly removals = new Map<number, readonly RowAction[]>();

  protected labelOf(id: number | null): string {
    return id === null ? '' : (this.labelFor(id) ?? String(id));
  }

  protected removal(number: number): readonly RowAction[] {
    let actions = this.removals.get(number);
    if (actions === undefined) {
      actions = [{ id: 'remove', label: `Remove line ${number}`, icon: 'trash-2', tone: 'danger' }];
      this.removals.set(number, actions);
    }
    return actions;
  }

  protected add(): void {
    const lines = this.lines();
    if (lines.length >= MAX_MANUFACTURERS_PER_ITEM) {
      return;
    }

    lines.push(manufacturerLine());
    lines.markAsDirty();
    this.focusLine(lines.length - 1);
  }

  protected remove(index: number): void {
    const lines = this.lines();
    lines.removeAt(index);
    lines.markAsDirty();
    this.focusLine(Math.min(index, lines.length - 1));
  }

  private labelFor(id: number): string | undefined {
    return this.knownLabels().get(id) ?? this.offeredLabels.get(id);
  }

  /**
   * Puts the focus where the person goes on from: the search of a line, once the table has been drawn with it; or Add line, when there is no line left. A button that has been pressed
   * is gone when the line is, and the focus would be left on nothing.
   */
  private focusLine(index: number): void {
    afterNextRender(
      () => {
        const element = this.host.nativeElement;
        const target = index < 0 ? element.querySelector<HTMLElement>('.actions button') : element.querySelectorAll('tbody tr')[index]?.querySelector<HTMLElement>('input[role="combobox"]');
        target?.focus();
      },
      { injector: this.injector },
    );
  }
}
