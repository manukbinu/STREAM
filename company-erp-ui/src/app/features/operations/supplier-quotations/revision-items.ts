import { Component, ElementRef, Injector, afterNextRender, computed, inject, input, output, signal, viewChild } from '@angular/core';
import type { FormGroup } from '@angular/forms';
import { Button, ConfirmService, DataCell, DataColumn, DataTable, RowActions, StatusBadge, UI_TEXT, formatDate, type RowAction, type RowTone } from '@erp/ui';
import type { UnitChoice } from '../rfqs/rfq-models';
import { MAX_REVISION_ITEMS, quantityOf } from './quotation-models';
import { RevisionItem, revisionItemFields, type OpenItem } from './revision-item';
import { addedRow, differencesOf, type AskedItem, type RevisionRow } from './revision-rows';

/** What an item that is open is called in the window's form. */
const OPEN_ITEM = 'openItem';

interface Row extends RevisionRow {
  /** "Item 3", or "the item that is added": what names the row to a screen reader. */
  readonly name: string;
  readonly identity: string;
  readonly quantityText: string;
  readonly neededBy: string;
  readonly differences: readonly string[];
  readonly actions: readonly RowAction[];
}

/**
 * The items of a revision that is being made: everything the version before asked for, which can be changed, left out and put back, and what is added. What each asks differently is said in the
 * words the supplier's sheet will have for it. The rows belong to the window, which sends them; nothing here is saved by itself.
 *
 * One item at a time is changed or added, in the place of the table (`RevisionItem`). While it is open its fields are part of the window's form: closing the window asks about what was typed in it,
 * and sending the revision looks at it first and takes it along (`takeOpen`), so that nothing that was typed is ever left behind without a word.
 */
