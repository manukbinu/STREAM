import { Component, ElementRef, LOCALE_ID, booleanAttribute, computed, inject, input, linkedSignal, model, signal, untracked } from '@angular/core';
import { Icon } from '../components/icon/icon';
import type { IconName } from '../components/icon/icons';
import { Skeleton } from '../components/skeleton/skeleton';
import { fillText, formatCount } from '../data/format';
import { EmptyState } from '../display/empty-state/empty-state';
import { UI_TEXT } from '../ui-text';
import { gridMove } from './grid-keys';
import {
  PermissionIndex,
  allBranches,
  codesOfMarks,
  describeVia,
  effectiveCells,
  effectiveCounts,
  markOf,
  marksOf,
  openByDefault,
  rowCounts,
  sameGrants,
  toggleGrant,
  visibleRows,
  type CatalogItem,
  type EffectiveCells,
  type VisibleRow,
} from './permission-cascade';
import {
  ALL_ACTIONS,
  type EffectivePermission,
  type PermissionCatalog,
  type PermissionCatalogAction,
  type PermissionGrant,
  type PermissionNodeType,
} from './permission-model';
import { PermissionCell } from './permission-cell';
import { PermissionToolbar } from './permission-toolbar';

/** What the matrix is for: to edit what a role grants, or to show what a person may do (and why), which nobody edits. */
export type PermissionTreeMode = 'grants' | 'effective';

/** One cell as the template draws it. */
interface CellView {
  readonly action: string;
  /** A box to tick, a mark (the effective view), or nothing: the action is not on this row. */
  readonly kind: 'box' | 'mark' | 'empty';
  /** `off`, `granted` or `covered` for a box; where the answer comes from for a mark. */
  readonly state: string;
  /** The box is ticked, here or from above. */
  readonly on: boolean;
  readonly covered: boolean;
  /** The accessible name of a box; what a screen reader reads in a mark. */
  readonly label: string;
  /** What the pointer is told: where a ticked box or a mark comes from. */
  readonly title: string | null;
  readonly icon: IconName | null;
  readonly word: string;
}

/** One row as the template draws it. */
interface RowView {
  readonly code: string;
  readonly name: string;
  readonly type: PermissionNodeType;
  readonly level: number;
  readonly position: number;
  readonly siblings: number;
  readonly expandable: boolean;
  readonly expanded: boolean;
  readonly active: boolean;
  /** How many of its actions are granted (or allowed), as it is written, and as a screen reader reads it. */
  readonly count: string;
  readonly countLabel: string;
  readonly cells: readonly CellView[];
  /** The row's own place among the rows that are drawn, from 0. */
  readonly parent: number;
}

const EMPTY_CELL: CellView = { action: '', kind: 'empty', state: 'none', on: false, covered: false, label: '', title: null, icon: null, word: '' };

/** The cell the keyboard is on: the row (by its code, which survives the rows being opened and closed) and the column, 0 being the row's name. */
interface Position {
  readonly row: string;
  readonly col: number;
}

/** How wide the placeholders of a matrix that is loading are, one under the other. */
const PLACEHOLDERS: readonly string[] = ['34%', '58%', '46%', '62%', '40%', '54%', '48%'];

/**
 * The permission matrix: the catalog as a grid, a row for every node (module, section, menu, page) indented by its level, a column for
 * every action. The WAI-ARIA treegrid pattern. It is for the screens that give permissions to a role and that show what a person may do.
 *
 * ```html
 * <erp-permission-tree [catalog]="catalog" [(grants)]="grants" [readonly]="!canEdit" />
 * <erp-permission-tree mode="effective" [catalog]="catalog" [effective]="rows" />
 * ```
 *
 * **Grants** (`mode="grants"`). A grant is an action on a node, and it **covers** the node and everything under it, pages added later too
 * (`docs/adr/0020`); the action *All actions* covers every action. So a box that something above reaches is shown ticked and quieter,
 * switched off, and says where it comes from ("from Administration") to a screen reader and to the pointer; it cannot be unticked below,
 * and unticking the node that covers it takes the grant away. A box is there only where the action exists on the row. A row says how many of
 * its actions are granted, and the summary how many permissions all the grants cover. `[(grants)]` is the list of grants, and it is always the
 * minimal one: what a grant above already covers is not in it (`minimalGrants`).
 *
 * **Effective** (`mode="effective"`). Read-only. For each page and action, a mark and a word (Allowed, Taken away, Not given) and, for a
 * screen reader and the pointer, where it comes from: a role, a rule given directly, a rule that takes it away, nothing. The rows are what
 * the server says (`effective`); the rows above the pages say how many of the permissions under them are allowed.
 *
 * **Reading and moving.** The filter narrows the rows by name and keeps the rows above the ones it finds; the two buttons open and close
 * every row. The grid is one stop in the Tab order. The arrows go from cell to cell, Home and End to the ends of the row (Ctrl: of the grid),
 * Page Up and Down ten rows; in the first column Right opens a row and Left closes it (or goes to the row above it in the tree), and Enter or
 * Space opens or closes it; Space ticks a box. It scrolls inside its own box, sideways as well as down, with the header and the first column
 * kept in view, so a long list of actions fits a phone and the page never scrolls sideways.
 */
