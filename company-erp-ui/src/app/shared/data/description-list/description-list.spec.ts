import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { StatusBadge } from '../../display/status-badge/status-badge';
import { DescriptionItem } from './description-item';
import { DescriptionList, type DescriptionColumns } from './description-list';

@Component({
  imports: [DescriptionList, DescriptionItem, StatusBadge],
  template: `
    <erp-description-list [heading]="heading()" [headingLevel]="level()" [columns]="columns()">
      <erp-description-item label="Code" value="ACME" />
      <erp-description-item label="Email" [value]="email()" />
      <erp-description-item label="Status"><erp-status-badge tone="success" label="Active" /></erp-description-item>
      <erp-description-item label="Notes" [value]="notes()" multiline />
      @if (website()) {
        <erp-description-item label="Website" [value]="website()" />
      }
      <erp-description-item label="Region">{{ region() }}</erp-description-item>
      <erp-description-item label="Branches" [value]="branches()" />
    </erp-description-list>
  `,
})
class Host {
  readonly heading = signal<string | undefined>(undefined);
  readonly level = signal<2 | 3 | 4 | 5 | 6>(3);
  readonly columns = signal<DescriptionColumns | '1' | '2'>('auto');
  readonly email = signal<string | null | undefined>('accounts@acme.example');
  readonly notes = signal<string | null>('First line\nSecond line');
  readonly website = signal<string | null>(null);
  readonly region = signal('');
  readonly branches = signal<number | null>(0);
}

describe('DescriptionList', () => {
  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const groups = () => [...element.querySelectorAll<HTMLElement>('dl > .group')];
    const group = (term: string) => groups().find((found) => found.querySelector('dt')?.textContent?.trim() === term) as HTMLElement;
    /** What a person would see in the value: its text and what is written inside the item, not the words of "Not set", which are drawn only when there is nothing else. */
    const value = (term: string) =>
      [...group(term).querySelectorAll('.text, .content')]
        .map((part) => part.textContent)
        .join('')
        .replace(/\s+/g, ' ')
        .trim();
    return { fixture, host: fixture.componentInstance, element, groups, group, value };
  }

  describe('the markup', () => {
    it('is a definition list of terms and their definitions, grouped, as HTML has it', () => {
      const { element, groups } = render();

      const list = element.querySelector('dl') as HTMLElement;
      expect([...list.children].every((child) => child.tagName === 'DIV')).toBe(true);
      for (const group of groups()) {
        expect([...group.children].map((child) => child.tagName)).toEqual(['DT', 'DD']);
      }
    });

    it('keeps the terms in the order they were written, among the ones that come and go', () => {
      const { fixture, host, groups } = render();
      expect(groups().map((group) => group.querySelector('dt')?.textContent?.trim())).toEqual(['Code', 'Email', 'Status', 'Notes', 'Region', 'Branches']);

      host.website.set('https://acme.example');
      fixture.detectChanges();

      expect(groups().map((group) => group.querySelector('dt')?.textContent?.trim())).toEqual(['Code', 'Email', 'Status', 'Notes', 'Website', 'Region', 'Branches']);
    });

    it('draws the items itself: where they are written, they are not in the page', () => {
      const { element } = render();

      expect(element.querySelectorAll('erp-description-item')).toHaveLength(0);
    });
  });

  describe('the values', () => {
    it('shows text, a number, and what is written inside an item', () => {
      const { group, value } = render();

      expect(value('Code')).toBe('ACME');
      expect(value('Email')).toBe('accounts@acme.example');
      expect(group('Status').querySelector('erp-status-badge')?.textContent).toContain('Active');
      expect(value('Branches')).toBe('0');
    });

    it('follows the values as they change', () => {
      const { fixture, host, value } = render();

      host.email.set('billing@acme.example');
      host.branches.set(12);
      host.region.set('North');
      fixture.detectChanges();

      expect(value('Email')).toBe('billing@acme.example');
      expect(value('Branches')).toBe('12');
      expect(value('Region')).toBe('North');
    });

    it('says "Not set" for a value that is not there, and shows the words only then', () => {
      const { fixture, host, group } = render();
      const none = (term: string) => group(term).querySelector<HTMLElement>('.none') as HTMLElement;
      const shown = (term: string) => getComputedStyle(none(term)).display !== 'none';

      // `region` is an empty interpolation and `website` is missing: both are empty. Text and a badge are not.
      host.email.set(null);
      fixture.detectChanges();

      expect(none('Email').textContent).toContain('Not set');
      expect(shown('Email')).toBe(true);
      expect(shown('Region')).toBe(true);
      expect(shown('Code')).toBe(false);
      expect(shown('Status')).toBe(false);
      expect(shown('Branches')).toBe(false);
    });

    it.each([undefined, null, '', '   '])('takes %j for no value', (email) => {
      const { fixture, host, group } = render();

      host.email.set(email);
      fixture.detectChanges();

      expect(group('Email').querySelector('.text')?.textContent).toBe('');
      expect(getComputedStyle(group('Email').querySelector('.none') as HTMLElement).display).not.toBe('none');
    });

    it('does not draw a dash for a screen reader: the dash is for the eye, the words are for it', () => {
      const { group } = render();

      const none = group('Region').querySelector('.none') as HTMLElement;
      expect(none.querySelector('[aria-hidden="true"]')?.textContent).toBe('—');
      expect(none.querySelector('.hidden')?.textContent).toBe('Not set');
    });

    it('keeps the line breaks of a value that says it has them, and no others', () => {
      const { group } = render();

      expect(group('Notes').querySelector('.value')?.hasAttribute('data-multiline')).toBe(true);
      expect(group('Code').querySelector('.value')?.hasAttribute('data-multiline')).toBe(false);
    });
  });

  describe('the heading and the columns', () => {
    it('has no heading unless it is given one', () => {
      const { element } = render();

      expect(element.querySelector('[role="heading"]')).toBeNull();
    });

    it('names a group of terms, as a heading of the level it is told', () => {
      const { fixture, host, element } = render();

      host.heading.set('Contact');
      fixture.detectChanges();
      const heading = element.querySelector('[role="heading"]') as HTMLElement;
      expect(heading.textContent?.trim()).toBe('Contact');
      expect(heading.getAttribute('aria-level')).toBe('3');

      host.level.set(4);
      fixture.detectChanges();
      expect(heading.getAttribute('aria-level')).toBe('4');
    });

    it('is as many columns as the room allows, unless it is told how many', () => {
      const { fixture, host, element } = render();
      const columns = () => element.querySelector('erp-description-list')?.getAttribute('data-columns');
      expect(columns()).toBe('auto');

      host.columns.set(2);
      fixture.detectChanges();
      expect(columns()).toBe('2');

      host.columns.set('fit');
      fixture.detectChanges();
      expect(columns()).toBe('fit');

      host.columns.set('1');
      fixture.detectChanges();
      expect(columns()).toBe('1');
    });
  });

  it('has no accessibility violations: with a heading, with every kind of value, and empty', async () => {
    const { fixture, host, element } = render();
    host.heading.set('Company');
    host.website.set('https://acme.example/a/very/long/address/that/has/to/wrap/somewhere/before/it/leaves/the/list');
    fixture.detectChanges();
    await expectNoAxeViolations(element);

    host.email.set(null);
    host.notes.set(null);
    host.branches.set(null);
    fixture.detectChanges();
    await expectNoAxeViolations(element);
  });
});
