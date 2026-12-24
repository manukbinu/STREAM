import { NgTemplateOutlet } from '@angular/common';
import { Component, ElementRef, contentChildren, computed, effect, inject, input, isDevMode, model, output, signal, untracked, viewChild, booleanAttribute } from '@angular/core';
import { Alert } from '../../components/alert/alert';
import { Button } from '../../components/button/button';
import { Icon } from '../../components/icon/icon';
import type { IconName } from '../../components/icon/icons';
import { Skeleton } from '../../components/skeleton/skeleton';
import { EmptyState } from '../../display/empty-state/empty-state';
import { UI_TEXT } from '../../ui-text';
import { fillText, wholeNumber } from '../format';
import { nextSort, type SortState } from '../sort';
import { DataColumn } from './column';

/**
 * How a row is set apart by the screen that shows it, without a class of its own:
 *  - `muted`: quieter text, for what is switched off (an inactive company);
 *  - `removed`: quieter text with a line through it, for what is deleted (always with a word that says so beside it: the line is not the only sign);
 *  - `highlight`: a tint, for the row that has just been saved.
 */
export type RowTone = 'muted' | 'removed' | 'highlight';

/** How wide the placeholders of a loading table are, one after the other, so that they do not look like a ruler. */
const SKELETON_WIDTHS: readonly string[] = ['72%', '54%', '63%', '45%', '58%'];

/**
 * The one table of the application: rows are data, columns are declared inside it, and a cell is a template. Flat, as everything that
 * repeats is (docs/adr/0014): hairlines between the rows, no depth, no blur. Put it in a flat card with no padding, or in `erp-list-page`.
 *
 * ```html
 * <erp-data-table label="Companies" [rows]="items()" [rowKey]="byId" [loading]="loading()" [error]="error()"
 *                 [sort]="query.sort()" (sortChange)="query.setSort($event)" (retry)="reload()"
 *                 emptyTitle="No companies yet" emptyDescription="Add the first one.">
 *   <erp-column id="code" header="Code" sortable primary><ng-template erpCell let-row>{{ row.code }}</ng-template></erp-column>
 *   <erp-column id="status" header="Status" hideBelow="md"><ng-template erpCell let-row><erp-status-badge .../></ng-template></erp-column>
 *   <erp-column id="actions" header="Actions" headerHidden width="fit" align="end"><ng-template erpCell let-row><erp-row-actions .../></ng-template></erp-column>
 *   <ng-container erpTableEmpty><erp-add-button (action)="add()">Add company</erp-add-button></ng-container>
 * </erp-data-table>
 * ```
 *
 * **States.** Loading with no rows shows placeholder rows as tall as real ones, so nothing jumps when the data comes; loading with rows
 * already on screen (a new page, a new sort) keeps them, quieter, with a line running along the top of the table, instead of blanking it. (The
 * rows are not dimmed with opacity: the words of a status badge are at the least contrast that reads, and any opacity would take them under it.)
 * An error is a message with Retry. No rows and nothing wrong is an empty state, with `erpTableEmpty` for the way out. The table is `aria-busy`
 * while it loads, and says so politely.
 *
 * **Sorting.** `sort` is the list's sort as `{ by, direction }`; the header of a `sortable` column is a button that asks for the other
 * direction, or ascending for a column that is not the sorted one, and the table says what it did. The table does not sort anything:
 * the screen (the server) does, and tells the table through `sort`. The sorted header has `aria-sort`, and every sortable header has an icon,
 * so the sign is never colour alone.
 *
 * **Narrow screens.** The table is as wide as its columns need and scrolls inside its own box, and the header stays in view while the rows
 * scroll (the box has a height limit: `--erp-data-table-max-height`). A box that has something to scroll to is a named region that the keyboard
 * can reach, so that it can be scrolled without a mouse; one that fits is not, and takes no Tab stop. Columns with `hideBelow` give way first.
 *
 * **Many columns, and sums.** A column that is `sticky` stays in place while the others scroll under it. `footerRows` are rows under the table that sum
 * it up, drawn by the `erpFooterCell` template of each column; they stay in view like the header where the window is tall enough. Whatever gets the
 * keyboard is scrolled clear of what stays in place (WCAG 2.4.11). Where the cells of a row are of several lines and are read across, `cellsFrom="top"`
 * starts them all on one line; else each stands in the middle of its row.
 */
