import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { Icon } from '../../components/icon/icon';
import { StatusBadge } from '../../display/status-badge/status-badge';
import type { SortState } from '../sort';
import { DataCell, DataColumn, DataFooterCell } from './column';
import { DataTable, type RowTone } from './data-table';

interface Company {
  readonly id: number;
  readonly code: string;
  readonly name: string;
  readonly branches: number;
  readonly active: boolean;
  readonly deleted?: boolean;
}

const COMPANIES: readonly Company[] = [
  { id: 1, code: 'ACME', name: 'Acme Ltd', branches: 4, active: true },
  { id: 2, code: 'GLX', name: 'Globex', branches: 12, active: false },
  { id: 3, code: 'INI', name: 'Initech', branches: 1, active: true, deleted: true },
];

@Component({
  imports: [DataTable, DataColumn, DataCell, StatusBadge],
  template: `
    <erp-data-table
      label="Companies"
      [rows]="rows()"
      [rowKey]="byId"
      [loading]="loading()"
      [error]="error()"
      [(sort)]="sort"
      [emptyTitle]="emptyTitle()"
      [emptyDescription]="emptyDescription()"
      [skeletonRows]="skeletonRows()"
      [rowTone]="tone"
      (retry)="retries = retries + 1"
    >
      <erp-column id="code" header="Code" sortable primary>
        <ng-template erpCell let-row let-position="index">{{ row.code }}<span class="position">{{ position }}</span></ng-template>
      </erp-column>
      <erp-column id="name" header="Name" sortable sortKey="companyName"><ng-template erpCell let-row>{{ row.name }}</ng-template></erp-column>
      <erp-column id="branches" header="Branches" align="end" hideBelow="md"><ng-template erpCell let-row>{{ row.branches }}</ng-template></erp-column>
      <erp-column id="status" header="Status">
        <ng-template erpCell let-row><erp-status-badge [tone]="row.active ? 'success' : 'neutral'" [label]="row.active ? 'Active' : 'Inactive'" /></ng-template>
      </erp-column>
      <erp-column id="actions" header="Actions" headerHidden width="fit" align="center">
        <ng-template erpCell let-row><button type="button" class="act">Edit {{ row.name }}</button></ng-template>
      </erp-column>
      <ng-container erpTableEmpty><button type="button" class="add">Add company</button></ng-container>
    </erp-data-table>
  `,
})
class Host {
  readonly rows = signal<readonly Company[] | null | undefined>(COMPANIES);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  readonly sort = signal<SortState | null>(null);
  readonly emptyTitle = signal<string | undefined>(undefined);
  readonly emptyDescription = signal<string | undefined>(undefined);
  readonly skeletonRows = signal<number | string>(4);
  retries = 0;
  readonly byId = (row: Company) => row.id;
  readonly tone = (row: Company): RowTone | null => (row.deleted ? 'removed' : row.active ? null : 'muted');
}

@Component({
  imports: [DataTable],
  template: `<erp-data-table label="Nothing" [rows]="[]" [rowKey]="key" />`,
})
class NoColumns {
  readonly key = (row: unknown) => String(row);
}

@Component({
  imports: [DataTable, DataColumn, DataCell],
  template: `
    <erp-data-table label="Two primaries" [rows]="rows" [rowKey]="key">
      <erp-column id="a" header="A" primary><ng-template erpCell let-row>{{ row }}</ng-template></erp-column>
      <erp-column id="b" header="B" primary><ng-template erpCell let-row>{{ row }}</ng-template></erp-column>
      <erp-column id="c" header="C"></erp-column>
    </erp-data-table>
  `,
})
class OddColumns {
  readonly rows = ['x', 'y'];
  readonly key = (row: string) => row;
}

