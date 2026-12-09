import { Component, InjectionToken, Injector, inject } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { lastValueFrom } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../testing/axe';
import { DEFAULT_UI_TEXT, UI_TEXT } from '../ui-text';
import { injectModal } from './inject-modal';
import { ModalAutofocus, ModalFooter, ModalMinSize, ModalWeight } from './modal-directives';
import { MAX_EXIT_WAIT_MS } from './modal';
import { ModalService } from './modal-service';
import { ModalSizing } from './modal-sizing';
import type { ModalConfig } from './modal-types';

/** A form: two fields, and a footer with the buttons a form modal will have. */
@Component({
  selector: 'erp-test-form',
  imports: [ModalFooter],
  template: `
    <input class="first" aria-label="Name" />
    <input class="second" aria-label="Code" />
    <ng-template erpModalFooter>
      <button class="save" type="button" (click)="modal.close('saved')">Save</button>
      <button class="dirty" type="button" (click)="modal.setDirty()">Change something</button>
      <button class="busy" type="button" (click)="modal.setBusy(true)">Start saving</button>
      <button class="cancel" type="button" (click)="modal.requestClose()">Cancel</button>
    </ng-template>
  `,
})
class TestForm {
  protected readonly modal = injectModal<{ id: number }, string>();
  readonly data = this.modal.data;
}

/** Content with a marked element, to show what takes focus first. */
@Component({
  selector: 'erp-test-marked',
  imports: [ModalAutofocus],
  template: `
    <input class="first" aria-label="Name" />
    <button class="marked" type="button" erpModalAutofocus>Marked</button>
  `,
})
class TestMarked {}

/** Content whose weight comes from its data: one entry per field, each entry its weight. */
@Component({
  selector: 'erp-test-weighted',
  imports: [ModalWeight, ModalMinSize],
  template: `
    @for (weight of weights; track $index) {
      <div [erpModalWeight]="weight"></div>
    }
    @if (tabs) {
      <div erpModalMinSize="xl"></div>
    }
  `,
})
class TestWeighted {
  private readonly modal = injectModal<{ weights: number[]; tabs?: boolean }>();
  protected readonly weights = this.modal.data.weights;
  protected readonly tabs = this.modal.data.tabs ?? false;
}

/** Content that can grow after it has rendered, as a form does when data arrives and more fields appear. */
@Component({ selector: 'erp-test-late', template: '<button class="grow" type="button" (click)="grow()">Grow</button>' })
class TestLate {
  private readonly sizing = inject(ModalSizing);

  grow() {
    for (let field = 0; field < 20; field++) {
      this.sizing.register();
    }
  }
}

const SCREEN = new InjectionToken<string>('SCREEN');

/** Content that needs something only the screen that opened it provides. */
@Component({ selector: 'erp-test-screen', template: '<p class="screen">{{ value }}</p>' })
class TestScreen {
  protected readonly value = inject(SCREEN);
}

/** Content that is only text: no field, no footer. */
@Component({ selector: 'erp-test-plain', template: '<p class="plain">Nothing to fill in.</p>' })
class TestPlain {}

