import { NgTemplateOutlet } from '@angular/common';
import { Component, DestroyRef, Directive, ElementRef, TemplateRef, booleanAttribute, computed, contentChild, inject, input, model, numberAttribute, output, signal } from '@angular/core';
import { Icon } from '../components/icon/icon';
import { Skeleton } from '../components/skeleton/skeleton';
import { ListNavigation } from '../overlays/internal/list-navigation';
import { UI_TEXT } from '../ui-text';
import { branchIds, branchesOpenTo, flattenTree, moveInTree, type TreeNode, type TreeRow } from './tree-model';

/** What the template of a node is given: `let-node` is the node; `let-expanded="expanded"` and the rest are named. */
export interface TreeNodeContext {
  readonly $implicit: TreeNode;
  readonly node: TreeNode;
  /** 0 for a node at the top. */
  readonly level: number;
  readonly expanded: boolean;
  readonly expandable: boolean;
  readonly selected: boolean;
}

/**
 * The template of what a node shows beside its opening mark: `<ng-template erpTreeNode let-node>...</ng-template>`, written inside an
 * `erp-tree`. Without one a node shows its icon and its label. (The node is not typed in the template: it is `any` there, as a table's row is.)
 */
@Directive({ selector: 'ng-template[erpTreeNode]' })
export class TreeNodeCell {
  readonly template = inject<TemplateRef<TreeNodeContext>>(TemplateRef);
}

/** A row as the template draws it: the row, whether it is the chosen one, and what a custom cell is given. */
interface DrawnRow extends TreeRow {
  readonly selected: boolean;
  readonly context: TreeNodeContext;
}

/** How wide the placeholders of a tree that is loading are, one under the other, and how far they are indented. */
const SKELETON: readonly { readonly level: number; readonly width: string }[] = [
  { level: 0, width: '46%' },
  { level: 1, width: '58%' },
  { level: 1, width: '40%' },
  { level: 0, width: '52%' },
  { level: 1, width: '34%' },
];

/**
 * A tree: nodes that have nodes under them, which are opened and closed. The WAI-ARIA tree pattern, flat: it is a list that scrolls, so it has
 * no depth of its own (docs/adr/0014).
 *
 * ```html
 * <erp-tree label="Departments" [nodes]="departments" [openLevels]="1" selectable [(selected)]="department" (activated)="open($event)" />
 * ```
 *
 *  - **Nodes** are `{ id, label, icon?, children?, disabled? }`. A node with `children` can be opened. Its row is what `erpTreeNode`
 *    draws (`<ng-template erpTreeNode let-node let-expanded="expanded">`); without it, the icon and the label. A long label wraps.
 *  - **Open and closed.** `[(expanded)]` is the ids of the open branches. Nothing set means `openLevels` levels are open (none, to start);
 *    the first time a branch is opened or closed it is the tree's own. `expandAll()`, `collapseAll()`, `expand(id)`, `collapse(id)` and
 *    `toggle(id)` do it from outside.
 *  - **Choosing** is for `selectable` trees: one node at a time, `[(selected)]` is its id. A node that is `disabled` can be reached and read
 *    and not chosen. `(activated)` is Enter, or a double click, on a node that is not disabled.
 *  - **Keyboard.** The tree is one stop in the Tab order, at the row that was last on (or the chosen one, or the first). Down and Up go
 *    from row to row; Right opens a branch, and on an open one goes to its first row; Left closes a branch, and on any other row goes to
 *    its parent; Home and End go to the first and last row; `*` opens every branch beside the row; Enter and Space choose; typing goes to the
 *    next row that begins with it.
 *  - **States.** `loading` shows placeholders where rows will be (and says so, once); a tree with no nodes says `emptyText`.
 */
@Component({
  selector: 'erp-tree',
  imports: [NgTemplateOutlet, Icon, Skeleton],
  templateUrl: './tree.html',
  styleUrl: './tree.scss',
})
export class Tree {
  protected readonly text = inject(UI_TEXT);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  constructor() {
    inject(DestroyRef).onDestroy(() => this.typeahead.destroy());
  }

  /** The accessible name of the tree: what it is a tree of ("Departments"). */
  readonly label = input.required<string>();
  readonly nodes = input<readonly TreeNode[]>([]);
  /** The ids of the branches that are open. `null`, until a branch is opened or closed, means the ones `openLevels` asks for. Two-way. */
  readonly expanded = model<readonly string[] | null>(null);
  /** How many levels are open when nobody has opened or closed anything: 0 shows only the top, 1 shows the next level, and so on. */
  readonly openLevels = input(0, { transform: (value: unknown) => Math.max(0, numberAttribute(value, 0)) });
  /** Nodes can be chosen, one at a time. */
  readonly selectable = input(false, { transform: booleanAttribute });
  /** The id of the chosen node, or `null`. Two-way. */
  readonly selected = model<string | null>(null);
  /** The rows are on their way. */
  readonly loading = input(false, { transform: booleanAttribute });
  /** What an empty tree says. Default: the library's "Nothing to show". */
  readonly emptyText = input<string | undefined>(undefined);