/** Many columns, as many as there are suppliers: the first stays in place, and two rows under the table sum it up. */
@Component({
  imports: [DataTable, DataColumn, DataCell, DataFooterCell],
  template: `
    <erp-data-table label="Prices" [rows]="rows()" [rowKey]="key" [footerRows]="sums()" [loading]="loading()" [cellsFrom]="cellsFrom()">
      <erp-column id="item" header="Item" primary sticky>
        <ng-template erpCell let-row>{{ row }}</ng-template>
        <ng-template erpFooterCell let-row let-position="index">{{ row.label }}<span class="position">{{ position }}</span></ng-template>
      </erp-column>
      @for (supplier of suppliers(); track supplier.code) {
        <erp-column [id]="supplier.code" [header]="supplier.code" [note]="supplier.name" hideBelow="sm" align="end">
          <ng-template erpCell let-row><button type="button">{{ supplier.code }} for {{ row }}</button></ng-template>
          <ng-template erpFooterCell let-row>{{ row.of[supplier.code] }}</ng-template>
        </erp-column>
      }
      <erp-column id="reason" header="Reason"><ng-template erpCell>none</ng-template></erp-column>
    </erp-data-table>
  `,
})
class Prices {
  readonly rows = signal<readonly string[]>(['gasket', 'valve']);
  readonly loading = signal(false);
  readonly cellsFrom = signal<'middle' | 'top'>('middle');
  readonly suppliers = signal<readonly { readonly code: string; readonly name?: string }[]>([{ code: 'S-1', name: 'First Supplies' }, { code: 'S-2' }]);
  readonly sums = signal<readonly unknown[]>([
    { label: 'Items priced', of: { 'S-1': '2 of 2', 'S-2': '1 of 2' } },
    { label: 'Total', of: { 'S-1': '30.00', 'S-2': '12.00' } },
  ]);
  readonly key = (row: string) => row;
}

/** jsdom has no layout and no ResizeObserver: these give the box a size, and the page the observer, to find out what the table does with them. */
class FakeObserver {
  static instances: FakeObserver[] = [];
  observed: Element[] = [];
  disconnected = false;
  constructor(readonly callback: () => void) {
    FakeObserver.instances.push(this);
  }
  observe(element: Element) {
    this.observed.push(element);
  }
  disconnect() {
    this.disconnected = true;
  }
}

