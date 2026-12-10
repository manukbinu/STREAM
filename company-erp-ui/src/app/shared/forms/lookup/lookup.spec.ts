import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { Observable, Subject } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { ModalService } from '../../modal/modal-service';
import { ModalSizing } from '../../modal/modal-sizing';
import { DEFAULT_UI_TEXT } from '../../ui-text';
import { Lookup, type LookupOption, type LookupResolve } from './lookup';

const SUPPLIERS: readonly LookupOption<number>[] = [
  { value: 1, label: 'Acme Industrial Supplies', description: 'Mumbai' },
  { value: 2, label: 'Acme Logistics' },
  { value: 3, label: 'Gulf Horizon Logistics', description: 'Riyadh' },
];

/** One question the lookup put to the server, which the test answers (or does not) when it likes. */
interface Call {
  readonly term: string;
  /** The lookup stopped waiting for the answer. */
  unsubscribed: boolean;
  reply(options: readonly LookupOption<number>[]): void;
  fail(): void;
}

let calls: Call[] = [];

/** The search the host gives the lookup: an observable per question, answered by the test. */
function search(term: string): Observable<readonly LookupOption<number>[]> {
  return new Observable((subscriber) => {
    const call: Call = {
      term,
      unsubscribed: false,
      reply: (options) => {
        subscriber.next(options);
        subscriber.complete();
      },
      fail: () => subscriber.error(new Error('The server is away.')),
    };
    calls.push(call);
    return () => {
      call.unsubscribed = true;
    };
  });
}

@Component({
  imports: [Lookup, ReactiveFormsModule],
  template: `
    <form (submit)="submitted = true; $event.preventDefault()">
      <erp-lookup
        label="Supplier"
        hint="Who sells it"
        [search]="search"
        [resolve]="resolve()"
        [minChars]="minChars()"
        [debounceMs]="debounceMs()"
        [placeholder]="placeholder()"
        [clearable]="clearable()"
        [readonly]="readonly()"
        [icon]="icon()"
        [required]="markedRequired()"
        [formControl]="control"
      />
    </form>
    <button type="button" class="outside">Outside</button>
  `,
})
class FieldHost {
  readonly search = search;
  readonly control = new FormControl<number | null>(null);
  readonly resolve = signal<LookupResolve<number> | undefined>(undefined);
  readonly minChars = signal(0);
  readonly debounceMs = signal(250);
  readonly placeholder = signal<string | undefined>(undefined);
  readonly clearable = signal(true);
  readonly readonly = signal(false);
  readonly icon = signal<'building' | undefined>(undefined);
  readonly markedRequired = signal(false);
  submitted = false;
}

@Component({
  imports: [Lookup],
  template: `<erp-lookup ariaLabel="Supplier" [search]="search" [(value)]="value" />`,
})
class SignalHost {
  readonly search = search;
  readonly value = signal<number | null>(null);
}

@Component({
  imports: [Lookup, ReactiveFormsModule],
  template: `<erp-lookup label="Supplier" [search]="search" [formControl]="control" />`,
})
class InModal {
  readonly search = search;
  readonly control = new FormControl<number | null>(null);
}

/** A lookup in a row of filters: no hint, and it gives up the line under it. */
@Component({ imports: [Lookup], template: `<erp-lookup ariaLabel="Person" [search]="search" [reserve]="reserve()" />` })
class FilterHost {
  readonly search = search;
  readonly reserve = signal(false);
}