@Component({
  selector: 'erp-permission-tree',
  imports: [EmptyState, Icon, PermissionCell, PermissionToolbar, Skeleton],
  templateUrl: './permission-tree.html',
  styleUrl: './permission-tree.scss',
  host: { '[attr.data-mode]': 'mode()', '(keydown)': 'onKeydown($event)', '(focusin)': 'onFocusIn($event)' },
})
export class PermissionTree {
  protected readonly text = inject(UI_TEXT);
  private readonly locale = inject(LOCALE_ID);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  /** What can be granted, where: the response of `GET permissions/catalog`. */
  readonly catalog = input.required<PermissionCatalog>();
  /** What is granted: a list of `{ node, action }`. Two-way: it changes to the minimal list as boxes are ticked and unticked. */
  readonly grants = model<readonly PermissionGrant[]>([]);
  readonly mode = input<PermissionTreeMode>('grants');
  /** Shows what is granted and lets nothing be changed (a role the platform relies on, or a person who may only look). */
  readonly readonly = input(false, { transform: booleanAttribute });
  /** For the effective view: what a person may do and where it comes from. */
  readonly effective = input<readonly EffectivePermission[]>([]);
  /** The accessible name of the grid. Default: the library's "Permissions". */
  readonly label = input<string | undefined>(undefined);
  /** The catalog is on its way: placeholders where the rows will be. */
  readonly loading = input(false, { transform: booleanAttribute });

  protected readonly index = computed(() => new PermissionIndex(this.catalog()));
  protected readonly viewing = computed(() => this.mode() === 'effective');
  protected readonly editable = computed(() => !this.readonly() && !this.viewing());

  /** What is typed in the filter. */
  protected readonly filter = signal('');
  /**
   * The nodes that are open, until somebody opens or closes one. Granting starts with the modules and sections, and whatever has a grant in it,
   * so that the menus can be seen; the effective view starts with everything, because what it says is on the pages.
   */
  private readonly opened = linkedSignal<{ readonly index: PermissionIndex; readonly viewing: boolean }, ReadonlySet<string>>({
    source: () => ({ index: this.index(), viewing: this.viewing() }),
    computation: ({ index, viewing }) => (viewing ? allBranches(index) : openByDefault(index, untracked(this.grants))),
  });

  private readonly rows = computed(() => visibleRows(this.index(), this.opened(), this.filter()));
  protected readonly columns = computed<readonly PermissionCatalogAction[]>(() =>
    this.viewing() ? this.index().columns.filter((column) => column.code !== ALL_ACTIONS) : this.index().columns,
  );

  private readonly marks = computed(() => marksOf(this.index(), this.viewing() ? [] : this.grants()));
  private readonly answers = computed<EffectiveCells>(() => effectiveCells(this.viewing() ? this.effective() : []));

  protected readonly view = computed<readonly RowView[]>(() => (this.viewing() ? this.effectiveView() : this.grantsView()));

  protected readonly summary = computed(() => {
    const index = this.index();
    let count: number;
    if (this.viewing()) {
      const counts = effectiveCounts(index, this.answers());
      count = index.roots.reduce((sum, root) => sum + (counts.get(root.code)?.allowed ?? 0), 0);
    } else {
      count = codesOfMarks(index, this.marks()).size;
    }
    const [one, many] = this.viewing() ? [this.text.permissionTreeAllowedOne, this.text.permissionTreeAllowed] : [this.text.permissionTreeGrantedOne, this.text.permissionTreeGranted];
    return count === 1 ? one : fillText(many, { count: formatCount(count, this.locale) });
  });

  /** What the grid is called, which is also what the filter says it filters. */
  protected readonly name = computed(() => this.label() ?? this.text.permissionTreeLabel);

  protected readonly noMatches = computed(() => fillText(this.text.permissionTreeNoMatches, { filter: this.filter().trim() }));
  protected readonly placeholders = PLACEHOLDERS;

  /** The cell the keyboard was last on: the grid's one stop in the Tab order. */
  private readonly lastAt = signal<Position | null>(null);
  protected readonly stop = computed<Position | null>(() => {
    const rows = this.view();
    const last = this.lastAt();
    if (last !== null && rows.some((row) => row.code === last.row) && last.col <= this.columns().length) {
      return last;
    }
    return rows.length > 0 ? { row: rows[0].code, col: 0 } : null;
  });