@Component({
  selector: 'erp-data-table',
  imports: [Alert, Button, EmptyState, Icon, NgTemplateOutlet, Skeleton],
  templateUrl: './data-table.html',
  styleUrls: ['./data-table.scss', './data-table-wide.scss'],
})
export class DataTable<T = unknown> {
  protected readonly text = inject(UI_TEXT);

  /** The name of the table, for a screen reader: "Companies". */
  readonly label = input.required<string>();
  /** The rows of the page. Nothing yet (`null`, `undefined`: a resource that has not answered) is no rows. */
  readonly rows = input.required<readonly T[] | null | undefined>();
  /** What tells one row from another and keeps it as itself when the rows change: its id. */
  readonly rowKey = input.required<(row: T) => string | number>();
  /** The rows are on their way. */
  readonly loading = input(false, { transform: booleanAttribute });
  /** Why the rows could not be had, in a sentence for a person; `null` or nothing when there is no problem. */
  readonly error = input<string | null | undefined>(undefined);
  /** How the rows are sorted. Two-way (`[(sort)]`), or `[sort]` and `(sortChange)` for a list that keeps it in the address. */
  readonly sort = model<SortState | null>(null);
  /** What the empty state says, and the icon over it. */
  readonly emptyTitle = input<string | undefined>(undefined);
  readonly emptyDescription = input<string | undefined>(undefined);
  readonly emptyIcon = input<IconName>('inbox');
  /** How many placeholder rows a table that is loading for the first time shows: the page size, so that nothing jumps. */
  readonly skeletonRows = input(6, { transform: wholeNumber(6, 1) });
  /** Sets a row apart: `(company) => (company.isDeleted ? 'removed' : company.isActive ? null : 'muted')`. Called for each row; keep it pure. */
  readonly rowTone = input<((row: T) => RowTone | null | undefined) | undefined>(undefined);
  /** Where the cells of a row stand to each other: each in the middle of its row, or all from its top, for cells of several lines that are read across. */
  readonly cellsFrom = input<'middle' | 'top'>('middle');
  /** Rows under the table that sum it up: `[{ label: 'Total', ... }]`. The column that names the rows names these too. */
  readonly footerRows = input<readonly unknown[]>([]);

  /** The person pressed Retry. The screen loads again. */
  readonly retry = output<void>();

  protected readonly columns = contentChildren(DataColumn);

  private readonly scroller = viewChild<ElementRef<HTMLElement>>('scroller');
  private readonly grid = viewChild<ElementRef<HTMLElement>>('grid');
  private readonly head = viewChild<ElementRef<HTMLElement>>('head');
  private readonly foot = viewChild<ElementRef<HTMLElement>>('foot');

  protected readonly list = computed<readonly T[]>(() => this.rows() ?? []);
  protected readonly hasRows = computed(() => this.list().length > 0);
  protected readonly showSkeleton = computed(() => this.loading() && !this.hasRows());
  protected readonly showTable = computed(() => this.hasRows() || this.showSkeleton());
  protected readonly showEmpty = computed(() => !this.loading() && !this.error() && !this.hasRows());
  /** Loading with rows on screen: they stay, and are dimmed. */
  protected readonly reloading = computed(() => this.loading() && this.hasRows());
  protected readonly skeleton = computed(() => Array.from({ length: this.skeletonRows() }, (_, index) => index));
  /** The column whose cells name their row. Only the first that says it is primary. */
  protected readonly rowHeader = computed(() => this.columns().find((column) => column.primary()) ?? null);

  /** The box has more to scroll to than it shows: then it is a region the keyboard can reach. */
  protected readonly overflowing = signal(false);
  /** How much of the box is under what stays in place, in pixels: the header, the rows that sum up, and a column that is `sticky`. */
  protected readonly covered = signal<{ readonly start: number; readonly end: number; readonly side: number }>(
    { start: 0, end: 0, side: 0 },
    { equal: (one, other) => one.start === other.start && one.end === other.end && one.side === other.side },
  );

