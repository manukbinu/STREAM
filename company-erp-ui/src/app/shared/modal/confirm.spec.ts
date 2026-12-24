import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../testing/axe';
import { DEFAULT_UI_TEXT } from '../ui-text';
import { ConfirmService, ModalService } from './modal-service';
import type { ConfirmOptions } from './modal-types';

describe('ConfirmService', () => {
  let confirm: ConfirmService;

  const one = <T extends HTMLElement = HTMLElement>(selector: string) => document.querySelector(`.cdk-overlay-container ${selector}`) as T;
  const buttons = () => [...document.querySelectorAll<HTMLButtonElement>('.cdk-overlay-container [role="alertdialog"] .footer button')];
  const labelled = (label: string) => buttons().find((button) => button.textContent?.trim() === label) as HTMLButtonElement;

  async function settle() {
    for (let round = 0; round < 10; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
  }

  async function ask(options: Partial<ConfirmOptions> = {}) {
    const answer = confirm.ask({ title: 'Delete company?', message: 'Its branches are deleted too.', ...options });
    await settle();
    return answer;
  }

  beforeEach(() => {
    vi.spyOn(window, 'scrollTo').mockImplementation(() => undefined);
    vi.spyOn(window, 'scroll').mockImplementation(() => undefined);
    confirm = TestBed.inject(ConfirmService);
  });

  afterEach(async () => {
    TestBed.inject(ModalService).closeAll();
    await settle();
    vi.restoreAllMocks();
  });

  it('is an alert dialog: named by its question and described by its message', async () => {
    void ask();
    await settle();

    const dialog = one('[role="alertdialog"]');
    expect(document.getElementById(dialog.getAttribute('aria-labelledby') as string)?.textContent?.trim()).toBe('Delete company?');
    expect(document.getElementById(dialog.getAttribute('aria-describedby') as string)?.textContent?.trim()).toBe('Its branches are deleted too.');
    expect(dialog.getAttribute('aria-modal')).toBe('true');
  });

  it('lists what it is about, one thing to a line, as a part of its description', async () => {
    void ask({ title: 'Complete?', message: 'Look at these first.', points: ['Not checked yet.', 'The price is 0.'] });
    await settle();

    const description = document.getElementById(one('[role="alertdialog"]').getAttribute('aria-describedby') as string) as HTMLElement;
    expect(description.querySelector('.message')?.textContent).toBe('Look at these first.');
    expect([...description.querySelectorAll('li')].map((point) => point.textContent)).toEqual(['Not checked yet.', 'The price is 0.']);
    await expectNoAxeViolations(one('[role="alertdialog"]'));
  });

  it('has no close button: the answer is one of the buttons', async () => {
    void ask();
    await settle();

    expect(one('.close')).toBeNull();
  });

  describe('the answer', () => {
    it('is yes when the confirming button is pressed', async () => {
      const answer = ask({ confirmLabel: 'Delete' });
      await settle();

      labelled('Delete').click();

      expect(await answer).toBe(true);
    });

    it('is no when the other button is pressed', async () => {
      const answer = ask({ cancelLabel: 'Keep it' });
      await settle();

      labelled('Keep it').click();

      expect(await answer).toBe(false);
    });

    it('is no when Escape is pressed', async () => {
      const answer = ask();
      await settle();

      document.body.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));

      expect(await answer).toBe(false);
    });

    it('is no when the dimmed page is clicked', async () => {
      const answer = ask();
      await settle();

      const scrim = one('.scrim');
      scrim.dispatchEvent(new Event('pointerdown', { bubbles: true }));
      scrim.dispatchEvent(new MouseEvent('click', { bubbles: true }));

      expect(await answer).toBe(false);
    });

    it('leaves nothing on the page afterwards', async () => {
      const answer = ask();
      await settle();

      labelled(DEFAULT_UI_TEXT.confirm).click();
      await answer;
      await settle();

      expect(one('[role="alertdialog"]')).toBeNull();
      expect(TestBed.inject(ModalService).openCount()).toBe(0);
    });
  });

  describe('the words', () => {
    it('are Confirm and Cancel unless it is told otherwise, and come from UI_TEXT', async () => {
      void ask();
      await settle();

      expect(buttons().map((button) => button.textContent?.trim())).toEqual([DEFAULT_UI_TEXT.cancel, DEFAULT_UI_TEXT.confirm]);
    });

    it('are its own when it is given them', async () => {
      void ask({ confirmLabel: 'Delete', cancelLabel: 'Keep it' });
      await settle();

      expect(buttons().map((button) => button.textContent?.trim())).toEqual(['Keep it', 'Delete']);
    });
  });

  describe('which answer is the filled one, goes last and has focus', () => {
    const variants = () => buttons().map((button) => button.dataset['variant']);

    it('the confirming one for an ordinary question', async () => {
      void ask({ confirmLabel: 'Continue', cancelLabel: 'Not now' });
      await settle();

      expect(variants()).toEqual(['secondary', 'primary']);
      expect(document.activeElement).toBe(labelled('Continue'));
    });

    it('the safe one for a destructive question, so that Enter by reflex does no harm', async () => {
      void ask({ tone: 'danger', confirmLabel: 'Delete', cancelLabel: 'Keep it' });
      await settle();

      expect(buttons().map((button) => button.textContent?.trim())).toEqual(['Delete', 'Keep it']);
      expect(variants()).toEqual(['secondary', 'primary']);
      expect(document.activeElement).toBe(labelled('Keep it'));
    });

    it('the destructive one, in red, when the question says so', async () => {
      void ask({ tone: 'danger', emphasis: 'confirm', confirmLabel: 'Delete', cancelLabel: 'Keep it' });
      await settle();

      expect(buttons().map((button) => button.textContent?.trim())).toEqual(['Keep it', 'Delete']);
      expect(variants()).toEqual(['secondary', 'danger']);
      expect(document.activeElement).toBe(labelled('Delete'));
    });
  });

  it('has no accessibility violations', async () => {
    void ask({ tone: 'danger', confirmLabel: 'Delete', cancelLabel: 'Keep it' });
    await settle();

    await expectNoAxeViolations(one('[role="alertdialog"]'));
  });
});
