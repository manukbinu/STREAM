import { TestBed } from '@angular/core/testing';
import { ModalService } from '@erp/ui';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../../testing/axe';
import { KitFinancialSection } from './financial-section';

describe('KitFinancialSection', () => {
  const overlay = () => document.querySelector('.cdk-overlay-container') as HTMLElement;

  async function settle() {
    for (let round = 0; round < 10; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
  }

  async function render() {
    const fixture = TestBed.createComponent(KitFinancialSection);
    fixture.detectChanges();
    await settle();
    const element = fixture.nativeElement as HTMLElement;
    const demo = (name: string) => [...element.querySelectorAll<HTMLButtonElement>('.flows__item button')].find((button) => button.textContent?.trim() === name) as HTMLButtonElement;
    /** The field whose label is exactly `label` ("Start" is the first of the pair, not "Start date"). */
    const field = (label: string) => {
      const labelled = [...element.querySelectorAll<HTMLLabelElement>('label')].find((candidate) => candidate.textContent?.trim() === label);
      return element.querySelector(`#${labelled?.htmlFor}`) as HTMLInputElement;
    };
    return { fixture, element, demo, field, result: () => element.querySelector('.result')?.textContent?.trim() };
  }

  beforeEach(() => {
    vi.spyOn(window, 'scrollTo').mockImplementation(() => undefined);
    vi.spyOn(window, 'scroll').mockImplementation(() => undefined);
  });

  afterEach(async () => {
    TestBed.inject(ModalService).closeAll();
    await settle();
    vi.restoreAllMocks();
  });

  it('has a card for each of the three things the stage added to the library', async () => {
    const { element } = await render();

    expect([...element.querySelectorAll(':scope > erp-card')].map((card) => card.querySelector('.title')?.textContent?.trim())).toEqual([
      'Date picker',
      'A question answered in words',
      'Where a year or a period stands',
    ]);
  });

  describe('the date picker', () => {
    it('shows what is wrong with the fields it says are wrong, including what the server said, as a form does after Save', async () => {
      const { element } = await render();

      const messages = [...element.querySelectorAll('.error')].map((error) => error.textContent?.trim());
      expect(messages).toContain('Start date, left empty is required.');
      expect(messages).toContain('Choose a date from 1 Jan 2026 to 31 Dec 2026.');
      expect(messages).toContain('Choose a date on or after 1 Jan 2026.');
      expect(messages).toContain('Another year already covers these dates.');
    });

    it('shows a read-only date in full, and a date that is not set as a dash', async () => {
      const { element } = await render();

      const values = [...element.querySelectorAll('.field[data-readonly] .value')].map((value) => value.textContent?.replace(/\s+/g, ' ').trim());
      expect(values).toEqual(['31 December 2026', '—Not set']);
    });

    it('has a field of every size', async () => {
      const { element } = await render();

      // Nine wells of the states (two of them are read-only and have none), then the three sizes, then the two of the pair.
      expect([...element.querySelectorAll('.well')].map((well) => well.getAttribute('data-size')).slice(-5, -2)).toEqual(['sm', 'md', 'lg']);
    });

    it('lets the end follow the start: the end cannot come before it', async () => {
      const { element, field, fixture } = await render();
      expect(field('End').getAttribute('min')).toBe('2026-04-01');

      field('Start').value = '2026-05-15';
      field('Start').dispatchEvent(new Event('input', { bubbles: true }));
      await settle();
      fixture.detectChanges();
      field('End').dispatchEvent(new Event('blur'));
      await settle();

      expect(field('End').getAttribute('min')).toBe('2026-05-15');
      const messages = [...element.querySelectorAll('.error')].map((error) => error.textContent?.trim());
      expect(messages).toContain('Choose a date on or after 15 May 2026.');
    });
  });

  describe('the question answered in words', () => {
    const dialog = () => overlay().querySelector('[role="alertdialog"]') as HTMLElement | null;
    const box = () => overlay().querySelector('textarea') as HTMLTextAreaElement;
    const footer = (label: string) => [...overlay().querySelectorAll<HTMLButtonElement>('.footer button')].find((button) => button.textContent?.trim() === label) as HTMLButtonElement;

    it('asks, and reports the reason it was given', async () => {
      const { demo, result, fixture } = await render();

      demo('Ask for a reason').click();
      await settle();
      expect(dialog()).not.toBeNull();
      expect(footer('Reopen').disabled).toBe(true);

      box().value = 'The auditors found a mistake.';
      box().dispatchEvent(new Event('input', { bubbles: true }));
      await settle();
      footer('Reopen').click();
      await settle();
      fixture.detectChanges();

      expect(dialog()).toBeNull();
      expect(result()).toBe('Ask for a reason: the reason was "The auditors found a mistake.".');
    });

    it('reports that it was cancelled', async () => {
      const { demo, result, fixture } = await render();

      demo('Ask for a reason').click();
      await settle();
      footer('Cancel').click();
      await settle();
      fixture.detectChanges();

      expect(result()).toBe('Ask for a reason: cancelled, nothing reopened.');
    });

    it('can ask for a longer reason, with a limit and a counter', async () => {
      const { demo } = await render();

      demo('Ask for a reason of at least 20 characters').click();
      await settle();

      expect(box().getAttribute('maxlength')).toBe('200');
      expect(overlay().querySelector('.counter')?.textContent).toContain('0 / 200');
      box().value = 'Too short';
      box().dispatchEvent(new Event('input', { bubbles: true }));
      await settle();
      expect(footer('Reopen').disabled).toBe(true);
    });
  });

  describe('where a year or a period stands', () => {
    it('says each of the four statuses with a word, a drawing and a tone of its own', async () => {
      const { element } = await render();

      const badges = [...element.querySelectorAll('.statuses erp-status-badge')];
      expect(badges.map((badge) => badge.textContent?.trim())).toEqual(['Draft', 'Open', 'Closed', 'Locked']);
      expect(badges.map((badge) => badge.getAttribute('data-tone'))).toEqual(['neutral', 'success', 'warning', 'danger']);
      expect(badges.every((badge) => badge.querySelector('erp-icon svg') !== null)).toBe(true);
    });

    it('shows the four actions that move a year along, every one of them raised and none of them the filled one', async () => {
      const { element } = await render();

      const buttons = [...element.querySelectorAll<HTMLButtonElement>('.actions button')];
      expect(buttons.map((button) => button.textContent?.trim())).toEqual(['Open year', 'Close year', 'Lock year', 'Reopen year']);
      expect(buttons.map((button) => button.dataset['variant'])).toEqual(['secondary', 'secondary', 'secondary', 'secondary']);
    });
  });

  it('has no accessibility violations', async () => {
    const { element } = await render();

    await expectNoAxeViolations(element);
  });
});