  // --- from outside ---------------------------------------------------------------------------------------------------------

  /** Opens every row. */
  expandAll(): void {
    this.opened.set(allBranches(this.index()));
  }

  /** Closes every row, so that only the modules are left. */
  collapseAll(): void {
    this.opened.set(new Set());
  }

  /** Puts the focus in the grid: the cell it was last on. */
  focus(): void {
    const stop = this.stop();
    const rowAt = stop === null ? -1 : this.view().findIndex((row) => row.code === stop.row);
    if (stop !== null && rowAt >= 0) {
      this.focusCell(rowAt, stop.col);
    }
  }

  // --- what the template calls ----------------------------------------------------------------------------------------------

  protected columnName(column: PermissionCatalogAction): string {
    return column.code === ALL_ACTIONS ? this.text.permissionTreeAllActions : column.name;
  }

  /** 0 for the one cell that is in the Tab order, -1 for the others: the keyboard moves between them with the arrows. */
  protected tab(row: RowView, col: number): 0 | -1 {
    const stop = this.stop();
    return stop !== null && stop.row === row.code && stop.col === col ? 0 : -1;
  }

  protected toggleRow(code: string): void {
    this.opened.update((open) => {
      const next = new Set(open);
      if (!next.delete(code)) {
        next.add(code);
      }
      return next;
    });
  }

  protected onFocusIn(event: FocusEvent): void {
    const cell = this.cellOf(event.target);
    const row = cell === null ? undefined : this.view()[Number(cell.dataset['r'])];
    if (cell !== null && row !== undefined) {
      this.lastAt.set({ row: row.code, col: Number(cell.dataset['c']) });
    }
  }

  /** A box was ticked or unticked: the grants change, and are the minimal list again. */
  protected toggle(row: RowView, cell: CellView, on: boolean): void {
    if (!this.editable() || cell.covered) {
      return;
    }

    const before = this.grants();
    const next = toggleGrant(this.index(), before, row.code, cell.action, on);
    if (!sameGrants(next, before) || next.length !== before.length) {
      this.grants.set(next);
    }
  }

  protected onKeydown(event: KeyboardEvent): void {
    const cell = this.cellOf(event.target);
    if (cell === null || event.altKey || event.metaKey || event.isComposing) {
      return;
    }

    const rows = this.view();
    const at = { row: Number(cell.dataset['r']), col: Number(cell.dataset['c']) };
    const row = rows[at.row];
    if (row === undefined) {
      return;
    }

    // The first column is the row's name: here the arrows open and close the row, as in a tree.
    if (at.col === 0) {
      if (event.key === 'ArrowRight' && row.expandable && !row.expanded) {
        event.preventDefault();
        this.toggleRow(row.code);
        return;
      }
      if (event.key === 'ArrowLeft') {
        event.preventDefault();
        if (row.expandable && row.expanded) {
          this.toggleRow(row.code);
        } else if (row.parent >= 0) {
          this.focusCell(row.parent, 0);
        }
        return;
      }
      if ((event.key === 'Enter' || event.key === ' ') && row.expandable) {
        event.preventDefault();
        this.toggleRow(row.code);
        return;
      }
    }

    const move = gridMove(event.key, event.ctrlKey, at, rows.length, this.columns().length + 1);
    if (move !== null) {
      event.preventDefault();
      this.focusCell(move.row, move.col);
    } else if (event.key.startsWith('Arrow') || event.key === 'Home' || event.key === 'End' || event.key === 'PageUp' || event.key === 'PageDown') {
      // A key the grid has taken and has nowhere to go with: the page must not scroll instead.
      event.preventDefault();
    }
  }

  // --- the rows ---------------------------------------------------------------------------------------------------------------

  private grantsView(): readonly RowView[] {
    const marks = this.marks();
    const index = this.index();
    const columns = this.columns();
    const rows = this.rows();
    const positions = new Map(rows.map((row, at) => [row.item.code, at] as const));

    return rows.map((row): RowView => {
      const item = row.item;
      const counts = rowCounts(item, marks);
      const group = item.children.length > 0;
      const cells = columns.map((column): CellView => {
        const mark = markOf(marks, item.code, column.code);
        if (mark.kind === 'none') {
          return { ...EMPTY_CELL, action: column.code };
        }

        const covered = mark.kind === 'covered';
        const on = mark.kind !== 'off';
        const action = this.columnName(column);
        const base = fillText(group ? this.text.permissionTreeCellGroup : this.text.permissionTreeCell, { action, node: item.node.name });
        const source = !covered ? null : mark.from === item.code ? this.text.permissionTreeCoveredByAll : fillText(this.text.permissionTreeCoveredBy, { source: index.get(mark.from)?.node.name ?? mark.from });
        return {
          action: column.code,
          kind: 'box',
          state: mark.kind,
          on,
          covered,
          label: source === null ? base : `${base}, ${source}`,
          title: source,
          icon: null,
          word: '',
        };
      });

      return this.rowView(row, positions, counts.total > 0 ? fillText(this.text.permissionTreeRowCount, { granted: counts.granted, total: counts.total }) : '', counts.total > 0 ? fillText(this.text.permissionTreeRowCountLabel, { granted: counts.granted, total: counts.total }) : '', cells);
    });
  }