  /** A node was activated: Enter on it, or a double click. Never a node that is disabled. */
  readonly activated = output<TreeNode>();

  protected readonly cell = contentChild(TreeNodeCell);

  private readonly open = computed<ReadonlySet<string>>(() => new Set(this.expanded() ?? branchesOpenTo(this.nodes(), this.openLevels())));
  private readonly flat = computed(() => flattenTree(this.nodes(), this.open()));

  protected readonly rows = computed<readonly DrawnRow[]>(() => {
    const selected = this.selectable() ? this.selected() : null;
    return this.flat().map((row) => {
      const chosen = row.node.id === selected;
      return {
        ...row,
        selected: chosen,
        context: { $implicit: row.node, node: row.node, level: row.level, expanded: row.expanded, expandable: row.expandable, selected: chosen },
      };
    });
  });

  /** The row that was last on, which is where the tree takes the focus when it is tabbed into. */
  private readonly current = signal<string | null>(null);
  /** The one row that is in the Tab order: the one that was last on, else the chosen one, else the first. */
  protected readonly stop = computed(() => {
    const rows = this.rows();
    const wanted = [this.current(), this.selectable() ? this.selected() : null];
    return wanted.find((id) => id !== null && rows.some((row) => row.node.id === id)) ?? rows[0]?.node.id ?? null;
  });

  protected readonly placeholders = SKELETON;
  private readonly typeahead = new ListNavigation(() => this.rows().map((row) => ({ label: row.node.label })));

  // --- from outside -----------------------------------------------------------------------------------------------------------

  expandAll(): void {
    this.expanded.set(branchIds(this.nodes()));
  }

  collapseAll(): void {
    this.expanded.set([]);
  }

  expand(id: string): void {
    this.expanded.set([...new Set([...this.open(), id])]);
  }

  collapse(id: string): void {
    this.expanded.set([...this.open()].filter((open) => open !== id));
  }

  toggle(id: string): void {
    if (this.open().has(id)) {
      this.collapse(id);
    } else {
      this.expand(id);
    }
  }

  /** Puts the focus on the tree: the row it was last on. */
  focus(): void {
    this.rowElement(this.stop())?.focus();
  }

  // --- what the template calls ------------------------------------------------------------------------------------------------

  protected isChosen(row: DrawnRow): 'true' | 'false' | null {
    return this.selectable() ? (row.selected ? 'true' : 'false') : null;
  }

  protected onFocus(row: DrawnRow): void {
    this.current.set(row.node.id);
  }

  protected onClick(row: DrawnRow): void {
    this.choose(row);
  }

  protected onDoubleClick(row: DrawnRow): void {
    if (row.node.disabled !== true) {
      this.activated.emit(row.node);
    }
  }

  protected onToggle(row: DrawnRow, event: Event): void {
    // The mark opens and closes; it is not a choice of the row.
    event.stopPropagation();
    this.toggle(row.node.id);
  }

  protected onKeydown(event: KeyboardEvent, row: DrawnRow, at: number): void {
    if (event.ctrlKey || event.altKey || event.metaKey || event.defaultPrevented) {
      return;
    }

    const move = moveInTree(event.key, this.rows(), at);
    if (move !== null) {
      event.preventDefault();
      switch (move.kind) {
        case 'focus':
          this.focusAt(move.index);
          break;
        case 'open':
          this.expand(move.id);
          break;
        case 'close':
          this.collapse(move.id);
          break;
        case 'open-siblings':
          this.expanded.set([...new Set([...this.open(), ...move.ids])]);
          break;
      }
      return;
    }

    if (['ArrowDown', 'ArrowUp', 'ArrowLeft', 'ArrowRight', 'Home', 'End'].includes(event.key)) {
      // A key the tree handles and has nowhere to go with: the page must not scroll instead.
      event.preventDefault();
      return;
    }

    // A space in the middle of a word that is being typed is a letter of it, not a choice.
    if ((event.key === ' ' && !this.typeahead.typing) || event.key === 'Enter') {
      event.preventDefault();
      this.choose(row);
      if (event.key === 'Enter' && row.node.disabled !== true) {
        this.activated.emit(row.node);
      }
      return;
    }

    if (event.key.length === 1) {
      this.typeahead.set(at);
      if (this.typeahead.typeahead(event.key)) {
        event.preventDefault();
        this.focusAt(this.typeahead.activeIndex());
      }
    }
  }

  // --- the rest -----------------------------------------------------------------------------------------------------------------

  private choose(row: DrawnRow): void {
    if (this.selectable() && row.node.disabled !== true) {
      this.selected.set(row.node.id);
    }
  }

  private focusAt(index: number): void {
    const row = this.rows()[index];
    if (row !== undefined) {
      this.current.set(row.node.id);
      this.rowElement(row.node.id)?.focus();
    }
  }

  private rowElement(id: string | null): HTMLElement | undefined {
    return id === null ? undefined : [...this.host.nativeElement.querySelectorAll<HTMLElement>('[role="treeitem"]')].find((element) => element.dataset['id'] === id);
  }
}
