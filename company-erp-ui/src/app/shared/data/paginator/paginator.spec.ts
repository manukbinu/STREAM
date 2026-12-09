import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { Paginator } from './paginator';

@Component({
  imports: [Paginator],
  template: `
    <erp-paginator
      [page]="page()"
      [pageSize]="pageSize()"
      [total]="total()"
      [pageSizes]="sizes()"
      [label]="label()"
      (pageChange)="requested.push($event)"
      (pageSizeChange)="sizesChosen.push($event)"
    />
    <button type="button" class="outside">Outside</button>
  `,
})
class Host {
  readonly page = signal<number | string>(1);
  readonly pageSize = signal<number | string>(25);
  readonly total = signal<number | string>(132);
  readonly sizes = signal<readonly number[]>([10, 25, 50, 100]);
  readonly label = signal<string | undefined>(undefined);
  readonly requested: number[] = [];
  readonly sizesChosen: number[] = [];
}

describe('Paginator', () => {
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

  const range = () => document.querySelector('erp-paginator .range')?.textContent?.trim();
  const button = (name: string) => document.querySelector<HTMLButtonElement>(`erp-paginator button[aria-label="${name}"]`);
  const buttonNames = () => [...document.querySelectorAll('erp-paginator .buttons button')].map((found) => found.getAttribute('aria-label'));
  const size = () => document.querySelector<HTMLButtonElement>('erp-paginator erp-select .trigger');
  const options = () => [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="option"]')];

  describe('the range', () => {
    it('says which rows are on screen, of how many', async () => {
      await render();

      expect(range()).toBe('1–25 of 132');
    });

    it('follows the page and the size, and ends at the last row on the last page', async () => {
      const { fixture, host } = await render();

      host.page.set(3);
      fixture.detectChanges();
      expect(range()).toBe('51–75 of 132');

      host.page.set(6);
      fixture.detectChanges();
      expect(range()).toBe('126–132 of 132');

      host.pageSize.set(50);
      host.page.set(2);
      fixture.detectChanges();
      expect(range()).toBe('51–100 of 132');
    });

    it('writes big numbers for the language of the application', async () => {
      const { fixture, host } = await render();

      host.total.set(12_345);
      fixture.detectChanges();

      expect(range()).toBe('1–25 of 12,345');
    });

    it('shows a page beyond the last as the last, and never asks for one', async () => {
      const { fixture, host } = await render();

      host.page.set(99);
      fixture.detectChanges();

      expect(range()).toBe('126–132 of 132');
      expect(button('Next page')?.disabled).toBe(true);
      expect(button('Last page')?.disabled).toBe(true);
    });

    it('is read out politely, whole, when it changes', async () => {
      await render();
      const live = document.querySelector('erp-paginator .range') as HTMLElement;

      expect(live.getAttribute('aria-live')).toBe('polite');
      expect(live.getAttribute('aria-atomic')).toBe('true');
    });

    it.each([
      [5, '5 results'],
      [25, '25 results'],
      [1, '1 result'],
      [0, 'No results'],
    ])('says only the count when there are %s rows, which fit one page', async (total, expected) => {
      const { fixture, host } = await render();

      host.total.set(total);
      fixture.detectChanges();

      expect(range()).toBe(expected);
      expect(document.querySelector('erp-paginator .buttons')).toBeNull();
      expect(document.querySelector('erp-paginator erp-select')).toBeNull();
    });

    it('takes what makes no sense for something that does', async () => {
      const { fixture, host } = await render();

      host.page.set('abc');
      host.pageSize.set(-4);
      host.total.set('soon');
      fixture.detectChanges();

      expect(range()).toBe('No results');
    });
  });

  describe('the buttons', () => {
    it('are the first, previous, next and last page, in that order, each named', async () => {
      await render();

      expect(buttonNames()).toEqual(['First page', 'Previous page', 'Next page', 'Last page']);
    });

    it('cannot go back from the first page', async () => {
      await render();

      expect(button('First page')?.disabled).toBe(true);
      expect(button('Previous page')?.disabled).toBe(true);
      expect(button('Next page')?.disabled).toBe(false);
      expect(button('Last page')?.disabled).toBe(false);
    });

    it('cannot go on from the last page', async () => {
      const { fixture, host } = await render();

      host.page.set(6);
      fixture.detectChanges();

      expect(button('First page')?.disabled).toBe(false);
      expect(button('Previous page')?.disabled).toBe(false);
      expect(button('Next page')?.disabled).toBe(true);
      expect(button('Last page')?.disabled).toBe(true);
    });

    it('can go anywhere from the middle', async () => {
      const { fixture, host } = await render();
      host.page.set(3);
      fixture.detectChanges();

      for (const name of ['First page', 'Previous page', 'Next page', 'Last page']) {
        expect(button(name)?.disabled).toBe(false);
      }
    });

    it('ask for the page they lead to', async () => {
      const { fixture, host } = await render();
      host.page.set(3);
      fixture.detectChanges();

      button('Next page')?.click();
      button('Previous page')?.click();
      button('First page')?.click();
      button('Last page')?.click();

      expect(host.requested).toEqual([4, 2, 1, 6]);
    });

    it('ask for nothing when there is nowhere to go', async () => {
      const { host } = await render();

      button('Previous page')?.click();
      button('First page')?.click();

      expect(host.requested).toEqual([]);
    });

    it('are icon buttons that are named, not words, and not part of the text', async () => {
      await render();

      for (const found of document.querySelectorAll('erp-paginator .buttons button')) {
        expect(found.textContent?.trim()).toBe('');
        expect(found.getAttribute('aria-label')).toBeTruthy();
      }
    });
  });

  describe('the page size', () => {
    it('is a control named "Rows per page", showing the size', async () => {
      await render();

      expect(size()?.getAttribute('aria-label')).toBe('Rows per page: 25');
    });

    it('offers the sizes, and the current one even when it is not among them', async () => {
      const { fixture, host } = await render();
      host.pageSize.set(30);
      fixture.detectChanges();

      size()?.click();
      await settle();

      expect(options().map((option) => option.textContent?.trim())).toEqual(['10', '25', '30', '50', '100']);
    });

    it('says what the person chose, and nothing for the size that is already there', async () => {
      const { host } = await render();

      size()?.click();
      await settle();
      options()[2].click();
      await settle();
      expect(host.sizesChosen).toEqual([50]);

      size()?.click();
      await settle();
      options()[1].click();
      await settle();
      expect(host.sizesChosen).toEqual([50]);
    });

    it('is left out in a narrow space by the stylesheet, not by the markup, so the arrows are all that is left', async () => {
      await render();

      // A container query cannot be run here; what can be shown is that the control is in the markup to be hidden by it.
      expect(document.querySelector('erp-paginator .size')).not.toBeNull();
    });
  });

  describe('the focus', () => {
    it('goes to the button on the other side when the one pressed has taken the person to the end', async () => {
      const { fixture, host } = await render();
      host.page.set(5);
      fixture.detectChanges();
      button('Next page')?.focus();

      button('Next page')?.click();
      host.page.set(6);
      fixture.detectChanges();
      await settle();

      expect(document.activeElement).toBe(button('Previous page'));
    });

    it('goes to Next when the person has been taken to the first page', async () => {
      const { fixture, host } = await render();
      host.page.set(2);
      fixture.detectChanges();
      button('Previous page')?.focus();

      button('Previous page')?.click();
      host.page.set(1);
      fixture.detectChanges();
      await settle();

      expect(document.activeElement).toBe(button('Next page'));
    });

    it('stays where it is while the button is still usable', async () => {
      const { fixture, host } = await render();
      host.page.set(2);
      fixture.detectChanges();
      button('Next page')?.focus();

      button('Next page')?.click();
      host.page.set(3);
      fixture.detectChanges();
      await settle();

      expect(document.activeElement).toBe(button('Next page'));
    });

    it('is not taken from somewhere else', async () => {
      const { fixture, host } = await render();
      host.page.set(5);
      fixture.detectChanges();
      button('Next page')?.click();
      document.querySelector<HTMLElement>('.outside')?.focus();

      host.page.set(6);
      fixture.detectChanges();
      await settle();

      expect(document.activeElement).toBe(document.querySelector('.outside'));
    });
  });

  it('is a navigation landmark that is named, and takes a name of its own', async () => {
    const { fixture, host } = await render();
    const nav = () => document.querySelector('erp-paginator nav');

    expect(nav()?.getAttribute('aria-label')).toBe('Pagination');

    host.label.set('Companies pages');
    fixture.detectChanges();
    expect(nav()?.getAttribute('aria-label')).toBe('Companies pages');
  });

  it('has no accessibility violations on the first page, in the middle, on the last, and with only a count', async () => {
    const { fixture, host, element } = await render();
    await expectNoAxeViolations(element);

    host.page.set(3);
    fixture.detectChanges();
    await expectNoAxeViolations(element);

    host.page.set(6);
    fixture.detectChanges();
    await expectNoAxeViolations(element);

    host.total.set(7);
    fixture.detectChanges();
    await expectNoAxeViolations(element);

    host.total.set(0);
    fixture.detectChanges();
    await expectNoAxeViolations(element);
  });
});
