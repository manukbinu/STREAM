import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { IconButton } from '../../components/button/icon-button';
import { ModalService } from '../../modal/modal-service';
import { MAX_LEAVE_MS } from '../internal/leave';
import type { TooltipPlacement } from '../internal/positions';
import { TOOLTIP_HIDE_DELAY_MS, TOOLTIP_SHOW_DELAY_MS, TOOLTIP_WARM_MS, Tooltip } from './tooltip';

@Component({
  imports: [Tooltip, IconButton],
  template: `
    <button type="button" class="host" [erpTooltip]="text()" [erpTooltipPlacement]="placement()" [erpTooltipDisabled]="disabled()">Save</button>
    <button type="button" class="second" erpTooltip="Second tooltip">Second</button>
    <erp-icon-button class="icon" icon="pencil" label="Edit" erpTooltip="Edit this company" />
    <button type="button" class="plain">No tooltip</button>
    <button type="button" class="named" erpTooltip="Companies" [erpTooltipDescribes]="false">Companies</button>
  `,
})
class Host {
  readonly text = signal('Save the company');
  readonly placement = signal<TooltipPlacement>('top');
  readonly disabled = signal(false);
}

@Component({ imports: [Tooltip], template: `<button type="button" class="in-modal" erpTooltip="Inside a modal">Inside</button>` })
class InModal {}

