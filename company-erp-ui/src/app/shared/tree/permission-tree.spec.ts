import { Component, signal, viewChild } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { afterEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../testing/axe';
import { COMPANY, ROLE, YEAR, effective, permissionCatalog, withExtraPage } from '../../../testing/permissions';
import { DEFAULT_UI_TEXT } from '../ui-text';
import type { EffectivePermission, PermissionCatalog, PermissionGrant } from './permission-model';
import { PermissionTree, type PermissionTreeMode } from './permission-tree';

const BASIC = 'administration.basic';
const COMPANIES = 'administration.basic.companies';
const ROLE_PERMISSIONS = 'administration.basic.roles.permissions';

const grant = (node: string, action: string): PermissionGrant => ({ node, action });

@Component({
  imports: [PermissionTree],
  template: `
    <erp-permission-tree
      [catalog]="catalog()"
      [(grants)]="grants"
      [mode]="mode()"
      [readonly]="readonly()"
      [effective]="rows()"
      [label]="label()"
      [loading]="loading()"
    />
  `,
})
class Host {
  readonly tree = viewChild.required(PermissionTree);
  readonly catalog = signal<PermissionCatalog>(permissionCatalog());
  readonly grants = signal<readonly PermissionGrant[]>([]);
  readonly mode = signal<PermissionTreeMode>('grants');
  readonly readonly = signal(false);
  readonly rows = signal<readonly EffectivePermission[]>([]);
  readonly label = signal<string | undefined>(undefined);
  readonly loading = signal(false);
}

describe('PermissionTree', () => {
  afterEach(() => vi.useRealTimers());

  async function settle() {
    for (let round = 0; round < 8; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
  }

  async function render(setup: (host: Host) => void = () => undefined) {
    const fixture = TestBed.createComponent(Host);
    setup(fixture.componentInstance);
    fixture.detectChanges();
    await settle();
    const element = fixture.nativeElement as HTMLElement;
    const host = fixture.componentInstance;

    const rows = () => [...element.querySelectorAll<HTMLElement>('tbody tr')];
    const codes = () => rows().map((row) => row.dataset['code']);
    const row = (code: string) => rows().find((candidate) => candidate.dataset['code'] === code) as HTMLElement;
    const headers = () => [...element.querySelectorAll('thead th')].map((header) => header.textContent?.trim());
    /** The cell of a row under the column with that name. */
    const cell = (code: string, column: string) => {
      const at = headers().indexOf(column);
      return row(code).children[at] as HTMLElement;
    };
    const boxIn = (code: string, column: string) => cell(code, column).querySelector('input') as HTMLInputElement | null;
    /** The box whose accessible name is `label`, or begins with it and goes on with a comma ("..., from Basic"). */
    const box = (label: string) =>
      [...element.querySelectorAll<HTMLInputElement>('input[type="checkbox"]')].find((candidate) => {
        const name = candidate.getAttribute('aria-label') ?? '';
        return name === label || name.startsWith(`${label},`);
      }) as HTMLInputElement;
    const press = async (target: HTMLElement) => {
      target.click();
      fixture.detectChanges();
      await settle();
    };
    const key = async (name: string, init: KeyboardEventInit = {}, on: Element | null = document.activeElement) => {
      on?.dispatchEvent(new KeyboardEvent('keydown', { key: name, bubbles: true, cancelable: true, ...init }));
      fixture.detectChanges();
      await settle();
    };
    const summary = () => element.querySelector('.summary')?.textContent?.trim();
    const change = async (mutate: () => void) => {
      mutate();
      fixture.detectChanges();
      await settle();
    };
    /** Types in the filter and leaves it, which is when it is passed on at once. */
    const typeFilter = async (text: string) => {
      const field = element.querySelector('input[type="search"]') as HTMLInputElement;
      field.value = text;
      field.dispatchEvent(new Event('input', { bubbles: true }));
      field.dispatchEvent(new Event('blur'));
      fixture.detectChanges();
      await settle();
    };
    return { fixture, host, element, rows, codes, row, headers, cell, boxIn, box, press, key, summary, change, typeFilter };
  }

  describe('what it draws', () => {
    it('is a treegrid with the name it was given, a header cell for the rows and one for each action, All actions first', async () => {
      const { element, headers, host, change } = await render();

      expect(element.querySelector('[role="treegrid"]')?.getAttribute('aria-label')).toBe(DEFAULT_UI_TEXT.permissionTreeLabel);
      expect(headers()).toEqual(['Where', 'All actions', 'View', 'Create', 'Edit', 'Delete', 'Restore', 'Export', 'Print', 'Open', 'Close', 'Lock', 'Reopen', 'Reopen locked']);
      expect([...element.querySelectorAll('thead th')].every((header) => header.getAttribute('role') === 'columnheader' && header.getAttribute('scope') === 'col')).toBe(true);

      await change(() => host.label.set('Permissions of Accountant'));
      expect(element.querySelector('[role="treegrid"]')?.getAttribute('aria-label')).toBe('Permissions of Accountant');
    });

    it('shows the modules and sections open and the menus closed, each row saying where it is in the tree', async () => {
      const { codes, row } = await render();

      expect(codes()).toEqual([
        'administration',
        BASIC,
        COMPANIES,
        'administration.basic.branches',
        'administration.basic.users',
        'administration.basic.roles',
        'administration.basic.financial-management',
        'administration.activity',
        'administration.activity.activity-logs',
        'administration.activity.deleted-records',
        'settings',
        'settings.login-page',
        'settings.organization-defaults',
      ]);
      expect(row('administration').getAttribute('aria-level')).toBe('1');
      expect(row(BASIC).getAttribute('aria-level')).toBe('2');
      expect(row(COMPANIES).getAttribute('aria-level')).toBe('3');
      expect(row(COMPANIES).getAttribute('aria-posinset')).toBe('1');
      expect(row(COMPANIES).getAttribute('aria-setsize')).toBe('5');
      expect(row('administration').getAttribute('aria-expanded')).toBe('true');
      expect(row(COMPANIES).getAttribute('aria-expanded')).toBe('false');
      expect(row('settings.login-page').getAttribute('aria-expanded')).toBe('false');
      expect(row('administration').querySelector('th')?.getAttribute('role')).toBe('rowheader');
    });

    it('opens what holds a grant, so that nothing that is granted is hidden', async () => {
      const { codes } = await render((host) => host.grants.set([grant(COMPANY, 'view')]));

      expect(codes()).toContain(COMPANY);
    });

    it('opens and closes every row with the two buttons', async () => {
      const { codes, element, press } = await render();
      const button = (name: string) => [...element.querySelectorAll('button')].find((candidate) => candidate.textContent?.trim() === name) as HTMLButtonElement;

      await press(button(DEFAULT_UI_TEXT.permissionTreeExpandAll));
      expect(codes()).toContain(COMPANY);
      expect(codes()).toContain(YEAR);
      expect(codes()).toHaveLength(25);

      await press(button(DEFAULT_UI_TEXT.permissionTreeCollapseAll));
      expect(codes()).toEqual(['administration', 'settings']);
    });

    it('opens and closes a row with the mark beside its name', async () => {
      const { codes, row, press } = await render();

      await press(row(COMPANIES).querySelector('button.toggle') as HTMLElement);
      expect(codes()).toContain(COMPANY);
      expect(row(COMPANIES).getAttribute('aria-expanded')).toBe('true');

      await press(row(COMPANIES).querySelector('button.toggle') as HTMLElement);
      expect(codes()).not.toContain(COMPANY);
    });

    it('has a box only where the action is on the row', async () => {
      const { host, boxIn, cell, change } = await render();
      await change(() => host.tree().expandAll());

      expect(boxIn(COMPANY, 'Edit')).not.toBeNull();
      expect(boxIn(COMPANY, 'Reopen locked')).toBeNull();
      expect(boxIn(YEAR, 'Reopen locked')).not.toBeNull();
      expect(boxIn(ROLE_PERMISSIONS, 'View')).not.toBeNull();
      expect(boxIn(ROLE_PERMISSIONS, 'Delete')).toBeNull();
      expect(cell(ROLE_PERMISSIONS, 'Delete').textContent).toContain(DEFAULT_UI_TEXT.permissionTreeNotAvailable);
      // A group has the actions of the pages under it.
      expect(boxIn(BASIC, 'Reopen locked')).not.toBeNull();
      expect(boxIn('settings', 'Create')).toBeNull();
    });

    it('has the financial period actions in the matrix', async () => {
      const { host, headers, boxIn, change } = await render();
      await change(() => host.tree().expandAll());

      for (const action of ['Open', 'Close', 'Lock', 'Reopen', 'Reopen locked']) {
        expect(headers()).toContain(action);
        expect(boxIn('administration.basic.financial-management.financial-period', action)).not.toBeNull();
      }
    });

    it('leaves out a column that no row has', async () => {
      const { headers } = await render();

      expect(headers()).not.toContain('Approve');
      expect(headers()).not.toContain('Import');
    });

    it('shows each row\'s name in full and says a row is switched off', async () => {
      const catalog = permissionCatalog();
      const { rows } = await render((host) =>
        host.catalog.set({
          ...catalog,
          nodes: catalog.nodes.map((node) => (node.code === COMPANIES ? { ...node, isActive: false, name: 'A menu with a name that is far too long to fit in the first column on a phone' } : node)),
        }),
      );

      const text = rows()
        .map((row) => row.textContent)
        .join('|');
      expect(text).toContain('A menu with a name that is far too long to fit in the first column on a phone');
      expect(text).toContain(DEFAULT_UI_TEXT.permissionTreeSwitchedOff);
    });
  });

  describe('granting', () => {
    it('grants an action on a page when its box is ticked, and says how many permissions that is', async () => {
      const { host, boxIn, box, press, summary, change } = await render();
      await change(() => host.tree().expandAll());
      expect(summary()).toBe('0 permissions granted');

      await press(box('View on Company'));

      expect(host.grants()).toEqual([grant(COMPANY, 'view')]);
      expect(boxIn(COMPANY, 'View')?.checked).toBe(true);
      expect(summary()).toBe('1 permission granted');
    });

    it('takes the grant away when the box is unticked again', async () => {
      const { host, box, press, summary, change } = await render((setup) => setup.grants.set([grant(COMPANY, 'view'), grant(COMPANY, 'edit')]));
      await change(() => host.tree().expandAll());

      await press(box('View on Company'));

      expect(host.grants()).toEqual([grant(COMPANY, 'edit')]);
      expect(summary()).toBe('1 permission granted');
    });

    it('says how many of a row\'s actions are granted, to the eye and to a screen reader', async () => {
      const { host, row, change } = await render((setup) => setup.grants.set([grant(COMPANY, 'view'), grant(COMPANY, 'edit')]));
      await change(() => host.tree().expandAll());

      const count = row(COMPANY).querySelector('.count') as HTMLElement;
      expect(count.querySelector('[aria-hidden="true"]')?.textContent).toBe('2 of 7');
      expect(count.querySelector('.sr')?.textContent).toBe('2 of 7 actions');
    });

    it('covers everything under a node that is ticked: what is under it is shown ticked, quieter and cannot be unticked, and says from where', async () => {
      const { host, boxIn, press, box, summary, change } = await render();
      await change(() => host.tree().expandAll());

      await press(box('View on Basic and everything under it'));

      expect(host.grants()).toEqual([grant(BASIC, 'view')]);
      const below = boxIn(COMPANY, 'View') as HTMLInputElement;
      expect(below.checked).toBe(true);
      expect(below.getAttribute('aria-disabled')).toBe('true');
      expect(below.getAttribute('aria-label')).toBe('View on Company, from Basic');
      expect(below.title).toBe('from Basic');
      expect(below.closest('.box')?.getAttribute('data-state')).toBe('covered');
      expect(boxIn(YEAR, 'View')?.checked).toBe(true);
      // Only that action, and only under that node.
      expect(boxIn(COMPANY, 'Edit')?.checked).toBe(false);
      expect(boxIn('settings.login-page.login-page', 'View')?.checked).toBe(false);
      // Eight pages in the basic section have a View.
      expect(summary()).toBe('8 permissions granted');
    });

    it('does nothing when a box that something above covers is pressed', async () => {
      const { host, boxIn, press, change } = await render((setup) => setup.grants.set([grant(BASIC, 'view')]));
      await change(() => host.tree().expandAll());
      const before = host.grants();

      await press(boxIn(COMPANY, 'View') as HTMLElement);

      expect(host.grants()).toBe(before);
      expect(boxIn(COMPANY, 'View')?.checked).toBe(true);
    });

    it('gives back what was under a node when the node is unticked', async () => {
      const { host, boxIn, press, box, summary, change } = await render((setup) => setup.grants.set([grant(BASIC, 'view')]));
      await change(() => host.tree().expandAll());

      await press(box('View on Basic and everything under it'));

      expect(host.grants()).toEqual([]);
      expect(boxIn(COMPANY, 'View')?.checked).toBe(false);
      expect(boxIn(COMPANY, 'View')?.getAttribute('aria-disabled')).toBeNull();
      expect(summary()).toBe('0 permissions granted');
    });

    it('drops the grants a new grant covers, so that the list stays the minimal one', async () => {
      const { host, press, box, change } = await render((setup) => setup.grants.set([grant(COMPANY, 'view'), grant(ROLE, 'view'), grant(COMPANY, 'edit')]));
      await change(() => host.tree().expandAll());

      await press(box('View on Basic and everything under it'));

      expect(host.grants()).toEqual([grant(BASIC, 'view'), grant(COMPANY, 'edit')]);
    });

    it('grants every action of a row with All actions, and shows the others covered by it', async () => {
      const { host, boxIn, press, box, row, summary, change } = await render((setup) => setup.grants.set([grant(COMPANY, 'view')]));
      await change(() => host.tree().expandAll());

      await press(box('All actions on Company'));

      expect(host.grants()).toEqual([grant(COMPANY, 'all')]);
      const view = boxIn(COMPANY, 'View') as HTMLInputElement;
      expect(view.checked).toBe(true);
      expect(view.getAttribute('aria-disabled')).toBe('true');
      expect(view.getAttribute('aria-label')).toBe('View on Company, from All actions on this row');
      expect(boxIn(COMPANY, 'Print')?.checked).toBe(true);
      expect((row(COMPANY).querySelector('.count [aria-hidden]') as HTMLElement).textContent).toBe('7 of 7');
      expect(summary()).toBe('7 permissions granted');
      // The row beside it is not touched.
      expect(boxIn('administration.basic.branches.branch', 'View')?.checked).toBe(false);
    });

    it('covers a page that is added to the catalog later, without a grant for it', async () => {
      const { host, boxIn, change, summary } = await render((setup) => setup.grants.set([grant('administration', 'all')]));
      await change(() => host.tree().expandAll());
      const before = summary();

      await change(() => host.catalog.set(withExtraPage(permissionCatalog(), COMPANIES, `${COMPANIES}.contact`, 'Contact', ['view', 'edit'])));
      await change(() => host.tree().expandAll());

      expect(boxIn(`${COMPANIES}.contact`, 'View')?.checked).toBe(true);
      expect(boxIn(`${COMPANIES}.contact`, 'View')?.getAttribute('aria-label')).toBe('View on Contact, from Administration');
      expect(summary()).not.toBe(before);
    });

    it('turns a list that is not minimal into the minimal one with the first change', async () => {
      const { host, press, box, change } = await render((setup) => setup.grants.set([grant(COMPANY, 'view'), grant(COMPANIES, 'view')]));
      await change(() => host.tree().expandAll());

      await press(box('Edit on Role'));

      expect(host.grants()).toEqual([grant(COMPANIES, 'view'), grant(ROLE, 'edit')]);
    });

    it('does not show a grant for something the catalog does not have, and does not fail on it', async () => {
      const { summary } = await render((setup) => setup.grants.set([grant('gone.node', 'view'), grant(COMPANY, 'reopen-locked')]));

      expect(summary()).toBe('0 permissions granted');
    });
  });

  describe('reading only', () => {
    it('shows what is granted and what is covered, flat, and changes nothing when a box is pressed', async () => {
      const { host, boxIn, press, change, element } = await render((setup) => {
        setup.grants.set([grant(BASIC, 'view'), grant(ROLE, 'edit')]);
        setup.readonly.set(true);
      });
      await change(() => host.tree().expandAll());
      const before = host.grants();

      expect(element.querySelector('[role="treegrid"]')?.getAttribute('aria-readonly')).toBe('true');
      expect(boxIn(ROLE, 'Edit')?.checked).toBe(true);
      expect(boxIn(ROLE, 'Edit')?.getAttribute('aria-readonly')).toBe('true');
      expect(boxIn(COMPANY, 'View')?.checked).toBe(true);
      expect(boxIn(COMPANY, 'View')?.getAttribute('aria-disabled')).toBe('true');

      await press(boxIn(ROLE, 'Edit') as HTMLElement);
      await press(boxIn(COMPANY, 'Edit') as HTMLElement);

      expect(host.grants()).toBe(before);
      expect(boxIn(COMPANY, 'Edit')?.checked).toBe(false);
    });

    it('can still be filtered, opened and closed', async () => {
      const { host, codes, change } = await render((setup) => setup.readonly.set(true));

      await change(() => host.tree().expandAll());

      expect(codes()).toContain(COMPANY);
    });
  });

  describe('the filter', () => {
    it('narrows the rows to the ones with that in their name and keeps the rows above them', async () => {
      const { element, codes, typeFilter } = await render();

      await typeFilter('permissions');

      expect(codes()).toEqual(['administration', BASIC, 'administration.basic.roles', ROLE_PERMISSIONS]);
      expect(element.querySelector('erp-filter-bar .count')?.textContent).toContain('1 filter active');
    });

    it('says when nothing has that name, and puts everything back with Clear filters', async () => {
      const { element, codes, typeFilter, press } = await render();

      await typeFilter('zzz');
      expect(element.querySelector('[role="treegrid"]')).toBeNull();
      expect(element.querySelector('.none')?.textContent).toContain('Nothing is called “zzz”.');

      const clear = [...element.querySelectorAll('button')].find((candidate) => candidate.textContent?.trim() === 'Clear filters') as HTMLElement;
      await press(clear);

      expect(element.querySelector('[role="treegrid"]')).not.toBeNull();
      expect(codes()).toContain('administration');
      expect((element.querySelector('input[type="search"]') as HTMLInputElement).value).toBe('');
    });

    it('ticks a box that is found by the filter', async () => {
      const { host, typeFilter, box, press } = await render();

      await typeFilter('permissions');
      await press(box('View on Role permissions'));

      expect(host.grants()).toEqual([grant(ROLE_PERMISSIONS, 'view')]);
    });

    it('keeps Enter in the search box for the search: a form round the matrix, which saves on Enter in a single-line field, never hears it', async () => {
      const { element, typeFilter } = await render();
      const heard = vi.fn();
      element.addEventListener('keydown', heard);
      await typeFilter('role');

      const field = element.querySelector('input[type="search"]') as HTMLInputElement;
      const enter = new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true });
      field.dispatchEvent(enter);

      expect(heard).not.toHaveBeenCalled();
      // And cancelled, which is what stops a browser from submitting the form round it, as it does on Enter in a text field.
      expect(enter.defaultPrevented).toBe(true);
      // Other keys still go where they go.
      field.dispatchEvent(new KeyboardEvent('keydown', { key: 'a', bubbles: true, cancelable: true }));
      expect(heard).toHaveBeenCalledOnce();
    });

    it('keeps the grants and the summary of the whole matrix while it shows a part', async () => {
      const { typeFilter, summary } = await render((host) => host.grants.set([grant(COMPANY, 'view'), grant(ROLE, 'edit')]));

      await typeFilter('permissions');

      expect(summary()).toBe('2 permissions granted');
    });
  });

  describe('the keyboard', () => {
    it('is one stop in the Tab order: the first row\'s name, then the cell that was last on', async () => {
      const { element, row, boxIn, host, change } = await render();
      await change(() => host.tree().expandAll());

      const stops = () => [...element.querySelectorAll('tbody [tabindex="0"]')];
      expect(stops()).toEqual([row('administration').querySelector('th')]);

      (boxIn(COMPANY, 'Edit') as HTMLElement).focus();
      await settle();
      expect(stops()).toEqual([boxIn(COMPANY, 'Edit')]);
    });

    it('moves between cells with the arrows, and stops at the edges', async () => {
      const { host, boxIn, key, change, row } = await render();
      await change(() => host.tree().expandAll());
      (boxIn(COMPANY, 'View') as HTMLElement).focus();

      await key('ArrowRight');
      expect(document.activeElement).toBe(boxIn(COMPANY, 'Create'));
      await key('ArrowDown');
      expect(document.activeElement).toBe(boxIn('administration.basic.branches', 'Create'));
      await key('ArrowLeft');
      await key('ArrowLeft');
      expect(document.activeElement).toBe(boxIn('administration.basic.branches', 'All actions'));
      await key('ArrowLeft');
      expect(document.activeElement).toBe(row('administration.basic.branches').querySelector('th'));
      // The first column is the row's name: Left closes the row it is on, and then goes to the row above it in the tree.
      await key('ArrowLeft');
      expect(row('administration.basic.branches').getAttribute('aria-expanded')).toBe('false');
      expect(document.activeElement).toBe(row('administration.basic.branches').querySelector('th'));
      await key('ArrowLeft');
      expect(document.activeElement).toBe(row(BASIC).querySelector('th'));
    });

    it('goes to the ends of a row with Home and End, and of the grid with Ctrl', async () => {
      const { host, boxIn, key, change, row } = await render();
      await change(() => host.tree().expandAll());
      (boxIn(COMPANY, 'Edit') as HTMLElement).focus();

      await key('Home');
      expect(document.activeElement).toBe(row(COMPANY).querySelector('th'));
      await key('End');
      expect(document.activeElement).toBe(row(COMPANY).lastElementChild);
      await key('Home', { ctrlKey: true });
      expect(document.activeElement).toBe(row('administration').querySelector('th'));
      await key('End', { ctrlKey: true });
      expect(document.activeElement).toBe(row('settings.organization-defaults.organization-defaults').lastElementChild);
    });

    it('goes a page of rows with Page Down and Page Up', async () => {
      const { host, boxIn, key, change, rows } = await render();
      await change(() => host.tree().expandAll());
      (boxIn(COMPANY, 'View') as HTMLElement).focus();
      const start = rows().findIndex((row) => row.dataset['code'] === COMPANY);

      await key('PageDown');
      const down = (document.activeElement as HTMLElement).closest('tr') as HTMLElement;
      expect(rows().indexOf(down)).toBe(start + 10);

      await key('PageUp');
      expect(((document.activeElement as HTMLElement).closest('tr') as HTMLElement).dataset['code']).toBe(COMPANY);
    });

    it('opens a row with Right in the first column and closes it with Left, and goes to the row above with Left on a row that is closed', async () => {
      const { row, key, codes } = await render();
      (row(COMPANIES).querySelector('th') as HTMLElement).focus();

      await key('ArrowRight');
      expect(codes()).toContain(COMPANY);
      expect(row(COMPANIES).getAttribute('aria-expanded')).toBe('true');
      expect(document.activeElement).toBe(row(COMPANIES).querySelector('th'));

      // On an open row, Right goes on to the next cell.
      await key('ArrowRight');
      expect(document.activeElement).toBe(row(COMPANIES).children[1].querySelector('input'));
      await key('ArrowLeft');
      await key('ArrowLeft');
      expect(codes()).not.toContain(COMPANY);
      expect(document.activeElement).toBe(row(COMPANIES).querySelector('th'));

      await key('ArrowLeft');
      expect(document.activeElement).toBe(row(BASIC).querySelector('th'));
      await key('ArrowLeft');
      await key('ArrowLeft');
      expect(codes()).not.toContain(BASIC.concat('.companies'));
    });

    it('opens and closes a row with Enter and Space in the first column', async () => {
      const { row, key, codes } = await render();
      (row(COMPANIES).querySelector('th') as HTMLElement).focus();

      await key('Enter');
      expect(codes()).toContain(COMPANY);
      await key(' ');
      expect(codes()).not.toContain(COMPANY);
    });

    it('ticks a box with Space, as a checkbox does', async () => {
      const { host, boxIn, change } = await render();
      await change(() => host.tree().expandAll());
      const edit = boxIn(COMPANY, 'Edit') as HTMLInputElement;
      edit.focus();

      // The browser turns a pressed Space on a checkbox into a click.
      edit.click();
      await settle();

      expect(host.grants()).toEqual([grant(COMPANY, 'edit')]);
      expect(document.activeElement).toBe(boxIn(COMPANY, 'Edit'));
    });

    it('does not take the keys that are the browser\'s', async () => {
      const { host, boxIn, change } = await render();
      await change(() => host.tree().expandAll());
      (boxIn(COMPANY, 'View') as HTMLElement).focus();
      const event = new KeyboardEvent('keydown', { key: 'ArrowRight', altKey: true, bubbles: true, cancelable: true });

      document.activeElement?.dispatchEvent(event);

      expect(event.defaultPrevented).toBe(false);
    });
  });

  describe('the effective view', () => {
    const rows: readonly EffectivePermission[] = [
      effective(COMPANY, 'view', 'role', ['Accountant']),
      effective(COMPANY, 'create', 'role', ['Accountant', 'Auditor']),
      effective(COMPANY, 'edit', 'direct-grant', [`${COMPANY}: Month end`]),
      effective(COMPANY, 'delete', 'direct-deny', [`${COMPANY}: Left the finance team`]),
      effective(COMPANY, 'restore', 'none'),
      effective(COMPANY, 'export', 'role', ['Auditor (on administration.basic)']),
      effective(ROLE, 'view', 'role', ['Accountant']),
    ];

    async function viewing(extra: (host: Host) => void = () => undefined) {
      const result = await render((host) => {
        host.mode.set('effective');
        host.rows.set(rows);
        extra(host);
      });
      await result.change(() => result.host.tree().expandAll());
      return result;
    }

    it('starts with every row open, because what it says is on the pages, and the grants start with the menus', async () => {
      const grants = await render();
      const effectiveView = await render((host) => {
        host.mode.set('effective');
        host.rows.set(rows);
      });

      expect(grants.codes()).not.toContain(COMPANY);
      expect(effectiveView.codes()).toHaveLength(25);
      expect(effectiveView.codes()).toContain(COMPANY);
    });

    it('shows a mark and a word for each action of a page, and no box to tick', async () => {
      const { cell, element } = await viewing();

      expect(element.querySelectorAll('input[type="checkbox"]')).toHaveLength(0);
      expect(cell(COMPANY, 'View').querySelector('.word')?.textContent).toBe('Allowed');
      expect(cell(COMPANY, 'Edit').querySelector('.word')?.textContent).toBe('Allowed');
      expect(cell(COMPANY, 'Delete').querySelector('.word')?.textContent).toBe('Taken away');
      expect(cell(COMPANY, 'Restore').querySelector('.word')?.textContent).toBe('Not given');
      // An action the server said nothing of is not given.
      expect(cell(COMPANY, 'Print').querySelector('.word')?.textContent).toBe('Not given');
      // Each is a drawing as well as a word, in its own shape.
      expect(cell(COMPANY, 'View').querySelector('erp-icon svg path')?.getAttribute('d')).not.toBe(cell(COMPANY, 'Delete').querySelector('erp-icon svg path')?.getAttribute('d'));
      expect(cell(COMPANY, 'View').querySelector('.mark')?.getAttribute('data-state')).toBe('role');
      expect(cell(COMPANY, 'Edit').querySelector('.mark')?.getAttribute('data-state')).toBe('direct-grant');
      expect(cell(COMPANY, 'Delete').querySelector('.mark')?.getAttribute('data-state')).toBe('direct-deny');
    });

    it('says where each answer comes from, in words, to a screen reader and to the pointer', async () => {
      const { cell } = await viewing();

      const read = (code: string, column: string) => cell(code, column).querySelector('.sr')?.textContent;
      expect(read(COMPANY, 'View')).toBe('View on Company: Allowed. From role Accountant');
      expect(read(COMPANY, 'Create')).toBe('Create on Company: Allowed. From roles Accountant · Auditor');
      expect(read(COMPANY, 'Edit')).toBe('Edit on Company: Allowed. Given directly on Company: Month end');
      expect(read(COMPANY, 'Delete')).toBe('Delete on Company: Taken away. Taken away directly on Company: Left the finance team');
      // A role that grants through a node above the page says which, by name.
      expect(read(COMPANY, 'Export')).toBe('Export on Company: Allowed. From role Auditor (on Basic)');
      expect(read(COMPANY, 'Restore')).toBe('Restore on Company: Not given. No role or rule gives it');
      expect(cell(COMPANY, 'View').querySelector('.mark')?.getAttribute('title')).toBe('From role Accountant');
      // What the server names by code is read by name.
      expect(cell(COMPANY, 'Edit').querySelector('.sr')?.textContent).not.toContain('administration.');
    });

    it('names the nodes that the server gave by their codes, in a rule and after a role, and leaves the rest as it was said', async () => {
      const { cell } = await viewing((host) =>
        host.rows.set([
          effective(COMPANY, 'edit', 'direct-grant', [COMPANIES]),
          effective(COMPANY, 'delete', 'direct-deny', ['administration.basic.companies: Left: the company']),
          effective(COMPANY, 'view', 'role', ['Accountant (on administration.basic.companies)', 'Auditor (on somewhere.else)']),
        ]),
      );

      const read = (column: string) => cell(COMPANY, column).querySelector('.sr')?.textContent;
      expect(read('Edit')).toBe('Edit on Company: Allowed. Given directly on Company');
      expect(read('Delete')).toBe('Delete on Company: Taken away. Taken away directly on Company: Left: the company');
      expect(read('View')).toBe('View on Company: Allowed. From roles Accountant (on Company) · Auditor (on somewhere.else)');
    });

    it('leaves out the All actions column, and the actions that are not on a page are empty cells', async () => {
      const { headers, cell } = await viewing();

      expect(headers()).not.toContain('All actions');
      expect(cell(ROLE_PERMISSIONS, 'Delete').textContent).toContain(DEFAULT_UI_TEXT.permissionTreeNotAvailable);
      expect(cell(ROLE_PERMISSIONS, 'Delete').querySelector('.mark')).toBeNull();
    });

    it('counts, on a page and on every row above it, how many of the permissions under it are allowed', async () => {
      const { row, summary } = await viewing();
      const count = (code: string) => (row(code).querySelector('.count [aria-hidden]') as HTMLElement).textContent;

      expect(count(COMPANY)).toBe('4 of 7');
      expect(count(ROLE)).toBe('1 of 7');
      expect(count(COMPANIES)).toBe('4 of 7');
      expect(count(BASIC)).toBe(`5 of ${(row(BASIC).querySelector('.count [aria-hidden]') as HTMLElement).textContent?.split(' of ')[1]}`);
      expect(summary()).toBe('5 permissions allowed');
    });

    it('cannot be changed: nothing in it is a box, and keys only move', async () => {
      const { key, host, cell } = await viewing();
      (cell(COMPANY, 'View') as HTMLElement).focus();

      await key('ArrowRight');

      expect(document.activeElement).toBe(cell(COMPANY, 'Create'));
      expect(host.grants()).toEqual([]);
    });

    it('is one stop in the Tab order, as the grants are, and the cells are the stops', async () => {
      const { element, cell } = await viewing();

      (cell(COMPANY, 'Edit') as HTMLElement).focus();
      await settle();

      expect([...element.querySelectorAll('tbody [tabindex="0"]')]).toEqual([cell(COMPANY, 'Edit')]);
    });

    it('has the key to its marks', async () => {
      const { element } = await viewing();

      expect([...element.querySelectorAll('.key .item')].map((item) => item.textContent?.trim())).toEqual([
        'Allowed by a role',
        'Given directly',
        'Taken away directly',
        'Not given',
      ]);
    });
  });

  describe('its states', () => {
    it('says it is loading once, with placeholders and no grid', async () => {
      const { element } = await render((host) => host.loading.set(true));

      expect(element.querySelector('[role="treegrid"]')).toBeNull();
      expect(element.querySelector('[aria-busy="true"]')?.textContent).toContain(DEFAULT_UI_TEXT.loading);
      expect(element.querySelectorAll('erp-skeleton').length).toBeGreaterThan(0);
    });

    it('says there is nothing to show when the catalog is empty', async () => {
      const { element } = await render((host) => host.catalog.set({ actions: [], nodes: [] }));

      expect(element.querySelector('[role="treegrid"]')).toBeNull();
      expect(element.textContent).toContain(DEFAULT_UI_TEXT.permissionTreeEmpty);
    });
  });

  describe('accessibility', () => {
    it('has nothing an accessibility check can fault: editing, with a grant, a covered box and every row open', async () => {
      const { host, element, change } = await render((setup) => setup.grants.set([grant(BASIC, 'view'), grant(ROLE, 'edit')]));
      await change(() => host.tree().expandAll());

      await expectNoAxeViolations(element);
    });

    it('has nothing an accessibility check can fault: reading only', async () => {
      const { host, element, change } = await render((setup) => {
        setup.grants.set([grant(BASIC, 'view'), grant(COMPANY, 'all')]);
        setup.readonly.set(true);
      });
      await change(() => host.tree().expandAll());

      await expectNoAxeViolations(element);
    });

    it('has nothing an accessibility check can fault: the effective view', async () => {
      const { host, element, change } = await render((setup) => {
        setup.mode.set('effective');
        setup.rows.set([effective(COMPANY, 'view', 'role', ['Accountant']), effective(COMPANY, 'delete', 'direct-deny', ['Left']), effective(COMPANY, 'edit', 'direct-grant', ['Month end'])]);
      });
      await change(() => host.tree().expandAll());

      await expectNoAxeViolations(element);
    });

    it('has nothing an accessibility check can fault: filtered, with nothing found, loading and empty', async () => {
      const { element, host, change, typeFilter } = await render();

      await typeFilter('role');
      await expectNoAxeViolations(element);

      await typeFilter('zzz');
      await expectNoAxeViolations(element);

      await change(() => host.loading.set(true));
      await expectNoAxeViolations(element);

      await change(() => {
        host.loading.set(false);
        host.catalog.set({ actions: [], nodes: [] });
      });
      await expectNoAxeViolations(element);
    });
  });
});
