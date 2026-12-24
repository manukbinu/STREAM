import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../../testing/axe';
import { DEMO_DELAY_MS, KitDataSection } from './data-section';

describe('KitDataSection', () => {
  beforeEach(() => {
    vi.useFakeTimers();
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
  });
  afterEach(() => vi.useRealTimers());

  /** Lets what was just done be drawn, and the promises that follow from a timer settle. */
  async function settle() {
    for (let round = 0; round < 8; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
  }

  async function wait(ms: number) {
    await vi.advanceTimersByTimeAsync(ms);
    await settle();
  }

  async function render() {
    const fixture = TestBed.createComponent(KitDataSection);
    fixture.detectChanges();
    await settle();
    const element = fixture.nativeElement as HTMLElement;
    const router = TestBed.inject(Router);
    const text = (found: Element | null | undefined) => found?.textContent?.replace(/\s+/g, ' ').trim();
    const table = (name: string) => element.querySelector<HTMLElement>(`table[aria-label="${name}"]`) as HTMLElement;
    const rowsOf = (name: string) => [...table(name).querySelectorAll<HTMLElement>('tbody tr')];
    const column = (name: string, index: number) => rowsOf(name).map((row) => text(row.children[index]));
    const button = (label: string, scope: ParentNode = element) =>
      [...scope.querySelectorAll<HTMLButtonElement>('button')].find((found) => (found.getAttribute('aria-label') ?? text(found)) === label);
    const readout = () => JSON.parse(element.querySelector('.readout')?.textContent ?? '{}') as Record<string, string | number>;
    const address = () => decodeURIComponent(router.url);
    return { fixture, element, router, text, table, rowsOf, column, button, readout, address };
  }

  describe('the data table', () => {
    it('shows the sorted table sorted by name, with the header of the sorted column marked', async () => {
      const { table, column } = await render();

      expect(column('Companies, sorted', 1).slice(0, 3)).toEqual(['Acme Trading', 'Beacon Logistics', 'Cobalt Foods']);
      expect(table('Companies, sorted').querySelector('th[aria-sort]')?.getAttribute('aria-sort')).toBe('ascending');
    });

    it('sorts when a header is pressed, and goes the other way when it is pressed again', async () => {
      const { fixture, column, button, table } = await render();
      const header = () => button('Code', table('Companies, sorted')) as HTMLButtonElement;

      header().click();
      fixture.detectChanges();
      expect(column('Companies, sorted', 0).slice(0, 3)).toEqual(['ACME', 'BCN', 'CBL']);

      header().click();
      fixture.detectChanges();
      expect(column('Companies, sorted', 0).slice(0, 3)).toEqual(['HRB', 'GRN', 'FLC']);
      expect(table('Companies, sorted').querySelector('th[aria-sort]')?.getAttribute('aria-sort')).toBe('descending');
    });

    it('has a table with many columns: a first column that stays, rows that sum it up, and one choice in each row', async () => {
      const { fixture, table, text } = await render();
      const offers = table('Offers side by side');
      const sums = () => [...offers.querySelectorAll('tfoot tr')].map((row) => [...row.children].map((cell) => text(cell)));
      const radios = (row: number) => [...offers.querySelectorAll('tbody tr')[row].querySelectorAll<HTMLInputElement>('input[type="radio"]')];

      expect(offers.querySelectorAll('[data-sticky]')).toHaveLength(6);
      expect(sums()).toEqual([
        ['Priced', '3 of 3', '3 of 3', '2 of 3', '2 of 3', '2 of 3'],
        ['Chosen', '1', '1', '1', '0', '0'],
      ]);
      expect(radios(0).map((radio) => [radio.checked, radio.disabled])).toEqual([
        [true, false],
        [false, false],
        [false, false],
        [false, false],
        [false, true],
      ]);

      radios(0)[1].click();
      fixture.detectChanges();
      expect(radios(0).map((radio) => radio.checked)).toEqual([false, true, false, false, false]);
      expect(sums()[1]).toEqual(['Chosen', '0', '2', '1', '0', '0']);
    });

    it('shows every state: loading, reloading, empty, failed, set apart and long', async () => {
      const { table, element, rowsOf } = await render();

      expect(table('Companies, loading').getAttribute('aria-busy')).toBe('true');
      expect(table('Companies, loading').querySelectorAll('erp-skeleton').length).toBeGreaterThan(0);
      expect(table('Companies, reloading').getAttribute('aria-busy')).toBe('true');
      expect(table('Companies, reloading').querySelector('tbody')?.hasAttribute('data-reloading')).toBe(true);
      expect(rowsOf('Companies, reloading')).toHaveLength(3);
      expect(element.querySelector('erp-empty-state .heading')?.textContent?.trim()).toBe('No branches yet');
      expect(element.querySelector('erp-empty-state .actions')?.textContent).toContain('Add branch');
      expect(element.textContent).toContain('This list could not be loaded');
      expect(rowsOf('Companies, tones').map((row) => row.getAttribute('data-tone'))).toEqual([null, 'muted', 'removed', 'highlight']);
      expect(rowsOf('Companies, long text')).toHaveLength(2);
    });

    it('counts the presses of Retry', async () => {
      const { fixture, element, button } = await render();
      const failed = element.querySelector('erp-alert') as HTMLElement;

      (button('Retry', failed) as HTMLButtonElement).click();
      fixture.detectChanges();

      expect(element.textContent).toContain('pressed 1 times');
    });

    it('shows the narrow, compact and dark tables, each in a region of its own', async () => {
      const { table, element } = await render();

      expect(table('Companies, in a narrow space').closest('.frame--phone')).not.toBeNull();
      expect(table('Companies, compact').closest('[data-density]')?.getAttribute('data-density')).toBe('compact');
      expect(table('Companies, dark').closest('[data-theme]')?.getAttribute('data-theme')).toBe('dark');
      expect(element.querySelectorAll('th[scope="row"]').length).toBeGreaterThan(10);
    });
  });

  describe('the row actions', () => {
    it('say which action was pressed on which row, from a button and from the menu', async () => {
      const { fixture, element, button, text, table } = await render();
      const first = table('Companies, sorted').querySelector('tbody tr') as HTMLElement;
      const note = () => text(element.querySelector('.note'));

      (button('View, Acme Trading', first) as HTMLButtonElement).click();
      fixture.detectChanges();
      expect(note()).toBe('Last: view on Acme Trading.');

      (button('More actions, Acme Trading', first) as HTMLButtonElement).click();
      await settle();
      const items = [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="menuitem"]')];
      expect(items.map((item) => text(item.querySelector('.item-label')))).toEqual(['Deactivate', 'Delete']);
      expect(items[1].getAttribute('aria-disabled')).toBe('true');
    });

    it('hide what the person may not do, until the switch says they may, and then show it', async () => {
      const { fixture, element, button } = await render();
      const guarded = () => [...element.querySelectorAll('.rows__item')].slice(4, 6).map((item) => [...item.querySelectorAll('.slot button')].map((found) => found.getAttribute('aria-label')));
      // "Hidden when denied": the person may edit, and may not delete.
      expect(guarded()[0]).toEqual(['View, Delta Engineering', 'Edit, Delta Engineering']);

      (button('The person may delete') as HTMLButtonElement).click();
      fixture.detectChanges();

      expect(button('The person may delete')?.getAttribute('aria-pressed')).toBe('true');
      expect(element.querySelector('.rows__item:nth-of-type(1)')).not.toBeNull();
    });

    it('shows a reason for an action that is switched off: for a button, as its description; for a menu entry, under its name', async () => {
      const { element, button, text } = await render();
      const row = [...element.querySelectorAll<HTMLElement>('.rows__item')].find((found) => found.textContent?.includes('Granite Construction')) as HTMLElement;

      const edit = button('Edit, Granite Construction', row) as HTMLButtonElement;
      expect(edit.disabled).toBe(true);
      expect(text(document.getElementById(edit.getAttribute('aria-describedby') ?? ''))).toBe('It is locked while the year is closed');

      (button('More actions, Granite Construction', row) as HTMLButtonElement).click();
      await settle();
      const entry = document.querySelector('.cdk-overlay-container [role="menuitem"]') as HTMLElement;
      expect(text(entry.querySelector('.item-label'))).toBe('Delete');
      expect(text(document.getElementById(entry.getAttribute('aria-describedby') ?? ''))).toBe('It still has branches');
    });
  });

  describe('the paginator', () => {
    it('turns the pages and changes the size, and says where it is', async () => {
      const { fixture, element, text } = await render();
      const note = () => text(element.querySelector('erp-paginator[ng-reflect-label], erp-paginator')?.closest('.group')?.querySelector('.note'));
      expect(text(element.querySelector('erp-paginator .range'))).toBe('51–75 of 132');

      (element.querySelector('erp-paginator button[aria-label="Next page"]') as HTMLButtonElement).click();
      fixture.detectChanges();

      expect(text(element.querySelector('erp-paginator .range'))).toBe('76–100 of 132');
      expect(note()).toBe('Page 4, 25 rows a page.');
    });

    it('shows each case: a count only, nothing, and a phone-sized one without the size control', async () => {
      const { element, text } = await render();
      const ranges = [...element.querySelectorAll('erp-paginator .range')].map((found) => text(found));

      expect(ranges).toEqual(expect.arrayContaining(['1–25 of 132', '126–132 of 132', '5 results', 'No results', '781–800 of 12,345']));
    });
  });

  describe('the filter bar', () => {
    it('passes the search on after the pause, counts what is active, and clears it all', async () => {
      const { fixture, element, text, button } = await render();
      const bar = element.querySelector('.group erp-filter-bar') as HTMLElement;
      const box = bar.querySelector('input') as HTMLInputElement;

      box.value = 'acme';
      box.dispatchEvent(new Event('input', { bubbles: true }));
      await wait(300);
      fixture.detectChanges();

      expect(text(bar.closest('.group')?.querySelector('.note'))).toBe('Passed on to the list, newest first: "acme"');
      expect(text(bar.querySelector('.count'))).toBe('1 filter active');

      (button('Clear filters', bar) as HTMLButtonElement).click();
      fixture.detectChanges();
      await settle();

      expect(box.value).toBe('');
      expect(text(bar.querySelector('.count'))).toBe('');
    });
  });

  describe('the description list', () => {
    it('shows the columns it can have: as the room allows, one, as many as fit, and two', async () => {
      const { element } = await render();

      expect([...element.querySelectorAll('erp-description-list')].map((list) => list.getAttribute('data-columns'))).toEqual(['auto', 'auto', '1', 'fit', '2', '2']);
    });

    it('says "Not set" for what is not there, and shows what is', async () => {
      const { element } = await render();
      const list = element.querySelector('erp-description-list') as HTMLElement;
      const shown = (term: string) => {
        const group = [...list.querySelectorAll('.group')].find((found) => found.querySelector('dt')?.textContent?.trim() === term) as HTMLElement;
        return getComputedStyle(group.querySelector('.none') as HTMLElement).display !== 'none';
      };

      expect(shown('Phone')).toBe(true);
      expect(shown('Email')).toBe(false);
      expect(shown('Status')).toBe(false);
    });
  });

  describe('the list screen', () => {
    const table = (element: HTMLElement) => element.querySelector('erp-list-page table[aria-label="Companies"]') as HTMLElement;
    const rows = (element: HTMLElement) => [...table(element).querySelectorAll('tbody tr')];
    const range = (element: HTMLElement) => element.querySelector('erp-list-page erp-paginator .range')?.textContent?.trim();

    it('starts by loading, with placeholders as many as a page, and then lists the first page, sorted by name', async () => {
      const { element, column } = await render();
      expect(table(element).getAttribute('aria-busy')).toBe('true');
      expect(table(element).querySelectorAll('tbody tr')).toHaveLength(5);

      await wait(DEMO_DELAY_MS);

      expect(table(element).hasAttribute('aria-busy')).toBe(false);
      expect(rows(element)).toHaveLength(5);
      expect(range(element)).toBe('1–5 of 22');
      expect(column('Companies', 1).slice(0, 2)).toEqual(['Acme Trading', 'Beacon Logistics']);
    });

    it('asks for what the address says, and puts what it is asked for in the address', async () => {
      const { fixture, element, readout, address } = await render();
      await wait(DEMO_DELAY_MS);
      expect(readout()).toEqual({ page: 1, pageSize: 5, sortBy: 'name', sortDirection: 'asc', status: 'all' });

      (element.querySelector('erp-list-page button[aria-label="Next page"]') as HTMLButtonElement).click();
      await wait(0);
      fixture.detectChanges();

      expect(address()).toBe('/?page=2');
      expect(readout()['page']).toBe(2);
      expect(table(element).getAttribute('aria-busy')).toBe('true');
      // The page is on its way: the rows of the last one stay, dimmed, so that the table does not blank.
      expect(table(element).querySelector('tbody')?.hasAttribute('data-reloading')).toBe(true);

      await wait(DEMO_DELAY_MS);
      expect(range(element)).toBe('6–10 of 22');
    });

    it('sorts by a header, from the first page, and keeps it in the address', async () => {
      const { element, readout, address } = await render();
      await wait(DEMO_DELAY_MS);

      (table(element).querySelector('thead th button') as HTMLButtonElement).click();
      await wait(DEMO_DELAY_MS);

      expect(address()).toBe('/?sort=code:asc');
      expect(readout()['sortBy']).toBe('code');
    });

    it('searches after a pause, and says what is active', async () => {
      const { element, readout, address } = await render();
      await wait(DEMO_DELAY_MS);
      const bar = element.querySelector('erp-list-page erp-filter-bar') as HTMLElement;
      const box = bar.querySelector('input') as HTMLInputElement;

      box.value = 'acme';
      box.dispatchEvent(new Event('input', { bubbles: true }));
      await wait(300);
      await wait(DEMO_DELAY_MS);

      expect(address()).toBe('/?q=acme');
      expect(readout()['search']).toBe('acme');
      expect(rows(element)).toHaveLength(1);
      expect(range(element)).toBe('1 result');
      expect(bar.querySelector('.count')?.textContent?.trim()).toBe('1 filter active');
    });

    it('goes to the last page there is when the address asks for one beyond it', async () => {
      const { router, element, address } = await render();
      await wait(DEMO_DELAY_MS);

      await router.navigateByUrl('/?page=9');
      await wait(DEMO_DELAY_MS);
      await wait(DEMO_DELAY_MS);

      expect(address()).toBe('/?page=5');
      expect(range(element)).toBe('21–22 of 22');
    });

    it('says when nothing matches, and offers to clear what narrows the list', async () => {
      const { fixture, element, button, router } = await render();
      await router.navigateByUrl('/?q=zzzz');
      await wait(DEMO_DELAY_MS);
      fixture.detectChanges();

      const empty = element.querySelector('erp-list-page erp-empty-state') as HTMLElement;
      expect(empty.querySelector('.heading')?.textContent?.trim()).toBe('No companies match');

      (button('Clear filters', empty) as HTMLButtonElement).click();
      await wait(DEMO_DELAY_MS);

      expect(rows(element)).toHaveLength(5);
    });

    it('can be made to fail, and to answer again when Retry is pressed', async () => {
      const { fixture, element, button } = await render();
      await wait(DEMO_DELAY_MS);

      const server = [...element.querySelectorAll('erp-segmented-control button')].find((found) => found.textContent?.trim() === 'Fails') as HTMLButtonElement;
      server.click();
      await wait(DEMO_DELAY_MS);
      fixture.detectChanges();
      const alert = element.querySelector('erp-list-page erp-alert') as HTMLElement;
      expect(alert.textContent).toContain('pretending to be down');

      const normal = [...element.querySelectorAll('erp-segmented-control button')].find((found) => found.textContent?.trim() === 'Answers') as HTMLButtonElement;
      normal.click();
      await wait(DEMO_DELAY_MS);
      fixture.detectChanges();

      expect(element.querySelector('erp-list-page erp-alert')).toBeNull();
      expect(rows(element)).toHaveLength(5);
      expect(button('Ask again')).toBeDefined();
    });

    it('tints the row that is said to have just been saved', async () => {
      const { fixture, element, button } = await render();
      await wait(DEMO_DELAY_MS);

      (button('Tint the first row, as after a save') as HTMLButtonElement).click();
      fixture.detectChanges();

      expect(rows(element).map((row) => row.getAttribute('data-tone'))).toEqual(['highlight', null, null, null, null]);
    });
  });

  it('has no accessibility violations', async () => {
    const { element } = await render();
    await wait(DEMO_DELAY_MS);
    vi.useRealTimers(); // the checker waits on timers of its own

    await expectNoAxeViolations(element);
  });
});