@Component({
  selector: 'erp-revision-items',
  imports: [Button, DataCell, DataColumn, DataTable, RevisionItem, RowActions, StatusBadge],
  template: `
    @if (open(); as item) {
      <erp-revision-item [open]="item" [units]="units()" (done)="finish($event)" (cancelled)="shut()" />
    } @else {
      <erp-data-table label="Items" [rows]="shown()" [rowKey]="rowKey" [rowTone]="tone" emptyTitle="No items" emptyDescription="Add what you ask for.">
        <erp-column id="number" header="#" width="fit" align="end">
          <ng-template erpCell let-row>
            @if (row.before; as before) {
              {{ before.number }}
            } @else {
              <span aria-hidden="true">+</span><span class="visually-hidden">Added</span>
            }
          </ng-template>
        </erp-column>
        <erp-column id="item" header="Item" primary>
          <ng-template erpCell let-row>
            <span class="item">
              <span>{{ row.now.description }}</span>
              @if (row.identity) {
                <span class="note">{{ row.identity }}</span>
              }
            </span>
          </ng-template>
        </erp-column>
        <erp-column id="quantity" header="Quantity" align="end">
          <ng-template erpCell let-row><span class="figure">{{ row.quantityText }}</span></ng-template>
        </erp-column>
        <erp-column id="requiredDate" header="Needed by" hideBelow="md">
          <ng-template erpCell let-row>{{ row.neededBy }}</ng-template>
        </erp-column>
        <erp-column id="different" header="Asked differently">
          <ng-template erpCell let-row>
            @if (row.leftOut) {
              <erp-status-badge tone="neutral" label="Left out" />
            } @else if (row.before === null) {
              <erp-status-badge tone="accent" label="New item" />
            } @else {
              <span class="different">
                @for (words of row.differences; track $index) {
                  <span>{{ words }}</span>
                } @empty {
                  <span class="note">As before</span>
                }
              </span>
            }
          </ng-template>
        </erp-column>
        <erp-column id="actions" header="Actions" headerHidden width="fit" align="end">
          <ng-template erpCell let-row><erp-row-actions [attr.data-row]="row.key" [actions]="row.actions" [context]="row.name" (action)="act($event, row)" /></ng-template>
        </erp-column>
      </erp-data-table>

      <div class="add">
        <erp-button icon="plus" [disabled]="!canAdd()" (action)="edit(null)">Add item</erp-button>
      </div>
    }
  `,
  styles: `
    :host {
      display: grid;
      gap: var(--erp-space-3);
      min-inline-size: 0;
    }

    .add {
      display: flex;
      justify-content: flex-end;
    }

    .item,
    .different {
      display: grid;
      gap: var(--erp-space-1);
    }

    .item {
      min-inline-size: calc(var(--erp-space-16) * 2);
    }

    .note {
      color: var(--erp-color-text-muted);
      font-size: var(--erp-font-size-sm);
    }

    .figure {
      white-space: nowrap;
    }

    .visually-hidden {
      position: absolute;
      inline-size: 1px;
      block-size: 1px;
      margin: -1px;
      padding: 0;
      overflow: hidden;
      border: 0;
      white-space: nowrap;
      clip-path: inset(50%);
    }
  `,
})
export class RevisionItems {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);
  private readonly confirm = inject(ConfirmService);
  private readonly text = inject(UI_TEXT);

  /** The form of the window these items are in. */
  readonly within = input.required<FormGroup>();
  readonly rows = input.required<readonly RevisionRow[]>();
  /** The company's units of measure that are offered. */
  readonly units = input<readonly UnitChoice[]>([]);
  readonly rowsChange = output<readonly RevisionRow[]>();

  /** The item that is being changed or added, if one is. */
  protected readonly open = signal<OpenItem | null>(null);
  private readonly item = viewChild(RevisionItem);

  protected readonly canAdd = computed(() => this.rows().length < MAX_REVISION_ITEMS);
  protected readonly rowKey = (row: Row): number => row.key;
  protected readonly tone = (row: Row): RowTone | null => (row.leftOut ? 'removed' : null);

  protected readonly shown = computed<readonly Row[]>(() =>
    this.rows().map((row) => {
      const added = row.before === null;
      return {
        ...row,
        name: row.before === null ? `the added item ${row.now.description}` : `item ${row.before.number}`,
        identity: [row.now.itemCode, row.now.manufacturerName, row.now.partNumber].filter((part) => part !== null && part !== '').join(' · '),
        quantityText: quantityOf(row.now),
        neededBy: row.now.requiredDate === null ? '' : formatDate(row.now.requiredDate),
        differences: differencesOf(row),
        actions: [
          { id: 'change', label: 'Change', icon: 'pencil', hidden: row.leftOut },
          { id: 'leave', label: 'Leave out', icon: 'minus', hidden: row.leftOut || added },
          { id: 'back', label: 'Put back', icon: 'undo-2', hidden: !row.leftOut },
          { id: 'remove', label: 'Remove', icon: 'trash-2', tone: 'danger', hidden: !added },
        ],
      };
    }),
  );

  protected act(action: string, { key }: Row): void {
    const row = this.rows().find((candidate) => candidate.key === key);
    if (row === undefined) {
      return;
    }

    switch (action) {
      case 'change':
        this.edit(row);
        break;
      case 'leave':
      case 'back':
        this.replace({ ...row, leftOut: action === 'leave' });
        break;
      default:
        this.rowsChange.emit(this.rows().filter((other) => other.key !== key));
    }
  }

  private replace(changed: RevisionRow): void {
    this.rowsChange.emit(this.rows().map((row) => (row.key === changed.key ? changed : row)));
  }

  /** Opens one item in the place of the table: the row's, or an empty one for an item that is added. */
  protected edit(row: RevisionRow | null): void {
    const fields = revisionItemFields(row?.now ?? null);
    this.within().addControl(OPEN_ITEM, fields, { emitEvent: false });
    this.open.set({ row, fields });
  }

  /** Takes an item that is still open as it stands. When something in it is wrong it stays open, and says so; when none is open there is nothing to take. */
  takeOpen(): void {
    const now = this.item()?.take() ?? null;
    if (now !== null) {
      this.put(now);
    }
  }

  protected finish(now: AskedItem): void {
    const row = this.open()?.row ?? null;
    this.put(now);
    this.focusOn(row);
  }

  /** Back to the table, with the item as it was. What was typed is asked about first, as a window that is closed does. */
  protected async shut(): Promise<void> {
    const open = this.open();
    if (open === null || (open.fields.dirty && !(await this.discards()))) {
      return;
    }
    this.close();
    this.focusOn(open.row);
  }

  private discards(): Promise<boolean> {
    return this.confirm.ask({
      title: this.text.discardTitle,
      message: 'What you typed for this item is not in the revision yet. If you go back now, it is lost.',
      confirmLabel: this.text.discard,
      cancelLabel: this.text.keepEditing,
      tone: 'danger',
    });
  }

  private put(now: AskedItem): void {
    const row = this.open()?.row ?? null;
    this.close();
    if (row === null) {
      this.rowsChange.emit([...this.rows(), addedRow(this.rows(), now)]);
    } else {
      this.replace({ ...row, now });
    }
  }

  private close(): void {
    // What was typed is in the rows by now, or was not wanted: it is no longer unsaved work of the window's.
    this.open()?.fields.markAsPristine();
    this.within().removeControl(OPEN_ITEM, { emitEvent: false });
    this.open.set(null);
  }

  /** The keyboard goes back to where the item was opened from: its row, or the button that adds. */
  private focusOn(row: RevisionRow | null): void {
    const place = row === null ? '.add' : `[data-row="${row.key}"]`;
    afterNextRender(() => this.host.nativeElement.querySelector<HTMLElement>(`${place} button`)?.focus(), { injector: this.injector });
  }
}
