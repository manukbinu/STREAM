import { Component, signal, viewChild } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { Button } from '../../components/button/button';
import { ModalService } from '../../modal/modal-service';
import { Popover, type PopoverPlacement, type PopoverRole, type PopoverTrigger } from './popover';

@Component({
  imports: [Popover],
  template: `
    <button
      type="button"
      class="trigger"
      [erpPopover]="panel"
      [(erpPopoverOpen)]="open"
      [erpPopoverRole]="role()"
      [erpPopoverPlacement]="placement()"
      [erpPopoverMatchWidth]="matchWidth()"
      [erpPopoverTrigger]="trigger()"
      erpPopoverLabel="Details"
      (opened)="opened.update((count) => count + 1)"
      (closed)="closed.update((count) => count + 1)"
    >
      Open
    </button>
    <button type="button" class="other">Other</button>
    <ng-template #panel>
      <button type="button" class="first">First</button>
      <button type="button" class="second">Second</button>
    </ng-template>
  `,
})
class Host {
  readonly open = signal(false);
  readonly role = signal<PopoverRole>('dialog');
  readonly placement = signal<PopoverPlacement>('bottom-start');
  readonly matchWidth = signal(false);
  readonly trigger = signal<PopoverTrigger>('click');
  readonly opened = signal(0);
  readonly closed = signal(0);
}

/** A trigger that is not a native button, which does not send a click for Enter and Space by itself. */
@Component({
  imports: [Popover],
  template: `
    <div class="trigger" tabindex="0" role="button" [erpPopover]="panel" erpPopoverLabel="Details">Open</div>
    <ng-template #panel><p>Panel</p></ng-template>
  `,
})
class PlainTrigger {}

/** The shared button, whose host is not the control that is pressed. */
@Component({
  imports: [Popover, Button],
  template: `
    <erp-button [erpPopover]="panel" erpPopoverRole="menu" erpPopoverLabel="Actions">Actions</erp-button>
    <ng-template #panel><p>Panel</p></ng-template>
  `,
})
class OnSharedButton {}

/** Content of a modal that opens a popover. */
@Component({
  imports: [Popover],
  template: `
    <button type="button" class="in-modal" [erpPopover]="panel" erpPopoverLabel="Details">Open</button>
    <ng-template #panel><button type="button" class="in-panel">In the panel</button></ng-template>
  `,
})
class InModal {}