describe('DataTable', () => {
  afterEach(() => vi.unstubAllGlobals());

  /** Lets what was just done be drawn. */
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
    return { fixture, host: fixture.componentInstance, element };
  }

  const one = <E extends HTMLElement = HTMLElement>(selector: string) => document.querySelector<E>(`erp-data-table ${selector}`);
  const all = <E extends HTMLElement = HTMLElement>(selector: string) => [...document.querySelectorAll<E>(`erp-data-table ${selector}`)];
  const text = (element: Element | null | undefined) => element?.textContent?.replace(/\s+/g, ' ').trim();
  const headers = () => all('thead th');
  const header = (name: string) => headers().find((found) => text(found.querySelector('.label')) === name) as HTMLElement;
  const bodyRows = () => all('tbody tr');
  const cellsOf = (row: number) => [...bodyRows()[row].children] as HTMLElement[];
  const sortButton = (name: string) => header(name).querySelector('button') as HTMLButtonElement;
  const status = () => text(one('.status'));

  describe('the table', () => {
    it('is a table named by its label, with a header row of column headers and a row for each row of data', async () => {
      await render();

      expect(one('table')?.getAttribute('aria-label')).toBe('Companies');
      expect(headers().map((found) => found.getAttribute('scope'))).toEqual(['col', 'col', 'col', 'col', 'col']);
      expect(headers().map((found) => text(found))).toEqual(['Code', 'Name', 'Branches', 'Status', 'Actions']);
      expect(bodyRows()).toHaveLength(3);
    });

    it('draws each cell from the template of its column, with the row, and its place', async () => {
      await render();

      expect(text(cellsOf(0)[0])).toBe('ACME0');
      expect(text(cellsOf(1)[1])).toBe('Globex');
      expect(text(cellsOf(2)[2])).toBe('1');
      expect(text(cellsOf(0)[3])).toBe('Active');
      expect(text(cellsOf(1)[3])).toBe('Inactive');
      expect(text(cellsOf(2)[0])).toBe('INI2');
    });

    it('makes the cells of the primary column the headers of their rows, and no other', async () => {
      await render();

      for (let row = 0; row < 3; row++) {
        const cells = cellsOf(row);
        expect(cells.map((cell) => cell.tagName)).toEqual(['TH', 'TD', 'TD', 'TD', 'TD']);
        expect(cells[0].getAttribute('scope')).toBe('row');
      }
    });

    it('follows its rows', async () => {
      const { fixture, host } = await render();

      host.rows.set([{ id: 9, code: 'NEW', name: 'Newco', branches: 0, active: true }, ...COMPANIES]);
      fixture.detectChanges();

      expect(bodyRows()).toHaveLength(4);
      expect(text(cellsOf(0)[0])).toBe('NEW0');
    });

    it('keeps a row as itself when the rows change order, because the key says which is which', async () => {
      const { fixture, host } = await render();
      const before = bodyRows();

      host.rows.set([...COMPANIES].reverse());
      fixture.detectChanges();

      // The same elements, moved: not new ones that look the same (which is what the focus inside a row would lose itself in).
      const after = bodyRows();
      expect(after).toHaveLength(3);
      expect(after[0]).toBe(before[2]);
      expect(after[1]).toBe(before[1]);
      expect(after[2]).toBe(before[0]);
    });

    it('puts a column that gives way, one that is aligned, and one that is narrow, where the stylesheet can find them', async () => {
      await render();

      expect(header('Branches').dataset['hideBelow']).toBe('md');
      expect(cellsOf(0)[2].dataset['hideBelow']).toBe('md');
      expect(header('Branches').dataset['align']).toBe('end');
      expect(cellsOf(0)[2].dataset['align']).toBe('end');
      expect(header('Name').dataset['hideBelow']).toBeUndefined();
      expect(headers()[4].dataset['width']).toBe('fit');
      expect(cellsOf(0)[4].dataset['width']).toBe('fit');
      expect(header('Code').dataset['width']).toBe('auto');
    });

    it('keeps the header of a column that has none on screen for a screen reader, and takes it off the screen', async () => {
      await render();

      const label = headers()[4].querySelector('.label') as HTMLElement;
      expect(label.textContent).toBe('Actions');
      expect(label.classList.contains('hidden')).toBe(true);
      expect(header('Name').classList.contains('hidden')).toBe(false);
    });

    it('sets a row apart by its tone, and says nothing for a row that has none', async () => {
      await render();

      expect(bodyRows().map((row) => row.getAttribute('data-tone'))).toEqual([null, 'muted', 'removed']);
    });

    it('takes a tone from a function it is given, row by row', async () => {
      const { fixture, host } = await render();

      host.rows.set([{ ...COMPANIES[0], deleted: true }]);
      fixture.detectChanges();

      expect(bodyRows()[0].getAttribute('data-tone')).toBe('removed');
    });
  });

  describe('sorting', () => {
    it('marks no header as sorted while the table is not', async () => {
      await render();

      expect(headers().some((found) => found.hasAttribute('aria-sort'))).toBe(false);
    });

    it('marks the sorted header, and only that, with the direction', async () => {
      const { fixture, host } = await render();

      host.sort.set({ by: 'code', direction: 'asc' });
      fixture.detectChanges();
      expect(headers().map((found) => found.getAttribute('aria-sort'))).toEqual(['ascending', null, null, null, null]);

      host.sort.set({ by: 'code', direction: 'desc' });
      fixture.detectChanges();
      expect(header('Code').getAttribute('aria-sort')).toBe('descending');
    });

    it('finds the sorted column by the key it sorts by, which is its id unless it says otherwise', async () => {
      const { fixture, host } = await render();

      host.sort.set({ by: 'name', direction: 'asc' });
      fixture.detectChanges();
      expect(headers().some((found) => found.hasAttribute('aria-sort'))).toBe(false);

      host.sort.set({ by: 'companyName', direction: 'asc' });
      fixture.detectChanges();
      expect(header('Name').getAttribute('aria-sort')).toBe('ascending');
    });

    it('makes a button of the header of a sortable column, and of no other', async () => {
      await render();

      expect(header('Code').querySelector('button')).not.toBeNull();
      expect(header('Name').querySelector('button')).not.toBeNull();
      expect(header('Branches').querySelector('button')).toBeNull();
      expect(header('Status').querySelector('button')).toBeNull();
      expect(sortButton('Code').type).toBe('button');
    });

    it('has a sign of the sort that is not colour: up, down, or both for a column that can be sorted', async () => {
      const { fixture, host } = await render();
      const icon = (name: string) => fixture.debugElement.queryAll(By.directive(Icon)).find((found) => (found.nativeElement as HTMLElement).classList.contains('sort-icon') && header(name).contains(found.nativeElement))?.componentInstance as Icon;

      expect(icon('Code').name()).toBe('chevrons-up-down');
      expect(icon('Name').name()).toBe('chevrons-up-down');

      host.sort.set({ by: 'code', direction: 'asc' });
      fixture.detectChanges();
      expect(icon('Code').name()).toBe('chevron-up');
      expect(icon('Name').name()).toBe('chevrons-up-down');

      host.sort.set({ by: 'code', direction: 'desc' });
      fixture.detectChanges();
      expect(icon('Code').name()).toBe('chevron-down');
    });

    it('asks for ascending on a column that is not the sorted one, and says so through the two-way binding', async () => {
      const { fixture, host } = await render();

      sortButton('Code').click();
      fixture.detectChanges();

      expect(host.sort()).toEqual({ by: 'code', direction: 'asc' });
      expect(header('Code').getAttribute('aria-sort')).toBe('ascending');
    });

    it('asks for the other direction on the sorted column, and goes round', async () => {
      const { fixture, host } = await render();
      host.sort.set({ by: 'code', direction: 'asc' });
      fixture.detectChanges();

      sortButton('Code').click();
      expect(host.sort()).toEqual({ by: 'code', direction: 'desc' });
      fixture.detectChanges();

      sortButton('Code').click();
      expect(host.sort()).toEqual({ by: 'code', direction: 'asc' });
    });

    it('asks for ascending, by the key the server knows, when another column is chosen', async () => {
      const { fixture, host } = await render();
      host.sort.set({ by: 'code', direction: 'desc' });
      fixture.detectChanges();

      sortButton('Name').click();

      expect(host.sort()).toEqual({ by: 'companyName', direction: 'asc' });
    });

    it('does not sort the rows: that is for whoever has them', async () => {
      const { fixture } = await render();

      sortButton('Name').click();
      fixture.detectChanges();

      expect(bodyRows().map((row) => text(row.children[0]))).toEqual(['ACME0', 'GLX1', 'INI2']);
    });

    it('says what it did, politely, and stops saying it when the list loads again', async () => {
      const { fixture, host } = await render();
      const region = one('.status') as HTMLElement;
      expect(region.getAttribute('role')).toBe('status');
      expect(status()).toBe('');

      sortButton('Code').click();
      fixture.detectChanges();
      expect(status()).toBe('Sorted by Code, ascending');

      sortButton('Code').click();
      fixture.detectChanges();
      expect(status()).toBe('Sorted by Code, descending');

      host.loading.set(true);
      fixture.detectChanges();
      expect(status()).toBe('Loading');

      host.loading.set(false);
      fixture.detectChanges();
      expect(status()).toBe('');
    });

    it('sorts from the keyboard: the header is a button, so Enter and Space press it', async () => {
      await render();

      expect(sortButton('Code').tagName).toBe('BUTTON');
      expect(sortButton('Code').tabIndex).toBe(0);
    });
  });

  describe('loading', () => {
    it('shows placeholder rows when there are no rows yet: as many as it is told, under the header, hidden from a screen reader', async () => {
      const { fixture, host } = await render();
      host.rows.set([]);
      host.loading.set(true);
      fixture.detectChanges();

      expect(headers()).toHaveLength(5);
      expect(one('tbody')?.getAttribute('aria-hidden')).toBe('true');
      expect(bodyRows()).toHaveLength(4);
      expect(all('tbody erp-skeleton')).toHaveLength(4 * 5);
      expect(all('tbody td')).toHaveLength(4 * 4);
      expect(all('tbody th')).toHaveLength(4);
      expect(one('table')?.getAttribute('aria-busy')).toBe('true');
      expect(one('.empty')).toBeNull();
    });

    it('takes the number of placeholder rows as text, and a number that makes no sense for the usual', async () => {
      const { fixture, host } = await render();
      host.rows.set([]);
      host.loading.set(true);
      host.skeletonRows.set('10');
      fixture.detectChanges();
      expect(bodyRows()).toHaveLength(10);

      host.skeletonRows.set('many');
      fixture.detectChanges();
      expect(bodyRows()).toHaveLength(6);
    });

    it('says it is loading, once, in words', async () => {
      const { fixture, host } = await render();

      host.rows.set([]);
      host.loading.set(true);
      fixture.detectChanges();

      expect(status()).toBe('Loading');
    });

    it('keeps the rows it has, quieter and busy, with a line along its top, when it loads again', async () => {
      const { fixture, host } = await render();
      expect(one('.progress')).toBeNull();

      host.loading.set(true);
      fixture.detectChanges();

      expect(bodyRows()).toHaveLength(3);
      expect(text(cellsOf(0)[0])).toBe('ACME0');
      expect(one('tbody')?.hasAttribute('data-reloading')).toBe(true);
      expect(one('tbody')?.hasAttribute('aria-hidden')).toBe(false);
      expect(one('table')?.getAttribute('aria-busy')).toBe('true');
      expect(all('erp-skeleton')).toHaveLength(0);
      // The line is for the eye: the table says it is busy in words and in aria-busy.
      expect(one('.progress')?.getAttribute('aria-hidden')).toBe('true');
    });

    it('has no line along its top while it shows placeholders: they say it already', async () => {
      const { fixture, host } = await render();

      host.rows.set([]);
      host.loading.set(true);
      fixture.detectChanges();

      expect(one('.progress')).toBeNull();
    });

    it('is plain again when it has loaded', async () => {
      const { fixture, host } = await render();
      host.loading.set(true);
      fixture.detectChanges();

      host.loading.set(false);
      fixture.detectChanges();

      expect(one('tbody')?.hasAttribute('data-reloading')).toBe(false);
      expect(one('table')?.hasAttribute('aria-busy')).toBe(false);
      expect(one('.progress')).toBeNull();
    });
  });

  describe('when the rows could not be had', () => {
    it('says so in an alert, with the reason, and a way to try again', async () => {
      const { fixture, host } = await render();
      host.rows.set([]);
      host.error.set('The server did not answer.');
      fixture.detectChanges();

      const alert = one('erp-alert') as HTMLElement;
      expect(alert.getAttribute('data-tone') ?? alert.querySelector('.alert')?.getAttribute('data-tone')).toBe('danger');
      expect(text(alert)).toContain('This list could not be loaded');
      expect(text(alert)).toContain('The server did not answer.');
      expect(text(alert.querySelector('button'))).toBe('Retry');
      expect(one('table')).toBeNull();
      expect(one('.empty')).toBeNull();
    });

    it('is announced, because it is an alert', async () => {
      const { fixture, host } = await render();
      host.error.set('Offline.');
      fixture.detectChanges();

      expect(one('erp-alert .alert')?.getAttribute('role')).toBe('alert');
    });

    it('asks the screen to load again when Retry is pressed, and keeps the keyboard with the table', async () => {
      const { fixture, host } = await render();
      host.rows.set([]);
      host.error.set('The server did not answer.');
      fixture.detectChanges();
      const retry = one('erp-alert button') as HTMLButtonElement;
      retry.focus();

      retry.click();

      expect(host.retries).toBe(1);
      expect(document.activeElement).toBe(one('.scroll'));
    });

    it('goes when the error does', async () => {
      const { fixture, host } = await render();
      host.error.set('Offline.');
      fixture.detectChanges();

      host.error.set(null);
      fixture.detectChanges();

      expect(one('erp-alert')).toBeNull();
    });

    it('shows the rows it has beside the message, if the screen has kept them', async () => {
      const { fixture, host } = await render();

      host.error.set('Offline.');
      fixture.detectChanges();

      expect(one('erp-alert')).not.toBeNull();
      expect(bodyRows()).toHaveLength(3);
    });
  });

  describe('when there are no rows', () => {
    async function empty() {
      const rendered = await render();
      rendered.host.rows.set([]);
      rendered.fixture.detectChanges();
      return rendered;
    }

    it('says so, in words the screen can choose, with the way out the screen gives', async () => {
      const { fixture, host } = await empty();
      expect(text(one('erp-empty-state .heading'))).toBe('Nothing to show');

      host.emptyTitle.set('No companies yet');
      host.emptyDescription.set('Add the first one to start.');
      fixture.detectChanges();

      expect(text(one('erp-empty-state .heading'))).toBe('No companies yet');
      expect(text(one('erp-empty-state .description'))).toBe('Add the first one to start.');
      expect(text(one('erp-empty-state .actions .add'))).toBe('Add company');
      expect(one('table')).toBeNull();
    });

    it('takes rows that have not come yet (null, undefined) for no rows', async () => {
      const { fixture, host } = await empty();

      host.rows.set(undefined);
      fixture.detectChanges();
      expect(text(one('erp-empty-state .heading'))).toBe('Nothing to show');

      host.loading.set(true);
      fixture.detectChanges();
      expect(bodyRows()).toHaveLength(4);

      host.loading.set(false);
      host.rows.set(null);
      fixture.detectChanges();
      expect(one('erp-empty-state')).not.toBeNull();
    });

    it('does not say so while it is loading, or when something is wrong', async () => {
      const { fixture, host } = await empty();

      host.loading.set(true);
      fixture.detectChanges();
      expect(one('erp-empty-state')).toBeNull();

      host.loading.set(false);
      host.error.set('Offline.');
      fixture.detectChanges();
      expect(one('erp-empty-state')).toBeNull();
    });
  });

  describe('a table that is wider or taller than its box', () => {
    beforeEach(() => {
      FakeObserver.instances = [];
      vi.stubGlobal('ResizeObserver', FakeObserver);
    });

    const size = (box: HTMLElement, metrics: { scrollWidth: number; clientWidth: number; scrollHeight: number; clientHeight: number }) => {
      for (const name of Object.keys(metrics) as (keyof typeof metrics)[]) {
        Object.defineProperty(box, name, { configurable: true, get: () => metrics[name] });
      }
    };
    const observer = () => FakeObserver.instances.at(-1) as FakeObserver;

    it('is not a stop in the Tab order, or a region, while everything fits', async () => {
      await render();
      size(one('.scroll') as HTMLElement, { scrollWidth: 600, clientWidth: 600, scrollHeight: 300, clientHeight: 300 });

      observer().callback();
      await settle();

      expect(one('.scroll')?.hasAttribute('role')).toBe(false);
      expect(one('.scroll')?.getAttribute('tabindex')).toBe('-1');
      expect(one('.scroll')?.hasAttribute('aria-label')).toBe(false);
    });

    it('is a named region the keyboard can reach as soon as it is wider than its box', async () => {
      await render();
      size(one('.scroll') as HTMLElement, { scrollWidth: 900, clientWidth: 600, scrollHeight: 300, clientHeight: 300 });

      observer().callback();
      await settle();

      expect(one('.scroll')?.getAttribute('role')).toBe('region');
      expect(one('.scroll')?.getAttribute('aria-label')).toBe('Companies');
      expect(one('.scroll')?.getAttribute('tabindex')).toBe('0');
    });

    it('is the same when it is taller than its box, which is what keeps the header in view', async () => {
      await render();
      size(one('.scroll') as HTMLElement, { scrollWidth: 600, clientWidth: 600, scrollHeight: 900, clientHeight: 400 });

      observer().callback();
      await settle();

      expect(one('.scroll')?.getAttribute('tabindex')).toBe('0');
    });

    it('is not fooled by a pixel of rounding', async () => {
      await render();
      size(one('.scroll') as HTMLElement, { scrollWidth: 601, clientWidth: 600, scrollHeight: 300, clientHeight: 300 });

      observer().callback();
      await settle();

      expect(one('.scroll')?.hasAttribute('role')).toBe(false);
    });

    it('goes back to being plain when it fits again', async () => {
      await render();
      const box = one('.scroll') as HTMLElement;
      size(box, { scrollWidth: 900, clientWidth: 600, scrollHeight: 300, clientHeight: 300 });
      observer().callback();
      await settle();
      expect(box.getAttribute('role')).toBe('region');

      size(box, { scrollWidth: 600, clientWidth: 600, scrollHeight: 300, clientHeight: 300 });
      observer().callback();
      await settle();

      expect(box.hasAttribute('role')).toBe(false);
    });

    it('watches the box and the table, and stops when the table goes', async () => {
      const { fixture } = await render();

      expect(observer().observed).toContain(one('.scroll'));
      expect(observer().observed).toContain(one('table'));

      fixture.destroy();
      expect(FakeObserver.instances.every((found) => found.disconnected)).toBe(true);
    });

    it('works where there is no ResizeObserver at all', async () => {
      vi.stubGlobal('ResizeObserver', undefined);

      await render();

      expect(one('table')).not.toBeNull();
      expect(one('.scroll')?.hasAttribute('role')).toBe(false);
    });
  });

  describe('a table with many columns, and rows that sum it up', () => {
    async function prices() {
      const fixture = TestBed.createComponent(Prices);
      fixture.detectChanges();
      await settle();
      return { fixture, host: fixture.componentInstance, element: fixture.nativeElement as HTMLElement };
    }
    const footer = () => all('tfoot tr').map((row) => [...row.children].map((cell) => `${cell.tagName} ${text(cell)}`.trim()));

    it('draws the rows under the table with the templates of the columns, named by the column that names every row', async () => {
      await prices();

      expect(footer()).toEqual([
        ['TH Items priced0', 'TD 2 of 2', 'TD 1 of 2', 'TD'],
        ['TH Total1', 'TD 30.00', 'TD 12.00', 'TD'],
      ]);
      expect(all('tfoot th').map((cell) => cell.getAttribute('scope'))).toEqual(['row', 'row']);
      expect(all('tfoot td').map((cell) => cell.dataset['align'])).toEqual(['end', 'end', 'start', 'end', 'end', 'start']);
      expect(all('tfoot td')[0].dataset['hideBelow']).toBe('sm');
    });

    it('has none without them, while it shows placeholders, or when it has no rows', async () => {
      const { fixture, host } = await prices();

      host.sums.set([]);
      fixture.detectChanges();
      expect(one('tfoot')).toBeNull();

      host.sums.set([{ label: 'Total', of: {} }]);
      host.rows.set([]);
      fixture.detectChanges();
      expect(one('tfoot')).toBeNull();

      host.loading.set(true);
      fixture.detectChanges();
      expect(all('tbody[aria-hidden="true"] tr').length).toBeGreaterThan(0);
      expect(one('tfoot')).toBeNull();
    });

    it('keeps a column in place in the header, in every row and under the table, and no other', async () => {
      await prices();

      const sticky = all('[data-sticky]').map((cell) => text(cell));
      expect(sticky).toEqual(['Item', 'gasket', 'valve', 'Items priced0', 'Total1']);
    });

    it('has the note of a column in its header, apart from the header itself', async () => {
      await prices();

      expect(headers().map((found) => text(found))).toEqual(['Item', 'S-1 First Supplies', 'S-2', 'Reason']);
      expect(header('S-1').querySelector('.head-note')?.textContent).toBe('First Supplies');
      expect(header('S-2').querySelector('.head-note')).toBeNull();
    });

    it('starts the cells of a row on one line where they are of several lines, and else has each in the middle of its row', async () => {
      const { fixture, host } = await prices();
      const from = () => one('tbody')?.getAttribute('data-cells-from');
      expect(from()).toBeNull();

      host.cellsFrom.set('top');
      fixture.detectChanges();
      expect(from()).toBe('top');
    });

    it('keeps the cells it has, and the keyboard in them, when the columns are made again from new data', async () => {
      const { fixture, host } = await prices();
      const button = cellsOf(1)[2].querySelector('button') as HTMLButtonElement;
      button.focus();

      host.suppliers.set([{ code: 'S-0' }, { code: 'S-1', name: 'First Supplies' }, { code: 'S-2' }]);
      fixture.detectChanges();
      await settle();

      expect(headers().map((found) => text(found))).toEqual(['Item', 'S-0', 'S-1 First Supplies', 'S-2', 'Reason']);
      expect(document.activeElement).toBe(button);
      expect(cellsOf(1)[3].contains(button)).toBe(true);
    });

    it('scrolls whatever gets the keyboard clear of what stays in place', async () => {
      FakeObserver.instances = [];
      vi.stubGlobal('ResizeObserver', FakeObserver);
      await prices();
      const box = one('.scroll') as HTMLElement;
      expect(box.getAttribute('style')).toBeNull();
      const size = (selector: string, name: 'offsetHeight' | 'offsetWidth', value: number) =>
        Object.defineProperty(one(selector) as HTMLElement, name, { configurable: true, get: () => value });
      size('thead', 'offsetHeight', 40);
      size('thead [data-sticky]', 'offsetWidth', 180);
      size('tfoot', 'offsetHeight', 72);

      const observer = FakeObserver.instances.at(-1) as FakeObserver;
      const covered = () => ['block-start', 'inline-start', 'block-end'].map((side) => box.style.getPropertyValue(`scroll-padding-${side}`));
      (one('tfoot') as HTMLElement).style.position = 'sticky';
      observer.callback();
      await settle();
      expect(covered()).toEqual(['40px', '180px', '72px']);

      // On a low window the rows that sum up scroll with the rest, and cover nothing.
      (one('tfoot') as HTMLElement).style.position = 'static';
      observer.callback();
      await settle();
      expect(covered()).toEqual(['40px', '180px', '']);
    });

    it('has no violations', async () => {
      const { element } = await prices();

      await expectNoAxeViolations(element);
    });
  });

  describe('what it tells the developer', () => {
    it('says when it has no columns, when two are primary, and when a column has no cells', async () => {
      const warn = vi.spyOn(console, 'warn').mockImplementation(() => undefined);

      const none = TestBed.createComponent(NoColumns);
      none.detectChanges();
      const odd = TestBed.createComponent(OddColumns);
      odd.detectChanges();

      const said = warn.mock.calls.map((call) => String(call[0]));
      expect(said.some((message) => message.includes('"Nothing" has no erp-column'))).toBe(true);
      expect(said.some((message) => message.includes('"Two primaries" has more than one primary column'))).toBe(true);
      expect(said.some((message) => message.includes('erp-column "c" of "Two primaries" has no <ng-template erpCell>'))).toBe(true);
      warn.mockRestore();
    });

    it('draws only the first of two primary columns as the header of the row', async () => {
      vi.spyOn(console, 'warn').mockImplementation(() => undefined);
      const fixture = TestBed.createComponent(OddColumns);
      fixture.detectChanges();

      const cells = [...(fixture.nativeElement as HTMLElement).querySelectorAll('tbody tr:first-child > *')].map((cell) => cell.tagName);
      expect(cells).toEqual(['TH', 'TD', 'TD']);
    });
  });

  describe('accessibility', () => {
    it('has no violations: plain, sorted, loading, reloading, with an error, and empty', async () => {
      const { fixture, host, element } = await render();
      await expectNoAxeViolations(element);

      host.sort.set({ by: 'code', direction: 'desc' });
      fixture.detectChanges();
      await expectNoAxeViolations(element);

      host.loading.set(true);
      fixture.detectChanges();
      await expectNoAxeViolations(element);

      host.rows.set([]);
      fixture.detectChanges();
      await expectNoAxeViolations(element);

      host.loading.set(false);
      host.error.set('The server did not answer.');
      fixture.detectChanges();
      await expectNoAxeViolations(element);

      host.error.set(null);
      fixture.detectChanges();
      await expectNoAxeViolations(element);
    });

    it('has no violations when the box is a region the keyboard can reach', async () => {
      FakeObserver.instances = [];
      vi.stubGlobal('ResizeObserver', FakeObserver);
      const { element } = await render();
      const box = one('.scroll') as HTMLElement;
      for (const [name, value] of Object.entries({ scrollWidth: 900, clientWidth: 600, scrollHeight: 300, clientHeight: 300 })) {
        Object.defineProperty(box, name, { configurable: true, get: () => value });
      }
      FakeObserver.instances.at(-1)?.callback();
      await settle();

      expect(box.getAttribute('role')).toBe('region');
      await expectNoAxeViolations(element);
    });
  });
});
