import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { expectNoAxeViolations } from '../../../../testing/axe';
import type { DiffLabels } from './diff-format';
import { DiffViewer } from './diff-viewer';

@Component({
  imports: [DiffViewer],
  template: `
    <erp-diff-viewer
      [old]="old()"
      [new]="current()"
      [labels]="labels()"
      [hideUnchanged]="hideUnchanged()"
      [beforeLabel]="beforeLabel()"
      [afterLabel]="afterLabel()"
      [maxLength]="maxLength()"
      [maxLines]="maxLines()"
      [label]="label()"
    />
  `,
})
class Host {
  readonly old = signal<unknown>(null);
  readonly current = signal<unknown>(null);
  readonly labels = signal<DiffLabels | null>(null);
  readonly hideUnchanged = signal(true);
  readonly beforeLabel = signal<string | undefined>(undefined);
  readonly afterLabel = signal<string | undefined>(undefined);
  readonly maxLength = signal(240);
  readonly maxLines = signal(6);
  readonly label = signal<string | undefined>(undefined);
}

describe('DiffViewer', () => {
  function render(old: unknown = null, current: unknown = null) {
    const fixture = TestBed.createComponent(Host);
    fixture.componentInstance.old.set(old);
    fixture.componentInstance.current.set(current);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const text = (found: Element | null | undefined) => found?.textContent?.replace(/\s+/g, ' ').trim();
    const rows = () => [...element.querySelectorAll<HTMLElement>('.row')];
    const row = (name: string) => rows().find((candidate) => text(candidate.querySelector('.property')) === name) as HTMLElement;
    const side = (rowElement: HTMLElement, which: 'before' | 'after') => rowElement.querySelector(`.cell[data-side="${which}"]`) as HTMLElement;
    return { fixture, host: fixture.componentInstance, element, text, rows, row, side };
  }

  describe('what it shows', () => {
    it('shows a changed property with its name made readable, what it was, what it is, and the word that says it changed', () => {
      const { row, side, text } = render({ displayName: 'Ada Lovelace' }, { displayName: 'Ada L.' });

      const changed = row('Display name');
      expect(text(changed.querySelector('erp-status-badge'))).toBe('Changed');
      expect(text(side(changed, 'before').querySelector('.value'))).toBe('Ada Lovelace');
      expect(text(side(changed, 'after').querySelector('.value'))).toBe('Ada L.');
    });

    it('names each side for a screen reader: every value has its own Before or After, whatever the room', () => {
      const { row, side, text } = render({ name: 'A' }, { name: 'B' });

      expect(text(side(row('Name'), 'before').querySelector('.side'))).toBe('Before');
      expect(text(side(row('Name'), 'after').querySelector('.side'))).toBe('After');
    });

    it('puts a sign in front of what was and what is, drawn differently, so that nothing depends on a colour', () => {
      const { row, side } = render({ name: 'A' }, { name: 'B' });

      const sign = (which: 'before' | 'after') => side(row('Name'), which).querySelector('.box .mark svg')?.innerHTML;
      expect(sign('before')).toBeTruthy();
      expect(sign('after')).toBeTruthy();
      expect(sign('before')).not.toBe(sign('after'));
    });

    it('shows a property that was added with nothing on the before side, and says in words that it was not there', () => {
      const { row, side, text } = render({}, { email: 'ada@example.test' });

      const added = row('Email');
      expect(text(added.querySelector('erp-status-badge'))).toBe('Added');
      expect(side(added, 'before').querySelector('.box')).toBeNull();
      expect(text(side(added, 'before').querySelector('.absent'))).toBe('—Not there');
      expect(text(side(added, 'after').querySelector('.value'))).toBe('ada@example.test');
    });

    it('shows a property that was removed with nothing on the after side', () => {
      const { row, side, text } = render({ phone: '+971 4 000 0000' }, { other: 1 });

      const removed = row('Phone');
      expect(text(removed.querySelector('erp-status-badge'))).toBe('Removed');
      expect(text(side(removed, 'before').querySelector('.value'))).toBe('+971 4 000 0000');
      expect(text(side(removed, 'after').querySelector('.absent'))).toBe('—Not there');
    });

    it('shows every property as added for a record that was created, and as removed for one that was deleted', () => {
      const created = render(null, { code: 'NWT', name: 'Northwind' });
      expect(created.rows().map((row) => created.text(row.querySelector('erp-status-badge')))).toEqual(['Added', 'Added']);

      const deleted = render({ code: 'NWT' }, null);
      expect(deleted.rows().map((row) => deleted.text(row.querySelector('erp-status-badge')))).toEqual(['Removed']);
    });

    it('is a list named for what it is, with a row for each property', () => {
      const { element, rows, host, fixture } = render({ a: 1, b: 1 }, { a: 2, b: 2 });
      expect(element.querySelector('ul.rows')?.getAttribute('aria-label')).toBe('Changes');
      expect(rows()).toHaveLength(2);

      host.label.set('Changes to the company');
      fixture.detectChanges();
      expect(element.querySelector('ul.rows')?.getAttribute('aria-label')).toBe('Changes to the company');
    });

    it('follows the values as they change', () => {
      const { fixture, host, rows } = render({ a: 1 }, { a: 2 });
      expect(rows()).toHaveLength(1);

      host.current.set({ a: 2, b: 3 });
      fixture.detectChanges();

      expect(rows()).toHaveLength(2);
    });
  });

  describe('what is the same', () => {
    it('is left out, and "Nothing changed." is said when nothing is left', () => {
      const { element, rows } = render({ a: 1, b: 2 }, { a: 1, b: 2 });

      expect(rows()).toHaveLength(0);
      expect(element.querySelector('.empty')?.textContent?.trim()).toBe('Nothing changed.');
      expect(element.querySelector('.empty')?.getAttribute('role')).toBe('status');
    });

    it('is shown with the rest when it is asked for, as it is, with no sign and no tint', () => {
      const { fixture, host, rows, row, side, text } = render({ a: 1, b: 2 }, { a: 1, b: 9 });
      expect(rows()).toHaveLength(1);

      host.hideUnchanged.set(false);
      fixture.detectChanges();

      expect(rows()).toHaveLength(2);
      expect(text(row('A').querySelector('erp-status-badge'))).toBe('Unchanged');
      expect(side(row('A'), 'before').querySelector('.mark')).toBeNull();
      expect(side(row('A'), 'after').querySelector('.mark')).toBeNull();
    });

    it('says that no values were recorded when there was nothing on either side', () => {
      const { element } = render(null, null);

      expect(element.querySelector('.empty')?.textContent?.trim()).toBe('No values were recorded.');
    });
  });

  describe('nested values and lists', () => {
    it('writes a nested property as the readable steps of its path, and a place in a list as "Item" and its number from 1', () => {
      const { rows, text } = render({ address: { city: 'Dubai' }, lines: [{ quantity: 1 }] }, { address: { city: 'Abu Dhabi' }, lines: [{ quantity: 2 }] });

      expect(rows().map((row) => text(row.querySelector('.property')))).toEqual(['Address › City', 'Lines › Item 1 › Quantity']);
    });

    it('shows one line for a nested property that was added, and not the whole object that holds it', () => {
      const { rows, text } = render({ address: { city: 'Dubai' } }, { address: { city: 'Dubai', zip: '00000' } });

      expect(rows().map((row) => text(row.querySelector('.property')))).toEqual(['Address › Zip']);
    });
  });

  describe('names and words from the screen', () => {
    it('uses the name the screen gives a property', () => {
      const { host, fixture, rows, text } = render({ displayName: 'A' }, { displayName: 'B' });
      host.labels.set({ properties: { displayName: 'Full name' } });
      fixture.detectChanges();

      expect(rows().map((row) => text(row.querySelector('.property')))).toEqual(['Full name']);
    });

    it('shows a value in the words the screen has for it, with the value it stands for, and the property without its "id"', () => {
      const { host, fixture, row, side, text } = render({ roleId: 3 }, { roleId: 5 });
      host.labels.set({ values: { roleId: { '3': 'Viewer', '5': 'Accountant' } } });
      fixture.detectChanges();

      const role = row('Role');
      expect(text(side(role, 'before').querySelector('.body'))).toBe('Viewer (3)');
      expect(text(side(role, 'after').querySelector('.body'))).toBe('Accountant (5)');
    });

    it('keeps the id of a property whose value has no words yet, and shows the value as it is', () => {
      const { host, fixture, row, side, text } = render({ roleId: 3 }, { roleId: 9 });
      host.labels.set({ values: { roleId: { '3': 'Viewer' } } });
      fixture.detectChanges();

      expect(text(side(row('Role'), 'before').querySelector('.body'))).toBe('Viewer (3)');
      expect(text(side(row('Role'), 'after').querySelector('.body'))).toBe('9');
    });

    it('calls the two sides what the screen calls them', () => {
      const { host, fixture, element, side, row } = render({ company: 'A' }, { company: 'B' });
      host.beforeLabel.set('From');
      host.afterLabel.set('To');
      fixture.detectChanges();

      expect([...element.querySelectorAll('.head span')].map((heading) => heading.textContent)).toEqual(['Property', 'From', 'To']);
      expect(side(row('Company'), 'before').querySelector('.side')?.textContent).toBe('From');
      expect(side(row('Company'), 'after').querySelector('.side')?.textContent).toBe('To');
    });
  });

  describe('how values are written', () => {
    it('writes nothing, a blank, an empty list and an empty object as words, apart from real values', () => {
      const { row, side, text } = render({ a: 'x', b: 'x', c: 'x', d: 'x' }, { a: null, b: '', c: [], d: {} });

      expect(text(side(row('A'), 'after').querySelector('.value'))).toBe('empty');
      expect(text(side(row('B'), 'after').querySelector('.value'))).toBe('empty text');
      expect(text(side(row('C'), 'after').querySelector('.value'))).toBe('empty list');
      expect(text(side(row('D'), 'after').querySelector('.value'))).toBe('empty object');
      expect(side(row('A'), 'after').querySelector('.value')?.getAttribute('data-kind')).toBe('empty');
    });

    it('writes a yes or no as a word', () => {
      const { row, side, text } = render({ isActive: true }, { isActive: false });

      expect(text(side(row('Is active'), 'before').querySelector('.value'))).toBe('Yes');
      expect(text(side(row('Is active'), 'after').querySelector('.value'))).toBe('No');
    });

    it('writes a day as people write days, and a moment in its own element with the time and with UTC for whoever points at it', () => {
      const { row, side, text } = render({ startDate: '2026-01-01', modifiedAt: '2026-12-09T08:04:08Z' }, { startDate: '2026-02-01', modifiedAt: '2026-12-10T09:00:00Z' });

      expect(text(side(row('Start date'), 'after').querySelector('.value'))).toBe('1 Feb 2026');
      const moment = side(row('Modified at'), 'after').querySelector('time') as HTMLTimeElement;
      expect(moment.getAttribute('datetime')).toBe('2026-12-10T09:00:00.000Z');
      expect(moment.textContent?.trim()).toMatch(/^\d{1,2} \w{3} 2026, \d{2}:\d{2}:\d{2}$/);
    });

    it('says what kind of value each side is when a property changed from one kind to another', () => {
      const { row, side, text } = render({ amount: 5 }, { amount: '5' });

      expect(text(side(row('Amount'), 'before').querySelector('.type'))).toBe('number');
      expect(text(side(row('Amount'), 'after').querySelector('.type'))).toBe('text');
    });

    it('does not say it for a change that is only another value of the same kind', () => {
      const { element } = render({ amount: 5 }, { amount: 6 });

      expect(element.querySelector('.type')).toBeNull();
    });

    it('keeps the line breaks of a text', () => {
      const { row, side } = render({ note: 'a' }, { note: 'one\ntwo' });

      expect(side(row('Note'), 'after').querySelector('.value')?.textContent).toBe('one\ntwo');
    });
  });

  describe('a long value', () => {
    const long = `${'word '.repeat(80)}end`;

    it('is cut short, and shows the rest when "Show more" is pressed, and cuts itself short again with "Show less"', () => {
      const { fixture, row, side, text } = render({ note: 'short' }, { note: long });
      const valueOf = () => text(side(row('Note'), 'after').querySelector('.value')) as string;
      const toggle = () => side(row('Note'), 'after').querySelector('erp-button button') as HTMLButtonElement;

      expect(valueOf().endsWith('…')).toBe(true);
      expect(valueOf().length).toBeLessThan(long.length);
      expect(toggle().textContent?.trim()).toBe('Show more');

      toggle().click();
      fixture.detectChanges();
      expect(valueOf()).toBe(long);
      expect(toggle().textContent?.trim()).toBe('Show less');

      toggle().click();
      fixture.detectChanges();
      expect(valueOf().endsWith('…')).toBe(true);
    });

    it('names the property in what the button says to a screen reader, so that several of them can be told apart', () => {
      const { row, side } = render({ note: long, other: long }, { note: 'a', other: 'b' });

      const button = side(row('Note'), 'before').querySelector('erp-button button') as HTMLButtonElement;
      expect(button.getAttribute('aria-label')).toBe('Show more of Note');
    });

    it('opens one value without opening the others', () => {
      const { fixture, row, side } = render({ a: 'x', b: 'x' }, { a: long, b: long });
      (side(row('A'), 'after').querySelector('erp-button button') as HTMLButtonElement).click();
      fixture.detectChanges();

      expect(side(row('A'), 'after').querySelector('.value')?.textContent?.endsWith('…')).toBe(false);
      expect(side(row('B'), 'after').querySelector('.value')?.textContent?.endsWith('…')).toBe(true);
    });

    it('is cut by lines too, and has no button for a value that fits', () => {
      const { host, fixture, row, side } = render({ note: 'x' }, { note: 'a\nb\nc\nd\ne\nf\ng\nh' });
      expect(side(row('Note'), 'after').querySelector('erp-button')).not.toBeNull();

      host.maxLines.set(20);
      fixture.detectChanges();
      expect(side(row('Note'), 'after').querySelector('erp-button')).toBeNull();
    });

    it('is cut where the screen says', () => {
      const { host, fixture, row, side } = render({ note: 'x' }, { note: 'a'.repeat(60) });
      expect(side(row('Note'), 'after').querySelector('erp-button')).toBeNull();

      host.maxLength.set(30);
      fixture.detectChanges();
      expect(side(row('Note'), 'after').querySelector('erp-button')).not.toBeNull();
    });
  });

  describe('too many properties', () => {
    it('shows the first of them and says how many are not shown', () => {
      const wide = Object.fromEntries(Array.from({ length: 410 }, (_, index) => [`p${index}`, index]));
      const { element, rows } = render(null, wide);

      expect(rows()).toHaveLength(400);
      expect(element.querySelector('.note')?.textContent?.trim()).toBe('Not shown: 10 more.');
    });
  });

  describe('accessibility', () => {
    let attached: HTMLElement;
    afterEach(() => attached?.remove());

    it.each([
      ['a change', { name: 'A', roleId: 1 }, { name: 'B', roleId: 2 }],
      ['a record that was created', null, { name: 'A', active: true, when: '2026-12-09T08:04:08Z' }],
      ['a record that was deleted', { name: 'A', note: '' }, null],
      ['nothing', null, null],
      ['nested values', { a: { b: [1, 2] } }, { a: { b: [1, 3] } }],
    ])('has no violations for %s', async (_name, old, current) => {
      const { element } = render(old, current);
      document.body.append(element);
      attached = element;

      await expectNoAxeViolations(element);
    });

    it('has no violations with a long value that is open', async () => {
      const { fixture, element, row, side } = render({ note: 'x' }, { note: 'word '.repeat(100) });
      document.body.append(element);
      attached = element;
      (side(row('Note'), 'after').querySelector('erp-button button') as HTMLButtonElement).click();
      fixture.detectChanges();

      await expectNoAxeViolations(element);
    });
  });
});