  private readonly announcement = signal('');
  protected readonly status = computed(() => (this.loading() ? this.text.loading : this.announcement()));

  constructor() {
    // A new load makes what was said about the last sort old.
    effect(() => {
      if (this.loading()) {
        untracked(() => this.announcement.set(''));
      }
    });

    // Whether the box scrolls follows its size and the table's. (Where there is no ResizeObserver, as in the unit tests, it does not.)
    effect((onCleanup) => {
      const scroller = this.scroller()?.nativeElement;
      const grid = this.grid()?.nativeElement;
      if (scroller === undefined || typeof ResizeObserver === 'undefined') {
        return;
      }

      const observer = new ResizeObserver(() => this.measure());
      observer.observe(scroller);
      if (grid !== undefined) {
        observer.observe(grid);
      }
      onCleanup(() => observer.disconnect());
    });

    if (isDevMode()) {
      effect(() => {
        const columns = this.columns();
        if (columns.length === 0) {
          console.warn(`erp-data-table "${this.label()}" has no erp-column inside it, so it has nothing to draw.`);
        }
        if (columns.filter((column) => column.primary()).length > 1) {
          console.warn(`erp-data-table "${this.label()}" has more than one primary column; only the first is the header of its rows.`);
        }
        for (const column of columns.filter((found) => found.cell() === undefined)) {
          console.warn(`erp-column "${column.id()}" of "${this.label()}" has no <ng-template erpCell>, so its cells are empty.`);
        }
      });
    }
  }

  protected keyOf = (row: T): string | number => this.rowKey()(row);

  protected toneOf(row: T): RowTone | null {
    return this.rowTone()?.(row) ?? null;
  }

  // --- sorting ----------------------------------------------------------------------------------------------------------------

  private sortKeyOf(column: DataColumn): string {
    return column.sortKey() ?? column.id();
  }

  /** What `aria-sort` says of a column: only the sorted one has it. */
  protected ariaSort(column: DataColumn): 'ascending' | 'descending' | null {
    const sort = this.sort();
    return column.sortable() && sort?.by === this.sortKeyOf(column) ? (sort.direction === 'asc' ? 'ascending' : 'descending') : null;
  }

  protected sortIcon(column: DataColumn): IconName {
    const direction = this.ariaSort(column);
    return direction === null ? 'chevrons-up-down' : direction === 'ascending' ? 'chevron-up' : 'chevron-down';
  }

  protected toggleSort(column: DataColumn): void {
    const next = nextSort(this.sort(), this.sortKeyOf(column));
    this.sort.set(next);
    this.announcement.set(fillText(next.direction === 'asc' ? this.text.tableSortedAscending : this.text.tableSortedDescending, { column: column.header() }));
  }

  // --- the rest ---------------------------------------------------------------------------------------------------------------

  protected skeletonWidth(row: number, column: number): string {
    return SKELETON_WIDTHS[(row + column) % SKELETON_WIDTHS.length];
  }

  protected onRetry(): void {
    this.retry.emit();
    // The message, and the button the person is on, are about to go. The box is what stays, so the keyboard stays with the table.
    this.scroller()?.nativeElement.focus();
  }

  private measure(): void {
    const scroller = this.scroller()?.nativeElement;
    if (scroller !== undefined) {
      // A pixel of slack: sizes are rounded, and a box that is a hair too small is not one that scrolls.
      this.overflowing.set(scroller.scrollWidth > scroller.clientWidth + 1 || scroller.scrollHeight > scroller.clientHeight + 1);
      const [head, foot] = [this.head()?.nativeElement, this.foot()?.nativeElement];
      this.covered.set({
        start: head?.offsetHeight ?? 0,
        // On a low window the rows that sum up scroll with the rest, and cover nothing.
        end: foot !== undefined && getComputedStyle(foot).position === 'sticky' ? foot.offsetHeight : 0,
        side: head?.querySelector<HTMLElement>('[data-sticky]')?.offsetWidth ?? 0,
      });
    }
  }
}