describe('ModalService', () => {
  let modals: ModalService;
  let opener: HTMLButtonElement;

  const overlay = () => document.querySelector('.cdk-overlay-container') as HTMLElement;
  const all = <T extends Element = HTMLElement>(selector: string) => [...document.querySelectorAll<T>(`.cdk-overlay-container ${selector}`)];
  const one = <T extends HTMLElement = HTMLElement>(selector: string) => all<T>(selector).at(0) as T;
  const last = <T extends HTMLElement = HTMLElement>(selector: string) => all<T>(selector).at(-1) as T;
  const press = (selector: string, scope: 'first' | 'last' = 'last') => (scope === 'last' ? last(selector) : one(selector)).click();

  /** Lets Angular render what was just opened, and any promise that follows from a click settle. */
  async function settle() {
    for (let round = 0; round < 10; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
  }

  function open(config: Partial<ModalConfig<{ id: number }>> = {}, component: typeof TestForm = TestForm) {
    return modals.open<TestForm, string, { id: number }>(component, { title: 'Add company', data: { id: 7 }, ...config });
  }

  beforeEach(() => {
    // jsdom has no layout to scroll; the CDK still asks to stop the page scrolling while a modal is open.
    vi.spyOn(window, 'scrollTo').mockImplementation(() => undefined);
    vi.spyOn(window, 'scroll').mockImplementation(() => undefined);

    modals = TestBed.inject(ModalService);
    opener = document.createElement('button');
    opener.textContent = 'Add new';
    document.body.append(opener);
    opener.focus();
  });

  afterEach(async () => {
    modals.closeAll();
    await settle();
    opener.remove();
    vi.restoreAllMocks();
  });

  describe('opening', () => {
    it('shows the content in a dialog that is modal, named by its title and described by its description', async () => {
      open({ title: 'Add company', description: 'A company owns branches.' });
      await settle();

      const dialog = one('[role="dialog"]');
      expect(dialog.getAttribute('aria-modal')).toBe('true');
      expect(document.getElementById(dialog.getAttribute('aria-labelledby') as string)?.textContent?.trim()).toBe('Add company');
      expect(document.getElementById(dialog.getAttribute('aria-describedby') as string)?.textContent?.trim()).toBe('A company owns branches.');
      expect(one('.first')).not.toBeUndefined();
    });

    it('has no description reference when it has no description', async () => {
      open({ title: 'Add company' });
      await settle();

      expect(one('[role="dialog"]').hasAttribute('aria-describedby')).toBe(false);
    });

    it('hands the content its data, and the mode, through injectModal()', async () => {
      const ref = open({ mode: 'edit', data: { id: 42 } });
      await settle();

      expect(ref.mode).toBe('edit');
      expect(ref.data).toEqual({ id: 42 });
      expect(ref.config.title).toBe('Add company');
    });

    it('defaults to create mode, and to a size picked from the content', async () => {
      const ref = open();
      await settle();

      expect(ref.mode).toBe('create');
      expect(ref.config.size).toBeUndefined();
      expect(ref.size()).toBe('sm');
    });

    it('creates the content from the injector it is given, so it sees the providers of the screen that opened it', async () => {
      const injector = Injector.create({ providers: [{ provide: SCREEN, useValue: 'from the screen' }], parent: TestBed.inject(Injector) });

      modals.open(TestScreen, { title: 'x', injector });
      await settle();

      expect(one('.screen').textContent).toBe('from the screen');
    });

    it('draws the title, the record it is about and a status, as text', async () => {
      open({ title: 'Northwind Trading', recordLabel: 'NWT', status: { label: 'Inactive', tone: 'warning' } });
      await settle();

      expect(one('.title').textContent?.trim()).toBe('Northwind Trading');
      expect(one('.record').textContent?.trim()).toBe('NWT');
      expect(one('.status').textContent?.trim()).toBe('Inactive');
      expect(one('.status').dataset['tone']).toBe('warning');
    });

    it('lets the content change the header while it is open', async () => {
      const ref = open({ title: 'Company' });
      await settle();

      ref.updateHeader({ title: 'Northwind Trading', recordLabel: 'NWT' });
      await settle();

      expect(one('.title').textContent?.trim()).toBe('Northwind Trading');
      expect(one('.record').textContent?.trim()).toBe('NWT');
      expect(ref.header().description).toBeUndefined();
    });

    it('has a close button with its own accessible name, and takes the words from UI_TEXT', async () => {
      open();
      await settle();
      expect(one('.close button').getAttribute('aria-label')).toBe(DEFAULT_UI_TEXT.close);
    });

    it('uses the words it is given for them', async () => {
      TestBed.resetTestingModule();
      TestBed.configureTestingModule({ providers: [{ provide: UI_TEXT, useValue: { ...DEFAULT_UI_TEXT, close: 'Schließen' } }] });
      modals = TestBed.inject(ModalService);

      open();
      await settle();

      expect(one('.close button').getAttribute('aria-label')).toBe('Schließen');
    });
  });

  describe('closing', () => {
    it('with a result: whoever opened it receives it, and the modal is gone', async () => {
      const ref = open();
      await settle();
      const result = lastValueFrom(ref.closed);

      press('.save');
      await settle();

      expect(await result).toBe('saved');
      expect(all('[role="dialog"]')).toHaveLength(0);
      expect(modals.openCount()).toBe(0);
    });

    it('without a result when it is dismissed', async () => {
      const ref = open();
      await settle();
      const result = lastValueFrom(ref.closed, { defaultValue: 'nothing' });

      await ref.requestClose();
      await settle();

      expect(await result).toBeUndefined();
    });

    it('tells a listener that arrives after it has closed how it closed', async () => {
      const ref = open();
      await settle();

      ref.close('saved');
      await settle();

      expect(await lastValueFrom(ref.closed)).toBe('saved');
    });

    it('can be closed only once: closing again changes nothing', async () => {
      const ref = open();
      await settle();
      const results: unknown[] = [];
      ref.closed.subscribe((result) => results.push(result));

      ref.close('first');
      ref.close('second');
      await settle();

      expect(results).toEqual(['first']);
    });

    it('marks itself as closing while it leaves', async () => {
      const ref = open();
      await settle();
      expect(ref.closing()).toBe(false);

      ref.close();

      expect(ref.closing()).toBe(true);
    });

    it('closeAll() closes every modal, without asking', async () => {
      open();
      open();
      await settle();
      one('.dirty').click();

      modals.closeAll();
      await settle();

      expect(all('[role="dialog"]')).toHaveLength(0);
      expect(modals.openCount()).toBe(0);
    });
  });

  describe('leaving (the exit animation)', () => {
    // jsdom has no animations. These tests give elements the part of the browser's animation API the shell uses.
    interface FakeAnimation {
      finished: Promise<unknown>;
      effect: { getComputedTiming: () => { iterations: number } };
    }
    const animation = (iterations: number, finished: Promise<unknown>): FakeAnimation => ({
      finished,
      effect: { getComputedTiming: () => ({ iterations }) },
    });

    function animate(forElement: (element: Element) => FakeAnimation[]) {
      Object.defineProperty(Element.prototype, 'getAnimations', {
        configurable: true,
        value(this: Element) {
          return forElement(this);
        },
      });
    }

    afterEach(() => {
      Reflect.deleteProperty(Element.prototype, 'getAnimations');
      vi.useRealTimers();
    });

    it('waits for the exit animation of the dimmed page and of the panel', async () => {
      let finish: () => void = () => undefined;
      const exiting = new Promise<void>((resolve) => (finish = resolve));
      animate((element) => (element.classList.contains('scrim') ? [animation(1, exiting)] : []));

      const ref = open();
      await settle();
      ref.close();
      await settle();
      expect(all('[role="dialog"]')).toHaveLength(1);
      expect(one('.scrim').hasAttribute('data-closing')).toBe(true);

      finish();
      await vi.waitFor(() => expect(all('[role="dialog"]')).toHaveLength(0));
    });

    it('does not wait for an animation that never ends, such as a spinner or a skeleton in the content', async () => {
      const endless = animation(Infinity, new Promise(() => undefined));
      // Endless animations everywhere: on the content, and even on the dimmed page itself.
      animate(() => [endless]);

      const ref = open();
      await settle();
      ref.close();

      await vi.waitFor(() => expect(all('[role="dialog"]')).toHaveLength(0));
    });

    it('closes after a short while even if an exit animation never finishes', async () => {
      // A finite animation that, for whatever reason, never reports that it has finished: on every element, whatever is asked of it.
      animate(() => [animation(1, new Promise(() => undefined))]);
      const ref = open();
      await settle();

      vi.useFakeTimers();
      ref.close();
      await vi.advanceTimersByTimeAsync(MAX_EXIT_WAIT_MS + 50);
      vi.useRealTimers();

      await vi.waitFor(() => expect(all('[role="dialog"]')).toHaveLength(0));
    });
  });

  describe('the one way a close is asked for (Escape, the close button, Cancel)', () => {
    const pressEscape = () => document.body.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));

    it('closes at once when nothing has changed: the close button', async () => {
      open();
      await settle();

      press('.close button');
      await settle();

      expect(all('[role="dialog"]')).toHaveLength(0);
    });

    it('closes at once when nothing has changed: Escape', async () => {
      open();
      await settle();

      pressEscape();
      await settle();

      expect(all('[role="dialog"]')).toHaveLength(0);
    });

    it('closes at once when nothing has changed: Cancel', async () => {
      open();
      await settle();

      press('.cancel');
      await settle();

      expect(all('[role="dialog"]')).toHaveLength(0);
    });

    it('with changes, asks first, and Keep editing leaves everything as it was', async () => {
      const ref = open();
      await settle();
      press('.dirty');

      pressEscape();
      await settle();

      expect(last('.title').textContent?.trim()).toBe(DEFAULT_UI_TEXT.discardTitle);
      expect(one('[role="alertdialog"]')).not.toBeUndefined();

      press('[role="alertdialog"] .footer button');
      await settle();

      expect(all('[role="dialog"]')).toHaveLength(1);
      expect(all('[role="alertdialog"]')).toHaveLength(0);
      expect(ref.dirty()).toBe(true);
      expect(ref.closing()).toBe(false);
    });

    it('with changes, Discard closes both the question and the form', async () => {
      const ref = open();
      await settle();
      press('.dirty');

      const closed = ref.requestClose();
      await settle();
      press('[role="alertdialog"] .footer button', 'first');
      await settle();

      expect(await closed).toBe(true);
      await vi.waitFor(() => expect(all('[role="dialog"], [role="alertdialog"]')).toHaveLength(0));
    });

    it('with changes, the close button asks as well', async () => {
      open();
      await settle();
      press('.dirty');

      press('.close button', 'first');
      await settle();

      expect(one('[role="alertdialog"]')).not.toBeUndefined();
    });

    it('asks with the safe answer, Keep editing, as the focused one', async () => {
      const ref = open();
      await settle();
      ref.setDirty();

      void ref.requestClose();
      await settle();

      expect(document.activeElement?.textContent?.trim()).toBe(DEFAULT_UI_TEXT.keepEditing);
    });

    it('does not ask again once the changes are saved', async () => {
      const ref = open();
      await settle();
      ref.setDirty();
      ref.setDirty(false);

      await ref.requestClose();
      await settle();

      expect(all('[role="alertdialog"]')).toHaveLength(0);
      expect(all('[role="dialog"]')).toHaveLength(0);
    });

    it('is refused while a save is in progress: nothing closes and nothing is asked', async () => {
      const ref = open();
      await settle();
      press('.busy');
      expect(ref.busy()).toBe(true);

      pressEscape();
      press('.close button', 'first');
      const closed = await ref.requestClose();
      await settle();

      expect(closed).toBe(false);
      expect(all('[role="dialog"]')).toHaveLength(1);
      expect(all('[role="alertdialog"]')).toHaveLength(0);
    });

    it('can still be closed by the code that is saving, with the result', async () => {
      const ref = open();
      await settle();
      ref.setBusy(true);
      const result = lastValueFrom(ref.closed);

      ref.close('saved');
      await settle();

      expect(await result).toBe('saved');
    });

    it('only the topmost modal hears Escape', async () => {
      open();
      await settle();
      open({ title: 'Nested' });
      await settle();

      pressEscape();
      await settle();

      expect(all('[role="dialog"]')).toHaveLength(1);
      expect(one('.title').textContent?.trim()).toBe('Add company');
    });

    it('ignores Escape with a modifier key, which is somebody else\'s shortcut', async () => {
      open();
      await settle();

      document.body.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', ctrlKey: true, bubbles: true }));
      await settle();

      expect(all('[role="dialog"]')).toHaveLength(1);
    });
  });

  describe('the dimmed page', () => {
    const clickOnThePage = (target: HTMLElement) => {
      target.dispatchEvent(new Event('pointerdown', { bubbles: true }));
      target.dispatchEvent(new MouseEvent('click', { bubbles: true }));
    };

    it('never closes a form: it is too easy to lose what was typed', async () => {
      open({ mode: 'create' });
      await settle();

      clickOnThePage(one('.scrim'));
      await settle();

      expect(all('[role="dialog"]')).toHaveLength(1);
    });

    it('closes a read-only view', async () => {
      open({ mode: 'view' });
      await settle();

      clickOnThePage(one('.scrim'));
      await settle();

      expect(all('[role="dialog"]')).toHaveLength(0);
    });

    it('can be told to close a form, and then still asks about unsaved changes', async () => {
      const ref = open({ mode: 'edit', closeOnBackdrop: true });
      await settle();
      ref.setDirty();

      clickOnThePage(one('.scrim'));
      await settle();

      expect(one('[role="alertdialog"]')).not.toBeUndefined();
    });

    it('ignores a click that began inside the panel and ended on the page (selecting text, dragging out)', async () => {
      open({ mode: 'view' });
      await settle();

      one('.panel').dispatchEvent(new Event('pointerdown', { bubbles: true }));
      one('.scrim').dispatchEvent(new MouseEvent('click', { bubbles: true }));
      await settle();

      expect(all('[role="dialog"]')).toHaveLength(1);
    });

    it('ignores a click inside the panel', async () => {
      open({ mode: 'view' });
      await settle();

      clickOnThePage(one('.panel'));
      await settle();

      expect(all('[role="dialog"]')).toHaveLength(1);
    });
  });

  describe('size', () => {
    const size = () => one('.panel').dataset['size'];

    it.each(['sm', 'md', 'lg', 'xl', 'fullscreen'] as const)('uses %s when it is asked for, whatever the content weighs', async (requested) => {
      modals.open(TestWeighted, { title: 'x', size: requested, data: { weights: [1, 1, 1, 1, 1, 1, 1, 1, 1, 1] } });
      await settle();

      expect(size()).toBe(requested);
    });

    it.each([
      [[1, 1, 1], 'sm'],
      [[1, 1, 1, 1], 'sm'],
      [[1, 1, 1, 1, 1], 'md'],
      [Array(8).fill(1), 'md'],
      [Array(9).fill(1), 'lg'],
      [Array(16).fill(1), 'lg'],
      [Array(17).fill(1), 'xl'],
      [[2, 2, 2, 1, 1], 'md'],
      [[2, 2, 2, 2, 1], 'lg'],
    ] as const)('picks from what the content weighs: %j is %s', async (weights, expected) => {
      modals.open(TestWeighted, { title: 'x', data: { weights: [...weights] } });
      await settle();

      expect(size()).toBe(expected);
    });

    it('is at least extra large when the content says it needs tabs or a table of lines', async () => {
      modals.open(TestWeighted, { title: 'x', data: { weights: [1, 1], tabs: true } });
      await settle();

      expect(size()).toBe('xl');
    });

    it('is never fullscreen unless asked: a form of any weight stops at extra large', async () => {
      modals.open(TestWeighted, { title: 'x', data: { weights: Array(80).fill(2) } });
      await settle();

      expect(size()).toBe('xl');
    });

    it('is decided by the first render and then fixed: content that grows afterwards does not make the modal jump', async () => {
      const ref = modals.open(TestLate, { title: 'x' });
      await settle();
      expect(size()).toBe('sm');

      one('.grow').click();
      await settle();

      expect(size()).toBe('sm');
      expect(ref.size()).toBe('sm');
    });
  });

  describe('the soft shadows that show there is more to scroll', () => {
    // jsdom has no layout and no ResizeObserver. These tests give the body a size, and the page the observer, to find out what the
    // shell does with them.
    class FakeObserver {
      static instances: FakeObserver[] = [];
      observed: Element[] = [];
      disconnected = false;
      constructor(readonly callback: () => void) {
        FakeObserver.instances.push(this);
      }
      observe(element: Element) {
        this.observed.push(element);
      }
      disconnect() {
        this.disconnected = true;
      }
    }

    const metrics = { scrollTop: 0, clientHeight: 400, scrollHeight: 400 };
    const body = () => one('.body');
    const attribute = (name: string) => one('.panel').hasAttribute(name);

    function size(element: HTMLElement) {
      for (const name of Object.keys(metrics) as (keyof typeof metrics)[]) {
        Object.defineProperty(element, name, { configurable: true, get: () => metrics[name] });
      }
    }

    beforeEach(() => {
      FakeObserver.instances = [];
      Object.assign(metrics, { scrollTop: 0, clientHeight: 400, scrollHeight: 400 });
      vi.stubGlobal('ResizeObserver', FakeObserver);
    });

    afterEach(() => {
      vi.unstubAllGlobals();
    });

    it('watches the body, and what is in it, while the modal is open, and stops when it closes', async () => {
      const ref = open();
      await settle();

      expect(FakeObserver.instances).toHaveLength(1);
      expect(FakeObserver.instances[0].observed).toContain(body());
      expect(FakeObserver.instances[0].observed).toContain(body().firstElementChild);
      expect(FakeObserver.instances[0].disconnected).toBe(false);

      ref.close();
      await settle();

      expect(FakeObserver.instances[0].disconnected).toBe(true);
    });

    it('shows neither shadow while everything fits', async () => {
      open();
      await settle();
      size(body());

      FakeObserver.instances[0].callback();
      await settle();

      expect(attribute('data-more-above')).toBe(false);
      expect(attribute('data-more-below')).toBe(false);
    });

    it('shows there is more below when the content is taller than the body, as soon as the body is resized', async () => {
      open();
      await settle();
      size(body());
      metrics.scrollHeight = 1000;

      FakeObserver.instances[0].callback();
      await settle();

      expect(attribute('data-more-below')).toBe(true);
      expect(attribute('data-more-above')).toBe(false);
    });

    it('follows the scrolling: more above once scrolled, nothing below at the bottom', async () => {
      open();
      await settle();
      size(body());
      metrics.scrollHeight = 1000;

      metrics.scrollTop = 300;
      body().dispatchEvent(new Event('scroll'));
      await settle();
      expect(attribute('data-more-above')).toBe(true);
      expect(attribute('data-more-below')).toBe(true);

      metrics.scrollTop = 600; // 600 + 400 = the whole content
      body().dispatchEvent(new Event('scroll'));
      await settle();
      expect(attribute('data-more-above')).toBe(true);
      expect(attribute('data-more-below')).toBe(false);
    });

    it('works where there is no ResizeObserver at all', async () => {
      vi.unstubAllGlobals();
      vi.stubGlobal('ResizeObserver', undefined);

      open();
      await settle();

      expect(all('[role="dialog"]')).toHaveLength(1);
    });
  });

  describe('the footer', () => {
    it('shows what the content registered, below the body, and it keeps working', async () => {
      const ref = open();
      await settle();

      expect(all('.footer button')).toHaveLength(4);
      expect(one('.footer').previousElementSibling?.classList.contains('body')).toBe(true);

      press('.footer .save');
      await settle();
      expect(ref.closing()).toBe(true);
    });

    it('is not drawn when the content has none', async () => {
      open({}, TestPlain as unknown as typeof TestForm);
      await settle();

      expect(all('.footer')).toHaveLength(0);
      expect(one('.plain').textContent).toContain('Nothing to fill in.');
    });
  });

  describe('focus', () => {
    it('goes to the first field of a form', async () => {
      open();
      await settle();

      expect(document.activeElement).toBe(one('.first'));
    });

    it('goes to what the content marked, over the first field', async () => {
      open({}, TestMarked as unknown as typeof TestForm);
      await settle();

      expect(document.activeElement).toBe(one('.marked'));
    });

    it('goes to the first thing in the footer of a read-only view, not to a field', async () => {
      open({ mode: 'view' });
      await settle();

      expect(document.activeElement).toBe(one('.footer .save'));
    });

    it('goes back to what had it when the modal closes', async () => {
      const ref = open();
      await settle();
      expect(document.activeElement).not.toBe(opener);

      ref.close();
      await settle();
      await vi.waitFor(() => expect(document.activeElement).toBe(opener));
    });

    it('goes back to the field of the first modal after a question about it is answered, although the modal was inert while it was asked', async () => {
      // A browser will not focus anything inside an inert subtree, which jsdom does not model: so say so.
      const focus = HTMLElement.prototype.focus;
      vi.spyOn(HTMLElement.prototype, 'focus').mockImplementation(function (this: HTMLElement, options?: FocusOptions) {
        if (!this.closest('[inert]')) {
          focus.call(this, options);
        }
      });

      const ref = open();
      await settle();
      expect(document.activeElement).toBe(one('.first'));
      ref.setDirty();

      void ref.requestClose();
      await settle();
      expect(document.activeElement?.textContent?.trim()).toBe(DEFAULT_UI_TEXT.keepEditing);

      press('[role="alertdialog"] .footer button'); // Keep editing
      await settle();

      await vi.waitFor(() => expect(document.activeElement).toBe(one('.first')));
    });

    it('goes back to the first modal, not the page, when the second one closes', async () => {
      open();
      await settle();
      const inner = open({ title: 'Nested' });
      await settle();
      expect(last('.first')).toBe(document.activeElement);

      inner.close();
      await settle();

      await vi.waitFor(() => expect(one('.first')).toBe(document.activeElement));
    });
  });

  describe('stacking', () => {
    it('lets a form be opened over a form, and marks the first as covered while the second is open', async () => {
      const first = open({ title: 'First' });
      await settle();
      const second = open({ title: 'Second' });
      await settle();

      expect(first.level).toBe(0);
      expect(second.level).toBe(1);
      expect(modals.openCount()).toBe(2);
      expect(all('erp-modal')[0].hasAttribute('inert')).toBe(true);
      expect(all('erp-modal')[1].hasAttribute('inert')).toBe(false);

      second.close();
      await settle();
      expect(all('erp-modal')[0].hasAttribute('inert')).toBe(false);
    });

    it('does not let a third form be opened: the flow is too deep', async () => {
      open();
      open();
      await settle();

      expect(() => open()).toThrow(/At most 2 modals/);
    });

    it('lets a question be asked over two forms, but only one question at a time', async () => {
      open();
      open();
      await settle();

      const first = modals.confirm({ title: 'Sure?', message: 'Really?' });
      await settle();
      expect(all('[role="alertdialog"]')).toHaveLength(1);

      await expect(modals.confirm({ title: 'Again?', message: 'Again?' })).rejects.toThrow(/Only one question/);

      press('[role="alertdialog"] .footer button');
      await settle();
      expect(await first).toBe(true);
    });

    it('lets forms be opened again once one is closed', async () => {
      const first = open();
      open();
      await settle();

      first.close();
      await settle();

      expect(() => open()).not.toThrow();
    });
  });

  it('has no accessibility violations: a form', async () => {
    open({ title: 'Add company', description: 'A company owns branches.', recordLabel: 'NWT', status: { label: 'Active', tone: 'success' } });
    await settle();

    await expectNoAxeViolations(overlay());
  });

  it('has no accessibility violations: two modals, and a question over them', async () => {
    open();
    open({ title: 'Nested' });
    await settle();
    void modals.confirm({ title: 'Sure?', message: 'Really?', tone: 'danger', confirmLabel: 'Delete' });
    await settle();

    await expectNoAxeViolations(overlay());
  });
});