describe('Lookup', () => {
  /** Lets what was just done be drawn: the list is created in one pass and renders in the next. */
  async function settle() {
    for (let round = 0; round < 8; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
  }

  async function render() {
    const fixture = TestBed.createComponent(FieldHost);
    fixture.detectChanges();
    await settle();
    return { fixture, host: fixture.componentInstance, control: fixture.componentInstance.control, element: fixture.nativeElement as HTMLElement };
  }

  const field = () => document.querySelector<HTMLInputElement>('erp-lookup input.native') as HTMLInputElement;
  const listbox = () => document.querySelector<HTMLElement>('.cdk-overlay-container [role="listbox"]');
  const options = () => [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="option"]')];
  const labels = () => options().map((option) => option.querySelector('.option-label, .option-text')?.textContent?.trim());
  const active = () => options().find((option) => option.hasAttribute('data-active'));
  const status = () => document.querySelector('.cdk-overlay-container .status')?.textContent?.replace(/\s+/g, ' ').trim();
  const clearButton = () => document.querySelector<HTMLButtonElement>('erp-lookup .clear button');
  const message = () => document.querySelector('erp-lookup .message')?.textContent?.trim();
  const press = (target: Element, key: string, init: KeyboardEventInit = {}) => {
    const event = new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true, ...init });
    target.dispatchEvent(event);
    return event;
  };

  /** Types into the field, as a person does: the text is what is in it, and an `input` event says so. */
  async function type(text: string) {
    field().value = text;
    field().dispatchEvent(new Event('input', { bubbles: true }));
    await settle();
  }

  /** Waits out the pause after typing, so that the question is asked. */
  async function pause(ms = 250) {
    await vi.advanceTimersByTimeAsync(ms);
    await settle();
  }

  beforeEach(() => {
    calls = [];
    vi.useFakeTimers();
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  describe('the field', () => {
    it('shows its label, its hint and the library’s placeholder while it is empty', async () => {
      await render();

      expect(document.querySelector('erp-lookup label')?.textContent).toContain('Supplier');
      expect(message()).toBe('Who sells it');
      expect(field().getAttribute('placeholder')).toBe(DEFAULT_UI_TEXT.lookupPlaceholder);
      expect(field().value).toBe('');
    });

    it('keeps the line under it for a message, and gives it up when it is asked to, for a row of filters', async () => {
      const fixture = TestBed.createComponent(FilterHost);
      fixture.detectChanges();
      const message = () => (fixture.nativeElement as HTMLElement).querySelector('.message') as HTMLElement;

      expect(message().hasAttribute('data-collapsed')).toBe(true);

      fixture.componentInstance.reserve.set(true);
      fixture.detectChanges();
      expect(message().hasAttribute('data-collapsed')).toBe(false);
    });

    it('takes its own placeholder', async () => {
      const { host, fixture } = await render();

      host.placeholder.set('Find a supplier');
      fixture.detectChanges();

      expect(field().getAttribute('placeholder')).toBe('Find a supplier');
    });

    it('is an editable combobox with a list, named by its label and described by its hint', async () => {
      await render();

      expect(field().getAttribute('role')).toBe('combobox');
      expect(field().getAttribute('aria-autocomplete')).toBe('list');
      expect(field().getAttribute('aria-haspopup')).toBe('listbox');
      expect(field().getAttribute('aria-expanded')).toBe('false');
      expect(field().hasAttribute('aria-controls')).toBe(false);
      expect(field().getAttribute('autocomplete')).toBe('off');
      const label = document.querySelector('erp-lookup label') as HTMLLabelElement;
      expect(label.getAttribute('for')).toBe(field().id);
      expect(document.getElementById(field().getAttribute('aria-describedby') as string)?.textContent).toContain('Who sells it');
    });

    it('shows an icon at the start when it is given one, and a chevron at the end', async () => {
      const { host, fixture } = await render();
      expect(document.querySelector('erp-lookup .icon')).toBeNull();
      expect(document.querySelector('erp-lookup .chevron')).not.toBeNull();

      host.icon.set('building');
      fixture.detectChanges();

      expect(document.querySelector('erp-lookup .icon')).not.toBeNull();
    });

    it('does nothing for the server until the person does something', async () => {
      await render();
      await pause(1000);

      expect(calls).toHaveLength(0);
    });
  });

  describe('showing a value that is already there', () => {
    it('asks `resolve` for its label, and says it is busy until the label is there, without searching', async () => {
      const { host, control, fixture } = await render();
      const answer = new Subject<LookupOption<number> | null>();
      host.resolve.set(() => answer);

      control.setValue(3);
      fixture.detectChanges();
      await settle();
      expect(field().value).toBe('');
      expect(field().getAttribute('aria-busy')).toBe('true');

      answer.next(SUPPLIERS[2]);
      await settle();

      expect(field().value).toBe('Gulf Horizon Logistics');
      expect(field().hasAttribute('aria-busy')).toBe(false);
      expect(calls).toHaveLength(0);
      expect(control.value).toBe(3);
    });

    it('takes a promise as well', async () => {
      const { host, control, fixture } = await render();
      host.resolve.set((value) => Promise.resolve(SUPPLIERS.find((supplier) => supplier.value === value) ?? null));

      control.setValue(2);
      fixture.detectChanges();
      await settle();

      expect(field().value).toBe('Acme Logistics');
    });

    it('shows the value itself when `resolve` finds nothing, fails, or is not there, so that the field is never blank and wrong', async () => {
      const { host, control, fixture } = await render();

      control.setValue(7);
      fixture.detectChanges();
      await settle();
      expect(field().value).toBe('7');

      host.resolve.set(() => Promise.resolve(null));
      control.setValue(8);
      fixture.detectChanges();
      await settle();
      expect(field().value).toBe('8');

      host.resolve.set(() => Promise.reject(new Error('gone')));
      control.setValue(9);
      fixture.detectChanges();
      await settle();
      expect(field().value).toBe('9');
      expect(field().hasAttribute('aria-busy')).toBe(false);
    });

    it('lets a newer value count for more than the answer for an older one that arrives late', async () => {
      const { host, control, fixture } = await render();
      const first = new Subject<LookupOption<number> | null>();
      host.resolve.set((value) => (value === 1 ? first : Promise.resolve(SUPPLIERS[1])));

      control.setValue(1);
      fixture.detectChanges();
      await settle();
      control.setValue(2);
      fixture.detectChanges();
      await settle();
      expect(field().value).toBe('Acme Logistics');

      first.next(SUPPLIERS[0]);
      await settle();

      expect(field().value).toBe('Acme Logistics');
    });

    it('empties the field when the form empties the control, and follows it as it changes', async () => {
      const { host, control, fixture } = await render();
      host.resolve.set((value) => Promise.resolve(SUPPLIERS.find((supplier) => supplier.value === value) ?? null));
      control.setValue(1);
      fixture.detectChanges();
      await settle();
      expect(field().value).toBe('Acme Industrial Supplies');

      control.reset();
      fixture.detectChanges();
      await settle();

      expect(field().value).toBe('');
    });

    it('is the flat label alone when it is read-only, without a field', async () => {
      const { host, control, fixture } = await render();
      host.resolve.set(() => Promise.resolve(SUPPLIERS[0]));
      control.setValue(1);
      host.readonly.set(true);
      fixture.detectChanges();
      await settle();

      expect(document.querySelector('erp-lookup input')).toBeNull();
      expect(document.querySelector('erp-lookup erp-field-value')?.textContent).toContain('Acme Industrial Supplies');
    });
  });

  describe('searching', () => {
    it('opens the list when the person types, and asks once they stop, for all of what they typed', async () => {
      await render();
      field().focus();

      await type('a');
      await pause(100);
      await type('ac');
      await pause(100);
      await type('acm');
      expect(calls).toHaveLength(0);
      expect(field().getAttribute('aria-expanded')).toBe('true');
      expect(field().getAttribute('aria-controls')).toBe(listbox()?.id ?? document.querySelector('.cdk-overlay-container [role="listbox"]')?.id);

      await pause(250);

      expect(calls.map((call) => call.term)).toEqual(['acm']);
    });

    it('waits as long as `debounceMs` says', async () => {
      const { host, fixture } = await render();
      host.debounceMs.set(600);
      fixture.detectChanges();

      await type('acm');
      await pause(400);
      expect(calls).toHaveLength(0);

      await pause(250);
      expect(calls).toHaveLength(1);
    });

    it('says it is searching while it waits for the answer, and then shows the results, the first of them active', async () => {
      await render();
      await type('acm');
      await pause();

      expect(status()).toBe(DEFAULT_UI_TEXT.loading);
      expect(document.querySelector('.cdk-overlay-container .status erp-spinner')).not.toBeNull();
      expect(listbox()?.getAttribute('aria-busy')).toBe('true');

      calls[0].reply(SUPPLIERS);
      await settle();

      expect(options()).toHaveLength(3);
      expect(labels()).toEqual(['Acme Industrial SuppliesMumbai', 'Acme Logistics', 'Gulf Horizon LogisticsRiyadh']);
      expect(options()[0].querySelector('.option-description')?.textContent).toBe('Mumbai');
      expect(active()).toBe(options()[0]);
      expect(field().getAttribute('aria-activedescendant')).toBe(options()[0].id);
      expect(listbox()?.hasAttribute('aria-busy')).toBe(false);
    });

    it('tells a screen reader how many results there are, and does not show it', async () => {
      await render();
      await type('acm');
      await pause();

      calls[0].reply(SUPPLIERS);
      await settle();
      expect(document.querySelector('.cdk-overlay-container .status .sr')?.textContent).toBe('3 results available.');
      expect(status()).toContain('3 results available.');

      await type('acme l');
      await pause();
      calls[1].reply([SUPPLIERS[1]]);
      await settle();
      expect(document.querySelector('.cdk-overlay-container .status .sr')?.textContent).toBe('1 result available.');
    });

    it('says there is nothing, and hides the empty list', async () => {
      await render();
      await type('zzz');
      await pause();

      calls[0].reply([]);
      await settle();

      expect(status()).toBe(DEFAULT_UI_TEXT.lookupNoResults);
      expect(options()).toHaveLength(0);
      expect(listbox()?.hasAttribute('hidden')).toBe(true);
    });

    it('says the search failed, and offers to try it again as a row the keyboard reaches', async () => {
      const { control } = await render();
      await type('acm');
      await pause();

      calls[0].fail();
      await settle();

      expect(status()).toBe(DEFAULT_UI_TEXT.lookupError);
      expect(options().map((option) => option.textContent?.trim())).toEqual([DEFAULT_UI_TEXT.lookupRetry]);
      expect(active()).toBe(options()[0]);
      expect(control.value).toBeNull();

      const event = press(field(), 'Enter');
      await settle();

      expect(event.defaultPrevented).toBe(true);
      expect(calls.map((call) => call.term)).toEqual(['acm', 'acm']);
      expect(status()).toBe(DEFAULT_UI_TEXT.loading);

      calls[1].reply(SUPPLIERS);
      await settle();
      expect(options()).toHaveLength(3);
    });

    it('tries again when the row is pressed', async () => {
      await render();
      await type('acm');
      await pause();
      calls[0].fail();
      await settle();

      options()[0].click();
      await settle();

      expect(calls).toHaveLength(2);
      expect(listbox()).not.toBeNull();
    });

    it('drops a search that is still out when a newer one starts, so that an old answer cannot overwrite a new one', async () => {
      await render();
      await type('ac');
      await pause();
      await type('acm');
      await pause();
      expect(calls.map((call) => call.term)).toEqual(['ac', 'acm']);
      expect(calls[0].unsubscribed).toBe(true);

      calls[1].reply([SUPPLIERS[0]]);
      await settle();
      calls[0].reply(SUPPLIERS); // too late: nobody is listening
      await settle();

      expect(labels()).toEqual(['Acme Industrial SuppliesMumbai']);
    });

    it('takes the options as a promise as well', async () => {
      @Component({
        imports: [Lookup],
        template: `<erp-lookup ariaLabel="Supplier" [search]="search" />`,
      })
      class WithPromise {
        readonly search = (term: string) => Promise.resolve(SUPPLIERS.filter((supplier) => supplier.label.toLowerCase().includes(term)));
      }
      const fixture = TestBed.createComponent(WithPromise);
      fixture.detectChanges();
      await settle();

      await type('logistics');
      await pause();

      expect(labels()).toEqual(['Acme Logistics', 'Gulf Horizon LogisticsRiyadh']);
    });

    it('waits for `minChars` letters, and says so in the list', async () => {
      const { host, fixture } = await render();
      host.minChars.set(3);
      fixture.detectChanges();

      await type('ac');
      await pause();

      expect(calls).toHaveLength(0);
      expect(status()).toBe('Type at least 3 characters to search.');

      await type('acm');
      await pause();
      expect(calls.map((call) => call.term)).toEqual(['acm']);
    });

    it('does not count blanks as letters', async () => {
      const { host, fixture } = await render();
      host.minChars.set(2);
      fixture.detectChanges();

      await type('a ');
      await pause();

      expect(calls).toHaveLength(0);
    });
  });

  describe('opening', () => {
    it('opens on a press and asks at once, for nothing, so that the server’s first suggestions show', async () => {
      await render();

      field().click();
      await settle();

      expect(listbox()).not.toBeNull();
      expect(calls.map((call) => call.term)).toEqual(['']);

      calls[0].reply(SUPPLIERS);
      await settle();
      expect(options()).toHaveLength(3);
    });

    it('opens with the arrow, and asks at once', async () => {
      await render();
      field().focus();

      const event = press(field(), 'ArrowDown');
      await settle();

      expect(event.defaultPrevented).toBe(true);
      expect(listbox()).not.toBeNull();
      expect(calls.map((call) => call.term)).toEqual(['']);
      expect(document.activeElement).toBe(field());
    });

    it('asks at once, for the words that are typed, when it is opened again', async () => {
      await render();
      await type('acm');
      press(field(), 'Escape');
      await settle();

      press(field(), 'ArrowDown');
      await settle();

      // Escape put the label back: what was typed is gone, so it asks for nothing.
      expect(calls.at(-1)?.term).toBe('');
    });

    it('does not close on a second press, because a press is also how the cursor is put somewhere', async () => {
      await render();
      field().click();
      await settle();

      field().click();
      await settle();

      expect(listbox()).not.toBeNull();
    });

    it('waits for letters before it says anything with `minChars`, even when opened with a press', async () => {
      const { host, fixture } = await render();
      host.minChars.set(2);
      fixture.detectChanges();

      field().click();
      await settle();

      expect(calls).toHaveLength(0);
      expect(status()).toBe('Type at least 2 characters to search.');
    });

    it('does not open when it is disabled or read-only', async () => {
      const { control, fixture } = await render();

      control.disable();
      fixture.detectChanges();
      field().click();
      await settle();

      expect(field().disabled).toBe(true);
      expect(listbox()).toBeNull();
    });
  });

  describe('choosing with the keyboard', () => {
    async function openWithResults() {
      const view = await render();
      field().focus();
      await type('acm');
      await pause();
      calls[0].reply(SUPPLIERS);
      await settle();
      return view;
    }

    it('moves with the arrows and the pages, and stops at the ends', async () => {
      await openWithResults();

      press(field(), 'ArrowDown');
      await settle();
      expect(active()).toBe(options()[1]);

      press(field(), 'ArrowDown');
      press(field(), 'ArrowDown');
      await settle();
      expect(active()).toBe(options()[2]);

      press(field(), 'ArrowUp');
      await settle();
      expect(active()).toBe(options()[1]);

      press(field(), 'PageDown');
      await settle();
      expect(active()).toBe(options()[2]);

      press(field(), 'PageUp');
      await settle();
      expect(active()).toBe(options()[0]);
    });

    it('stops the page from scrolling with the keys it uses, and leaves Home and End to the cursor', async () => {
      await openWithResults();

      for (const key of ['ArrowDown', 'ArrowUp', 'PageDown', 'PageUp']) {
        expect(press(field(), key).defaultPrevented).toBe(true);
      }
      expect(press(field(), 'Home').defaultPrevented).toBe(false);
      expect(press(field(), 'End').defaultPrevented).toBe(false);
    });

    it('chooses the active result with Enter, closes, puts its label in the field and keeps the focus there', async () => {
      const { control } = await openWithResults();
      press(field(), 'ArrowDown');
      await settle();

      const event = press(field(), 'Enter');
      await settle();

      expect(event.defaultPrevented).toBe(true);
      expect(control.value).toBe(2);
      expect(field().value).toBe('Acme Logistics');
      expect(listbox()).toBeNull();
      expect(document.activeElement).toBe(field());
    });

    it('chooses the first result with Enter alone, because it is the one that is active when the results come', async () => {
      const { control } = await openWithResults();

      press(field(), 'Enter');
      await settle();

      expect(control.value).toBe(1);
      expect(field().value).toBe('Acme Industrial Supplies');
    });

    it('does not let Enter reach the form while the list is open, and lets it through when the list is closed', async () => {
      const { host } = await openWithResults();

      const whileOpen = press(field(), 'Enter');
      await settle();
      expect(whileOpen.defaultPrevented).toBe(true);
      expect(host.submitted).toBe(false);

      const closed = press(field(), 'Enter');
      expect(closed.defaultPrevented).toBe(false);
    });

    it('closes on Enter with nothing to choose, and chooses nothing', async () => {
      const { control } = await render();
      await type('zzz');
      await pause();
      calls[0].reply([]);
      await settle();

      const event = press(field(), 'Enter');
      await settle();

      expect(event.defaultPrevented).toBe(true);
      expect(control.value).toBeNull();
      expect(listbox()).toBeNull();
    });

    it('closes on Escape and puts the label of what was chosen back, choosing nothing', async () => {
      const { host, control, fixture } = await render();
      host.resolve.set(() => Promise.resolve(SUPPLIERS[2]));
      control.setValue(3);
      fixture.detectChanges();
      await settle();
      field().focus();
      await type('acm');
      await pause();
      calls[0].reply(SUPPLIERS);
      await settle();

      press(field(), 'Escape');
      await settle();

      expect(listbox()).toBeNull();
      expect(control.value).toBe(3);
      expect(field().value).toBe('Gulf Horizon Logistics');
      expect(document.activeElement).toBe(field());
    });

    it('keeps with Tab a result that the arrows moved to, as a native select does, and not the one that happens to be first', async () => {
      const { control } = await openWithResults();
      press(field(), 'Tab');
      await settle();
      expect(control.value).toBeNull();
      expect(field().value).toBe('');
      expect(listbox()).toBeNull();

      await type('acm');
      await pause();
      calls[1].reply(SUPPLIERS);
      await settle();
      press(field(), 'ArrowDown');
      await settle();
      const event = press(field(), 'Tab');
      await settle();

      expect(event.defaultPrevented).toBe(false);
      expect(control.value).toBe(2);
      expect(field().value).toBe('Acme Logistics');
    });
  });

  describe('choosing with the mouse', () => {
    it('chooses a result that is pressed', async () => {
      const { control } = await render();
      await type('acm');
      await pause();
      calls[0].reply(SUPPLIERS);
      await settle();

      options()[2].click();
      await settle();

      expect(control.value).toBe(3);
      expect(field().value).toBe('Gulf Horizon Logistics');
      expect(listbox()).toBeNull();
    });

    it('does not take the focus from the field when the list is pressed', async () => {
      await render();
      field().click();
      await settle();
      calls[0].reply(SUPPLIERS);
      await settle();

      const event = new MouseEvent('mousedown', { bubbles: true, cancelable: true });
      options()[0].dispatchEvent(event);

      expect(event.defaultPrevented).toBe(true);
    });

    it('marks the result that is held with a check, and says so to a screen reader', async () => {
      const { host, control, fixture } = await render();
      host.resolve.set(() => Promise.resolve(SUPPLIERS[1]));
      control.setValue(2);
      fixture.detectChanges();
      await settle();

      field().click();
      await settle();
      calls[0].reply(SUPPLIERS);
      await settle();

      expect(options().map((option) => option.getAttribute('aria-selected'))).toEqual(['false', 'true', 'false']);
      expect(options().map((option) => option.querySelector('.option-check') !== null)).toEqual([false, true, false]);
    });

    it('closes on a press anywhere else, and puts the label back', async () => {
      await render();
      await type('acm');

      (document.querySelector('.outside') as HTMLElement).click();
      await settle();

      expect(listbox()).toBeNull();
      expect(field().value).toBe('');
    });
  });

  describe('as a form control', () => {
    it('tells the control what was chosen, and marks it changed; choosing what it already holds is no change', async () => {
      const { host, control, fixture } = await render();
      host.resolve.set(() => Promise.resolve(SUPPLIERS[0]));
      control.setValue(1);
      fixture.detectChanges();
      await settle();
      const changes: (number | null)[] = [];
      control.valueChanges.subscribe((value) => changes.push(value));

      field().click();
      await settle();
      calls[0].reply(SUPPLIERS);
      await settle();
      options()[0].click();
      await settle();
      expect(changes).toEqual([]);

      field().click();
      await settle();
      calls[1].reply(SUPPLIERS);
      await settle();
      options()[2].click();
      await settle();

      expect(changes).toEqual([3]);
      expect(control.dirty).toBe(true);
    });

    it('is disabled with its control, and enabled again with it', async () => {
      const { control, fixture } = await render();

      control.disable();
      fixture.detectChanges();
      expect(field().disabled).toBe(true);
      expect((document.querySelector('erp-lookup .well') as HTMLElement).hasAttribute('data-disabled')).toBe(true);

      control.enable();
      fixture.detectChanges();
      expect(field().disabled).toBe(false);
    });

    it('marks the control touched when the focus leaves it, and when its list closes', async () => {
      const { control } = await render();
      field().focus();
      expect(control.touched).toBe(false);

      field().dispatchEvent(new FocusEvent('blur'));
      expect(control.touched).toBe(true);

      control.markAsUntouched();
      field().click();
      await settle();
      expect(control.touched).toBe(false);
      press(field(), 'Escape');
      await settle();
      expect(control.touched).toBe(true);
    });

    it('puts back the label when the person leaves with words that were not chosen', async () => {
      const { host, control, fixture } = await render();
      host.resolve.set(() => Promise.resolve(SUPPLIERS[0]));
      control.setValue(1);
      fixture.detectChanges();
      await settle();
      field().focus();
      field().value = 'Gulf';
      field().dispatchEvent(new Event('input', { bubbles: true }));
      await settle();
      press(field(), 'Escape');
      await settle();
      expect(field().value).toBe('Acme Industrial Supplies');

      field().value = 'Gulf';
      field().dispatchEvent(new Event('input', { bubbles: true }));
      await settle();
      field().dispatchEvent(new FocusEvent('blur'));
      press(field(), 'Tab');
      await settle();

      expect(field().value).toBe('Acme Industrial Supplies');
      expect(control.value).toBe(1);
    });

    it('empties the control when the person empties the field', async () => {
      const { host, control, fixture } = await render();
      host.resolve.set(() => Promise.resolve(SUPPLIERS[0]));
      control.setValue(1);
      fixture.detectChanges();
      await settle();
      field().focus();

      await type('');

      expect(control.value).toBeNull();
      expect(control.dirty).toBe(true);
    });

    it('marks a required field by the validator of its control: a sign to see, and `aria-required` to hear', async () => {
      const { control, fixture } = await render();
      expect(document.querySelector('erp-lookup .mark')).toBeNull();

      control.addValidators(Validators.required);
      control.updateValueAndValidity();
      fixture.detectChanges();

      expect(document.querySelector('erp-lookup .mark')?.getAttribute('aria-hidden')).toBe('true');
      expect(field().getAttribute('aria-required')).toBe('true');
    });

    it('can be marked required without a validator', async () => {
      const { host, fixture } = await render();

      host.markedRequired.set(true);
      fixture.detectChanges();

      expect(document.querySelector('erp-lookup .mark')).not.toBeNull();
    });

    it('says what is wrong once the control is touched, and goes back to the hint when it is fixed', async () => {
      const { host, control, fixture } = await render();
      host.resolve.set(() => Promise.resolve(SUPPLIERS[0]));
      control.addValidators(Validators.required);
      control.updateValueAndValidity();
      fixture.detectChanges();
      expect(field().hasAttribute('aria-invalid')).toBe(false);

      control.markAsTouched();
      fixture.detectChanges();
      expect(message()).toBe('Supplier is required.');
      expect(field().getAttribute('aria-invalid')).toBe('true');
      expect((document.querySelector('erp-lookup .well') as HTMLElement).hasAttribute('data-invalid')).toBe(true);

      control.setValue(1);
      fixture.detectChanges();
      await settle();
      expect(message()).toBe('Who sells it');
    });

    it('shows what the server said at once', async () => {
      const { control, fixture } = await render();

      control.setErrors({ server: 'This supplier is blocked.' });
      control.markAsTouched();
      fixture.detectChanges();

      expect(message()).toContain('This supplier is blocked.');
    });

    it('holds its value two ways, without a form', async () => {
      const fixture = TestBed.createComponent(SignalHost);
      fixture.detectChanges();
      await settle();

      field().click();
      await settle();
      calls[0].reply(SUPPLIERS);
      await settle();
      options()[1].click();
      await settle();
      fixture.detectChanges();

      expect(fixture.componentInstance.value()).toBe(2);
      expect(field().value).toBe('Acme Logistics');

      fixture.componentInstance.value.set(null);
      fixture.detectChanges();
      await settle();
      expect(field().value).toBe('');
    });

    it('tells objects apart with compareWith', async () => {
      interface Supplier {
        id: number;
      }
      @Component({
        imports: [Lookup, ReactiveFormsModule],
        template: `<erp-lookup label="Supplier" [search]="find" [resolve]="byId" [compareWith]="same" [formControl]="control" />`,
      })
      class Objects {
        readonly find = () => Promise.resolve<LookupOption<Supplier>[]>([{ value: { id: 1 }, label: 'One' }, { value: { id: 2 }, label: 'Two' }]);
        readonly byId = (value: Supplier) => Promise.resolve<LookupOption<Supplier>>({ value, label: `Supplier ${value.id}` });
        readonly same = (a: Supplier, b: Supplier) => a.id === b.id;
        readonly control = new FormControl<Supplier | null>({ id: 2 });
      }
      const fixture = TestBed.createComponent(Objects);
      fixture.detectChanges();
      await settle();
      expect(field().value).toBe('Supplier 2');

      field().click();
      await pause(0);
      await settle();

      expect(options().map((option) => option.getAttribute('aria-selected'))).toEqual(['false', 'true']);
    });
  });

  describe('clearing', () => {
    it('has a button that empties it, only while there is something to empty', async () => {
      const { host, control, fixture } = await render();
      expect(clearButton()).toBeNull();

      host.resolve.set(() => Promise.resolve(SUPPLIERS[0]));
      control.setValue(1);
      fixture.detectChanges();
      await settle();
      expect(clearButton()?.getAttribute('aria-label')).toBe(DEFAULT_UI_TEXT.selectClear);

      field().focus();
      (clearButton() as HTMLButtonElement).click();
      await settle();
      fixture.detectChanges();

      expect(control.value).toBeNull();
      expect(field().value).toBe('');
      expect(clearButton()).toBeNull();
      expect(document.activeElement).toBe(field());
    });

    it('has one for words that were typed, too, and does not take the cursor out of the field when pressed', async () => {
      await render();
      await type('acm');
      expect(clearButton()).not.toBeNull();

      const event = new MouseEvent('mousedown', { bubbles: true, cancelable: true });
      (document.querySelector('erp-lookup .clear') as HTMLElement).dispatchEvent(event);

      expect(event.defaultPrevented).toBe(true);
    });

    it('asks again for everything when the list is open as it is emptied', async () => {
      await render();
      await type('acm');
      await pause();
      calls[0].reply(SUPPLIERS);
      await settle();

      (clearButton() as HTMLButtonElement).click();
      await settle();

      expect(calls.at(-1)?.term).toBe('');
    });

    it('has none when it is not clearable, disabled or read-only', async () => {
      const { host, control, fixture } = await render();
      await type('acm');
      host.clearable.set(false);
      fixture.detectChanges();
      expect(clearButton()).toBeNull();

      host.clearable.set(true);
      control.disable();
      fixture.detectChanges();
      expect(clearButton()).toBeNull();
    });
  });

  describe('in a modal', () => {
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

    it('weighs one, as a field does, so that the modal can pick its size', async () => {
      @Component({
        imports: [Lookup],
        providers: [ModalSizing],
        template: `<erp-lookup label="One" [search]="search" /><erp-lookup label="Two" [search]="search" />`,
      })
      class Two {
        readonly search = search;
      }
      const fixture = TestBed.createComponent(Two);
      fixture.detectChanges();
      await settle();

      const sizing = fixture.debugElement.injector.get(ModalSizing);
      expect(sizing.weight()).toBe(2);

      fixture.destroy();
      expect(sizing.weight()).toBe(0);
    });

    it('opens its list above the modal', async () => {
      modals.open(InModal, { title: 'A modal' });
      await settle();

      field().click();
      await settle();

      const container = document.querySelector('.cdk-overlay-container') as HTMLElement;
      expect([...container.querySelectorAll('erp-modal, erp-popover-panel')].map((element) => element.tagName.toLowerCase())).toEqual(['erp-modal', 'erp-popover-panel']);
    });

    it('closes the list on Escape without closing the modal, and a second Escape closes the modal', async () => {
      const ref = modals.open(InModal, { title: 'A modal' });
      await settle();
      field().focus();
      field().click();
      await settle();

      press(field(), 'Escape');
      await settle();

      expect(listbox()).toBeNull();
      expect(modalElements()).toHaveLength(1);
      expect(ref.closing()).toBe(false);
      expect(document.activeElement).toBe(field());

      press(field(), 'Escape');
      await settle();
      expect(modalElements()).toHaveLength(0);
    });
  });

  describe('accessibility', () => {
    it.each<[string, (host: FieldHost) => void]>([
      ['empty', () => undefined],
      ['with a value', (host) => (host.resolve.set(() => Promise.resolve(SUPPLIERS[0])), host.control.setValue(1))],
      ['with a value that nothing resolves', (host) => host.control.setValue(9)],
      ['with an icon', (host) => host.icon.set('building')],
      ['required and touched', (host) => (host.control.addValidators(Validators.required), host.control.markAsTouched(), host.control.updateValueAndValidity())],
      ['disabled', (host) => host.control.disable()],
      ['read-only', (host) => (host.resolve.set(() => Promise.resolve(SUPPLIERS[0])), host.control.setValue(1), host.readonly.set(true))],
      ['read-only and empty', (host) => host.readonly.set(true)],
    ])('has no axe violations: %s', async (_, arrange) => {
      const { fixture, host } = await render();
      arrange(host);
      fixture.detectChanges();
      await settle();

      vi.useRealTimers(); // axe waits on timers of its own
      await expectNoAxeViolations(document.body);
    });

    it.each<[string, (host: FieldHost) => Promise<void>]>([
      [
        'open with results',
        async () => {
          await type('acm');
          await pause();
          calls[0].reply(SUPPLIERS);
          await settle();
        },
      ],
      [
        'open and searching',
        async () => {
          await type('acm');
          await pause();
        },
      ],
      [
        'open and empty',
        async () => {
          await type('acm');
          await pause();
          calls[0].reply([]);
          await settle();
        },
      ],
      [
        'open after a failure',
        async () => {
          await type('acm');
          await pause();
          calls[0].fail();
          await settle();
        },
      ],
      [
        'open and waiting for letters',
        async (host) => {
          host.minChars.set(3);
          await type('ac');
          await pause();
        },
      ],
    ])('has no axe violations: %s', async (_, act) => {
      const { fixture, host } = await render();
      field().focus();
      await act(host);
      fixture.detectChanges();
      await settle();

      vi.useRealTimers(); // axe waits on timers of its own
      await expectNoAxeViolations(document.body);
    });
  });
});
