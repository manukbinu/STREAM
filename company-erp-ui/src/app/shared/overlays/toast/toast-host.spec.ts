import { Component, Type, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { OverlayContainer } from '@angular/cdk/overlay';
import { ModalService } from '../../modal/modal-service';
import { DEFAULT_UI_TEXT } from '../../ui-text';
import { MAX_LEAVE_MS } from '../internal/leave';
import { MAX_TOASTS, NotificationService } from './notification-service';
import { ToastHost } from './toast-host';
import { MIN_TIME_LEFT_MS } from './toast';

/** A page that is not the host, with something to keep focus in, to show focus coming back. */
@Component({
  imports: [ToastHost],
  template: `
    <button type="button" class="elsewhere">Elsewhere</button>
    <erp-toast-host />
  `,
})
class Page {}

/** Two hosts, drawn one after the other, either of which can go. */
@Component({
  imports: [ToastHost],
  template: '@if (a()) { <erp-toast-host class="a" /> } @if (b()) { <erp-toast-host class="b" /> }',
})
class TwoHosts {
  readonly a = signal(true);
  readonly b = signal(true);
}

describe('ToastHost', () => {
  let notifications: NotificationService;

  /** Lets what was just done be drawn: the host renders in a first pass, and the live regions follow in a second. */
  async function settle() {
    for (let round = 0; round < 6; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
  }

  async function render<T extends Page | TwoHosts = Page>(component: Type<T> = Page as Type<T>) {
    const fixture = TestBed.createComponent(component);
    fixture.detectChanges();
    await settle();
    return fixture;
  }

  const shown = () => [...document.querySelectorAll<HTMLElement>('erp-toast')];
  const live = (role: 'status' | 'alert') => document.body.querySelector<HTMLElement>(`.announcer [role="${role}"]`) as HTMLElement;
  const button = (toast: HTMLElement, name: string) =>
    [...toast.querySelectorAll('button')].find((candidate) => candidate.textContent?.trim() === name || candidate.getAttribute('aria-label') === name) as HTMLButtonElement;

  beforeEach(() => {
    vi.useFakeTimers();
    notifications = TestBed.inject(NotificationService);
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  describe('drawing', () => {
    it('draws nothing while there is nothing to say, and has its live regions ready before the first toast', async () => {
      await render();

      expect(shown()).toHaveLength(0);
      expect(document.querySelector<HTMLElement>('.toasts')?.hidden).toBe(true);
      expect(live('status').textContent?.trim()).toBe('');
      expect(live('alert').textContent?.trim()).toBe('');
    });

    it('draws a toast with its tone, title, message and a way to dismiss it', async () => {
      await render();

      notifications.show({ tone: 'success', title: 'Saved', message: 'Company added' });
      await settle();

      const [toast] = shown();
      expect(toast.dataset['tone']).toBe('success');
      expect(toast.querySelector('.title')?.textContent).toBe('Saved');
      expect(toast.querySelector('.message')?.textContent).toBe('Company added');
      expect(button(toast, DEFAULT_UI_TEXT.dismissNotification)).toBeDefined();
      expect(document.querySelector<HTMLElement>('.toasts')?.hidden).toBe(false);
    });

    it('names the region the toasts are in', async () => {
      await render();
      notifications.info('Hello');
      await settle();

      const region = document.querySelector('.toasts') as HTMLElement;
      expect(region.getAttribute('role')).toBe('region');
      expect(region.getAttribute('aria-label')).toBe(DEFAULT_UI_TEXT.notifications);
    });

    it('gives each tone an icon of its own, so the tone is never colour alone', async () => {
      await render();
      notifications.show({ tone: 'info', message: 'one' });
      notifications.show({ tone: 'success', message: 'two' });
      notifications.show({ tone: 'warning', message: 'three' });
      notifications.show({ tone: 'danger', message: 'four' });
      await settle();

      const drawings = shown().map((toast) => toast.querySelector('erp-icon svg')?.innerHTML ?? '');
      expect(drawings.every((drawing) => drawing.length > 0)).toBe(true);
      expect(new Set(drawings).size).toBe(4);
    });

    it('draws the toasts oldest first, and never more than the service allows', async () => {
      await render();

      for (let index = 0; index < MAX_TOASTS; index++) {
        notifications.info(`toast ${index}`);
      }
      await settle();
      expect(shown().map((toast) => toast.querySelector('.message')?.textContent)).toEqual(['toast 0', 'toast 1', 'toast 2', 'toast 3']);

      notifications.info('toast 4');
      await settle();
      vi.advanceTimersByTime(MAX_LEAVE_MS);
      await settle();
      expect(shown().map((toast) => toast.querySelector('.message')?.textContent)).toEqual(['toast 1', 'toast 2', 'toast 3', 'toast 4']);
    });

    it('lets a dismissed toast fade out where it is, so the others do not jump, and then removes it', async () => {
      await render();
      const first = notifications.info('first');
      notifications.info('second');
      await settle();

      notifications.dismiss(first);
      await settle();
      expect(shown()).toHaveLength(2);
      expect(shown()[0].hasAttribute('data-leaving')).toBe(true);
      expect(shown()[1].hasAttribute('data-leaving')).toBe(false);

      vi.advanceTimersByTime(MAX_LEAVE_MS);
      await settle();
      expect(shown().map((toast) => toast.querySelector('.message')?.textContent)).toEqual(['second']);
    });

    it('removes a toast when its exit animation ends', async () => {
      await render();
      const id = notifications.info('going');
      await settle();

      notifications.dismiss(id);
      await settle();
      shown()[0].dispatchEvent(new Event('animationend'));
      await settle();

      expect(shown()).toHaveLength(0);
    });
  });

  describe('time', () => {
    it('dismisses a toast by itself after its duration', async () => {
      await render();
      notifications.info('Gone soon', { duration: 3000 });
      await settle();

      vi.advanceTimersByTime(2999);
      await settle();
      expect(notifications.toasts()).toHaveLength(1);

      vi.advanceTimersByTime(1);
      await settle();
      expect(notifications.toasts()).toHaveLength(0);
    });

    it('keeps a toast with no duration until someone dismisses it', async () => {
      await render();
      notifications.info('Stays', { duration: null });
      await settle();

      vi.advanceTimersByTime(10 * 60_000);
      await settle();

      expect(notifications.toasts()).toHaveLength(1);
    });

    it('stops the clock while the pointer is over the toast, and goes on with the time that was left when it leaves', async () => {
      await render();
      notifications.info('Reading', { duration: 5000 });
      await settle();

      vi.advanceTimersByTime(1000);
      shown()[0].dispatchEvent(new Event('pointerenter'));
      vi.advanceTimersByTime(60_000);
      await settle();
      expect(notifications.toasts()).toHaveLength(1);

      shown()[0].dispatchEvent(new Event('pointerleave'));
      vi.advanceTimersByTime(3999);
      await settle();
      expect(notifications.toasts()).toHaveLength(1);

      vi.advanceTimersByTime(1);
      await settle();
      expect(notifications.toasts()).toHaveLength(0);
    });

    it('leaves a moment to finish reading when the pointer leaves almost at the end', async () => {
      await render();
      notifications.info('Nearly gone', { duration: 5000 });
      await settle();

      vi.advanceTimersByTime(4900);
      shown()[0].dispatchEvent(new Event('pointerenter'));
      shown()[0].dispatchEvent(new Event('pointerleave'));
      vi.advanceTimersByTime(MIN_TIME_LEFT_MS - 1);
      await settle();
      expect(notifications.toasts()).toHaveLength(1);

      vi.advanceTimersByTime(1);
      await settle();
      expect(notifications.toasts()).toHaveLength(0);
    });

    it('stops the clock while the keyboard focus is inside the toast, and restarts it when focus leaves', async () => {
      await render();
      notifications.info('Focused', { duration: 4000, action: { label: 'Undo', run: () => undefined } });
      await settle();
      const [toast] = shown();

      button(toast, 'Undo').focus();
      vi.advanceTimersByTime(60_000);
      await settle();
      expect(notifications.toasts()).toHaveLength(1);

      (document.querySelector('.elsewhere') as HTMLElement).focus();
      vi.advanceTimersByTime(4000);
      await settle();
      expect(notifications.toasts()).toHaveLength(0);
    });

    it('does not restart the clock while the pointer is still over a toast that focus has left', async () => {
      await render();
      notifications.info('Both', { duration: 4000, action: { label: 'Undo', run: () => undefined } });
      await settle();
      const [toast] = shown();

      toast.dispatchEvent(new Event('pointerenter'));
      button(toast, 'Undo').focus();
      (document.querySelector('.elsewhere') as HTMLElement).focus();
      vi.advanceTimersByTime(60_000);
      await settle();

      expect(notifications.toasts()).toHaveLength(1);
    });
  });

  describe('dismissing', () => {
    it('dismisses with the close button', async () => {
      await render();
      notifications.info('Close me', { duration: null });
      await settle();

      button(shown()[0], DEFAULT_UI_TEXT.dismissNotification).click();
      await settle();

      expect(notifications.toasts()).toHaveLength(0);
    });

    it('dismisses with Escape when focus is in the toast, and nobody else hears that Escape', async () => {
      await render();
      notifications.info('Escape me', { duration: null, action: { label: 'Undo', run: () => undefined } });
      await settle();
      const heard = vi.fn();
      document.body.addEventListener('keydown', heard);

      button(shown()[0], 'Undo').focus();
      const event = new KeyboardEvent('keydown', { key: 'Escape', bubbles: true, cancelable: true });
      button(shown()[0], 'Undo').dispatchEvent(event);
      await settle();
      document.body.removeEventListener('keydown', heard);

      expect(notifications.toasts()).toHaveLength(0);
      expect(heard).not.toHaveBeenCalled();
      expect(event.defaultPrevented).toBe(true);
    });

    it('gives focus back to what had it before it went into the toast', async () => {
      await render();
      const elsewhere = document.querySelector('.elsewhere') as HTMLButtonElement;
      notifications.info('Back', { duration: null });
      await settle();

      elsewhere.focus();
      button(shown()[0], DEFAULT_UI_TEXT.dismissNotification).focus();
      expect(document.activeElement).not.toBe(elsewhere);
      button(shown()[0], DEFAULT_UI_TEXT.dismissNotification).click();
      await settle();

      expect(document.activeElement).toBe(elsewhere);
    });

    it('runs the action, then dismisses the toast', async () => {
      await render();
      const run = vi.fn();
      notifications.info('Deleted', { duration: null, action: { label: 'Undo', run } });
      await settle();

      button(shown()[0], 'Undo').click();
      await settle();

      expect(run).toHaveBeenCalledTimes(1);
      expect(notifications.toasts()).toHaveLength(0);
    });

    it('dismisses even when the action throws, and the error is reported, not swallowed', async () => {
      const reported = vi.spyOn(console, 'error').mockImplementation(() => undefined);
      await render();
      notifications.info('Oops', {
        duration: null,
        action: {
          label: 'Undo',
          run: () => {
            throw new Error('nope');
          },
        },
      });
      await settle();

      button(shown()[0], 'Undo').click();
      await settle();

      expect(reported).toHaveBeenCalled();
      expect(notifications.toasts()).toHaveLength(0);
      reported.mockRestore();
    });
  });

  describe('announcing', () => {
    it('says information and success politely, and warnings and errors assertively, each in a region that was already there', async () => {
      await render();
      const polite = live('status');
      const assertive = live('alert');

      notifications.info('Polite one');
      notifications.success('Polite two');
      notifications.warning('Careful');
      notifications.error('Broken');
      await settle();

      expect([...polite.querySelectorAll('p')].map((line) => line.textContent)).toEqual(['Polite one', 'Polite two']);
      expect([...assertive.querySelectorAll('p')].map((line) => line.textContent)).toEqual(['Careful', 'Broken']);
      // The same elements: a region that is created together with its text may not be announced at all.
      expect(live('status')).toBe(polite);
      expect(live('alert')).toBe(assertive);
    });

    it('reads the title before the message', async () => {
      await render();

      notifications.show({ title: 'Saved', message: 'Company added' });
      await settle();

      expect(live('status').textContent?.trim()).toBe('Saved. Company added');
    });

    it('only announces what is added, not everything again, and takes the text away with the toast', async () => {
      await render();

      expect(live('status').getAttribute('aria-atomic')).toBe('false');
      expect(live('alert').getAttribute('aria-atomic')).toBe('false');

      const id = notifications.info('One');
      await settle();
      notifications.dismiss(id);
      await settle();

      expect(live('status').textContent?.trim()).toBe('');
    });

    it('does not make the toasts on screen live, so they are not read a second time', async () => {
      await render();
      notifications.error('Not live');
      await settle();

      expect(shown()[0].closest('[aria-live], [role="alert"], [role="status"]')).toBeNull();
    });

    it('keeps its live regions in <body>, where an open modal does not hide them from screen readers', async () => {
      vi.useRealTimers();
      vi.spyOn(window, 'scrollTo').mockImplementation(() => undefined);
      const fixture = await render();
      const announcer = document.querySelector('.announcer') as HTMLElement;
      expect(announcer.parentElement).toBe(document.body);
      expect(fixture.nativeElement.contains(announcer)).toBe(false);

      @Component({ template: '<p>A modal</p>' })
      class Content {}
      TestBed.inject(ModalService).open(Content, { title: 'A modal' });
      await settle();

      // The dialog hides every other child of <body>... except those that say they are live.
      expect(fixture.nativeElement.getAttribute('aria-hidden')).toBe('true');
      expect(announcer.hasAttribute('aria-hidden')).toBe(false);
      expect(announcer.closest('[aria-hidden="true"]')).toBeNull();

      TestBed.inject(ModalService).closeAll();
      await settle();
      vi.restoreAllMocks();
    });

    it('takes its live regions out of <body> when it goes', async () => {
      const fixture = await render();
      expect(document.querySelector('.announcer')).not.toBeNull();

      fixture.destroy();

      expect(document.querySelector('.announcer')).toBeNull();
    });
  });

  describe('the top layer', () => {
    /** jsdom has no popover API: these stand in for it, and record what the host did with the layer. */
    let calls: string[];
    let blurOnHide: boolean;

    beforeEach(() => {
      calls = [];
      blurOnHide = false;
      Object.defineProperty(HTMLElement.prototype, 'showPopover', {
        configurable: true,
        value() {
          calls.push('show');
        },
      });
      Object.defineProperty(HTMLElement.prototype, 'hidePopover', {
        configurable: true,
        value() {
          calls.push('hide');
          // The browser takes the focus out of a popover that is put away.
          if (blurOnHide && this.contains(document.activeElement)) {
            (document.activeElement as HTMLElement).blur();
          }
        },
      });
    });

    afterEach(() => {
      delete (HTMLElement.prototype as { showPopover?: unknown }).showPopover;
      delete (HTMLElement.prototype as { hidePopover?: unknown }).hidePopover;
    });

    it('is a popover that nothing closes by itself, so that it is in the top layer where the modals are', async () => {
      await render();

      expect(document.querySelector('.toasts')?.getAttribute('popover')).toBe('manual');
    });

    it('is shown with the first toast, raised with each new one, and put away when there is nothing left', async () => {
      await render();
      calls.length = 0;

      const first = notifications.info('one', { duration: null });
      await settle();
      expect(calls).toEqual(['hide', 'show']);

      calls.length = 0;
      const second = notifications.info('two', { duration: null });
      await settle();
      expect(calls).toEqual(['hide', 'show']);

      // Dismissing one is not a new toast: nothing is raised for it.
      calls.length = 0;
      notifications.dismiss(first);
      await settle();
      expect(calls).toEqual([]);

      notifications.dismiss(second);
      vi.advanceTimersByTime(MAX_LEAVE_MS);
      await settle();
      expect(calls.at(-1)).toBe('hide');
      expect(calls).not.toContain('show');
    });

    it('is raised again when a modal opens over toasts that are still there, but not for a tooltip, which is above a toast', async () => {
      await render();
      notifications.info('Staying', { duration: null });
      await settle();
      const container = TestBed.inject(OverlayContainer).getContainerElement();
      calls.length = 0;

      const modal = document.createElement('div');
      modal.innerHTML = '<erp-modal></erp-modal>';
      container.append(modal);
      await settle();
      expect(calls).toEqual(['hide', 'show']);

      calls.length = 0;
      const tooltip = document.createElement('div');
      tooltip.innerHTML = '<erp-tooltip-panel></erp-tooltip-panel>';
      container.append(tooltip);
      await settle();
      expect(calls).toEqual([]);
    });

    it('stops watching the overlays when there are no toasts to keep above them', async () => {
      await render();
      const id = notifications.info('Gone', { duration: null });
      await settle();
      notifications.dismiss(id);
      vi.advanceTimersByTime(MAX_LEAVE_MS);
      await settle();
      calls.length = 0;

      TestBed.inject(OverlayContainer).getContainerElement().append(document.createElement('div'));
      await settle();

      expect(calls).toEqual([]);
    });

    it('gives the focus back to what had it when the layer is raised', async () => {
      await render();
      notifications.info('Has focus', { duration: null, action: { label: 'Undo', run: () => undefined } });
      await settle();
      const undo = button(shown()[0], 'Undo');
      undo.focus();
      blurOnHide = true;

      notifications.info('Another', { duration: null });
      await settle();

      expect(document.activeElement).toBe(undo);
    });

    it('does nothing about it where the browser has no popover, and the layer scale does the work', async () => {
      delete (HTMLElement.prototype as { showPopover?: unknown }).showPopover;
      delete (HTMLElement.prototype as { hidePopover?: unknown }).hidePopover;
      await render();

      notifications.info('Plain');
      await settle();

      expect(shown()).toHaveLength(1);
      expect(calls).toEqual([]);
    });
  });

  describe('more than one host', () => {
    it('lets only the first one draw, so a toast is never shown, announced or timed twice', async () => {
      await render(TwoHosts);
      notifications.info('Once');
      await settle();

      expect(shown()).toHaveLength(1);
      expect(document.querySelectorAll('.announcer')).toHaveLength(1);
      expect(live('status').querySelectorAll('p')).toHaveLength(1);
    });

    it('lets the next one take over when the first goes', async () => {
      const fixture = await render(TwoHosts);
      const element: HTMLElement = fixture.nativeElement;
      notifications.info('Take over', { duration: null });
      await settle();
      expect(element.querySelectorAll('erp-toast-host.a erp-toast')).toHaveLength(1);
      expect(element.querySelectorAll('erp-toast-host.b erp-toast')).toHaveLength(0);

      fixture.componentInstance.a.set(false);
      fixture.detectChanges();
      await settle();

      expect(element.querySelectorAll('erp-toast-host.b erp-toast')).toHaveLength(1);
      expect(shown()).toHaveLength(1);
      expect(document.querySelectorAll('.announcer')).toHaveLength(1);
    });
  });

  describe('accessibility', () => {
    it('has no axe violations with a toast of every tone, one with an action, and the live regions', async () => {
      vi.useRealTimers();
      await render();

      notifications.show({ tone: 'info', title: 'Information', message: 'Your changes are saved automatically.', duration: null });
      notifications.show({ tone: 'success', message: 'Company added.', duration: null });
      notifications.show({ tone: 'warning', message: 'This period closes tomorrow.', duration: null, action: { label: 'View', run: () => undefined } });
      notifications.show({ tone: 'danger', title: 'Not saved', message: 'The company could not be saved.', duration: null });
      await settle();

      await expectNoAxeViolations(document.body);
    });

    it('has no axe violations while empty', async () => {
      vi.useRealTimers();
      await render();

      await expectNoAxeViolations(document.body);
    });
  });
});
