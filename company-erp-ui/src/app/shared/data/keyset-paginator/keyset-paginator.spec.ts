import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { KeysetPaginator } from './keyset-paginator';

@Component({
  imports: [KeysetPaginator],
  template: `
    <erp-keyset-paginator
      [summary]="summary()"
      [hasNewer]="hasNewer()"
      [hasOlder]="hasOlder()"
      [pageSize]="pageSize()"
      [pageSizes]="sizes()"
      [label]="label()"
      (older)="asked.push('older')"
      (newer)="asked.push('newer')"
      (newest)="asked.push('newest')"
      (pageSizeChange)="sizesChosen.push($event)"
    />
    <button type="button" class="outside">Outside</button>
  `,
})
class Host {
  readonly summary = signal('50 entries, from 10 Dec 2026, 13:30 back to 9 Dec 2026, 08:12');
  readonly hasNewer = signal(true);
  readonly hasOlder = signal(true);
  readonly pageSize = signal<number | string>(50);
  readonly sizes = signal<readonly number[]>([25, 50, 100, 200]);
  readonly label = signal<string | undefined>(undefined);
  readonly asked: string[] = [];
  readonly sizesChosen: number[] = [];
}

describe('KeysetPaginator', () => {
  /** Lets what was just done be drawn: the size list is created in one pass and renders in the next, and the focus rule runs after it. */
  async function settle() {
    for (let round = 0; round < 8; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
  }

  async function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    await settle();
    return { fixture, host: fixture.componentInstance, element: fixture.nativeElement as HTMLElement };
  }

  const range = () => document.querySelector('erp-keyset-paginator .range')?.textContent?.trim();
  const button = (name: string) => [...document.querySelectorAll<HTMLButtonElement>('erp-keyset-paginator .buttons button')].find((found) => (found.getAttribute('aria-label') ?? found.textContent?.trim()) === name);
  const buttonNames = () => [...document.querySelectorAll('erp-keyset-paginator .buttons button')].map((found) => found.getAttribute('aria-label') ?? found.textContent?.trim());
  const size = () => document.querySelector<HTMLButtonElement>('erp-keyset-paginator erp-select .trigger');
  const options = () => [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="option"]')];

  describe('where the person is', () => {
    it('says it in the words the list gave, which it reads out politely, whole, when they change', async () => {
      const { fixture, host } = await render();
      const live = document.querySelector('erp-keyset-paginator .range') as HTMLElement;

      expect(range()).toBe('50 entries, from 10 Dec 2026, 13:30 back to 9 Dec 2026, 08:12');
      expect(live.getAttribute('aria-live')).toBe('polite');
      expect(live.getAttribute('aria-atomic')).toBe('true');

      host.summary.set('12 entries');
      fixture.detectChanges();
      expect(range()).toBe('12 entries');
    });
  });

  describe('the buttons', () => {
    it('are Newest, Newer and Older, in that order, each named', async () => {
      await render();

      expect(buttonNames()).toEqual(['Newest', 'Newer', 'Older']);
    });

    it('can go either way from the middle', async () => {
      await render();

      for (const name of ['Newest', 'Newer', 'Older']) {
        expect(button(name)?.disabled).toBe(false);
      }
    });

    it('cannot go to the newer from the newest page', async () => {
      const { fixture, host } = await render();
      host.hasNewer.set(false);
      fixture.detectChanges();

      expect(button('Newest')?.disabled).toBe(true);
      expect(button('Newer')?.disabled).toBe(true);
      expect(button('Older')?.disabled).toBe(false);
    });

    it('cannot go to the older from the last page', async () => {
      const { fixture, host } = await render();
      host.hasOlder.set(false);
      fixture.detectChanges();

      expect(button('Older')?.disabled).toBe(true);
      expect(button('Newer')?.disabled).toBe(false);
    });

    it('ask for what they lead to', async () => {
      const { host } = await render();

      button('Older')?.click();
      button('Newer')?.click();
      button('Newest')?.click();

      expect(host.asked).toEqual(['older', 'newer', 'newest']);
    });

    it('ask for nothing when there is nowhere to go', async () => {
      const { fixture, host } = await render();
      host.hasNewer.set(false);
      host.hasOlder.set(false);
      fixture.detectChanges();

      button('Older')?.click();
      button('Newer')?.click();
      button('Newest')?.click();

      expect(host.asked).toEqual([]);
    });
  });

  describe('the page size', () => {
    it('is a control named "Rows per page", showing the size', async () => {
      await render();

      expect(size()?.getAttribute('aria-label')).toBe('Rows per page: 50');
    });

    it('offers the sizes, and the current one even when it is not among them', async () => {
      const { fixture, host } = await render();
      host.pageSize.set(75);
      fixture.detectChanges();

      size()?.click();
      await settle();

      expect(options().map((option) => option.textContent?.trim())).toEqual(['25', '50', '75', '100', '200']);
    });

    it('says what the person chose, and nothing for the size that is already there', async () => {
      const { host } = await render();

      size()?.click();
      await settle();
      options()[2].click();
      await settle();
      expect(host.sizesChosen).toEqual([100]);

      size()?.click();
      await settle();
      options()[1].click();
      await settle();
      expect(host.sizesChosen).toEqual([100]);
    });

    it('is not there when there is only one size, which is nothing to choose', async () => {
      const { fixture, host } = await render();
      host.sizes.set([50]);
      fixture.detectChanges();

      expect(document.querySelector('erp-keyset-paginator erp-select')).toBeNull();
    });
  });

  describe('the focus', () => {
    it('goes to Newer when Older has taken the person to the last page', async () => {
      const { fixture, host } = await render();
      button('Older')?.focus();

      button('Older')?.click();
      host.hasOlder.set(false);
      fixture.detectChanges();
      await settle();

      expect(document.activeElement).toBe(button('Newer'));
    });

    it('goes to Older when Newer or Newest has taken the person to the first page', async () => {
      const { fixture, host } = await render();
      button('Newer')?.focus();

      button('Newer')?.click();
      host.hasNewer.set(false);
      fixture.detectChanges();
      await settle();
      expect(document.activeElement).toBe(button('Older'));

      host.hasNewer.set(true);
      fixture.detectChanges();
      button('Newest')?.focus();
      button('Newest')?.click();
      host.hasNewer.set(false);
      fixture.detectChanges();
      await settle();
      expect(document.activeElement).toBe(button('Older'));
    });

    it('stays where it is while the button is still usable', async () => {
      const { fixture, host } = await render();
      button('Older')?.focus();

      button('Older')?.click();
      host.summary.set('Another page');
      fixture.detectChanges();
      await settle();

      expect(document.activeElement).toBe(button('Older'));
    });

    it('is not taken from somewhere else', async () => {
      const { fixture, host } = await render();
      button('Older')?.click();
      document.querySelector<HTMLElement>('.outside')?.focus();

      host.hasOlder.set(false);
      fixture.detectChanges();
      await settle();

      expect(document.activeElement).toBe(document.querySelector('.outside'));
    });
  });

  it('is a navigation landmark that is named, and takes a name of its own', async () => {
    const { fixture, host } = await render();
    const nav = () => document.querySelector('erp-keyset-paginator nav');

    expect(nav()?.getAttribute('aria-label')).toBe('Pagination');

    host.label.set('Activity pages');
    fixture.detectChanges();
    expect(nav()?.getAttribute('aria-label')).toBe('Activity pages');
  });

  it('has no accessibility violations in the middle, on the newest page, on the last, and with nothing to go to', async () => {
    const { fixture, host, element } = await render();
    await expectNoAxeViolations(element);

    host.hasNewer.set(false);
    fixture.detectChanges();
    await expectNoAxeViolations(element);

    host.hasNewer.set(true);
    host.hasOlder.set(false);
    fixture.detectChanges();
    await expectNoAxeViolations(element);

    host.hasNewer.set(false);
    host.summary.set('No entries');
    fixture.detectChanges();
    await expectNoAxeViolations(element);
  });
});
