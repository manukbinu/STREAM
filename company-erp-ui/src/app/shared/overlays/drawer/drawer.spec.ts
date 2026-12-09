import { Dialog } from '@angular/cdk/dialog';
import { Component, InjectionToken, Injector, inject } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { lastValueFrom } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { ConfirmService, ModalService } from '../../modal/modal-service';
import { DEFAULT_UI_TEXT, UI_TEXT } from '../../ui-text';
import { Select, type SelectOption } from '../select/select';
import { MAX_DRAWER_EXIT_WAIT_MS } from './drawer';
import { DrawerFooter } from './drawer-directives';
import { DrawerService } from './drawer-service';
import { injectDrawer } from './inject-drawer';
import type { DrawerConfig, DrawerSide, DrawerSize } from './drawer-types';

/** A sheet: a field, something from its data, and a footer. */
@Component({
  selector: 'erp-test-sheet',
  imports: [DrawerFooter],
  template: `
    <input class="first" aria-label="Name" />
    <p class="note">{{ drawer.data.note }}</p>
    <ng-template erpDrawerFooter>
      <button class="apply" type="button" (click)="drawer.close('applied')">Apply</button>
    </ng-template>
  `,
})
class TestSheet {
  protected readonly drawer = injectDrawer<{ note: string }, string>();
}

/** A sheet with nothing to type in and no footer: the focus has to go to the close button. */
@Component({ selector: 'erp-test-plain', template: `<p class="plain">Nothing to change here.</p>` })
class TestPlain {}

/** A sheet with only a button in its body, and a footer. */
@Component({
  selector: 'erp-test-buttons',
  imports: [DrawerFooter],
  template: `
    <button class="inbody" type="button">In the body</button>
    <ng-template erpDrawerFooter><button class="infooter" type="button">In the footer</button></ng-template>
  `,
})
class TestButtons {}

const OPTIONS: readonly SelectOption<string>[] = [
  { value: 'a', label: 'Alpha' },
  { value: 'b', label: 'Beta' },
];

/** A sheet with a list that opens above it. */
@Component({
  selector: 'erp-test-select',
  imports: [Select, ReactiveFormsModule],
  template: `<erp-select label="Letter" [options]="options" [formControl]="letter" />`,
})
class TestSelect {
  readonly options = OPTIONS;
  readonly letter = new FormControl<string | null>(null);
}

const GREETING = new InjectionToken<string>('GREETING');

/** A sheet that needs something only its opener provides. */
@Component({ selector: 'erp-test-token', template: `<p class="greeting">{{ greeting }}</p>` })
class TestToken {
  protected readonly greeting = inject(GREETING);
}

/** A modal's content, for the rule that a drawer does not open over one. */
@Component({ selector: 'erp-test-modal', template: `<input aria-label="Name" />` })
class TestModal {}