  private effectiveView(): readonly RowView[] {
    const index = this.index();
    const answers = this.answers();
    const counts = effectiveCounts(index, answers);
    const columns = this.columns();
    const rows = this.rows();
    const positions = new Map(rows.map((row, at) => [row.item.code, at] as const));

    return rows.map((row): RowView => {
      const item = row.item;
      const here = counts.get(item.code);
      const page = item.node.type === 'page';
      const cells = columns.map((column): CellView => {
        if (!page || !item.actions.includes(column.code)) {
          return { ...EMPTY_CELL, action: column.code };
        }
        return this.markView(column, item, answers.get(item.code)?.get(column.code));
      });

      const hasCounts = here !== undefined && here.total > 0;
      return this.rowView(
        row,
        positions,
        hasCounts ? fillText(this.text.permissionTreeRowCount, { granted: here.allowed, total: here.total }) : '',
        hasCounts ? fillText(this.text.permissionTreeRowCountLabel, { granted: here.allowed, total: here.total }) : '',
        cells,
      );
    });
  }

  private rowView(row: VisibleRow, positions: ReadonlyMap<string, number>, count: string, countLabel: string, cells: readonly CellView[]): RowView {
    const item = row.item;
    return {
      code: item.code,
      name: item.node.name,
      type: item.node.type,
      level: item.level,
      position: row.position,
      siblings: row.siblings,
      expandable: row.expandable,
      expanded: row.expanded,
      active: item.node.isActive,
      count,
      countLabel,
      cells,
      parent: item.parent === null ? -1 : (positions.get(item.parent.code) ?? -1),
    };
  }

  /** One answer of the effective view: a mark, a word and where it comes from. */
  private markView(column: PermissionCatalogAction, item: CatalogItem, answer: EffectivePermission | undefined): CellView {
    const index = this.index();
    const source = answer?.source ?? 'none';
    // The server names nodes by code; a person reads their names.
    const via = (answer?.via ?? []).map((entry) => describeVia(index, entry, source === 'direct-grant' || source === 'direct-deny')).filter((entry) => entry !== '');
    const joined = via.join(' · ');

    let word: string;
    let icon: IconName;
    let why: string;
    switch (source) {
      case 'role':
        [word, icon] = [this.text.permissionTreeYes, 'check'];
        why = fillText(via.length > 1 ? this.text.permissionTreeFromRoles : this.text.permissionTreeFromRole, { via: joined }).trim();
        break;
      case 'direct-grant':
        [word, icon] = [this.text.permissionTreeYes, 'user-plus'];
        why = via.length === 0 ? this.text.permissionTreeGivenDirectly : fillText(this.text.permissionTreeGivenDirectlyWhy, { via: joined });
        break;
      case 'direct-deny':
        [word, icon] = [this.text.permissionTreeTakenAway, 'ban'];
        why = via.length === 0 ? this.text.permissionTreeTakenAwayDirectly : fillText(this.text.permissionTreeTakenAwayDirectlyWhy, { via: joined });
        break;
      default:
        [word, icon] = [this.text.permissionTreeNotGiven, 'minus'];
        why = this.text.permissionTreeNobodyGives;
    }

    const name = fillText(this.text.permissionTreeCell, { action: column.name, node: item.node.name });
    return { action: column.code, kind: 'mark', state: source, on: answer?.allowed === true, covered: false, label: `${name}: ${word}. ${why}`, title: why, icon, word };
  }

  // --- the focus ---------------------------------------------------------------------------------------------------------------

  /** The cell of the grid that holds `target` (or is it), if there is one. */
  private cellOf(target: EventTarget | null): HTMLElement | null {
    return target instanceof HTMLElement ? target.closest<HTMLElement>('[data-c]') : null;
  }

  private focusCell(row: number, col: number): void {
    const cell = this.host.nativeElement.querySelector<HTMLElement>(`[data-r="${row}"][data-c="${col}"]`);
    const code = this.view()[row]?.code;
    if (cell !== null && code !== undefined) {
      this.lastAt.set({ row: code, col });
      (cell.querySelector<HTMLElement>('input') ?? cell).focus();
    }
  }
}
