import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { FilterBar } from './filter-bar';

@Component({
  imports: [FilterBar],
  template: `
    <erp-filter-bar
      [search]="search()"
      [searchable]="searchable()"
      [searchLabel]="searchLabel()"
      [searchPlaceholder]="placeholder()"
      [debounce]="debounce()"
      [activeCount]="active()"
      [label]="label()"
      (searchChange)="changes.push($event)"
      (clear)="cleared = cleared + 1"
    >
      @if (withFilters()) {
        <button type="button" class="filter">Status</button>
      }
    </erp-filter-bar>
    <button type="button" class="outside">Outside</button>
  `,
})
class Host {
  readonly search = signal('');
  readonly searchable = signal(true);
  readonly searchLabel = signal<string | undefined>(undefined);
  readonly placeholder = signal<string | undefined>(undefined);
  readonly debounce = signal<number | string>(300);
  readonly active = signal(0);
  readonly label = signal<string | undefined>(undefined);
  readonly withFilters = signal(true);
  /** Everything the bar told the list about the search, in order. */
  readonly changes: string[] = [];
  cleared = 0;
}

describe('FilterBar', () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const host = fixture.componentInstance;
    return { fixture, host, element: fixture.nativeElement as HTMLElement };
  }

  const box = () => document.querySelector<HTMLInputElement>('erp-filter-bar input') as HTMLInputElement;
  const type = (text: string) => {
    box().value = text;
    box().dispatchEvent(new Event('input', { bubbles: true }));
  };
  const button = (name: string) => [...document.querySelectorAll<HTMLButtonElement>('erp-filter-bar button')].find((found) => (found.getAttribute('aria-label') ?? found.textContent?.trim()) === name);
  const count = () => document.querySelector('erp-filter-bar .count')?.textContent?.trim();

  describe('the search box', () => {
    it('is a search field named "Search", whose words are for a screen reader and, until something is typed, for the eye', () => {
      render();

      const label = document.querySelector('erp-filter-bar label') as HTMLLabelElement;
      expect(box().type).toBe('search');
      expect(label.htmlFor).toBe(box().id);
      expect(label.textContent?.trim()).toBe('Search');
      expect(box().placeholder).toBe('Search');
    });

    it('takes the name and the words the screen gives it', () => {
      const { fixture, host } = render();

      host.searchLabel.set('Search companies');
      host.placeholder.set('Search by code or name');
      fixture.detectChanges();

      expect(document.querySelector('erp-filter-bar label')?.textContent?.trim()).toBe('Search companies');
      expect(box().placeholder).toBe('Search by code or name');
    });

    it('is not there at all when the list has no search', () => {
      const { fixture, host } = render();

      host.searchable.set(false);
      fixture.detectChanges();

      expect(document.querySelector('erp-filter-bar input')).toBeNull();
      expect(document.querySelector('erp-filter-bar .filter')).not.toBeNull();
    });

    it('shows what the list says is searched for', () => {
      const { fixture, host } = render();

      host.search.set('acme');
      fixture.detectChanges();

      expect(box().value).toBe('acme');
    });
  });

  describe('typing', () => {
    it('passes the text on once the person has stopped, and not before', () => {
      const { host } = render();

      type('ac');
      vi.advanceTimersByTime(299);
      expect(host.changes).toEqual([]);

      vi.advanceTimersByTime(1);
      expect(host.changes).toEqual(['ac']);
    });

    it('waits again for every key, and passes on only the last text', () => {
      const { host } = render();

      type('a');
      vi.advanceTimersByTime(200);
      type('ac');
      vi.advanceTimersByTime(200);
      type('acm');
      vi.advanceTimersByTime(299);
      expect(host.changes).toEqual([]);

      vi.advanceTimersByTime(1);
      expect(host.changes).toEqual(['acm']);
    });

    it('waits as long as it is told to', () => {
      const { fixture, host } = render();
      host.debounce.set('50');
      fixture.detectChanges();

      type('a');
      vi.advanceTimersByTime(50);

      expect(host.changes).toEqual(['a']);
    });

    it('passes it on at once on Enter', () => {
      const { host } = render();

      type('acme');
      box().dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));

      expect(host.changes).toEqual(['acme']);
      vi.advanceTimersByTime(1000);
      expect(host.changes).toEqual(['acme']);
    });

    it('passes it on at once when the person leaves the box', () => {
      const { host } = render();
      box().focus();

      type('acme');
      box().blur();

      expect(host.changes).toEqual(['acme']);
    });

    it('passes on the text without the spaces round it, and nothing at all when it is the same', () => {
      const { fixture, host } = render();

      type('  acme  ');
      vi.advanceTimersByTime(300);
      expect(host.changes).toEqual(['acme']);
      expect(box().value).toBe('  acme  ');

      host.search.set('acme');
      fixture.detectChanges();
      type('acme ');
      vi.advanceTimersByTime(300);
      expect(host.changes).toEqual(['acme']);
    });

    it('stops at the length the address can carry', () => {
      render();

      expect(box().maxLength).toBe(200);
    });

    it('does not pass anything on after it has gone', () => {
      const { fixture, host } = render();

      type('acme');
      fixture.destroy();
      vi.advanceTimersByTime(1000);

      expect(host.changes).toEqual([]);
    });
  });

  describe('the cross', () => {
    it('is there while the box has text in it, and not otherwise', () => {
      const { fixture, host } = render();
      expect(button('Clear search')).toBeUndefined();

      type('acme');
      fixture.detectChanges();
      expect(button('Clear search')).not.toBeUndefined();

      host.search.set('');
      type('');
      fixture.detectChanges();
      expect(button('Clear search')).toBeUndefined();
    });

    it('empties the box, tells the list at once, and keeps the cursor in the box', () => {
      const { fixture, host } = render();
      host.search.set('acme');
      fixture.detectChanges();

      button('Clear search')?.click();
      fixture.detectChanges();

      expect(box().value).toBe('');
      expect(host.changes).toEqual(['']);
      expect(document.activeElement).toBe(box());
    });

    it('is not part of what the mouse takes the cursor out of the box for', () => {
      const { fixture } = render();
      type('acme');
      fixture.detectChanges();

      const press = new MouseEvent('mousedown', { bubbles: true, cancelable: true });
      document.querySelector('erp-filter-bar .reset')?.dispatchEvent(press);

      expect(press.defaultPrevented).toBe(true);
    });
  });

  describe('when the list changes the search itself', () => {
    it('shows the new text, and drops what the person had not finished typing', () => {
      const { fixture, host } = render();
      host.search.set('acme');
      fixture.detectChanges();

      type('acme lt');
      host.search.set('globex');
      fixture.detectChanges();
      vi.advanceTimersByTime(1000);

      expect(box().value).toBe('globex');
      expect(host.changes).toEqual([]);
    });

    it('does not take back what the person has typed since, when it is only saying back what it was told', () => {
      const { fixture, host } = render();

      type('acm');
      vi.advanceTimersByTime(300);
      expect(host.changes).toEqual(['acm']);
      type('acme');
      // The list takes a moment to put it in the address, and says it back after the person has gone on.
      host.search.set('acm');
      fixture.detectChanges();

      expect(box().value).toBe('acme');
      vi.advanceTimersByTime(300);
      expect(host.changes).toEqual(['acm', 'acme']);
    });

    it('shows a text that comes back after it was cleared, even if it is one the person typed before', () => {
      const { fixture, host } = render();
      type('acm');
      vi.advanceTimersByTime(300);
      host.search.set('acm');
      fixture.detectChanges();

      host.search.set('');
      fixture.detectChanges();
      expect(box().value).toBe('');

      host.search.set('acm');
      fixture.detectChanges();
      expect(box().value).toBe('acm');
    });
  });

  describe('the active filters', () => {
    it('says nothing, and offers nothing to clear, while nothing is active', () => {
      render();

      expect(count()).toBe('');
      expect(button('Clear filters')).toBeUndefined();
    });

    it('says how many are, and offers to clear them', () => {
      const { fixture, host } = render();

      host.active.set(1);
      fixture.detectChanges();
      expect(count()).toBe('1 filter active');
      expect(button('Clear filters')).not.toBeUndefined();

      host.active.set(3);
      fixture.detectChanges();
      expect(count()).toBe('3 filters active');
    });

    it('reads the count out politely when it changes, from a place that is always there', () => {
      render();

      expect(document.querySelector('erp-filter-bar .count')?.getAttribute('role')).toBe('status');
    });

    it('tells the list, empties the box, and does not wait for what the person was typing', () => {
      const { fixture, host } = render();
      host.active.set(2);
      type('acme');
      fixture.detectChanges();

      button('Clear filters')?.click();
      fixture.detectChanges();
      vi.advanceTimersByTime(1000);

      expect(host.cleared).toBe(1);
      expect(box().value).toBe('');
      expect(host.changes).toEqual([]);
    });

    it('puts the cursor in the search box when the button has gone, so the keyboard is not left with nothing', () => {
      const { fixture, host } = render();
      host.active.set(2);
      fixture.detectChanges();
      button('Clear filters')?.focus();

      button('Clear filters')?.click();
      host.active.set(0);
      fixture.detectChanges();
      TestBed.tick();

      expect(button('Clear filters')).toBeUndefined();
      expect(document.activeElement).toBe(box());
    });

    it('does not take the cursor from where the person has put it since', () => {
      const { fixture, host } = render();
      host.active.set(2);
      fixture.detectChanges();

      button('Clear filters')?.click();
      document.querySelector<HTMLElement>('.outside')?.focus();
      host.active.set(0);
      fixture.detectChanges();
      TestBed.tick();

      expect(document.activeElement).toBe(document.querySelector('.outside'));
    });
  });

  it('is a search landmark with a name, and takes another', () => {
    const { fixture, host } = render();
    const bar = () => document.querySelector('erp-filter-bar [role="search"]');

    expect(bar()?.getAttribute('aria-label')).toBe('Filters');

    host.label.set('Filter companies');
    fixture.detectChanges();
    expect(bar()?.getAttribute('aria-label')).toBe('Filter companies');
  });

  it('shows the controls that are written inside it', () => {
    const { fixture, host } = render();

    expect(document.querySelector('erp-filter-bar .controls .filter')).not.toBeNull();

    host.withFilters.set(false);
    fixture.detectChanges();
    expect(document.querySelector('erp-filter-bar .controls .filter')).toBeNull();
    expect(document.querySelector('erp-filter-bar .controls')?.matches(':empty')).toBe(true);
  });

  it('has no accessibility violations, empty, with text, and with filters active', async () => {
    // The checker waits on timers of its own.
    vi.useRealTimers();
    const { fixture, host, element } = render();
    await expectNoAxeViolations(element);

    host.search.set('acme');
    host.active.set(2);
    fixture.detectChanges();
    await expectNoAxeViolations(element);

    host.searchable.set(false);
    fixture.detectChanges();
    await expectNoAxeViolations(element);
  });
});
