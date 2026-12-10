import { Component, signal, viewChild } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { afterEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../testing/axe';
import { TYPEAHEAD_PAUSE_MS } from '../overlays/internal/list-navigation';
import { DEFAULT_UI_TEXT } from '../ui-text';
import { Tree, TreeNodeCell } from './tree';
import { branchIds, branchesOpenTo, flattenTree, moveInTree, type TreeNode } from './tree-model';

const NODES: readonly TreeNode[] = [
  {
    id: 'company',
    label: 'Company',
    icon: 'building',
    children: [
      { id: 'finance', label: 'Finance', children: [{ id: 'payables', label: 'Payables' }, { id: 'receivables', label: 'Receivables' }] },
      { id: 'people', label: 'People' },
      { id: 'legal', label: 'Legal and compliance, including every contract that was signed before the company moved', disabled: true },
    ],
  },
  { id: 'branches', label: 'Branches', children: [{ id: 'lagos', label: 'Lagos' }, { id: 'berlin', label: 'Berlin' }] },
  { id: 'archive', label: 'Archive' },
];

@Component({
  imports: [Tree],
  template: `
    <erp-tree
      label="Departments"
      [nodes]="nodes()"
      [(expanded)]="expanded"
      [openLevels]="openLevels()"
      [selectable]="selectable()"
      [(selected)]="selected"
      [loading]="loading()"
      [emptyText]="emptyText()"
      (activated)="activated.push($event.id)"
    />
  `,
})
class Host {
  readonly tree = viewChild.required(Tree);
  readonly nodes = signal<readonly TreeNode[]>(NODES);
  readonly expanded = signal<readonly string[] | null>(null);
  readonly openLevels = signal(0);
  readonly selectable = signal(false);
  readonly selected = signal<string | null>(null);
  readonly loading = signal(false);
  readonly emptyText = signal<string | undefined>(undefined);
  readonly activated: string[] = [];
}

@Component({
  imports: [Tree, TreeNodeCell],
  template: `
    <erp-tree label="Departments" [nodes]="nodes" [openLevels]="1">
      <ng-template erpTreeNode let-node let-level="level" let-expanded="expanded" let-expandable="expandable">
        <span class="custom">{{ node.label }} (level {{ level }}, {{ expandable ? (expanded ? 'open' : 'closed') : 'leaf' }})</span>
      </ng-template>
    </erp-tree>
  `,
})
class CustomHost {
  readonly nodes = NODES;
}

describe('Tree', () => {
  afterEach(() => vi.useRealTimers());

  async function settle() {
    for (let round = 0; round < 6; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
  }

  async function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    await settle();
    const element = fixture.nativeElement as HTMLElement;
    const rows = () => [...element.querySelectorAll<HTMLElement>('[role="treeitem"]')];
    const row = (id: string) => rows().find((candidate) => candidate.dataset['id'] === id) as HTMLElement;
    const names = () => rows().map((candidate) => candidate.dataset['id']);
    const press = async (key: string, on: HTMLElement | null = document.activeElement as HTMLElement | null, init: KeyboardEventInit = {}) => {
      on?.dispatchEvent(new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true, ...init }));
      await settle();
    };
    return { fixture, host: fixture.componentInstance, element, rows, row, names, press };
  }

  describe('what it draws', () => {
    it('is a tree with the name it was given, and rows that say where they are in it', async () => {
      const { element, row, rows } = await render();

      expect(element.querySelector('[role="tree"]')?.getAttribute('aria-label')).toBe('Departments');
      expect(rows().map((candidate) => candidate.textContent?.trim())).toEqual(['Company', 'Branches', 'Archive']);
      expect(row('company').getAttribute('aria-level')).toBe('1');
      expect(row('company').getAttribute('aria-posinset')).toBe('1');
      expect(row('company').getAttribute('aria-setsize')).toBe('3');
      expect(row('archive').getAttribute('aria-posinset')).toBe('3');
    });

    it('says a branch is closed or open, and a node with nothing under it nothing', async () => {
      const { host, fixture, row } = await render();

      expect(row('company').getAttribute('aria-expanded')).toBe('false');
      expect(row('archive').hasAttribute('aria-expanded')).toBe(false);

      host.expanded.set(['company']);
      fixture.detectChanges();
      await settle();

      expect(row('company').getAttribute('aria-expanded')).toBe('true');
      expect(row('finance').getAttribute('aria-level')).toBe('2');
      expect(row('finance').getAttribute('aria-setsize')).toBe('3');
    });

    it('opens the levels it is asked to when nobody has opened or closed anything', async () => {
      const { host, fixture, names } = await render();
      expect(names()).toEqual(['company', 'branches', 'archive']);

      host.openLevels.set(1);
      fixture.detectChanges();
      await settle();
      expect(names()).toEqual(['company', 'finance', 'people', 'legal', 'branches', 'lagos', 'berlin', 'archive']);

      host.openLevels.set(2);
      fixture.detectChanges();
      await settle();
      expect(names()).toContain('payables');
    });

    it('wraps a label that is long, whole, in the row', async () => {
      const { host, fixture, row } = await render();
      host.expanded.set(['company']);
      fixture.detectChanges();
      await settle();

      expect(row('legal').textContent).toContain('every contract that was signed before the company moved');
    });

    it('draws what the template of a node says, with where the node is and whether it is open', async () => {
      const fixture = TestBed.createComponent(CustomHost);
      fixture.detectChanges();
      await settle();

      expect([...(fixture.nativeElement as HTMLElement).querySelectorAll('.custom')].map((custom) => custom.textContent)).toEqual([
        'Company (level 0, open)',
        'Finance (level 1, closed)',
        'People (level 1, leaf)',
        'Legal and compliance, including every contract that was signed before the company moved (level 1, leaf)',
        'Branches (level 0, open)',
        'Lagos (level 1, leaf)',
        'Berlin (level 1, leaf)',
        'Archive (level 0, leaf)',
      ]);
    });
  });

  describe('opening and closing', () => {
    it('opens a branch with its mark, closes it again, and does not choose the row', async () => {
      const { host, fixture, row, names, element } = await render();
      host.selectable.set(true);
      fixture.detectChanges();

      (row('company').querySelector('button.toggle') as HTMLElement).click();
      await settle();
      expect(names()).toEqual(['company', 'finance', 'people', 'legal', 'branches', 'archive']);
      expect(host.selected()).toBeNull();

      (row('company').querySelector('button.toggle') as HTMLElement).click();
      await settle();
      expect(names()).toEqual(['company', 'branches', 'archive']);
      expect(element.querySelectorAll('button.toggle').length).toBe(2);
    });

    it('keeps which branches are open in the model, and follows it', async () => {
      const { host, row, names, fixture } = await render();

      (row('branches').querySelector('button.toggle') as HTMLElement).click();
      await settle();
      expect(host.expanded()).toEqual(['branches']);

      host.expanded.set(['company', 'finance']);
      fixture.detectChanges();
      await settle();
      expect(names()).toEqual(['company', 'finance', 'payables', 'receivables', 'people', 'legal', 'branches', 'archive']);
    });

    it('opens and closes everything from outside', async () => {
      const { host, names, fixture } = await render();

      host.tree().expandAll();
      fixture.detectChanges();
      await settle();
      expect(names()).toHaveLength(10);

      host.tree().collapseAll();
      fixture.detectChanges();
      await settle();
      expect(names()).toEqual(['company', 'branches', 'archive']);

      host.tree().toggle('branches');
      fixture.detectChanges();
      await settle();
      expect(names()).toEqual(['company', 'branches', 'lagos', 'berlin', 'archive']);
    });
  });

  describe('the keyboard', () => {
    it('is one stop in the Tab order: the first row, and then the row that was last on', async () => {
      const { row, press } = await render();
      expect(['company', 'branches', 'archive'].map((id) => row(id).tabIndex)).toEqual([0, -1, -1]);

      row('company').focus();
      await press('ArrowDown');
      expect(['company', 'branches', 'archive'].map((id) => row(id).tabIndex)).toEqual([-1, 0, -1]);
    });

    it('goes from row to row with Down and Up, and to the ends with Home and End, and stops there', async () => {
      const { row, press } = await render();
      row('company').focus();

      await press('ArrowDown');
      expect(document.activeElement).toBe(row('branches'));
      await press('End');
      expect(document.activeElement).toBe(row('archive'));
      await press('ArrowDown');
      expect(document.activeElement).toBe(row('archive'));
      await press('ArrowUp');
      expect(document.activeElement).toBe(row('branches'));
      await press('Home');
      expect(document.activeElement).toBe(row('company'));
      await press('ArrowUp');
      expect(document.activeElement).toBe(row('company'));
    });

    it('opens a closed branch with Right, goes into an open one, and does nothing on a node with nothing under it', async () => {
      const { row, press, names } = await render();
      row('company').focus();

      await press('ArrowRight');
      expect(names()).toEqual(['company', 'finance', 'people', 'legal', 'branches', 'archive']);
      expect(document.activeElement).toBe(row('company'));

      await press('ArrowRight');
      expect(document.activeElement).toBe(row('finance'));

      await press('ArrowDown');
      expect(document.activeElement).toBe(row('people'));
      await press('ArrowRight');
      expect(document.activeElement).toBe(row('people'));
    });

    it('closes an open branch with Left, and otherwise goes to the parent', async () => {
      const { row, press, names, host, fixture } = await render();
      host.expanded.set(['company', 'finance']);
      fixture.detectChanges();
      await settle();

      row('payables').focus();
      await press('ArrowLeft');
      expect(document.activeElement).toBe(row('finance'));

      await press('ArrowLeft');
      expect(names()).toEqual(['company', 'finance', 'people', 'legal', 'branches', 'archive']);
      expect(document.activeElement).toBe(row('finance'));

      await press('ArrowLeft');
      expect(document.activeElement).toBe(row('company'));
      await press('ArrowLeft');
      expect(names()).toEqual(['company', 'branches', 'archive']);
      await press('ArrowLeft');
      expect(document.activeElement).toBe(row('company'));
    });

    it('opens every branch beside the row with *', async () => {
      const { row, press, names } = await render();
      row('company').focus();

      await press('*');

      expect(names()).toEqual(['company', 'finance', 'people', 'legal', 'branches', 'lagos', 'berlin', 'archive']);
    });

    it('goes to the next row that begins with what is typed, ignoring capitals', async () => {
      // A pause ends the word being typed: the clock is the test's.
      vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] });
      const { row, press, host, fixture } = await render();
      host.openLevels.set(1);
      fixture.detectChanges();
      await settle();
      row('company').focus();

      await press('l');
      expect(document.activeElement).toBe(row('legal'));
      await press('l');
      expect(document.activeElement).toBe(row('lagos'));

      vi.advanceTimersByTime(TYPEAHEAD_PAUSE_MS + 1);
      await press('B');
      expect(document.activeElement).toBe(row('berlin'));
      await press('b');
      expect(document.activeElement).toBe(row('branches'));

      vi.advanceTimersByTime(TYPEAHEAD_PAUSE_MS + 1);
      await press('a');
      await press('r');
      expect(document.activeElement).toBe(row('archive'));
    });

    it('does not take the keys it has no use for', async () => {
      const { row } = await render();
      row('company').focus();
      const event = new KeyboardEvent('keydown', { key: 'a', ctrlKey: true, bubbles: true, cancelable: true });

      row('company').dispatchEvent(event);

      expect(event.defaultPrevented).toBe(false);
    });
  });

  describe('choosing', () => {
    it('chooses nothing in a tree that cannot be chosen from, and says nothing about it', async () => {
      const { row, host } = await render();

      row('company').click();
      await settle();

      expect(host.selected()).toBeNull();
      expect(row('company').hasAttribute('aria-selected')).toBe(false);
    });

    it('chooses the row that is pressed, one at a time, and says which', async () => {
      const { row, host, fixture } = await render();
      host.selectable.set(true);
      fixture.detectChanges();
      await settle();

      row('archive').click();
      await settle();
      expect(host.selected()).toBe('archive');
      expect(row('archive').getAttribute('aria-selected')).toBe('true');
      expect(row('company').getAttribute('aria-selected')).toBe('false');

      row('company').click();
      await settle();
      expect(host.selected()).toBe('company');
      expect(row('archive').getAttribute('aria-selected')).toBe('false');
    });

    it('chooses with Space and Enter, and Enter activates', async () => {
      const { row, host, fixture, press } = await render();
      host.selectable.set(true);
      fixture.detectChanges();
      await settle();
      row('branches').focus();

      await press(' ');
      expect(host.selected()).toBe('branches');
      expect(host.activated).toEqual([]);

      row('archive').focus();
      await press('Enter');
      expect(host.selected()).toBe('archive');
      expect(host.activated).toEqual(['archive']);
    });

    it('activates with a double click', async () => {
      const { row, host } = await render();

      row('archive').dispatchEvent(new MouseEvent('dblclick', { bubbles: true }));

      expect(host.activated).toEqual(['archive']);
    });

    it('lets a disabled node be reached and read, and never chosen or activated', async () => {
      const { row, host, fixture, press } = await render();
      host.selectable.set(true);
      host.expanded.set(['company']);
      fixture.detectChanges();
      await settle();

      expect(row('legal').getAttribute('aria-disabled')).toBe('true');
      row('people').focus();
      await press('ArrowDown');
      expect(document.activeElement).toBe(row('legal'));

      await press('Enter');
      row('legal').click();
      row('legal').dispatchEvent(new MouseEvent('dblclick', { bubbles: true }));
      await settle();

      expect(host.selected()).toBeNull();
      expect(host.activated).toEqual([]);
    });

    it('shows the chosen row to the tab stop when the focus comes back to the tree', async () => {
      const { row, host, fixture } = await render();
      host.selectable.set(true);
      host.selected.set('archive');
      fixture.detectChanges();
      await settle();

      expect(['company', 'branches', 'archive'].map((id) => row(id).tabIndex)).toEqual([-1, -1, 0]);
    });
  });

  describe('its states', () => {
    it('says it is loading once, with placeholders where the rows will be and no tree yet', async () => {
      const { host, fixture, element } = await render();
      host.loading.set(true);
      fixture.detectChanges();
      await settle();

      expect(element.querySelector('[role="tree"]')).toBeNull();
      expect(element.querySelector('[aria-busy="true"]')?.textContent).toContain(DEFAULT_UI_TEXT.loading);
      expect(element.querySelectorAll('erp-skeleton').length).toBeGreaterThan(0);
    });

    it('says what it is empty of: the library\'s words, or the screen\'s', async () => {
      const { host, fixture, element } = await render();
      host.nodes.set([]);
      fixture.detectChanges();
      await settle();
      expect(element.querySelector('.empty')?.textContent).toBe(DEFAULT_UI_TEXT.treeEmpty);

      host.emptyText.set('No departments yet.');
      fixture.detectChanges();
      await settle();
      expect(element.querySelector('.empty')?.textContent).toBe('No departments yet.');
      expect(element.querySelector('[role="tree"]')).toBeNull();
    });
  });

  it('has nothing an accessibility check can fault, open, chosen from and with a disabled node', async () => {
    const { host, fixture, element } = await render();
    host.selectable.set(true);
    host.selected.set('finance');
    host.expanded.set(['company', 'finance', 'branches']);
    fixture.detectChanges();
    await settle();

    await expectNoAxeViolations(element);
  });

  it('has nothing an accessibility check can fault while it loads or when it is empty', async () => {
    const { host, fixture, element } = await render();
    host.loading.set(true);
    fixture.detectChanges();
    await settle();
    await expectNoAxeViolations(element);

    host.loading.set(false);
    host.nodes.set([]);
    fixture.detectChanges();
    await settle();
    await expectNoAxeViolations(element);
  });
});