describe('DrawerService', () => {
  let drawers: DrawerService;
  let opener: HTMLButtonElement;

  async function settle() {
    for (let round = 0; round < 8; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
  }

  const container = () => document.querySelector('.cdk-overlay-container') as HTMLElement;
  const dialog = () => container().querySelector<HTMLElement>('[role="dialog"]');
  const panel = () => container().querySelector<HTMLElement>('erp-drawer .panel');
  const scrim = () => container().querySelector<HTMLElement>('erp-drawer .scrim');
  const title = () => container().querySelector('erp-drawer .title')?.textContent?.trim();
  const closeButton = () => container().querySelector<HTMLButtonElement>('erp-drawer .close button');
  const press = (target: Element, key: string, init: KeyboardEventInit = {}) => {
    const event = new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true, ...init });
    target.dispatchEvent(event);
    return event;
  };

  function open(config: Partial<DrawerConfig<{ note: string }>> = {}) {
    return drawers.open<TestSheet, string, { note: string }>(TestSheet, { title: 'Filters', data: { note: 'Narrow the list down.' }, ...config });
  }

  beforeEach(() => {
    // The browser has no need to scroll in these tests, and jsdom cannot.
    vi.spyOn(window, 'scrollTo').mockImplementation(() => undefined);
    vi.spyOn(window, 'scroll').mockImplementation(() => undefined);
    drawers = TestBed.inject(DrawerService);
    opener = document.createElement('button');
    opener.textContent = 'Open the filters';
    document.body.append(opener);
    opener.focus();
  });

  afterEach(async () => {
    TestBed.inject(ModalService).closeAll();
    drawers.closeAll();
    await settle();
    opener.remove();
    vi.restoreAllMocks();
  });

  describe('what it draws', () => {
    it('is a dialog that is modal, named by its title and described by its description, with the content inside it', async () => {
      open({ description: 'Choose what the list shows.' });
      await settle();

      expect(dialog()).not.toBeNull();
      expect(dialog()?.getAttribute('aria-modal')).toBe('true');
      expect(title()).toBe('Filters');
      expect(dialog()?.getAttribute('aria-labelledby')).toBe(container().querySelector('.title')?.id);
      expect(dialog()?.getAttribute('aria-describedby')).toBe(container().querySelector('.description')?.id);
      expect(container().querySelector('.description')?.textContent).toBe('Choose what the list shows.');
      expect(container().querySelector('.note')?.textContent).toBe('Narrow the list down.');
    });

    it('has no description element, and no description for the dialog, when it has none', async () => {
      open();
      await settle();

      expect(container().querySelector('.description')).toBeNull();
      expect(dialog()?.hasAttribute('aria-describedby')).toBe(false);
    });

    it('comes from the end, at a medium size, unless it is asked otherwise', async () => {
      open();
      await settle();

      expect(panel()?.dataset['side']).toBe('end');
      expect(panel()?.dataset['size']).toBe('md');
      expect(scrim()?.dataset['side']).toBe('end');
    });

    it.each<[DrawerSide, DrawerSize]>([
      ['start', 'sm'],
      ['end', 'lg'],
      ['bottom', 'md'],
      ['end', 'full'],
    ])('comes from the %s at size %s when it is asked to', async (side, size) => {
      open({ side, size });
      await settle();

      expect(panel()?.dataset['side']).toBe(side);
      expect(panel()?.dataset['size']).toBe(size);
    });

    it('has a close button with a name of its own', async () => {
      open();
      await settle();

      expect(closeButton()?.getAttribute('aria-label')).toBe(DEFAULT_UI_TEXT.drawerClose);
    });

    it('says the close button’s name in the words of the application, not only the library’s', async () => {
      TestBed.resetTestingModule();
      TestBed.configureTestingModule({ providers: [{ provide: UI_TEXT, useValue: { ...DEFAULT_UI_TEXT, drawerClose: 'Schließen' } }] });
      TestBed.inject(DrawerService).open(TestPlain, { title: 'Filter' });
      await settle();

      expect(closeButton()?.getAttribute('aria-label')).toBe('Schließen');
      TestBed.inject(DrawerService).closeAll();
      await settle();
    });

    it('puts a footer where the content says, which stays in view, and keeps its context', async () => {
      const ref = open();
      await settle();

      const footer = container().querySelector('erp-drawer .footer') as HTMLElement;
      expect(footer.querySelector('.apply')?.textContent).toBe('Apply');

      (footer.querySelector('.apply') as HTMLElement).click();
      expect(await lastValueFrom(ref.closed)).toBe('applied');
    });

    it('has no footer when the content has none', async () => {
      drawers.open(TestPlain, { title: 'Plain' });
      await settle();

      expect(container().querySelector('erp-drawer .footer')).toBeNull();
    });

    it('changes its header while it is open', async () => {
      const ref = open({ description: 'First.' });
      await settle();

      ref.updateHeader({ title: 'Filters (3)', description: 'Second.' });
      await settle();

      expect(title()).toBe('Filters (3)');
      expect(container().querySelector('.description')?.textContent).toBe('Second.');
    });

    it('creates the content from the injector it was given, so that it sees what the screen that opened it provides', async () => {
      const injector = Injector.create({ providers: [{ provide: GREETING, useValue: 'Hello from the opener' }], parent: TestBed.inject(Injector) });
      drawers.open(TestToken, { title: 'Token', injector });
      await settle();

      expect(container().querySelector('.greeting')?.textContent).toBe('Hello from the opener');
    });

    it('has a handle for the content only inside a drawer', () => {
      expect(() => TestBed.runInInjectionContext(() => injectDrawer())).toThrow();
    });
  });

  describe('how it closes', () => {
    it('closes with the result it was given, once, and a listener that comes late still hears it', async () => {
      const ref = open();
      const heard: (string | undefined)[] = [];
      ref.closed.subscribe((result) => heard.push(result));
      await settle();

      ref.close('done');
      await settle();

      expect(heard).toEqual(['done']);
      expect(dialog()).toBeNull();
      expect(await lastValueFrom(ref.closed)).toBe('done');
    });

    it('closes with nothing when it is dismissed', async () => {
      const ref = open();
      await settle();

      closeButton()?.click();
      await settle();

      expect(dialog()).toBeNull();
      expect(await lastValueFrom(ref.closed, { defaultValue: 'none' })).toBeUndefined();
    });

    it('closes on Escape, once the keys that belong to something else have been left alone', async () => {
      open();
      await settle();

      expect(press(document.activeElement as Element, 'Escape', { shiftKey: true }).defaultPrevented).toBe(false);
      expect(press(document.activeElement as Element, 'Escape', { ctrlKey: true }).defaultPrevented).toBe(false);
      expect(dialog()).not.toBeNull();

      const event = press(document.activeElement as Element, 'Escape');
      await settle();

      expect(event.defaultPrevented).toBe(true);
      expect(dialog()).toBeNull();
    });

    it('closes on a press on the dimmed page, and not on one inside the sheet', async () => {
      open();
      await settle();

      (panel() as HTMLElement).dispatchEvent(new PointerEvent('pointerdown', { bubbles: true }));
      (panel() as HTMLElement).click();
      await settle();
      expect(dialog()).not.toBeNull();

      (scrim() as HTMLElement).dispatchEvent(new PointerEvent('pointerdown', { bubbles: true }));
      (scrim() as HTMLElement).click();
      await settle();
      expect(dialog()).toBeNull();
    });

    it('does not close when a drag that began in the sheet ends on the dimmed page, as when text is being selected', async () => {
      open();
      await settle();

      (panel() as HTMLElement).dispatchEvent(new PointerEvent('pointerdown', { bubbles: true }));
      (scrim() as HTMLElement).click();
      await settle();

      expect(dialog()).not.toBeNull();
    });

    it('is on its way out as soon as it is told to close, and is gone when its exit animation is over', async () => {
      const ref = open();
      await settle();
      let finish: () => void = () => undefined;
      const finished = new Promise<void>((resolve) => (finish = resolve));
      (scrim() as HTMLElement).getAnimations = () => [{ finished, effect: { getComputedTiming: () => ({ iterations: 1 }) } }] as unknown as Animation[];
      (panel() as HTMLElement).getAnimations = () => [];

      ref.close('x');
      await settle();
      expect(ref.closing()).toBe(true);
      expect(scrim()?.hasAttribute('data-closing')).toBe(true);
      expect(dialog()).not.toBeNull();

      finish();
      await settle();
      expect(dialog()).toBeNull();
    });

    it('does not wait for an animation that never ends', async () => {
      vi.useFakeTimers();
      const ref = open();
      await settle();
      (scrim() as HTMLElement).getAnimations = () => [{ finished: new Promise(() => undefined), effect: { getComputedTiming: () => ({ iterations: 1 }) } }] as unknown as Animation[];
      (panel() as HTMLElement).getAnimations = () => [];

      ref.close();
      await vi.advanceTimersByTimeAsync(MAX_DRAWER_EXIT_WAIT_MS + 50);
      await settle();
      vi.useRealTimers();

      expect(dialog()).toBeNull();
    });

    it('ignores a second request to close', async () => {
      const ref = open();
      const heard: (string | undefined)[] = [];
      ref.closed.subscribe((result) => heard.push(result));
      await settle();

      ref.close('first');
      ref.close('second');
      await settle();

      expect(heard).toEqual(['first']);
    });

    it('closes with `closeAll`, for when the page it belongs to goes away', async () => {
      const ref = open();
      await settle();

      drawers.closeAll();
      await settle();

      expect(dialog()).toBeNull();
      expect(ref.closing()).toBe(true);
      expect(drawers.isOpen()).toBe(false);
    });

    it('lets a Select in it close its own list on Escape, and stays open; a second Escape closes the drawer', async () => {
      drawers.open(TestSelect, { title: 'Select' });
      await settle();
      const trigger = container().querySelector('erp-select .trigger') as HTMLButtonElement;
      trigger.focus();
      trigger.click();
      await settle();
      expect(container().querySelector('[role="listbox"]')).not.toBeNull();

      press(trigger, 'Escape');
      await settle();
      expect(container().querySelector('[role="listbox"]')).toBeNull();
      expect(dialog()).not.toBeNull();

      press(trigger, 'Escape');
      await settle();
      expect(dialog()).toBeNull();
    });
  });

  describe('focus', () => {
    it('goes to the first field of the content', async () => {
      open();
      await settle();

      expect(document.activeElement).toBe(container().querySelector('.first'));
    });

    it('goes to the first thing in the footer when there is no field', async () => {
      drawers.open(TestButtons, { title: 'Buttons' });
      await settle();
      // A button in the body is not a field, so the footer's button is the first thing that is.
      expect(document.activeElement).toBe(container().querySelector('.infooter'));
    });

    it('goes to the close button when there is nothing else to press', async () => {
      drawers.open(TestPlain, { title: 'Plain' });
      await settle();

      expect(document.activeElement).toBe(closeButton());
    });

    it('goes back to what opened the drawer when it closes', async () => {
      const ref = open();
      await settle();
      expect(document.activeElement).not.toBe(opener);

      ref.close();
      await settle();

      expect(document.activeElement).toBe(opener);
    });

    it('goes back to what opened it even when the browser took the focus from it, as it does from what becomes inert', async () => {
      // jsdom keeps the focus on an element that becomes inert; a browser does not. Say what a browser does.
      const setAttribute = Element.prototype.setAttribute;
      vi.spyOn(Element.prototype, 'setAttribute').mockImplementation(function (this: Element, name: string, value: string) {
        setAttribute.call(this, name, value);
        if (name === 'inert' && this.contains(document.activeElement)) {
          (document.activeElement as HTMLElement).blur();
        }
      });
      const ref = open();
      await settle();
      expect(opener.hasAttribute('inert')).toBe(true);

      ref.close();
      await settle();

      expect(document.activeElement).toBe(opener);
    });
  });

  describe('the page behind it', () => {
    it('is inert while the drawer is open, and not afterwards, including what the application had made inert', async () => {
      const page = document.createElement('div');
      const already = document.createElement('div');
      already.setAttribute('inert', '');
      document.body.append(page, already);

      const ref = open();
      await settle();
      expect(page.hasAttribute('inert')).toBe(true);
      expect(opener.hasAttribute('inert')).toBe(true);
      expect(container().hasAttribute('inert')).toBe(false);

      ref.close();
      await settle();
      expect(page.hasAttribute('inert')).toBe(false);
      expect(already.hasAttribute('inert')).toBe(true);
      expect(opener.hasAttribute('inert')).toBe(false);
      page.remove();
      already.remove();
    });

    it('leaves the live regions of the toasts alone, so that what is said while a drawer is open is still heard', async () => {
      const live = document.createElement('div');
      live.setAttribute('aria-live', 'off');
      document.body.append(live);

      open();
      await settle();

      expect(live.hasAttribute('inert')).toBe(false);
      live.remove();
    });

    it('is given back when the drawer is taken down by something else than `close`, as when the browser navigates', async () => {
      const ref = open();
      const heard: (string | undefined)[] = [];
      ref.closed.subscribe((result) => heard.push(result));
      await settle();
      expect(opener.hasAttribute('inert')).toBe(true);

      // The CDK takes the overlay down by itself, and the drawer's own way out is never taken.
      TestBed.inject(Dialog).closeAll();
      await settle();

      expect(dialog()).toBeNull();
      expect(opener.hasAttribute('inert')).toBe(false);
      expect(ref.closing()).toBe(true);
      expect(heard).toEqual([undefined]);
      expect(drawers.isOpen()).toBe(false);
    });
  });

  describe('the rules', () => {
    it('is one at a time: a second is refused, with words that say why, and the first is untouched', async () => {
      open();
      await settle();

      expect(() => drawers.open(TestPlain, { title: 'Second' })).toThrow('Only one drawer can be open at a time');
      expect(container().querySelectorAll('erp-drawer')).toHaveLength(1);
      expect(title()).toBe('Filters');
    });

    it('can open another once the first has closed, and says whether one is open', async () => {
      const first = open();
      await settle();
      expect(drawers.isOpen()).toBe(true);

      first.close();
      await settle();
      expect(drawers.isOpen()).toBe(false);

      drawers.open(TestPlain, { title: 'Second' });
      await settle();
      expect(title()).toBe('Second');
    });

    it('leaves nothing behind when it cannot be opened: the page is not inert, and the next drawer can be opened', async () => {
      const dialog = TestBed.inject(Dialog);
      vi.spyOn(dialog, 'open').mockImplementationOnce(() => {
        throw new Error('The dialog could not be made.');
      });

      expect(() => open()).toThrow('The dialog could not be made.');
      expect(opener.hasAttribute('inert')).toBe(false);
      expect(drawers.isOpen()).toBe(false);

      open();
      await settle();
      expect(dialog.openDialogs).toHaveLength(1);
    });

    it('is refused over a modal, with words that say why, and nothing is left behind', async () => {
      TestBed.inject(ModalService).open(TestModal, { title: 'A record' });
      await settle();

      expect(() => open()).toThrow('A drawer cannot be opened over a modal');
      expect(drawers.isOpen()).toBe(false);
      expect(container().querySelector('erp-drawer')).toBeNull();
      expect(opener.hasAttribute('inert')).toBe(false);
    });

    it('is refused over a question as well, which is a modal', async () => {
      void TestBed.inject(ConfirmService).ask({ title: 'Sure?', message: 'Really?' });
      await settle();

      expect(() => open()).toThrow('A drawer cannot be opened over a modal');
    });

    it('lets a modal open over it: a question can be asked from a drawer, and the drawer stays', async () => {
      open();
      await settle();

      TestBed.inject(ModalService).open(TestModal, { title: 'A record' });
      await settle();

      expect(container().querySelectorAll('erp-modal')).toHaveLength(1);
      expect(dialog()).not.toBeNull();
      expect(drawers.isOpen()).toBe(true);
    });
  });

  describe('accessibility', () => {
    it.each<[string, DrawerSide, DrawerSize]>([
      ['from the end', 'end', 'md'],
      ['from the start', 'start', 'sm'],
      ['from the bottom', 'bottom', 'lg'],
      ['full', 'end', 'full'],
    ])('has no axe violations: %s', async (_, side, size) => {
      open({ side, size, description: 'Choose what the list shows.' });
      await settle();

      await expectNoAxeViolations(document.body);
    });

    it('has no axe violations with nothing in it but a paragraph, and with a list open above it', async () => {
      drawers.open(TestPlain, { title: 'Plain' });
      await settle();
      await expectNoAxeViolations(document.body);
      drawers.closeAll();
      await settle();

      drawers.open(TestSelect, { title: 'Select' });
      await settle();
      (container().querySelector('erp-select .trigger') as HTMLButtonElement).click();
      await settle();
      await expectNoAxeViolations(document.body);
    });
  });
});