describe('Tooltip', () => {
  /** Lets what was just done be drawn, and the promises that follow from a timer settle. */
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
    return { fixture, host: fixture.componentInstance };
  }

  /** Moves time on, and lets the work that the timers start finish. */
  async function wait(ms: number) {
    await vi.advanceTimersByTimeAsync(ms);
    await settle();
  }

  const host = () => document.querySelector('.host') as HTMLElement;
  const second = () => document.querySelector('.second') as HTMLElement;
  const tips = () => [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container erp-tooltip-panel')];
  const tip = () => tips()[0];
  const hover = (element: Element, type: 'pointerenter' | 'pointerleave', pointerType = 'mouse') =>
    element.dispatchEvent(Object.assign(new Event(type, { bubbles: false }), { pointerType }));
  // A real focus: `:focus-visible`, which is what tells the keyboard from a click, only matches an element that has the focus.
  const focusIn = (element: HTMLElement) => element.focus();
  const press = (target: Element, key: string) => {
    const event = new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true });
    target.dispatchEvent(event);
    return event;
  };
  const description = (element: Element) =>
    (element.getAttribute('aria-describedby') ?? '')
      .split(' ')
      .map((id) => document.getElementById(id)?.textContent)
      .filter(Boolean);

  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  describe('on hover', () => {
    it('appears when the pointer has rested on the element for a moment, and not before', async () => {
      await render();

      hover(host(), 'pointerenter');
      await wait(TOOLTIP_SHOW_DELAY_MS - 1);
      expect(tips()).toHaveLength(0);

      await wait(1);
      expect(tips()).toHaveLength(1);
      expect(tip().textContent).toBe('Save the company');
    });

    it('does not appear if the pointer is gone before the moment is up', async () => {
      await render();

      hover(host(), 'pointerenter');
      await wait(TOOLTIP_SHOW_DELAY_MS - 100);
      hover(host(), 'pointerleave');
      await wait(TOOLTIP_SHOW_DELAY_MS);

      expect(tips()).toHaveLength(0);
    });

    it('never appears for a finger: a touch is not a hover', async () => {
      await render();

      hover(host(), 'pointerenter', 'touch');
      await wait(TOOLTIP_SHOW_DELAY_MS * 3);

      expect(tips()).toHaveLength(0);
    });

    it('goes when the pointer leaves, after a moment in which the pointer can reach it', async () => {
      await render();
      hover(host(), 'pointerenter');
      await wait(TOOLTIP_SHOW_DELAY_MS);
      expect(tips()).toHaveLength(1);

      hover(host(), 'pointerleave');
      await wait(TOOLTIP_HIDE_DELAY_MS - 1);
      expect(tips()).toHaveLength(1);

      await wait(1 + MAX_LEAVE_MS);
      expect(tips()).toHaveLength(0);
    });

    it('stays while the pointer is on the tooltip itself, and goes when it leaves that', async () => {
      await render();
      hover(host(), 'pointerenter');
      await wait(TOOLTIP_SHOW_DELAY_MS);

      hover(host(), 'pointerleave');
      await wait(TOOLTIP_HIDE_DELAY_MS / 2);
      hover(tip(), 'pointerenter');
      await wait(TOOLTIP_HIDE_DELAY_MS * 5);
      expect(tips()).toHaveLength(1);

      hover(tip(), 'pointerleave');
      await wait(TOOLTIP_HIDE_DELAY_MS + MAX_LEAVE_MS);
      expect(tips()).toHaveLength(0);
    });

    it('does not make anyone wait again right after another tooltip has gone', async () => {
      await render();
      hover(host(), 'pointerenter');
      await wait(TOOLTIP_SHOW_DELAY_MS);
      hover(host(), 'pointerleave');
      await wait(TOOLTIP_HIDE_DELAY_MS + MAX_LEAVE_MS);
      expect(tips()).toHaveLength(0);

      hover(second(), 'pointerenter');
      await wait(0);

      expect(tips()).toHaveLength(1);
      expect(tip().textContent).toBe('Second tooltip');
    });

    it('makes them wait again once it is quiet', async () => {
      await render();
      hover(host(), 'pointerenter');
      await wait(TOOLTIP_SHOW_DELAY_MS);
      hover(host(), 'pointerleave');
      await wait(TOOLTIP_HIDE_DELAY_MS + MAX_LEAVE_MS + TOOLTIP_WARM_MS);

      hover(second(), 'pointerenter');
      await wait(TOOLTIP_SHOW_DELAY_MS - 1);

      expect(tips()).toHaveLength(0);
    });

    it('goes on a click, because the person has what they came for', async () => {
      await render();
      hover(host(), 'pointerenter');
      await wait(TOOLTIP_SHOW_DELAY_MS);
      expect(tips()).toHaveLength(1);

      host().click();
      await wait(MAX_LEAVE_MS);

      expect(tips()).toHaveLength(0);
    });

    it('does not come back until the pointer has gone away and returned', async () => {
      await render();
      hover(host(), 'pointerenter');
      await wait(TOOLTIP_SHOW_DELAY_MS);
      host().click();
      await wait(MAX_LEAVE_MS + TOOLTIP_SHOW_DELAY_MS * 2);

      expect(tips()).toHaveLength(0);
    });

    it('goes when anything scrolls, as what it is about moves away', async () => {
      await render();
      hover(host(), 'pointerenter');
      await wait(TOOLTIP_SHOW_DELAY_MS);
      expect(tips()).toHaveLength(1);

      document.dispatchEvent(new Event('scroll'));
      await wait(MAX_LEAVE_MS);

      expect(tips()).toHaveLength(0);
    });
  });

  describe('on focus', () => {
    it('appears at once when the keyboard puts the focus on the element, and goes when the focus leaves', async () => {
      await render();

      focusIn(host());
      await wait(0);
      expect(tips()).toHaveLength(1);

      host().blur();
      await wait(TOOLTIP_HIDE_DELAY_MS + MAX_LEAVE_MS);
      expect(tips()).toHaveLength(0);
    });

    it('does not appear when a click put the focus there', async () => {
      await render();
      // `:focus-visible` is what tells a keyboard from a click: it does not match for a focus that a click caused.
      vi.spyOn(host(), 'matches').mockImplementation((selector) => selector !== ':focus-visible');

      focusIn(host());
      await wait(TOOLTIP_SHOW_DELAY_MS * 2);

      expect(tips()).toHaveLength(0);
    });

    it('stays while the focus is there, though the pointer comes and goes', async () => {
      await render();
      focusIn(host());
      await wait(0);

      hover(host(), 'pointerenter');
      hover(host(), 'pointerleave');
      await wait(TOOLTIP_HIDE_DELAY_MS * 5);

      expect(tips()).toHaveLength(1);
    });

    it('is shown for the control inside a shared component, whose wrapper is what carries it', async () => {
      await render();
      const wrapper = document.querySelector('.icon') as HTMLElement;
      const button = wrapper.querySelector('button') as HTMLButtonElement;

      focusIn(button);
      await wait(0);

      expect(tips()).toHaveLength(1);
      expect(tip().textContent).toBe('Edit this company');
    });
  });

  describe('dismissing', () => {
    it('goes on Escape, which dismisses it even when the pointer, and not the focus, is on the element', async () => {
      await render();
      hover(host(), 'pointerenter');
      await wait(TOOLTIP_SHOW_DELAY_MS);

      const event = press(document.body, 'Escape');
      await wait(MAX_LEAVE_MS);

      expect(tips()).toHaveLength(0);
      expect(event.defaultPrevented).toBe(true);
    });

    it('does not let anyone else hear the Escape that dismisses it', async () => {
      await render();
      hover(host(), 'pointerenter');
      await wait(TOOLTIP_SHOW_DELAY_MS);
      const heard = vi.fn();
      document.addEventListener('keydown', heard);

      press(document.body, 'Escape');
      document.removeEventListener('keydown', heard);

      expect(heard).not.toHaveBeenCalled();
    });

    it('does not close a modal that is under it: the first Escape is for the tooltip, the next for the modal', async () => {
      vi.spyOn(window, 'scrollTo').mockImplementation(() => undefined);
      vi.spyOn(window, 'scroll').mockImplementation(() => undefined);
      const modals = TestBed.inject(ModalService);
      const ref = modals.open(InModal, { title: 'A modal' });
      await settle();
      hover(document.querySelector('.in-modal') as Element, 'pointerenter');
      await wait(TOOLTIP_SHOW_DELAY_MS);
      expect(tips()).toHaveLength(1);

      press(document.body, 'Escape');
      await wait(MAX_LEAVE_MS);
      expect(tips()).toHaveLength(0);
      expect(ref.closing()).toBe(false);
      expect(document.querySelectorAll('.cdk-overlay-container erp-modal')).toHaveLength(1);

      press(document.body, 'Escape');
      await wait(MAX_LEAVE_MS);
      expect(document.querySelectorAll('.cdk-overlay-container erp-modal')).toHaveLength(0);
      vi.restoreAllMocks();
    });
  });

  describe('what it says', () => {
    it('is on a layer of its own, above what else the container holds', async () => {
      await render();
      hover(host(), 'pointerenter');
      await wait(TOOLTIP_SHOW_DELAY_MS);

      const wrapper = (tip().closest('.cdk-overlay-connected-position-bounding-box') ?? tip().parentElement?.parentElement) as HTMLElement;
      expect(wrapper.style.zIndex).toBe('var(--erp-z-tooltip)');
    });

    it('is hidden from assistive technology, which has the same words as the element’s description', async () => {
      await render();
      hover(host(), 'pointerenter');
      await wait(TOOLTIP_SHOW_DELAY_MS);

      expect(tip().getAttribute('aria-hidden')).toBe('true');
      expect(description(host())).toEqual(['Save the company']);
    });

    it('describes the element whether or not it is on screen', async () => {
      await render();

      expect(tips()).toHaveLength(0);
      expect(description(host())).toEqual(['Save the company']);
    });

    it('describes the control inside a shared component, not its wrapper', async () => {
      await render();
      const wrapper = document.querySelector('.icon') as HTMLElement;

      expect(wrapper.hasAttribute('aria-describedby')).toBe(false);
      expect(description(wrapper.querySelector('button') as HTMLElement)).toEqual(['Edit this company']);
    });

    it('can be only to look at, where it says what the element already says (a row of icons with their names), so a screen reader does not say it twice', async () => {
      await render();
      const named = document.querySelector('.named') as HTMLElement;

      expect(description(named)).toEqual([]);

      hover(named, 'pointerenter');
      await wait(TOOLTIP_SHOW_DELAY_MS);

      expect(tips()).toHaveLength(1);
      expect(tip().textContent?.trim()).toBe('Companies');
      expect(description(named)).toEqual([]);
    });

    it('is never the accessible name: the button keeps its own', async () => {
      await render();

      expect(host().textContent?.trim()).toBe('Save');
      expect(host().hasAttribute('aria-label')).toBe(false);
      expect(document.querySelector('.icon button')?.getAttribute('aria-label')).toBe('Edit');
    });

    it('follows the text as it changes, in the description and on screen', async () => {
      const { host: state, fixture } = await render();
      hover(host(), 'pointerenter');
      await wait(TOOLTIP_SHOW_DELAY_MS);

      state.text.set('Save and close');
      fixture.detectChanges();
      await settle();

      expect(description(host())).toEqual(['Save and close']);
    });

    it.each<TooltipPlacement>(['top', 'bottom', 'start', 'end'])('can be placed %s', async (placement) => {
      const { host: state, fixture } = await render();
      state.placement.set(placement);
      fixture.detectChanges();

      hover(host(), 'pointerenter');
      await wait(TOOLTIP_SHOW_DELAY_MS);

      expect(tips()).toHaveLength(1);
    });
  });

  describe('when there is nothing to say', () => {
    it('does not appear, and does not describe, when it is disabled', async () => {
      const { host: state, fixture } = await render();
      state.disabled.set(true);
      fixture.detectChanges();
      await settle();

      hover(host(), 'pointerenter');
      focusIn(host());
      await wait(TOOLTIP_SHOW_DELAY_MS * 2);

      expect(tips()).toHaveLength(0);
      expect(description(host())).toEqual([]);
    });

    it('describes again when it is enabled again', async () => {
      const { host: state, fixture } = await render();
      state.disabled.set(true);
      fixture.detectChanges();
      await settle();

      state.disabled.set(false);
      fixture.detectChanges();
      await settle();

      expect(description(host())).toEqual(['Save the company']);
    });

    it('goes when it is disabled while it is showing', async () => {
      const { host: state, fixture } = await render();
      hover(host(), 'pointerenter');
      await wait(TOOLTIP_SHOW_DELAY_MS);
      expect(tips()).toHaveLength(1);

      state.disabled.set(true);
      fixture.detectChanges();
      await wait(MAX_LEAVE_MS);

      expect(tips()).toHaveLength(0);
    });

    it('does not appear for empty text', async () => {
      const { host: state, fixture } = await render();
      state.text.set('');
      fixture.detectChanges();
      await settle();

      hover(host(), 'pointerenter');
      await wait(TOOLTIP_SHOW_DELAY_MS * 2);

      expect(tips()).toHaveLength(0);
      expect(description(host())).toEqual([]);
    });
  });

  describe('cleaning up', () => {
    it('takes the tooltip, its timers and its description away with the element', async () => {
      const { fixture } = await render();
      hover(host(), 'pointerenter');
      await wait(TOOLTIP_SHOW_DELAY_MS);
      hover(second(), 'pointerenter');
      expect(tips()).toHaveLength(1);

      fixture.destroy();
      await wait(MAX_LEAVE_MS);

      expect(tips()).toHaveLength(0);
      expect(vi.getTimerCount()).toBe(0);
    });
  });

  describe('accessibility', () => {
    it('has no axe violations, with the tooltip on screen or not', async () => {
      vi.useRealTimers();
      await render();
      await expectNoAxeViolations(document.body);

      focusIn(host());
      await new Promise((resolve) => setTimeout(resolve, 10));
      await settle();
      expect(tips()).toHaveLength(1);

      await expectNoAxeViolations(document.body);
    });
  });
});