describe('the rows of a tree', () => {
  it('leaves out what is under a branch that is closed, and numbers the rest among the rows beside them', () => {
    const rows = flattenTree(NODES, new Set(['company']));

    expect(rows.map((row) => [row.node.id, row.level, row.position, row.siblings])).toEqual([
      ['company', 0, 1, 3],
      ['finance', 1, 1, 3],
      ['people', 1, 2, 3],
      ['legal', 1, 3, 3],
      ['branches', 0, 2, 3],
      ['archive', 0, 3, 3],
    ]);
    expect(rows[1]).toMatchObject({ expandable: true, expanded: false, parentId: 'company' });
  });

  it('knows its branches, and which of them are open to a number of levels', () => {
    expect(branchIds(NODES)).toEqual(['company', 'finance', 'branches']);
    expect(branchesOpenTo(NODES, 0)).toEqual([]);
    expect(branchesOpenTo(NODES, 1)).toEqual(['company', 'branches']);
    expect(branchesOpenTo(NODES, 2)).toEqual(['company', 'finance', 'branches']);
  });

  it('moves as the tree pattern says, and says nothing for a key that is not for it', () => {
    const rows = flattenTree(NODES, new Set(['company', 'finance']));
    const at = (id: string) => rows.findIndex((row) => row.node.id === id);

    expect(moveInTree('ArrowDown', rows, at('company'))).toEqual({ kind: 'focus', index: 1 });
    expect(moveInTree('ArrowUp', rows, 0)).toBeNull();
    expect(moveInTree('ArrowDown', rows, rows.length - 1)).toBeNull();
    expect(moveInTree('ArrowRight', rows, at('branches'))).toEqual({ kind: 'open', id: 'branches' });
    expect(moveInTree('ArrowRight', rows, at('company'))).toEqual({ kind: 'focus', index: 1 });
    expect(moveInTree('ArrowLeft', rows, at('company'))).toEqual({ kind: 'close', id: 'company' });
    expect(moveInTree('ArrowLeft', rows, at('payables'))).toEqual({ kind: 'focus', index: at('finance') });
    expect(moveInTree('ArrowLeft', rows, at('archive'))).toBeNull();
    expect(moveInTree('*', rows, at('company'))).toEqual({ kind: 'open-siblings', ids: ['branches'] });
    expect(moveInTree('*', rows, at('archive'))).toEqual({ kind: 'open-siblings', ids: ['branches'] });
    expect(moveInTree('x', rows, 0)).toBeNull();
    expect(moveInTree('ArrowDown', rows, 99)).toBeNull();
  });
});