describe('Popover', () => {
  /** Lets what was just done be drawn: the panel is created in one pass and renders in the next. */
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

  const trigger = () => document.querySelector('.trigger') as HTMLElement;
  const other = () => document.querySelector('.other') as HTMLElement;
  const panels = () => [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container erp-popover-panel')];
  const body = () => document.querySelector<HTMLElement>('.cdk-overlay-container erp-popover-panel .body') as HTMLElement;
  const press = (target: Element, key: string, init: KeyboardEventInit = {}) => {
    const event = new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true, ...init });
    target.dispatchEvent(event);
    return event;
  };

  describe('opening and closing', () => {
    it('is closed to begin with, and says so on its trigger', async () => {
      await render();

      expect(panels()).toHaveLength(0);
      expect(trigger().getAttribute('aria-haspopup')).toBe('dialog');
      expect(trigger().getAttribute('aria-expanded')).toBe('false');
      expect(trigger().hasAttribute('aria-controls')).toBe(false);
    });

    it('opens on a click, and points the trigger at the panel', async () => {
      const { host } = await render();

      trigger().click();
      await settle();

      expect(panels()).toHaveLength(1);
      expect(host.open()).toBe(true);
      expect(host.opened()).toBe(1);
      expect(trigger().getAttribute('aria-expanded')).toBe('true');
      expect(body().id).toBe(trigger().getAttribute('aria-controls'));
      expect(body().getAttribute('role')).toBe('dialog');
      expect(body().getAttribute('aria-label')).toBe('Details');
    });

    it('draws the template it was given', async () => {
      await render();

      trigger().click();
      await settle();

      expect([...body().querySelectorAll('button')].map((button) => button.textContent?.trim())).toEqual(['First', 'Second']);
    });

    it('closes on a second click of the trigger, and does not open again', async () => {
      const { host } = await render();
      trigger().click();
      await settle();

      trigger().click();
      await settle();

      expect(panels()).toHaveLength(0);
      expect(host.open()).toBe(false);
      expect(host.closed()).toBe(1);
      expect(trigger().getAttribute('aria-expanded')).toBe('false');
    });

    it('opens with the Down arrow, and not when it is open already', async () => {
      const { host } = await render();

      const event = press(trigger(), 'ArrowDown');
      await settle();
      expect(panels()).toHaveLength(1);
      expect(event.defaultPrevented).toBe(true);

      press(trigger(), 'ArrowDown');
      await settle();
      expect(panels()).toHaveLength(1);
      expect(host.opened()).toBe(1);
    });

    it('leaves the arrow alone when a modifier is held', async () => {
      await render();

      press(trigger(), 'ArrowDown', { altKey: true });
      press(trigger(), 'ArrowDown', { ctrlKey: true });
      await settle();

      expect(panels()).toHaveLength(0);
    });

    it('opens and closes with Enter and Space on a trigger that is not a native button', async () => {
      const fixture = TestBed.createComponent(PlainTrigger);
      fixture.detectChanges();
      await settle();
      const control = trigger();

      press(control, 'Enter');
      await settle();
      expect(panels()).toHaveLength(1);

      press(control, ' ');
      await settle();
      expect(panels()).toHaveLength(0);
    });

    it('does not act on Enter or Space for a native button: the click that the browser sends does it', async () => {
      await render();

      press(trigger(), 'Enter');
      press(trigger(), ' ');
      await settle();

      expect(panels()).toHaveLength(0);
    });

    it('follows the model, and says when it was opened and closed', async () => {
      const { fixture, host } = await render();

      host.open.set(true);
      fixture.detectChanges();
      await settle();
      expect(panels()).toHaveLength(1);
      expect(host.opened()).toBe(1);

      host.open.set(false);
      fixture.detectChanges();
      await settle();
      expect(panels()).toHaveLength(0);
      expect(host.closed()).toBe(1);
    });

    it('can be opened and closed by whoever has it, through its exported name', async () => {
      @Component({
        imports: [Popover],
        template: `
          <button type="button" class="trigger" #pop="erpPopover" [erpPopover]="panel" erpPopoverLabel="Details">Open</button>
          <ng-template #panel><p>Panel</p></ng-template>
        `,
      })
      class Controlled {
        readonly pop = viewChild.required(Popover);
      }
      const fixture = TestBed.createComponent(Controlled);
      fixture.detectChanges();
      await settle();
      const pop = fixture.componentInstance.pop();

      pop.show();
      await settle();
      expect(panels()).toHaveLength(1);
      expect(pop.panelElement).toBe(panels()[0]);

      pop.hide();
      await settle();
      expect(panels()).toHaveLength(0);
      expect(pop.panelElement).toBeNull();

      pop.toggle();
      await settle();
      expect(panels()).toHaveLength(1);
      pop.toggle();
      await settle();
      expect(panels()).toHaveLength(0);
    });

    it('leaves it all to the owner when the trigger is manual', async () => {
      const { fixture, host } = await render();
      host.trigger.set('manual');
      fixture.detectChanges();

      trigger().click();
      press(trigger(), 'ArrowDown');
      await settle();
      expect(panels()).toHaveLength(0);

      host.open.set(true);
      fixture.detectChanges();
      await settle();
      expect(panels()).toHaveLength(1);
    });

    it('opens and closes again quickly without leaving two panels', async () => {
      const { fixture, host } = await render();

      host.open.set(true);
      fixture.detectChanges();
      host.open.set(false);
      fixture.detectChanges();
      host.open.set(true);
      fixture.detectChanges();
      await settle();

      expect(panels()).toHaveLength(1);
    });

    it('takes the panel down with its trigger', async () => {
      const { fixture } = await render();
      trigger().click();
      await settle();
      expect(panels()).toHaveLength(1);

      fixture.destroy();
      await settle();

      expect(panels()).toHaveLength(0);
    });

    it('opens in every placement', async () => {
      const { fixture, host } = await render();

      for (const placement of ['bottom-start', 'bottom-end', 'top-start', 'top-end', 'end-start', 'start-start'] as const) {
        host.placement.set(placement);
        host.open.set(true);
        fixture.detectChanges();
        await settle();
        expect(panels()).toHaveLength(1);

        host.open.set(false);
        fixture.detectChanges();
        await settle();
        expect(panels()).toHaveLength(0);
      }
    });
  });

  describe('closing from outside', () => {
    it('closes on a click anywhere else, and not on a click inside the panel', async () => {
      const { host } = await render();
      trigger().click();
      await settle();

      (document.querySelector('.first') as HTMLElement).click();
      await settle();
      expect(panels()).toHaveLength(1);

      other().click();
      await settle();
      expect(panels()).toHaveLength(0);
      expect(host.open()).toBe(false);
    });

    it('closes on Escape, wherever the focus is', async () => {
      await render();
      trigger().click();
      await settle();

      const event = press(document.body, 'Escape');
      await settle();

      expect(panels()).toHaveLength(0);
      expect(event.defaultPrevented).toBe(true);
    });

    it('ignores Escape with a modifier', async () => {
      await render();
      trigger().click();
      await settle();

      press(document.body, 'Escape', { shiftKey: true });
      await settle();

      expect(panels()).toHaveLength(1);
    });

    it('does not let anyone else hear the Escape that closes it', async () => {
      await render();
      trigger().click();
      await settle();
      const heard = vi.fn();
      document.addEventListener('keydown', heard);

      press(document.body, 'Escape');
      await settle();
      document.removeEventListener('keydown', heard);

      expect(heard).not.toHaveBeenCalled();
    });

    it('closes when the trigger scrolls out of view', async () => {
      const observers: { callback: IntersectionObserverCallback; observed: Element[] }[] = [];
      vi.stubGlobal(
        'IntersectionObserver',
        class {
          readonly observed: Element[] = [];
          constructor(readonly callback: IntersectionObserverCallback) {
            observers.push(this);
          }
          observe(element: Element) {
            this.observed.push(element);
          }
          disconnect() {
            this.observed.length = 0;
          }
        },
      );
      try {
        await render();
        trigger().click();
        await settle();
        expect(panels()).toHaveLength(1);
        expect(observers.at(-1)?.observed).toEqual([trigger()]);

        observers.at(-1)?.callback([{ isIntersecting: true } as IntersectionObserverEntry], {} as IntersectionObserver);
        await settle();
        expect(panels()).toHaveLength(1);

        observers.at(-1)?.callback([{ isIntersecting: false } as IntersectionObserverEntry], {} as IntersectionObserver);
        await settle();
        expect(panels()).toHaveLength(0);
      } finally {
        vi.unstubAllGlobals();
      }
    });

    it('follows the trigger when a page or a region scrolls, but not when the panel itself does', async () => {
      const frames = vi.spyOn(window, 'requestAnimationFrame').mockImplementation(() => 1);
      await render();
      trigger().click();
      await settle();
      frames.mockClear();

      document.dispatchEvent(new Event('scroll'));
      expect(frames).toHaveBeenCalledTimes(1);

      frames.mockClear();
      body().dispatchEvent(new Event('scroll'));
      expect(frames).not.toHaveBeenCalled();
      frames.mockRestore();
    });
  });

  describe('focus', () => {
    it('takes focus into a dialog', async () => {
      await render();

      trigger().click();
      await settle();

      expect(document.activeElement).toBe(document.querySelector('.first'));
    });

    it('keeps Tab inside a dialog: the last control goes round to the first, and the first goes back to the last on Shift and Tab', async () => {
      await render();
      trigger().click();
      await settle();
      const first = document.querySelector('.first') as HTMLElement;
      const second = document.querySelector('.second') as HTMLElement;

      // In the middle of the panel Tab is left to the browser.
      expect(press(first, 'Tab').defaultPrevented).toBe(false);

      second.focus();
      const forward = press(second, 'Tab');
      expect(forward.defaultPrevented).toBe(true);
      expect(document.activeElement).toBe(first);

      const backward = press(first, 'Tab', { shiftKey: true });
      expect(backward.defaultPrevented).toBe(true);
      expect(document.activeElement).toBe(second);
    });

    it('leaves Tab to the browser with a modifier, and does not add anything to the page for the trap', async () => {
      await render();
      trigger().click();
      await settle();
      const second = document.querySelector('.second') as HTMLElement;
      second.focus();

      expect(press(second, 'Tab', { ctrlKey: true }).defaultPrevented).toBe(false);
      expect(document.querySelectorAll('.cdk-focus-trap-anchor')).toHaveLength(0);
    });

    it('keeps the focus on the panel when there is nothing in it that takes focus', async () => {
      @Component({
        imports: [Popover],
        template: `
          <button type="button" class="trigger" [erpPopover]="panel" erpPopoverLabel="Details">Open</button>
          <ng-template #panel><p>Only text.</p><button type="button" disabled>Off</button></ng-template>
        `,
      })
      class Empty {}
      TestBed.createComponent(Empty).detectChanges();
      await settle();
      trigger().click();
      await settle();
      expect(document.activeElement).toBe(body());

      expect(press(body(), 'Tab').defaultPrevented).toBe(true);
      expect(document.activeElement).toBe(body());
    });

    it('leaves the focus on the trigger for a listbox and a menu: their content knows its items', async () => {
      const { fixture, host } = await render();
      for (const role of ['listbox', 'menu'] as const) {
        host.role.set(role);
        fixture.detectChanges();
        trigger().focus();

        trigger().click();
        await settle();
        expect(document.activeElement).toBe(trigger());
        expect(body().getAttribute('role')).toBe(role);
        expect(trigger().getAttribute('aria-haspopup')).toBe(role);

        trigger().click();
        await settle();
      }
    });

    it('gives the focus back to the trigger when Escape closes it', async () => {
      await render();
      trigger().click();
      await settle();
      expect(document.activeElement).toBe(document.querySelector('.first'));

      press(document.activeElement as Element, 'Escape');
      await settle();

      expect(document.activeElement).toBe(trigger());
    });

    it('gives the focus back when something in the panel closes it, and the panel had the focus', async () => {
      const { fixture, host } = await render();
      trigger().click();
      await settle();

      host.open.set(false);
      fixture.detectChanges();
      await settle();

      expect(document.activeElement).toBe(trigger());
    });

    it('leaves the focus where the person put it when they click something else', async () => {
      await render();
      trigger().click();
      await settle();

      other().focus();
      other().click();
      await settle();

      expect(panels()).toHaveLength(0);
      expect(document.activeElement).toBe(other());
    });

    it('does not take the focus from something else that has it when it is closed by the owner', async () => {
      const { fixture, host } = await render();
      host.role.set('menu');
      fixture.detectChanges();
      trigger().click();
      await settle();
      other().focus();

      host.open.set(false);
      fixture.detectChanges();
      await settle();

      expect(document.activeElement).toBe(other());
    });
  });

  describe('on a shared component', () => {
    it('puts its aria attributes on the button inside, which is what is pressed', async () => {
      const fixture = TestBed.createComponent(OnSharedButton);
      fixture.detectChanges();
      await settle();
      const host = fixture.nativeElement.querySelector('erp-button') as HTMLElement;
      const button = host.querySelector('button') as HTMLButtonElement;

      expect(host.hasAttribute('aria-expanded')).toBe(false);
      expect(button.getAttribute('aria-haspopup')).toBe('menu');
      expect(button.getAttribute('aria-expanded')).toBe('false');

      button.click();
      await settle();

      expect(button.getAttribute('aria-expanded')).toBe('true');
      expect(button.getAttribute('aria-controls')).toBe(body().id);
    });
  });

  describe('inside a modal', () => {
    let modals: ModalService;

    beforeEach(() => {
      vi.spyOn(window, 'scrollTo').mockImplementation(() => undefined);
      vi.spyOn(window, 'scroll').mockImplementation(() => undefined);
      modals = TestBed.inject(ModalService);
    });

    afterEach(async () => {
      modals.closeAll();
      await settle();
      vi.restoreAllMocks();
    });

    const modalElements = () => document.querySelectorAll('.cdk-overlay-container erp-modal');

    it('opens above the modal', async () => {
      modals.open(InModal, { title: 'A modal' });
      await settle();

      (document.querySelector('.in-modal') as HTMLElement).click();
      await settle();

      const container = document.querySelector('.cdk-overlay-container') as HTMLElement;
      const order = [...container.querySelectorAll('erp-modal, erp-popover-panel')].map((element) => element.tagName.toLowerCase());
      expect(order).toEqual(['erp-modal', 'erp-popover-panel']);
    });

    it('closes on Escape without closing the modal, and the next Escape closes the modal', async () => {
      const ref = modals.open(InModal, { title: 'A modal' });
      await settle();
      (document.querySelector('.in-modal') as HTMLElement).click();
      await settle();
      expect(panels()).toHaveLength(1);

      press(document.activeElement ?? document.body, 'Escape');
      await settle();
      expect(panels()).toHaveLength(0);
      expect(modalElements()).toHaveLength(1);
      expect(ref.closing()).toBe(false);

      press(document.activeElement ?? document.body, 'Escape');
      await settle();
      expect(modalElements()).toHaveLength(0);
    });

    it('returns the focus to its trigger, inside the modal, after Escape', async () => {
      modals.open(InModal, { title: 'A modal' });
      await settle();
      const control = document.querySelector('.in-modal') as HTMLElement;
      control.focus();
      control.click();
      await settle();
      expect(document.activeElement).toBe(document.querySelector('.in-panel'));

      press(document.activeElement as Element, 'Escape');
      await settle();

      expect(document.activeElement).toBe(control);
    });
  });

  describe('accessibility', () => {
    it('has no axe violations, closed or open', async () => {
      const { fixture } = await render();
      await expectNoAxeViolations(document.body);

      trigger().click();
      await settle();
      fixture.detectChanges();

      await expectNoAxeViolations(document.body);
    });
  });
});
