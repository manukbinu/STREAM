import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../testing/axe';
import { DEFAULT_UI_TEXT } from '../ui-text';
import { ConfirmService, ModalService } from './modal-service';
import type { ReasonOptions } from './modal-types';

describe('ConfirmService.askReason', () => {
  let confirm: ConfirmService;

  const one = <T extends HTMLElement = HTMLElement>(selector: string) => document.querySelector(`.cdk-overlay-container ${selector}`) as T;
  const buttons = () => [...document.querySelectorAll<HTMLButtonElement>('.cdk-overlay-container [role="alertdialog"] .footer button')];
  const labelled = (label: string) => buttons().find((button) => button.textContent?.trim() === label) as HTMLButtonElement;
  const box = () => one<HTMLTextAreaElement>('textarea');

  async function settle() {
    for (let round = 0; round < 10; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
  }

  async function ask(options: Partial<ReasonOptions> = {}) {
    const answer = confirm.askReason({ title: 'Reopen 2026?', message: 'Say why it is being reopened.', label: 'Reason', confirmLabel: 'Reopen', ...options });
    await settle();
    return answer;
  }

  async function type(text: string) {
    box().value = text;
    box().dispatchEvent(new Event('input', { bubbles: true }));
    await settle();
  }

  const pressEnter = (init: KeyboardEventInit) => box().dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, ...init }));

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

  it('is an alert dialog: named by its question and described by what is about to happen', async () => {
    void ask();
    await settle();

    const dialog = one('[role="alertdialog"]');
    expect(document.getElementById(dialog.getAttribute('aria-labelledby') as string)?.textContent?.trim()).toBe('Reopen 2026?');
    expect(document.getElementById(dialog.getAttribute('aria-describedby') as string)?.textContent?.trim()).toBe('Say why it is being reopened.');
    expect(dialog.getAttribute('aria-modal')).toBe('true');
  });

  it('starts with the cursor in the box for the reason, which is named and says it is required', async () => {
    void ask({ label: 'Reason for reopening' });
    await settle();

    expect(document.activeElement).toBe(box());
    expect(one<HTMLLabelElement>('label').textContent).toContain('Reason for reopening');
    expect(box().getAttribute('aria-required')).toBe('true');
    expect(one('.mark')).not.toBeNull();
  });

  describe('the answer that goes ahead', () => {
    it('cannot be given until a reason is written', async () => {
      void ask();
      await settle();

      expect(labelled('Reopen').disabled).toBe(true);

      await type('The auditors found a mistake.');

      expect(labelled('Reopen').disabled).toBe(false);
    });

    it('does not count spaces as a reason', async () => {
      void ask();
      await settle();

      await type('      ');

      expect(labelled('Reopen').disabled).toBe(true);

      await type('  x  ');
      expect(labelled('Reopen').disabled).toBe(false);

      await type('   ');
      expect(labelled('Reopen').disabled).toBe(true);
    });

    it('does nothing when pressed while it is switched off', async () => {
      const answer = ask();
      let settled = false;
      void answer.then(() => (settled = true));
      await settle();

      labelled('Reopen').click();
      await settle();

      expect(settled).toBe(false);
      expect(one('[role="alertdialog"]')).not.toBeNull();
    });

    it('is the reason, without the spaces round it', async () => {
      const answer = ask();
      await settle();
      await type('  The auditors found a mistake.\n');

      labelled('Reopen').click();

      expect(await answer).toBe('The auditors found a mistake.');
    });

    it('can be given from the keyboard with Ctrl or Cmd and Enter, when the reason is good enough', async () => {
      const answer = ask();
      await settle();

      pressEnter({ ctrlKey: true });
      await settle();
      expect(one('[role="alertdialog"]')).not.toBeNull();

      await type('A reason');
      pressEnter({ metaKey: true });

      expect(await answer).toBe('A reason');
    });

    it('is not what plain Enter does: that is a new line, as in any text area', async () => {
      void ask();
      await settle();
      await type('A reason');

      pressEnter({});
      await settle();

      expect(one('[role="alertdialog"]')).not.toBeNull();
    });
  });

  describe('how long a reason has to be', () => {
    it('is asked for, and said beside the box once the person has left it, until it is', async () => {
      void ask({ minLength: 10 });
      await settle();

      await type('Too short');
      expect(labelled('Reopen').disabled).toBe(true);
      box().dispatchEvent(new Event('blur'));
      await settle();
      expect(one('.error')?.textContent?.trim()).toBe('Reason must be at least 10 characters.');

      await type('Long enough, then');
      expect(labelled('Reopen').disabled).toBe(false);
      expect(one('.error')).toBeNull();
    });

    it('counts the characters that are not spaces round it', async () => {
      void ask({ minLength: 5 });
      await settle();

      await type('   abcd   ');
      expect(labelled('Reopen').disabled).toBe(true);

      await type('   abcde   ');
      expect(labelled('Reopen').disabled).toBe(false);
    });

    it('stops the box at its limit, and shows how much is left, when there is one', async () => {
      void ask({ maxLength: 40 });
      await settle();

      expect(box().getAttribute('maxlength')).toBe('40');
      expect(one('.counter')?.textContent).toContain('0 / 40');
    });

    it('has no limit and no counter otherwise', async () => {
      void ask();
      await settle();

      expect(box().hasAttribute('maxlength')).toBe(false);
      expect(one('.counter')).toBeNull();
    });
  });

  describe('giving up', () => {
    it('is null when Cancel is pressed, whatever was typed', async () => {
      const answer = ask();
      await settle();
      await type('Half of a reason');

      labelled(DEFAULT_UI_TEXT.cancel).click();

      expect(await answer).toBeNull();
    });

    it('is null when Escape is pressed, with no question about what was typed', async () => {
      const answer = ask();
      await settle();
      await type('Half of a reason');

      document.body.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));

      expect(await answer).toBeNull();
      await settle();
      expect(one('[role="alertdialog"]')).toBeNull();
    });

    it('is not done by a click on the dimmed page: what was typed is not thrown away by a stray click', async () => {
      void ask();
      await settle();
      await type('Half of a reason');

      const scrim = one('.scrim');
      scrim.dispatchEvent(new Event('pointerdown', { bubbles: true }));
      scrim.dispatchEvent(new MouseEvent('click', { bubbles: true }));
      await settle();

      expect(one('[role="alertdialog"]')).not.toBeNull();
      expect(box().value).toBe('Half of a reason');
    });
  });

  describe('the words', () => {
    it('are Confirm and Cancel unless it is told otherwise, and come from UI_TEXT', async () => {
      void ask({ confirmLabel: undefined });
      await settle();

      expect(buttons().map((button) => button.textContent?.trim())).toEqual([DEFAULT_UI_TEXT.cancel, DEFAULT_UI_TEXT.confirm]);
    });

    it('are its own when it is given them', async () => {
      void ask({ confirmLabel: 'Reopen the year', cancelLabel: 'Leave it closed' });
      await settle();

      expect(buttons().map((button) => button.textContent?.trim())).toEqual(['Leave it closed', 'Reopen the year']);
    });

    it('make the answer that goes ahead the filled one, and put it last', async () => {
      void ask();
      await settle();

      expect(buttons().map((button) => button.dataset['variant'])).toEqual(['secondary', 'primary']);
    });
  });

  it('leaves nothing on the page afterwards', async () => {
    const answer = ask();
    await settle();
    await type('Reason');

    labelled('Reopen').click();
    await answer;
    await settle();

    expect(one('[role="alertdialog"]')).toBeNull();
    expect(TestBed.inject(ModalService).openCount()).toBe(0);
  });

  it('is one question at a time: a second is refused, as it is for a yes-or-no question', async () => {
    void ask();
    await settle();

    await expect(confirm.askReason({ title: 'Another', message: 'Another question.', label: 'Reason' })).rejects.toThrow(/one question/i);
    expect(TestBed.inject(ModalService).openCount()).toBe(1);
  });

  it('has no accessibility violations', async () => {
    void ask({ minLength: 10, maxLength: 200 });
    await settle();

    await expectNoAxeViolations(one('[role="alertdialog"]'));
  });

  it('has no accessibility violations once something is wrong', async () => {
    void ask({ minLength: 10 });
    await settle();
    await type('short');
    box().dispatchEvent(new Event('blur'));
    await settle();

    await expectNoAxeViolations(one('[role="alertdialog"]'));
  });
});
