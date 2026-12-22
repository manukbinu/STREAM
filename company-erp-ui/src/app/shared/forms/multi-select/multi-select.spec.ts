import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { FormControl, FormsModule, ReactiveFormsModule, Validators } from '@angular/forms';
import { Observable, of } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { ModalService } from '../../modal/modal-service';
import { ModalSizing } from '../../modal/modal-sizing';
import { TYPEAHEAD_PAUSE_MS } from '../../overlays/internal/list-navigation';
import type { SelectOption } from '../../overlays/select/select';
import { DEFAULT_UI_TEXT } from '../../ui-text';
import { MultiSelect, type MultiSelectSearch, type MultiSelectVariant } from './multi-select';

const ROLES: readonly SelectOption<number>[] = [
  { value: 1, label: 'Administrator', description: 'Everything, in every module' },
  { value: 2, label: 'Purchasing officer' },
  { value: 3, label: 'Accountant' },
  { value: 4, label: 'Viewer' },
  { value: 5, label: 'Auditor', disabled: true },
];

/** Twelve options: more than the eight that a list shows without a search box. */
const MANY: readonly SelectOption<number>[] = Array.from({ length: 12 }, (_, index) => ({ value: index + 1, label: `Branch ${String(index + 1).padStart(2, '0')}` }));

@Component({
  imports: [MultiSelect, ReactiveFormsModule],
  template: `
    <erp-multi-select
      label="Roles"
      [hint]="hint()"
      [options]="options()"
      [formControl]="control"
      [placeholder]="placeholder()"
      [showSelectAll]="showSelectAll()"
      [maxSelected]="maxSelected()"
      [searchThreshold]="searchThreshold()"
      [loading]="loading()"
      [emptyText]="emptyText()"
      [readonly]="readonly()"
      [size]="size()"
      [reserve]="reserve()"
      [required]="markedRequired()"
    />
    <button type="button" class="outside">Outside</button>
  `,
})
class FieldHost {
  readonly control = new FormControl<readonly number[] | null>([]);
  readonly hint = signal<string | undefined>('What the user may do');
  readonly options = signal<readonly SelectOption<number>[]>(ROLES);
  readonly placeholder = signal<string | undefined>(undefined);
  readonly showSelectAll = signal(false);
  readonly maxSelected = signal<number | undefined>(undefined);
  readonly searchThreshold = signal(8);
  readonly loading = signal(false);
  readonly emptyText = signal<string | undefined>(undefined);
  readonly readonly = signal(false);
  readonly size = signal<'sm' | 'md' | 'lg'>('md');
  readonly reserve = signal(true);
  readonly markedRequired = signal(false);
}

@Component({
  imports: [MultiSelect],
  template: `<erp-multi-select [variant]="variant()" ariaLabel="Status" icon="filter" [options]="options" [(value)]="value" />`,
})
class SignalHost {
  readonly variant = signal<MultiSelectVariant>('chip');
  readonly options = ROLES;
  readonly value = signal<readonly number[] | null>([2]);
}

@Component({
  imports: [MultiSelect, FormsModule],
  template: `<erp-multi-select label="Roles" [options]="options" [ngModel]="value()" (ngModelChange)="changes.push($event)" />`,
})
class ModelHost {
  readonly options = ROLES;
  readonly value = signal<readonly number[]>([1]);
  readonly changes: (readonly number[] | null)[] = [];
}

@Component({
  imports: [MultiSelect, ReactiveFormsModule],
  template: `<erp-multi-select label="Roles" [options]="options" [formControl]="control" />`,
})
class InModal {
  readonly options = ROLES;
  readonly control = new FormControl<readonly number[] | null>([]);
}

/** A multi-select that says nothing about its buttons: what a screen gets without asking for anything. */
@Component({
  imports: [MultiSelect, ReactiveFormsModule],
  template: `
    <erp-multi-select label="Roles" [options]="options" [formControl]="control" />
    <erp-multi-select variant="chip" ariaLabel="Status" [options]="options" [formControl]="chip" />
  `,
})
class Unasked {
  readonly options = ROLES;
  readonly control = new FormControl<readonly number[] | null>([]);
  readonly chip = new FormControl<readonly number[] | null>([]);
}

@Component({
  imports: [MultiSelect, ReactiveFormsModule],
  providers: [ModalSizing],
  template: `
    <erp-multi-select label="One" [options]="options" [formControl]="one" />
    <erp-multi-select variant="chip" ariaLabel="Two" [options]="options" [formControl]="two" />
  `,
})
class Several {
  readonly options = ROLES;
  readonly one = new FormControl<readonly number[] | null>([]);
  readonly two = new FormControl<readonly number[] | null>([]);
}

/** What a server that is asked for manufacturers has: the first, with an ID, for the order in which it is answered. */
const MAKERS: readonly SelectOption<number>[] = [
  { value: 11, label: '29010420 · NORTHWIND CONTROLS CORP.', description: 'AE' },
  { value: 12, label: '29010421 · Acme Fasteners', description: 'DE' },
  { value: 13, label: 'Zeta Valves' },
];

/** One question the control put to the server, which the test answers (or does not) when it likes. */
interface Call {
  readonly term: string;
  /** The control stopped waiting for the answer. */
  unsubscribed: boolean;
  reply(options: readonly SelectOption<number>[]): void;
  fail(): void;
}

let calls: Call[] = [];

/** The search the host gives the control: an observable per question, answered by the test. */
const askServer: MultiSelectSearch<number> = (term) =>
  new Observable<readonly SelectOption<number>[]>((subscriber) => {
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

@Component({
  imports: [MultiSelect, ReactiveFormsModule],
  template: `
    <erp-multi-select
      label="Manufacturers"
      [search]="search()"
      [chosenOptions]="chosen()"
      [formControl]="control"
      [showSelectAll]="showSelectAll()"
      [maxSelected]="maxSelected()"
      [emptyText]="emptyText()"
      [loading]="loading()"
      [readonly]="readonly()"
    />
    <button type="button" class="outside">Outside</button>
  `,
})
class SearchHost {
  readonly search = signal<MultiSelectSearch<number>>(askServer);
  readonly control = new FormControl<readonly number[] | null>([]);
  readonly chosen = signal<readonly SelectOption<number>[]>([]);
  /** What a screen gets without asking: the buttons are on. */
  readonly showSelectAll = signal(true);
  readonly maxSelected = signal<number | undefined>(undefined);
  readonly emptyText = signal<string | undefined>(undefined);
  readonly loading = signal(false);
  readonly readonly = signal(false);
}

describe('MultiSelect', () => {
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

  const trigger = (index = 0) => document.querySelectorAll<HTMLButtonElement>('erp-multi-select .trigger')[index];
  const listbox = () => document.querySelector<HTMLElement>('.cdk-overlay-container [role="listbox"]');
  const options = () => [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="option"]')];
  const labels = () => options().map((option) => option.querySelector('.option-label')?.textContent?.trim());
  const active = () => options().find((option) => option.hasAttribute('data-active'));
  const activeLabel = () => active()?.querySelector('.option-label')?.textContent?.trim();
  const checked = () => options().map((option) => option.getAttribute('aria-selected') === 'true');
  const searchBox = () => document.querySelector<HTMLInputElement>('.cdk-overlay-container input');
  const status = () => document.querySelector('.cdk-overlay-container .status')?.textContent?.trim();
  const actionButton = (name: string) =>
    [...document.querySelectorAll<HTMLButtonElement>('.cdk-overlay-container .actions button')].find((button) => button.textContent?.trim() === name) as HTMLButtonElement;
  const chips = () => [...document.querySelectorAll<HTMLElement>('erp-multi-select .chips:not([data-readonly]) .chip')];
  const chipTexts = () => chips().map((chip) => chip.querySelector('.label')?.textContent?.trim());
  const remover = (name: string) => document.querySelector<HTMLButtonElement>(`erp-multi-select .remove[aria-label="Remove ${name}"]`) as HTMLButtonElement;
  const message = () => document.querySelector('erp-multi-select .field .message')?.textContent?.trim();
  const press = (target: Element, key: string, init: KeyboardEventInit = {}) => {
    const event = new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true, ...init });
    target.dispatchEvent(event);
    return event;
  };
  const type = (input: HTMLInputElement, text: string) => {
    input.value = text;
    input.dispatchEvent(new Event('input', { bubbles: true }));
  };

  async function open() {
    trigger().click();
    await settle();
  }

  describe('the field', () => {
    it('shows its label, its hint and the placeholder while nothing is chosen', async () => {
      await render();

      expect(document.querySelector('erp-multi-select .label')?.textContent).toContain('Roles');
      expect(message()).toBe('What the user may do');
      expect(trigger().textContent).toContain(DEFAULT_UI_TEXT.selectPlaceholder);
      expect(document.querySelector('erp-multi-select .value')?.classList.contains('placeholder')).toBe(true);
      expect(chips()).toHaveLength(0);
    });

    it('takes its own placeholder', async () => {
      const { host, fixture } = await render();

      host.placeholder.set('Choose roles');
      fixture.detectChanges();

      expect(trigger().textContent).toContain('Choose roles');
    });

    it('is a combobox that opens a multi-select listbox, named by its label and described by its hint', async () => {
      await render();

      expect(trigger().getAttribute('role')).toBe('combobox');
      expect(trigger().getAttribute('aria-haspopup')).toBe('listbox');
      expect(trigger().getAttribute('aria-expanded')).toBe('false');
      expect(trigger().hasAttribute('aria-controls')).toBe(false);
      expect(trigger().type).toBe('button');

      const label = document.querySelector('erp-multi-select label') as HTMLElement;
      expect(trigger().getAttribute('aria-labelledby')).toBe(label.id);
      expect(label.getAttribute('for')).toBe(trigger().id);
      const description = trigger().getAttribute('aria-describedby') as string;
      expect(document.getElementById(description)?.textContent).toContain('What the user may do');
    });

    it('draws what is chosen as chips, in the order of the options whatever order the value is in', async () => {
      const { control, fixture } = await render();

      control.setValue([4, 1, 3]);
      fixture.detectChanges();
      await settle();

      expect(chipTexts()).toEqual(['Administrator', 'Accountant', 'Viewer']);
      expect(document.querySelector('erp-multi-select .value')?.classList.contains('placeholder')).toBe(false);
    });

    it('gives every chip a button that names what it takes away, and keeps those buttons out of the tab order', async () => {
      const { control, fixture } = await render();
      control.setValue([1, 4]);
      fixture.detectChanges();

      const buttons = [...document.querySelectorAll<HTMLButtonElement>('erp-multi-select .remove')];
      expect(buttons.map((button) => button.getAttribute('aria-label'))).toEqual(['Remove Administrator', 'Remove Viewer']);
      expect(buttons.every((button) => button.getAttribute('tabindex') === '-1' && button.type === 'button')).toBe(true);
    });

    it('says how many are chosen to a screen reader, and in words only when there are no chips to say it', async () => {
      const { control, fixture } = await render();

      control.setValue([1, 3]);
      fixture.detectChanges();

      const words = document.querySelector('erp-multi-select .value') as HTMLElement;
      expect(words.textContent).toBe('2 selected');
      expect(words.classList.contains('sr')).toBe(true);
    });

    it('names the list of chips', async () => {
      const { control, fixture } = await render();
      control.setValue([1]);
      fixture.detectChanges();

      expect(document.querySelector('erp-multi-select ul.chips')?.getAttribute('aria-label')).toBe(DEFAULT_UI_TEXT.multiSelectChips);
    });

    it('takes the size it is asked for, a medium one by default', async () => {
      const { host, fixture } = await render();
      const control = () => document.querySelector('erp-multi-select .well') as HTMLElement;
      expect(control().dataset['size']).toBe('md');

      host.size.set('lg');
      fixture.detectChanges();
      expect(control().dataset['size']).toBe('lg');
    });

    it('gives each control ids of its own', async () => {
      const fixture = TestBed.createComponent(Several);
      fixture.detectChanges();
      await settle();

      const ids = [...document.querySelectorAll('erp-multi-select .trigger')].map((control) => control.id);
      expect(new Set(ids).size).toBe(2);
    });

    it('keeps the line under the control for messages unless it is told not to', async () => {
      const { host, fixture } = await render();
      const line = () => document.querySelector('erp-multi-select .message') as HTMLElement;
      host.hint.set(undefined);
      fixture.detectChanges();
      expect(line().hasAttribute('data-collapsed')).toBe(false);

      host.reserve.set(false);
      fixture.detectChanges();
      expect(line().hasAttribute('data-collapsed')).toBe(true);

      host.hint.set('Back again');
      fixture.detectChanges();
      expect(line().hasAttribute('data-collapsed')).toBe(false);
    });
  });

  describe('what the value holds', () => {
    it('keeps a value that no option has, and shows it as it is, so that it can be seen and taken away', async () => {
      const { control, fixture } = await render();

      control.setValue([2, 99]);
      fixture.detectChanges();
      await settle();

      expect(chipTexts()).toEqual(['Purchasing officer', '99']);
      expect(chips()[1].hasAttribute('data-unknown')).toBe(true);

      remover('99').click();
      fixture.detectChanges();
      expect(control.value).toEqual([2]);
    });

    it('keeps it when another option is chosen, after the options that are chosen', async () => {
      const { control, fixture } = await render();
      control.setValue([99, 2]);
      fixture.detectChanges();
      await settle();

      await open();
      options()[0].click();
      await settle();

      expect(control.value).toEqual([1, 2, 99]);
    });

    it('holds back a value without an option while the options are on their way, and then shows it', async () => {
      const { control, host, fixture } = await render();
      host.options.set([]);
      host.loading.set(true);
      control.setValue([2, 3]);
      fixture.detectChanges();
      await settle();
      expect(chips()).toHaveLength(0);
      expect(trigger().getAttribute('aria-busy')).toBe('true');
      // Nothing to draw, so the control says that it is loading, where everyone can read it, and not that two are chosen.
      expect(trigger().textContent).toContain(DEFAULT_UI_TEXT.loading);
      expect(document.querySelector('erp-multi-select .value')?.classList.contains('placeholder')).toBe(true);
      expect(document.querySelector('erp-multi-select .value')?.classList.contains('sr')).toBe(false);

      host.options.set(ROLES);
      host.loading.set(false);
      fixture.detectChanges();
      await settle();

      expect(chipTexts()).toEqual(['Purchasing officer', 'Accountant']);
    });

    it('shows an unknown value once the options have arrived without it', async () => {
      const { control, host, fixture } = await render();
      host.loading.set(true);
      control.setValue([99]);
      fixture.detectChanges();
      expect(chips()).toHaveLength(0);

      host.loading.set(false);
      fixture.detectChanges();

      expect(chipTexts()).toEqual(['99']);
    });

    it('is never in the form twice: a value listed twice is one chip, and one change makes it a list without the repeat', async () => {
      const { control, fixture } = await render();
      control.setValue([2, 2, 99, 99]);
      fixture.detectChanges();
      await settle();
      expect(chipTexts()).toEqual(['Purchasing officer', '99']);

      remover('Purchasing officer').click();
      fixture.detectChanges();

      expect(control.value).toEqual([99]);
    });

    it('tells objects apart with compareWith', async () => {
      interface Company {
        id: number;
        name: string;
      }
      @Component({
        imports: [MultiSelect, ReactiveFormsModule],
        template: `<erp-multi-select label="Companies" [options]="options" [compareWith]="same" [formControl]="control" />`,
      })
      class Objects {
        readonly options: SelectOption<Company>[] = [
          { value: { id: 1, name: 'One' }, label: 'One' },
          { value: { id: 2, name: 'Two' }, label: 'Two' },
        ];
        readonly same = (a: Company, b: Company) => a.id === b.id;
        // Another object with the same id: what a record loaded from the server looks like.
        readonly control = new FormControl<readonly Company[] | null>([{ id: 2, name: 'Two, loaded' }]);
      }
      const fixture = TestBed.createComponent(Objects);
      fixture.detectChanges();
      await settle();

      expect(chipTexts()).toEqual(['Two']);
      await open();
      expect(checked()).toEqual([false, true]);
    });
  });

  describe('opening', () => {
    it('opens on a click, with the list below, named like the control, and points the control at it', async () => {
      await render();

      await open();

      expect(trigger().getAttribute('aria-expanded')).toBe('true');
      expect(listbox()).not.toBeNull();
      expect(trigger().getAttribute('aria-controls')).toBe(listbox()?.id);
      expect(listbox()?.getAttribute('aria-labelledby')).toBe(document.querySelector('erp-multi-select label')?.id);
      expect(listbox()?.getAttribute('aria-multiselectable')).toBe('true');
      expect(options()).toHaveLength(5);
    });

    it('draws each option with its check box, its label and its description, and says which are chosen', async () => {
      const { control } = await render();
      control.setValue([2]);

      await open();

      expect(options()[0].querySelector('.option-label')?.textContent).toBe('Administrator');
      expect(options()[0].querySelector('.option-description')?.textContent).toBe('Everything, in every module');
      expect(options()[1].querySelector('.option-description')).toBeNull();
      expect(options().every((option) => option.querySelector('.box') !== null)).toBe(true);
      expect(checked()).toEqual([false, true, false, false, false]);
      expect(options()[1].querySelector('.box')?.getAttribute('aria-hidden')).toBe('true');
    });

    it('gives the focus to the button when a chip or the well is pressed, as pressing the button would, so that the keys have somewhere to go', async () => {
      const { control, fixture } = await render();
      control.setValue([1]);
      fixture.detectChanges();
      expect(document.activeElement).not.toBe(trigger());

      (document.querySelector('erp-multi-select .chip .label') as HTMLElement).click();
      await settle();

      expect(document.activeElement).toBe(trigger());
      expect(listbox()).not.toBeNull();
    });

    it('opens when a chip is pressed, and when the well is, not only on the button', async () => {
      const { control, fixture } = await render();
      control.setValue([1]);
      fixture.detectChanges();

      (document.querySelector('erp-multi-select .chip .label') as HTMLElement).click();
      await settle();
      expect(listbox()).not.toBeNull();

      (document.querySelector('erp-multi-select .well') as HTMLElement).click();
      await settle();
      expect(listbox()).toBeNull();
    });

    it.each(['Enter', ' ', 'ArrowDown', 'ArrowUp'])('opens with %j, and keeps the focus on the control', async (key) => {
      await render();
      trigger().focus();

      const event = press(trigger(), key);
      await settle();

      expect(listbox()).not.toBeNull();
      expect(event.defaultPrevented).toBe(true);
      expect(document.activeElement).toBe(trigger());
    });

    it('starts on the first option that is chosen, or on the first when none is', async () => {
      const { control } = await render();
      await open();
      expect(activeLabel()).toBe('Administrator');
      press(trigger(), 'Escape');
      await settle();

      control.setValue([3, 4]);
      await open();
      expect(activeLabel()).toBe('Accountant');
    });

    it('opens on the first option with Home and the last that can be changed with End', async () => {
      await render();

      press(trigger(), 'End');
      await settle();
      expect(activeLabel()).toBe('Viewer'); // the Auditor is switched off
      press(trigger(), 'Escape');
      await settle();

      press(trigger(), 'Home');
      await settle();
      expect(activeLabel()).toBe('Administrator');
    });

    it('says which option is active through the control, which keeps the focus', async () => {
      await render();
      await open();

      const id = trigger().getAttribute('aria-activedescendant') as string;
      expect(document.getElementById(id)).toBe(active());
    });

    it('does not open when it is disabled or read-only', async () => {
      const { host, control, fixture } = await render();

      control.disable();
      fixture.detectChanges();
      expect(trigger().disabled).toBe(true);
      trigger().click();
      (document.querySelector('erp-multi-select .well') as HTMLElement).click();
      await settle();
      expect(listbox()).toBeNull();

      control.enable();
      host.readonly.set(true);
      fixture.detectChanges();
      expect(trigger()).toBeUndefined(); // read-only is the chips alone
    });
  });

  describe('choosing with the keyboard', () => {
    it('moves with the arrows, Home, End and the pages, passing over what is switched off', async () => {
      await render();
      await open();

      press(trigger(), 'ArrowDown');
      press(trigger(), 'ArrowDown');
      press(trigger(), 'ArrowDown');
      await settle();
      expect(activeLabel()).toBe('Viewer');

      press(trigger(), 'ArrowDown'); // Auditor is switched off, and it is the last
      await settle();
      expect(activeLabel()).toBe('Viewer');

      press(trigger(), 'Home');
      await settle();
      expect(activeLabel()).toBe('Administrator');

      press(trigger(), 'End');
      await settle();
      expect(activeLabel()).toBe('Viewer');

      press(trigger(), 'PageUp');
      await settle();
      expect(activeLabel()).toBe('Administrator');
    });

    it('stops the page from scrolling with the keys it uses', async () => {
      await render();
      await open();

      for (const key of ['ArrowDown', 'ArrowUp', 'Home', 'End', 'PageDown', 'PageUp']) {
        expect(press(trigger(), key).defaultPrevented).toBe(true);
      }
    });

    it('turns the active option on with Space, and off with Space again, and the list stays open', async () => {
      const { control } = await render();
      trigger().focus();
      await open();
      press(trigger(), 'ArrowDown');
      await settle();

      press(trigger(), ' ');
      await settle();
      expect(control.value).toEqual([2]);
      expect(checked()).toEqual([false, true, false, false, false]);
      expect(listbox()).not.toBeNull();
      expect(document.activeElement).toBe(trigger());
      expect(chipTexts()).toEqual(['Purchasing officer']);

      press(trigger(), ' ');
      await settle();
      expect(control.value).toEqual([]);
      expect(checked()).toEqual([false, false, false, false, false]);
    });

    it('does the same with Enter, and the release of a Space does not press the button again', async () => {
      const { control } = await render();
      await open();

      press(trigger(), 'Enter');
      await settle();
      expect(control.value).toEqual([1]);
      expect(listbox()).not.toBeNull();

      press(trigger(), ' ');
      const release = new KeyboardEvent('keyup', { key: ' ', bubbles: true, cancelable: true });
      trigger().dispatchEvent(release);
      expect(release.defaultPrevented).toBe(true);
    });

    it('lets the release of a Space that it did not use do what it does', async () => {
      await render();
      const release = new KeyboardEvent('keyup', { key: ' ', bubbles: true, cancelable: true });

      trigger().dispatchEvent(release);

      expect(release.defaultPrevented).toBe(false);
    });

    it('closes on Escape without changing anything, and keeps the focus on the control', async () => {
      const { control } = await render();
      control.setValue([3]);
      trigger().focus();
      await open();
      press(trigger(), 'ArrowDown');
      await settle();

      press(trigger(), 'Escape');
      await settle();

      expect(listbox()).toBeNull();
      expect(control.value).toEqual([3]);
      expect(document.activeElement).toBe(trigger());
    });

    it('closes on Tab and lets the focus go on from the control', async () => {
      await render();
      trigger().focus();
      await open();

      const event = press(trigger(), 'Tab');
      await settle();

      expect(listbox()).toBeNull();
      expect(event.defaultPrevented).toBe(false);
      expect(document.activeElement).toBe(trigger());
    });

    it('does nothing for a switched-off option, and leaves it as it was', async () => {
      const { control } = await render();
      control.setValue([5]);
      await open();
      press(trigger(), 'End');
      await settle();
      expect(activeLabel()).toBe('Viewer');

      options()[4].click();
      await settle();

      expect(control.value).toEqual([5]);
      expect(options()[4].getAttribute('aria-disabled')).toBe('true');
      expect(options()[4].getAttribute('aria-selected')).toBe('true');
    });

    it('does nothing when Enter is pressed with no option to act on', async () => {
      const { control, host } = await render();
      host.options.set([]);
      await open();

      press(trigger(), 'Enter');
      await settle();

      expect(control.value).toEqual([]);
      expect(listbox()).not.toBeNull();
    });

    it('closes with Alt and the Up arrow', async () => {
      await render();
      await open();

      press(trigger(), 'ArrowUp', { altKey: true });
      await settle();

      expect(listbox()).toBeNull();
    });
  });

  describe('typing', () => {
    beforeEach(() => vi.useFakeTimers());
    afterEach(() => vi.useRealTimers());

    it('opens a closed control on the option that starts with the letter, and chooses nothing', async () => {
      const { control } = await render();

      press(trigger(), 'v');
      await vi.advanceTimersByTimeAsync(0);
      await settle();

      expect(listbox()).not.toBeNull();
      expect(activeLabel()).toBe('Viewer');
      expect(control.value).toEqual([]);
    });

    it('moves the active option on an open one, and goes on to the next that starts with the same letter', async () => {
      await render();
      await open();

      press(trigger(), 'a');
      await settle();
      expect(activeLabel()).toBe('Accountant');

      vi.advanceTimersByTime(TYPEAHEAD_PAUSE_MS);
      press(trigger(), 'a');
      await settle();
      expect(activeLabel()).toBe('Administrator'); // the Auditor is switched off, so it goes round
    });

    it('takes a space as part of the word being typed, not as a key that turns an option on', async () => {
      const { control } = await render();
      await open();

      for (const key of ['p', 'u', 'r', ' ']) {
        press(trigger(), key);
      }
      await settle();

      expect(activeLabel()).toBe('Purchasing officer');
      expect(control.value).toEqual([]);
    });

    it('leaves keys with Ctrl or Meta to the browser', async () => {
      await render();

      const event = press(trigger(), 'v', { ctrlKey: true });

      expect(event.defaultPrevented).toBe(false);
      expect(listbox()).toBeNull();
    });
  });

  describe('taking a chip away', () => {
    it('takes it away with its button, without opening the list, and tells the form', async () => {
      const { control, fixture } = await render();
      control.setValue([1, 3]);
      fixture.detectChanges();
      await settle();
      const changes: (readonly number[] | null)[] = [];
      control.valueChanges.subscribe((value) => changes.push(value));

      remover('Administrator').click();
      fixture.detectChanges();
      await settle();

      expect(control.value).toEqual([3]);
      expect(changes).toEqual([[3]]);
      expect(chipTexts()).toEqual(['Accountant']);
      expect(listbox()).toBeNull();
      expect(control.dirty).toBe(true);
    });

    it('does not take the focus from the control when the button is pressed', async () => {
      const { control, fixture } = await render();
      control.setValue([1]);
      fixture.detectChanges();

      const event = new MouseEvent('mousedown', { bubbles: true, cancelable: true });
      remover('Administrator').dispatchEvent(event);

      expect(event.defaultPrevented).toBe(true);
    });

    it('takes the last chip away with Backspace, closed or open', async () => {
      const { control, fixture } = await render();
      control.setValue([1, 2, 3]);
      fixture.detectChanges();
      trigger().focus();

      const closed = press(trigger(), 'Backspace');
      expect(closed.defaultPrevented).toBe(true);
      expect(control.value).toEqual([1, 2]);

      await open();
      press(trigger(), 'Backspace');
      await settle();
      expect(control.value).toEqual([1]);
      expect(listbox()).not.toBeNull();
    });

    it('does nothing with Backspace when nothing is chosen', async () => {
      const { control } = await render();

      press(trigger(), 'Backspace');

      expect(control.value).toEqual([]);
      expect(control.dirty).toBe(false);
    });

    it('does not take away what cannot be changed: its chip has a button that is off, and Backspace passes over it', async () => {
      const { control, fixture } = await render();
      control.setValue([2, 5]);
      fixture.detectChanges();
      await settle();

      expect(remover('Auditor').disabled).toBe(true);
      remover('Auditor').click();
      expect(control.value).toEqual([2, 5]);

      press(trigger(), 'Backspace');
      expect(control.value).toEqual([5]);
      press(trigger(), 'Backspace');
      expect(control.value).toEqual([5]);
    });

    it('has no buttons on its chips when it is disabled', async () => {
      const { control, fixture } = await render();
      control.setValue([1]);
      control.disable();
      fixture.detectChanges();

      expect(remover('Administrator').disabled).toBe(true);
    });
  });

  describe('the mouse', () => {
    it('turns an option that is clicked on and off, and the list stays open', async () => {
      const { control } = await render();
      await open();

      options()[2].click();
      await settle();
      expect(control.value).toEqual([3]);
      expect(listbox()).not.toBeNull();

      options()[0].click();
      await settle();
      expect(control.value).toEqual([1, 3]);

      options()[2].click();
      await settle();
      expect(control.value).toEqual([1]);
    });

    it('does not take the focus from the control when the list is pressed', async () => {
      await render();
      await open();

      const event = new MouseEvent('mousedown', { bubbles: true, cancelable: true });
      options()[1].dispatchEvent(event);

      expect(event.defaultPrevented).toBe(true);
    });

    it('closes on a click anywhere else, and a click on the control closes it too', async () => {
      await render();
      await open();

      (document.querySelector('.outside') as HTMLElement).click();
      await settle();
      expect(listbox()).toBeNull();

      await open();
      trigger().click();
      await settle();
      expect(listbox()).toBeNull();
    });

    it('marks what is chosen with a tick as well as a colour, and puts the options in the order of the options whatever order they were chosen in', async () => {
      const { control } = await render();
      await open();

      options()[3].click();
      await settle();
      options()[1].click();
      await settle();

      expect(control.value).toEqual([2, 4]);
      expect(options()[1].querySelector('.box erp-icon')).not.toBeNull();
    });
  });

  describe('as a form control', () => {
    it('shows the value the control has, and follows it as it changes from outside', async () => {
      const { control, fixture } = await render();

      control.setValue([2, 4]);
      fixture.detectChanges();
      expect(chipTexts()).toEqual(['Purchasing officer', 'Viewer']);

      control.reset();
      fixture.detectChanges();
      expect(chips()).toHaveLength(0);
      expect(trigger().textContent).toContain(DEFAULT_UI_TEXT.selectPlaceholder);
    });

    it('tells the control what was chosen, in the order of the options, and marks it changed', async () => {
      const { control } = await render();
      const changes: (readonly number[] | null)[] = [];
      control.valueChanges.subscribe((value) => changes.push(value));
      await open();

      options()[3].click();
      await settle();
      options()[0].click();
      await settle();

      expect(changes).toEqual([[4], [1, 4]]);
      expect(control.dirty).toBe(true);
    });

    it('does not report what is not a change', async () => {
      const { control, host } = await render();
      host.showSelectAll.set(true);
      control.setValue([]);
      const changes: (readonly number[] | null)[] = [];
      control.valueChanges.subscribe((value) => changes.push(value));
      await open();

      press(trigger(), 'Backspace');
      options()[4].click();
      await settle();

      expect(changes).toEqual([]);
    });

    it('is disabled with its control, and enabled again with it', async () => {
      const { control, fixture } = await render();

      control.disable();
      fixture.detectChanges();
      expect(trigger().disabled).toBe(true);
      expect((document.querySelector('erp-multi-select .well') as HTMLElement).hasAttribute('data-disabled')).toBe(true);

      control.enable();
      fixture.detectChanges();
      expect(trigger().disabled).toBe(false);
    });

    it('treats a form value that is not a list as nothing chosen', async () => {
      const { control, fixture } = await render();
      control.setValue([2]);
      fixture.detectChanges();

      control.setValue(null);
      fixture.detectChanges();

      expect(chips()).toHaveLength(0);
    });

    it('marks the control touched when it closes, however it closes, and when the focus leaves it closed', async () => {
      const { control } = await render();
      await open();
      expect(control.touched).toBe(false);

      press(trigger(), 'Escape');
      await settle();
      expect(control.touched).toBe(true);

      control.markAsUntouched();
      trigger().dispatchEvent(new FocusEvent('blur'));
      expect(control.touched).toBe(true);
    });

    it('does not mark it touched while the focus only goes to the list', async () => {
      const { control } = await render();
      await open();

      trigger().dispatchEvent(new FocusEvent('blur'));

      expect(control.touched).toBe(false);
    });

    it('marks a required field by the validator of its control: a sign to see, and `aria-required` to hear, not both read out', async () => {
      const { control, fixture } = await render();
      expect(document.querySelector('erp-multi-select .mark')).toBeNull();

      control.addValidators(Validators.required);
      control.updateValueAndValidity();
      fixture.detectChanges();

      const mark = document.querySelector('erp-multi-select .mark') as HTMLElement;
      expect(mark.getAttribute('aria-hidden')).toBe('true');
      expect(trigger().getAttribute('aria-required')).toBe('true');
    });

    it('can be marked required without a validator', async () => {
      const { host, fixture } = await render();

      host.markedRequired.set(true);
      fixture.detectChanges();

      expect(document.querySelector('erp-multi-select .mark')).not.toBeNull();
      expect(trigger().getAttribute('aria-required')).toBe('true');
    });

    it('says what is wrong once the control is touched, "at least one" being what required means for a list, and not before', async () => {
      const { control, fixture } = await render();
      control.addValidators(Validators.required);
      control.updateValueAndValidity();
      fixture.detectChanges();
      expect(trigger().hasAttribute('aria-invalid')).toBe(false);

      control.markAsTouched();
      fixture.detectChanges();

      expect(message()).toBe('Roles is required.');
      expect(trigger().getAttribute('aria-invalid')).toBe('true');
      expect((document.querySelector('erp-multi-select .well') as HTMLElement).hasAttribute('data-invalid')).toBe(true);
      expect(trigger().getAttribute('aria-describedby')).toBe(document.querySelector('erp-multi-select .errors')?.id);
    });

    it('goes back to the hint when something is chosen', async () => {
      const { control, fixture } = await render();
      control.addValidators(Validators.required);
      control.markAsTouched();
      control.updateValueAndValidity();
      fixture.detectChanges();
      expect(message()).toBe('Roles is required.');

      control.setValue([1]);
      fixture.detectChanges();

      expect(message()).toBe('What the user may do');
      expect(trigger().hasAttribute('aria-invalid')).toBe(false);
    });

    it('shows what the server said at once', async () => {
      const { control, fixture } = await render();

      control.setErrors({ server: 'Administrators need a second role.' });
      control.markAsTouched();
      fixture.detectChanges();

      expect(message()).toContain('Administrators need a second role.');
    });

    it('works with ngModel, as a field in a template-driven form does', async () => {
      const fixture = TestBed.createComponent(ModelHost);
      fixture.detectChanges();
      await settle();
      expect(chipTexts()).toEqual(['Administrator']);

      await open();
      options()[2].click();
      await settle();

      expect(fixture.componentInstance.changes).toEqual([[1, 3]]);
    });
  });

  describe('search', () => {
    async function openMany() {
      const view = await render();
      view.host.options.set(MANY);
      view.fixture.detectChanges();
      await open();
      return view;
    }

    it('has no search box for eight options or fewer, and has one for more', async () => {
      await render();
      await open();
      expect(searchBox()).toBeNull();
      press(trigger(), 'Escape');
      await settle();

      const { host, fixture } = await render();
      host.options.set(MANY);
      fixture.detectChanges();
      await open();
      expect(searchBox()).not.toBeNull();
    });

    it('puts the focus in the search box, which names the active option, and has the roles of a combobox', async () => {
      await openMany();

      expect(document.activeElement).toBe(searchBox());
      expect(searchBox()?.getAttribute('role')).toBe('combobox');
      expect(searchBox()?.getAttribute('aria-controls')).toBe(listbox()?.id);
      expect(searchBox()?.getAttribute('aria-activedescendant')).toBe(active()?.id);
      expect(trigger().hasAttribute('aria-activedescendant')).toBe(false);
    });

    it('takes the number of options that makes a search box from its input', async () => {
      const { host, fixture } = await render();
      host.searchThreshold.set(3);
      fixture.detectChanges();
      await open();
      expect(searchBox()).not.toBeNull();
    });

    it('filters the options as the person types, ignoring capitals and accents, and searches the description too', async () => {
      const { host, fixture } = await render();
      host.options.set([
        ...ROLES,
        { value: 6, label: 'Zürich office', description: 'CHF' },
        { value: 7, label: 'Dubai office' },
        { value: 8, label: 'Cairo office' },
        { value: 9, label: 'Paris office' },
      ]);
      fixture.detectChanges();
      await open();

      type(searchBox() as HTMLInputElement, 'ZURICH');
      await settle();
      expect(labels()).toEqual(['Zürich office']);

      type(searchBox() as HTMLInputElement, 'chf');
      await settle();
      expect(labels()).toEqual(['Zürich office']);
    });

    it('says there are no matches, and hides the empty list', async () => {
      await openMany();

      type(searchBox() as HTMLInputElement, 'zzz');
      await settle();

      expect(options()).toHaveLength(0);
      expect(status()).toBe(DEFAULT_UI_TEXT.noMatches);
      expect(listbox()?.hasAttribute('hidden')).toBe(true);
    });

    it('moves with the arrows and turns an option on with Enter, from the search box, and the list stays open', async () => {
      const { control } = await openMany();

      press(searchBox() as HTMLElement, 'ArrowDown');
      press(searchBox() as HTMLElement, 'Enter');
      await settle();

      expect(control.value).toEqual([2]);
      expect(listbox()).not.toBeNull();
      expect(document.activeElement).toBe(searchBox());
    });

    it('leaves Home, End and the space to the search box', async () => {
      await openMany();

      expect(press(searchBox() as HTMLElement, 'Home').defaultPrevented).toBe(false);
      expect(press(searchBox() as HTMLElement, 'End').defaultPrevented).toBe(false);
      expect(press(searchBox() as HTMLElement, ' ').defaultPrevented).toBe(false);
      expect(listbox()).not.toBeNull();
    });

    it('takes the last chip away with Backspace only while there is nothing in the search box to delete', async () => {
      const { control } = await openMany();
      control.setValue([1, 2]);

      type(searchBox() as HTMLInputElement, 'br');
      const withText = press(searchBox() as HTMLElement, 'Backspace');
      expect(withText.defaultPrevented).toBe(false);
      expect(control.value).toEqual([1, 2]);

      type(searchBox() as HTMLInputElement, '');
      await settle();
      const empty = press(searchBox() as HTMLElement, 'Backspace');
      await settle();

      expect(empty.defaultPrevented).toBe(true);
      expect(control.value).toEqual([1]);
    });

    it('closes on Escape and gives the focus back to the control', async () => {
      const { control } = await openMany();
      type(searchBox() as HTMLInputElement, '03');

      press(searchBox() as HTMLElement, 'Escape');
      await settle();

      expect(listbox()).toBeNull();
      expect(control.value).toEqual([]);
      expect(document.activeElement).toBe(trigger());
    });

    it('closes on Tab, with the focus on the control so that Tab goes on from it', async () => {
      await openMany();

      const event = press(searchBox() as HTMLElement, 'Tab');
      await settle();

      expect(listbox()).toBeNull();
      expect(event.defaultPrevented).toBe(false);
      expect(document.activeElement).toBe(trigger());
    });

    it('starts the search with the letters typed on the closed control, before the box has the focus', async () => {
      const { host, fixture } = await render();
      host.options.set(MANY);
      fixture.detectChanges();
      trigger().focus();

      press(trigger(), 'Enter');
      press(trigger(), '0');
      press(trigger(), '3');
      await settle();

      expect(searchBox()?.value).toBe('03');
      expect(document.activeElement).toBe(searchBox());
      expect(labels()).toEqual(['Branch 03']);
    });

    it('forgets the search when it closes', async () => {
      await openMany();
      type(searchBox() as HTMLInputElement, '03');
      await settle();
      press(searchBox() as HTMLElement, 'Escape');
      await settle();

      await open();

      expect(searchBox()?.value).toBe('');
      expect(options()).toHaveLength(12);
    });
  });

  describe('Select all, Clear and a limit', () => {
    async function openWithButtons() {
      const view = await render();
      view.host.showSelectAll.set(true);
      view.fixture.detectChanges();
      trigger().focus();
      await open();
      return view;
    }

    it('has the buttons when nothing is said about them, as a field and as a chip, so that every multi-select has them', async () => {
      const fixture = TestBed.createComponent(Unasked);
      fixture.detectChanges();
      await settle();

      trigger(0).click();
      await settle();
      expect(actionButton('Select all')).toBeDefined();
      expect(actionButton('Clear')).toBeDefined();
      press(trigger(0), 'Escape');
      await settle();

      trigger(1).click();
      await settle();
      expect(actionButton('Select all')).toBeDefined();
      expect(actionButton('Clear')).toBeDefined();
    });

    it('has no buttons when they are left out, and then Ctrl+A is left alone too', async () => {
      await render();
      await open();

      expect(document.querySelector('.cdk-overlay-container .actions')).toBeNull();
      expect(press(trigger(), 'a', { ctrlKey: true }).defaultPrevented).toBe(false);
    });

    it('chooses every option that can be changed with "Select all", and goes on holding what cannot', async () => {
      const { control } = await openWithButtons();
      expect(document.querySelector('.cdk-overlay-container .actions')?.getAttribute('role')).toBe('group');

      actionButton('Select all').click();
      await settle();

      expect(control.value).toEqual([1, 2, 3, 4]);
      expect(actionButton('Select all').disabled).toBe(true);
      expect(actionButton('Clear').disabled).toBe(false);
    });

    it('clears what can be cleared, with "Clear", and keeps what cannot be changed', async () => {
      const { control } = await openWithButtons();
      control.setValue([1, 5, 99]);
      await settle();

      actionButton('Clear').click();
      await settle();

      expect(control.value).toEqual([5]);
    });

    it('does not take the focus from the control when a button is pressed with the mouse', async () => {
      await openWithButtons();

      const event = new MouseEvent('mousedown', { bubbles: true, cancelable: true });
      actionButton('Clear').dispatchEvent(event);

      expect(event.defaultPrevented).toBe(true);
    });

    it('chooses all with Ctrl+A, and none when all are chosen', async () => {
      const { control } = await openWithButtons();

      const first = press(trigger(), 'a', { ctrlKey: true });
      await settle();
      expect(first.defaultPrevented).toBe(true);
      expect(control.value).toEqual([1, 2, 3, 4]);

      press(trigger(), 'A', { metaKey: true });
      await settle();
      expect(control.value).toEqual([]);
    });

    it('chooses only what a search found with "Select all", and the rest once the search is emptied', async () => {
      const { host, control, fixture } = await render();
      host.options.set(MANY);
      host.showSelectAll.set(true);
      fixture.detectChanges();
      await open();

      type(searchBox() as HTMLInputElement, 'Branch 1');
      await settle();
      expect(labels()).toEqual(['Branch 10', 'Branch 11', 'Branch 12']);

      actionButton('Select all').click();
      await settle();
      expect(control.value).toEqual([10, 11, 12]);
      expect(actionButton('Select all').disabled).toBe(true);

      type(searchBox() as HTMLInputElement, '');
      await settle();
      expect(actionButton('Select all').disabled).toBe(false);
      actionButton('Select all').click();
      await settle();
      expect(control.value).toEqual([1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12]);
    });

    it('clears everything that is chosen with "Clear", what a search is hiding too', async () => {
      const { host, control, fixture } = await render();
      host.options.set(MANY);
      host.showSelectAll.set(true);
      fixture.detectChanges();
      control.setValue([1, 2, 12]);
      await open();

      type(searchBox() as HTMLInputElement, 'Branch 12');
      await settle();
      actionButton('Clear').click();
      await settle();

      expect(control.value).toEqual([]);
    });

    it('does not turn the others off with Ctrl+A when only what a search found is shown, and only chooses what is shown', async () => {
      const { host, control, fixture } = await render();
      host.options.set(MANY);
      host.showSelectAll.set(true);
      fixture.detectChanges();
      await open();
      type(searchBox() as HTMLInputElement, 'Branch 1');
      await settle();

      const first = press(trigger(), 'a', { ctrlKey: true });
      await settle();
      expect(first.defaultPrevented).toBe(true);
      expect(control.value).toEqual([10, 11, 12]);

      const second = press(trigger(), 'a', { ctrlKey: true });
      await settle();
      expect(second.defaultPrevented).toBe(true);
      expect(control.value).toEqual([10, 11, 12]);
    });

    it('leaves what is chosen alone with Ctrl+A when the limit keeps "Select all" from being offered', async () => {
      const { host, control, fixture } = await render();
      host.showSelectAll.set(true);
      host.maxSelected.set(3);
      fixture.detectChanges();
      control.setValue([1]);
      await open();
      expect(actionButton('Select all').disabled).toBe(true);

      press(trigger(), 'a', { ctrlKey: true });
      await settle();

      expect(control.value).toEqual([1]);
    });

    it('is off while the options are on their way, and on again when they have come', async () => {
      const { host, fixture } = await render();
      host.showSelectAll.set(true);
      host.loading.set(true);
      fixture.detectChanges();
      await open();
      expect(actionButton('Select all').disabled).toBe(true);

      host.loading.set(false);
      fixture.detectChanges();
      await settle();
      expect(actionButton('Select all').disabled).toBe(false);
    });

    it('gives the focus back to the control when a button that was pressed with the keyboard switches itself off', async () => {
      const { control } = await openWithButtons();
      press(trigger(), 'Tab');
      expect(document.activeElement).toBe(actionButton('Select all'));

      actionButton('Select all').click();
      await settle();

      expect(control.value).toEqual([1, 2, 3, 4]);
      expect(actionButton('Select all').disabled).toBe(true);
      expect(document.activeElement).toBe(trigger());

      // The same for "Clear", which is off once nothing is left to clear.
      press(trigger(), 'Tab');
      expect(document.activeElement).toBe(actionButton('Clear'));
      actionButton('Clear').click();
      await settle();
      expect(control.value).toEqual([]);
      expect(document.activeElement).toBe(trigger());
    });

    it('gives the focus back to the search box when there is one', async () => {
      const { host, control, fixture } = await render();
      host.options.set(MANY);
      host.showSelectAll.set(true);
      fixture.detectChanges();
      await open();
      press(searchBox() as HTMLElement, 'Tab');
      expect(document.activeElement).toBe(actionButton('Select all'));

      actionButton('Select all').click();
      await settle();

      expect(control.value).toHaveLength(12);
      expect(document.activeElement).toBe(searchBox());
    });

    it('leaves the focus where it is when a button is pressed with the pointer', async () => {
      await openWithButtons();
      trigger().focus();

      actionButton('Select all').click();
      await settle();

      expect(document.activeElement).toBe(trigger());
    });

    it('leaves Ctrl+A to the text in the search box', async () => {
      const { host, fixture } = await render();
      host.options.set(MANY);
      host.showSelectAll.set(true);
      fixture.detectChanges();
      await open();

      const event = press(searchBox() as HTMLElement, 'a', { ctrlKey: true });
      await settle();

      expect(event.defaultPrevented).toBe(false);
    });

    it('sends Tab through the buttons, then out of the control, and Shift+Tab back to the control', async () => {
      await openWithButtons();

      const into = press(trigger(), 'Tab');
      expect(into.defaultPrevented).toBe(true);
      expect(document.activeElement).toBe(actionButton('Select all'));

      const onward = press(actionButton('Select all'), 'Tab');
      expect(onward.defaultPrevented).toBe(false);
      expect(listbox()).not.toBeNull();
    });

    it('goes past the last button to the rest of the page, closing the list and keeping the focus where Tab continues from', async () => {
      const { control } = await openWithButtons();
      control.setValue([1]);
      await settle();
      press(trigger(), 'Tab');

      actionButton('Clear').focus();
      const onward = press(actionButton('Clear'), 'Tab');
      await settle();

      expect(onward.defaultPrevented).toBe(false);

      expect(listbox()).toBeNull();
      expect(document.activeElement).toBe(trigger());
    });

    it('goes back from the first button to the control, keeping the list open', async () => {
      await openWithButtons();
      press(trigger(), 'Tab');
      expect(document.activeElement).toBe(actionButton('Select all'));

      const back = press(actionButton('Select all'), 'Tab', { shiftKey: true });
      await settle();

      expect(back.defaultPrevented).toBe(true);
      expect(listbox()).not.toBeNull();
      expect(document.activeElement).toBe(trigger());
    });

    it('closes on Escape from a button, and the focus goes back to the control', async () => {
      await openWithButtons();
      press(trigger(), 'Tab');

      press(actionButton('Select all'), 'Escape');
      await settle();

      expect(listbox()).toBeNull();
      expect(document.activeElement).toBe(trigger());
    });

    it('passes over a button that is off, and does not stop Tab when neither can be pressed', async () => {
      const { host, control } = await openWithButtons();
      host.options.set([]);
      control.setValue([]);
      await settle();

      const event = press(trigger(), 'Tab');
      await settle();

      expect(event.defaultPrevented).toBe(false);
      expect(listbox()).toBeNull();
    });

    it('stops at the limit: the options that are not chosen are switched off, the list says why, and one that is chosen can still be turned off', async () => {
      const { host, control, fixture } = await render();
      host.maxSelected.set(2);
      fixture.detectChanges();
      await open();

      options()[0].click();
      await settle();
      options()[1].click();
      await settle();
      expect(control.value).toEqual([1, 2]);
      expect(options().map((option) => option.getAttribute('aria-disabled'))).toEqual([null, null, 'true', 'true', 'true']);
      expect(status()).toBe('Choose at most 2.');

      options()[2].click();
      await settle();
      expect(control.value).toEqual([1, 2]);

      options()[0].click();
      await settle();
      expect(control.value).toEqual([2]);
      expect(options().map((option) => option.getAttribute('aria-disabled'))).toEqual([null, null, null, null, 'true']);
      expect(status()).toBe('');
    });

    it('does not offer "Select all" when it would pass the limit, nor take it with Ctrl+A', async () => {
      const { host, control, fixture } = await render();
      host.showSelectAll.set(true);
      host.maxSelected.set(3);
      fixture.detectChanges();
      await open();

      expect(actionButton('Select all').disabled).toBe(true);
      press(trigger(), 'a', { ctrlKey: true });
      await settle();
      expect(control.value).toEqual([]);
    });

    it('moves the active option off one that the limit has just switched off', async () => {
      const { host, control, fixture } = await render();
      host.maxSelected.set(1);
      fixture.detectChanges();
      await open();
      press(trigger(), 'ArrowDown');
      press(trigger(), 'ArrowDown');
      await settle();
      expect(activeLabel()).toBe('Accountant');

      control.setValue([1]);
      await settle();

      expect(activeLabel()).toBe('Administrator');
    });
  });

  describe('what is in the list', () => {
    it('says why it is empty, in its own words or the library’s', async () => {
      const { host, fixture } = await render();
      host.options.set([]);

      await open();
      expect(status()).toBe(DEFAULT_UI_TEXT.noOptions);
      press(trigger(), 'Escape');
      await settle();

      host.emptyText.set('No roles have been defined yet');
      fixture.detectChanges();
      await open();
      expect(status()).toBe('No roles have been defined yet');
    });

    it('says it is busy while it loads', async () => {
      const { host, fixture } = await render();
      host.loading.set(true);
      fixture.detectChanges();

      await open();

      expect(listbox()?.getAttribute('aria-busy')).toBe('true');
      expect(status()).toBe(DEFAULT_UI_TEXT.loading);
      expect(document.querySelector('.cdk-overlay-container .status erp-spinner')).not.toBeNull();
    });

    it('draws options that arrive while the list is open, and moves the active one when its option goes', async () => {
      const { host, fixture } = await render();
      host.options.set([]);
      host.loading.set(true);
      fixture.detectChanges();
      await open();
      expect(options()).toHaveLength(0);

      host.options.set(ROLES);
      host.loading.set(false);
      fixture.detectChanges();
      await settle();
      expect(options()).toHaveLength(5);
      expect(activeLabel()).toBe('Administrator');

      press(trigger(), 'End');
      await settle();
      host.options.set(ROLES.slice(0, 2));
      fixture.detectChanges();
      await settle();
      expect(activeLabel()).toBe('Administrator');
    });
  });

  describe('read-only', () => {
    it('shows the chips alone, flat, without buttons, and cannot be opened', async () => {
      const { host, control, fixture } = await render();
      control.setValue([1, 3]);
      host.readonly.set(true);
      fixture.detectChanges();
      await settle();

      const list = document.querySelector('erp-multi-select .chips[data-readonly]') as HTMLElement;
      expect([...list.querySelectorAll('.chip')].map((chip) => chip.textContent?.trim())).toEqual(['Administrator', 'Accountant']);
      expect(list.querySelector('button')).toBeNull();
      expect(document.querySelector('erp-multi-select .trigger')).toBeNull();
      expect(document.querySelector('erp-multi-select .field')?.hasAttribute('data-readonly')).toBe(true);
    });

    it('draws the first twelve of very many and offers the rest, so that a view stays a view', async () => {
      const { host, control, fixture } = await render();
      host.options.set(Array.from({ length: 150 }, (_, index) => ({ value: index + 1, label: `Group ${index + 1}` })));
      control.setValue(Array.from({ length: 150 }, (_, index) => index + 1));
      host.readonly.set(true);
      fixture.detectChanges();
      await settle();

      const drawn = () => [...document.querySelectorAll('erp-multi-select .chips[data-readonly] .chip')];
      const toggle = () => document.querySelector('erp-multi-select .fold button') as HTMLButtonElement;
      expect(drawn()).toHaveLength(12);
      expect(toggle().textContent?.trim()).toBe('Show all 150');

      toggle().click();
      fixture.detectChanges();
      expect(drawn()).toHaveLength(150);
      expect(toggle().textContent?.trim()).toBe('Show fewer');

      toggle().click();
      fixture.detectChanges();
      expect(drawn()).toHaveLength(12);
      await expectNoAxeViolations(document.querySelector('erp-multi-select') as HTMLElement);
    });

    it('folds nothing away when there are thirteen or fewer: one over is drawn, not hidden', async () => {
      const { host, control, fixture } = await render();
      host.options.set(Array.from({ length: 13 }, (_, index) => ({ value: index + 1, label: `Group ${index + 1}` })));
      control.setValue(Array.from({ length: 13 }, (_, index) => index + 1));
      host.readonly.set(true);
      fixture.detectChanges();
      await settle();

      expect(document.querySelectorAll('erp-multi-select .chips[data-readonly] .chip')).toHaveLength(13);
      expect(document.querySelector('erp-multi-select .fold')).toBeNull();
    });

    it('shows a dash with "Not set" for a screen reader when nothing is chosen', async () => {
      const { host, fixture } = await render();
      host.readonly.set(true);
      fixture.detectChanges();

      expect(document.querySelector('erp-multi-select erp-field-value')?.textContent).toContain(DEFAULT_UI_TEXT.noValue);
    });

    it('is read-only in a modal that shows a record, whatever it was told', async () => {
      const modals = TestBed.inject(ModalService);
      vi.spyOn(window, 'scrollTo').mockImplementation(() => undefined);
      vi.spyOn(window, 'scroll').mockImplementation(() => undefined);
      const ref = modals.open(InModal, { title: 'Record', mode: 'view' });
      await settle();

      expect(document.querySelector('.cdk-overlay-container erp-multi-select .trigger')).toBeNull();
      expect(document.querySelector('.cdk-overlay-container erp-multi-select erp-field-value')).not.toBeNull();

      ref.close();
      await settle();
      vi.restoreAllMocks();
    });
  });

  describe('the chip', () => {
    async function renderChip(variant: MultiSelectVariant = 'chip') {
      const fixture = TestBed.createComponent(SignalHost);
      fixture.componentInstance.variant.set(variant);
      fixture.detectChanges();
      await settle();
      return { fixture, host: fixture.componentInstance };
    }

    it('has no label, no message line and no chips, and is a small pill that says which is chosen, or how many', async () => {
      const { host, fixture } = await renderChip();

      expect(document.querySelector('erp-multi-select .label')).toBeNull();
      expect(document.querySelector('erp-multi-select .message')).toBeNull();
      expect(document.querySelector('erp-multi-select .chips')).toBeNull();
      expect((document.querySelector('erp-multi-select') as HTMLElement).dataset['variant']).toBe('chip');
      expect((document.querySelector('erp-multi-select .well') as HTMLElement).dataset['size']).toBe('sm');
      expect(trigger().textContent).toContain('Purchasing officer');

      host.value.set([1, 3]);
      fixture.detectChanges();
      expect(trigger().textContent).toContain('2 selected');

      host.value.set([]);
      fixture.detectChanges();
      expect(trigger().textContent).toContain(DEFAULT_UI_TEXT.selectPlaceholder);
    });

    it('is named by its aria label and what is chosen, and shows the icon of what it filters', async () => {
      const { host, fixture } = await renderChip();
      expect(trigger().getAttribute('aria-label')).toBe('Status: Purchasing officer');
      expect(trigger().hasAttribute('aria-labelledby')).toBe(false);
      expect(document.querySelector('erp-multi-select .leading')).not.toBeNull();

      host.value.set([1, 2, 3]);
      fixture.detectChanges();
      expect(trigger().getAttribute('aria-label')).toBe('Status: 3 selected');
    });

    it('holds its value two ways, without a form, and opens a list with the same keyboard', async () => {
      const { host, fixture } = await renderChip();

      press(trigger(), 'ArrowDown');
      await settle();
      expect(listbox()?.getAttribute('aria-label')).toBe('Status');
      options()[2].click();
      await settle();
      fixture.detectChanges();

      expect(host.value()).toEqual([2, 3]);

      host.value.set([1]);
      fixture.detectChanges();
      expect(trigger().textContent).toContain('Administrator');
    });

    it('is a field again when it is asked to be', async () => {
      await renderChip('field');

      expect(document.querySelector('erp-multi-select label')).toBeNull(); // no label was given: the aria label names it
      expect(document.querySelector('erp-multi-select .chips')).not.toBeNull();
    });
  });

  describe('how many chips fit', () => {
    class FakeObserver {
      static readonly instances: FakeObserver[] = [];
      constructor(readonly callback: () => void) {
        FakeObserver.instances.push(this);
      }
      observe(): void {
        // A resize is announced by the test, which has the callback.
      }
      disconnect(): void {
        FakeObserver.instances.splice(FakeObserver.instances.indexOf(this), 1);
      }
    }

    /** There is no layout in jsdom: say how wide things are, by what they are. */
    function layout(row: number, chip = 60, probe = 40, cutLabel = '') {
      const has = (element: Element, name: string) => element.classList.contains(name);
      vi.spyOn(HTMLElement.prototype, 'offsetWidth', 'get').mockImplementation(function (this: HTMLElement) {
        return has(this, 'probe') ? probe : has(this, 'chip') ? chip : 0;
      });
      vi.spyOn(Element.prototype, 'clientWidth', 'get').mockImplementation(function (this: Element) {
        return has(this, 'chips') ? row : has(this, 'label') ? 80 : 0;
      });
      vi.spyOn(Element.prototype, 'scrollWidth', 'get').mockImplementation(function (this: Element) {
        return has(this, 'label') && this.textContent === cutLabel ? 120 : has(this, 'label') ? 80 : 0;
      });
    }

    beforeEach(() => {
      FakeObserver.instances.length = 0;
      vi.stubGlobal('ResizeObserver', FakeObserver);
    });

    afterEach(() => {
      vi.restoreAllMocks();
      vi.unstubAllGlobals();
    });

    it('shows every chip when they fit, with no mark', async () => {
      layout(400);
      const { control, fixture } = await render();

      control.setValue([1, 2, 3]);
      fixture.detectChanges();
      await settle();

      expect(chips().map((chip) => chip.hasAttribute('data-overflow'))).toEqual([false, false, false]);
      expect(document.querySelector('erp-multi-select .more:not(.probe)')).toBeNull();
    });

    it('hides the chips that do not fit, and says how many with "+N more", measuring the mark with the widest it can be', async () => {
      layout(200);
      const { control, fixture } = await render();

      control.setValue([1, 2, 3, 4]);
      fixture.detectChanges();
      await settle();

      expect(chips().map((chip) => chip.hasAttribute('data-overflow'))).toEqual([false, false, true, true]);
      expect(document.querySelector('erp-multi-select .more:not(.probe)')?.textContent?.trim()).toBe('+2 more');
      expect(document.querySelector('erp-multi-select .probe')?.getAttribute('aria-hidden')).toBe('true');
      expect(document.querySelector('erp-multi-select .probe')?.textContent?.trim()).toBe('+4 more');
    });

    it('adds back the room the mark takes from the row, so that it is the same whether or not the mark is showing', async () => {
      // The row is 150 wide when the mark (50) is there, and would be 200 without it: what the chips share is 200 either way.
      const has = (element: Element, name: string) => element.classList.contains(name);
      vi.spyOn(HTMLElement.prototype, 'offsetWidth', 'get').mockImplementation(function (this: HTMLElement) {
        return has(this, 'probe') ? 40 : has(this, 'more') ? 50 : has(this, 'chip') ? 60 : 0;
      });
      vi.spyOn(Element.prototype, 'clientWidth', 'get').mockImplementation(function (this: Element) {
        return has(this, 'chips') ? (document.querySelector('.more:not(.probe)') ? 150 : 200) : has(this, 'label') ? 80 : 0;
      });
      vi.spyOn(Element.prototype, 'scrollWidth', 'get').mockImplementation(() => 80);
      const { control, fixture } = await render();

      control.setValue([1, 2, 3, 4]);
      fixture.detectChanges();
      await settle();
      await settle();

      expect(chips().map((chip) => chip.hasAttribute('data-overflow'))).toEqual([false, false, true, true]);
      expect(document.querySelector('erp-multi-select .more:not(.probe)')?.textContent?.trim()).toBe('+2 more');
    });

    it('measures again when the room changes', async () => {
      layout(200);
      const { control, fixture } = await render();
      control.setValue([1, 2, 3, 4]);
      fixture.detectChanges();
      await settle();
      expect(document.querySelector('erp-multi-select .more:not(.probe)')?.textContent?.trim()).toBe('+2 more');

      vi.restoreAllMocks();
      layout(500);
      FakeObserver.instances.forEach((observer) => observer.callback());
      await settle();

      expect(document.querySelector('erp-multi-select .more:not(.probe)')).toBeNull();
      expect(chips().every((chip) => !chip.hasAttribute('data-overflow'))).toBe(true);
    });

    it('shows more again when a chip is taken away', async () => {
      layout(170);
      const { control, fixture } = await render();
      control.setValue([1, 2, 3, 4]);
      fixture.detectChanges();
      await settle();

      remover('Administrator').click();
      fixture.detectChanges();
      await settle();

      expect(chips().map((chip) => chip.hasAttribute('data-overflow'))).toEqual([false, false, true]);
      expect(document.querySelector('erp-multi-select .more:not(.probe)')?.textContent?.trim()).toBe('+1 more');
    });

    it('gives a tooltip to the words that are cut off, and to no others', async () => {
      layout(400, 60, 40, 'Purchasing officer');
      const { control, fixture } = await render();

      control.setValue([1, 2]);
      fixture.detectChanges();
      await settle();

      const label = (name: string) => [...document.querySelectorAll('erp-multi-select .chip .label')].find((candidate) => candidate.textContent?.trim() === name) as HTMLElement;
      expect(label('Purchasing officer').hasAttribute('aria-describedby')).toBe(true);
      expect(label('Administrator').hasAttribute('aria-describedby')).toBe(false);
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
      const fixture = TestBed.createComponent(Several);
      fixture.detectChanges();
      await settle();

      const sizing = fixture.debugElement.injector.get(ModalSizing);
      expect(sizing.weight()).toBe(2);

      fixture.destroy();
      expect(sizing.weight()).toBe(0);
    });

    it('opens above the modal', async () => {
      modals.open(InModal, { title: 'A modal' });
      await settle();

      trigger().click();
      await settle();

      const container = document.querySelector('.cdk-overlay-container') as HTMLElement;
      expect([...container.querySelectorAll('erp-modal, erp-popover-panel')].map((element) => element.tagName.toLowerCase())).toEqual(['erp-modal', 'erp-popover-panel']);
    });

    it('closes on Escape without closing the modal, and the focus goes back to the control', async () => {
      const ref = modals.open(InModal, { title: 'A modal' });
      await settle();
      trigger().focus();
      trigger().click();
      await settle();

      press(trigger(), 'Escape');
      await settle();

      expect(listbox()).toBeNull();
      expect(modalElements()).toHaveLength(1);
      expect(ref.closing()).toBe(false);
      expect(document.activeElement).toBe(trigger());

      press(trigger(), 'Escape');
      await settle();
      expect(modalElements()).toHaveLength(0);
    });

    it('chooses options in a modal and leaves the modal open', async () => {
      modals.open(InModal, { title: 'A modal' });
      await settle();
      trigger().click();
      await settle();

      options()[2].click();
      await settle();

      expect(chipTexts()).toEqual(['Accountant']);
      expect(modalElements()).toHaveLength(1);
    });
  });

  describe('asking the server', () => {
    beforeEach(() => {
      calls = [];
      vi.useFakeTimers();
    });

    afterEach(() => {
      vi.useRealTimers();
    });

    async function renderSearch(value: readonly number[] = [], chosen: readonly SelectOption<number>[] = []) {
      const fixture = TestBed.createComponent(SearchHost);
      fixture.componentInstance.control.setValue(value);
      fixture.componentInstance.chosen.set(chosen);
      fixture.detectChanges();
      await settle();
      return { fixture, host: fixture.componentInstance, control: fixture.componentInstance.control };
    }

    /** Waits out the pause after typing, so that the question is asked. */
    async function pause(ms = 250) {
      await vi.advanceTimersByTimeAsync(ms);
      await settle();
    }

    /** Opens the list and has the server answer the question that opening it asks. */
    async function openAnswered(answer: readonly SelectOption<number>[] = MAKERS) {
      await open();
      calls[0].reply(answer);
      await settle();
    }

    const asked = () => calls.map((call) => call.term);
    const searchField = () => searchBox() as HTMLInputElement;

    describe('what it asks, and when', () => {
      it('asks the server nothing until the list is opened, and then asks for nothing in particular, at once, and says that it waits', async () => {
        await renderSearch();
        await pause(1000);
        expect(calls).toHaveLength(0);

        await open();

        expect(asked()).toEqual(['']);
        expect(status()).toBe(DEFAULT_UI_TEXT.loading);
        expect(listbox()?.getAttribute('aria-busy')).toBe('true');
      });

      it('lists what the server answers as it answers it, with a search box that is always there', async () => {
        await renderSearch();
        await open();

        calls[0].reply([MAKERS[2], MAKERS[0]]);
        await settle();

        expect(labels()).toEqual(['Zeta Valves', '29010420 · NORTHWIND CONTROLS CORP.']);
        expect(options()[1].querySelector('.option-description')?.textContent).toBe('AE');
        expect(searchBox()?.getAttribute('placeholder')).toBe(DEFAULT_UI_TEXT.multiSelectSearchPlaceholder);
        expect(searchBox()?.getAttribute('aria-label')).toBe(DEFAULT_UI_TEXT.selectSearch);
        expect(document.activeElement).toBe(searchBox());
        expect(status()).toBe('2 results available.');
        expect(listbox()?.hasAttribute('aria-busy')).toBe(false);
      });

      it('tells a screen reader that there is one result, in the singular', async () => {
        await renderSearch();
        await openAnswered([MAKERS[1]]);

        expect(status()).toBe(DEFAULT_UI_TEXT.lookupOneResult);
      });

      it('asks again once the person has stopped typing, for the whole of what was typed, and not before', async () => {
        await renderSearch();
        await openAnswered();

        type(searchField(), 'c');
        await pause(200);
        type(searchField(), 'ca');
        await pause(249);
        expect(asked()).toEqual(['']);

        await pause(1);
        expect(asked()).toEqual(['', 'ca']);
      });

      it('takes the pause from `debounceMs`', async () => {
        @Component({
          imports: [MultiSelect],
          template: `<erp-multi-select label="Manufacturers" [search]="search" [debounceMs]="50" [(value)]="value" />`,
        })
        class Quick {
          readonly search = askServer;
          readonly value = signal<readonly number[] | null>([]);
        }
        const fixture = TestBed.createComponent(Quick);
        fixture.detectChanges();
        await settle();
        await open();

        type(searchField(), 'x');
        await pause(49);
        expect(asked()).toEqual(['']);

        await pause(1);
        expect(asked()).toEqual(['', 'x']);
      });

      it('does not filter what the server answered by what is typed, nor put it in another order: the list is what the server says', async () => {
        await renderSearch();
        await openAnswered();

        type(searchField(), 'zz');
        await settle();
        // Nothing has been asked yet, and nothing is taken out of what is shown.
        expect(labels()).toHaveLength(3);

        await pause();
        calls[1].reply([MAKERS[1], MAKERS[2]]);
        await settle();

        expect(labels()).toEqual(['29010421 · Acme Fasteners', 'Zeta Valves']);
      });

      it('says it is asking while it waits, and keeps what was in the list until the answer comes', async () => {
        await renderSearch();
        await openAnswered();

        type(searchField(), 'ca');
        await pause();

        expect(status()).toBe(DEFAULT_UI_TEXT.loading);
        expect(labels()).toHaveLength(3);
        expect(listbox()?.getAttribute('aria-busy')).toBe('true');

        calls[1].reply([MAKERS[0]]);
        await settle();

        expect(labels()).toEqual([MAKERS[0].label]);
        expect(listbox()?.hasAttribute('aria-busy')).toBe(false);
      });

      it('drops the answer to a question that was overtaken, so that an older answer never overwrites a newer one', async () => {
        await renderSearch();
        await open();
        type(searchField(), 'ca');
        await pause();
        expect(asked()).toEqual(['', 'ca']);
        expect(calls[0].unsubscribed).toBe(true);

        calls[0].reply(MAKERS);
        calls[1].reply([MAKERS[0]]);
        await settle();

        expect(labels()).toEqual([MAKERS[0].label]);
      });

      it('takes a promise as well as an observable', async () => {
        const { host, fixture } = await renderSearch();
        host.search.set(() => Promise.resolve(MAKERS));
        fixture.detectChanges();

        await open();

        expect(labels()).toEqual(MAKERS.map((option) => option.label));
      });

      it('starts the search with the letters typed on the closed control, and asks at once for them', async () => {
        await renderSearch();
        trigger().focus();

        press(trigger(), 'c');
        await settle();

        expect(asked()).toEqual(['c']);
        expect(searchBox()?.value).toBe('c');
        expect(document.activeElement).toBe(searchBox());
      });

      it('takes what is typed on the control while the list is on its way to the search box as the start of the search', async () => {
        await renderSearch();
        trigger().focus();

        press(trigger(), 'Enter');
        press(trigger(), 'c');
        press(trigger(), 'a');
        await pause();

        expect(asked()).toEqual(['', 'ca']);
        expect(searchBox()?.value).toBe('ca');
      });
    });

    describe('what is chosen', () => {
      it('keeps what was ticked ticked, and its chip, when another search takes it out of the list', async () => {
        const { control } = await renderSearch();
        await openAnswered();
        options()[1].click();
        await settle();
        expect(control.value).toEqual([12]);
        expect(chipTexts()).toEqual(['29010421 · Acme Fasteners']);

        type(searchField(), 'zeta');
        await pause();
        calls[1].reply([MAKERS[2]]);
        await settle();
        expect(labels()).toEqual(['Zeta Valves']);
        expect(chipTexts()).toEqual(['29010421 · Acme Fasteners']);
        expect(checked()).toEqual([false]);

        type(searchField(), '');
        await pause();
        calls[2].reply(MAKERS);
        await settle();
        expect(checked()).toEqual([false, true, false]);
      });

      it('keeps the order the person chose in, whatever the order of the list, and puts a new choice at the end', async () => {
        const { control } = await renderSearch();
        await openAnswered();

        options()[2].click();
        options()[0].click();
        await settle();
        expect(control.value).toEqual([13, 11]);
        expect(chipTexts()).toEqual(['Zeta Valves', '29010420 · NORTHWIND CONTROLS CORP.']);
        expect(control.dirty).toBe(true);

        options()[2].click();
        options()[1].click();
        await settle();
        expect(control.value).toEqual([11, 12]);
        expect(chipTexts()).toEqual(['29010420 · NORTHWIND CONTROLS CORP.', '29010421 · Acme Fasteners']);
      });

      it('draws what is already held from `chosenOptions`, in the order of the value', async () => {
        await renderSearch([12, 11], [MAKERS[0], MAKERS[1]]);

        expect(chipTexts()).toEqual(['29010421 · Acme Fasteners', '29010420 · NORTHWIND CONTROLS CORP.']);
        expect(chips().every((chip) => !chip.hasAttribute('data-unknown'))).toBe(true);
      });

      it('names a value with the labels that arrive later, as `chosenOptions` changes', async () => {
        const { host, fixture } = await renderSearch([11]);
        expect(chipTexts()).toEqual(['11']);

        host.chosen.set([MAKERS[0]]);
        fixture.detectChanges();
        await settle();

        expect(chipTexts()).toEqual(['29010420 · NORTHWIND CONTROLS CORP.']);
        expect(chips()[0].hasAttribute('data-unknown')).toBe(false);
      });

      it('shows a value that nothing names as the dashed chip with the value itself, which can be taken away, and is not stopped by it', async () => {
        const { control } = await renderSearch([99], [MAKERS[0]]);
        expect(chipTexts()).toEqual(['99']);
        expect(chips()[0].hasAttribute('data-unknown')).toBe(true);

        await openAnswered();
        options()[0].click();
        await settle();
        expect(control.value).toEqual([99, 11]);
        expect(chipTexts()).toEqual(['99', '29010420 · NORTHWIND CONTROLS CORP.']);

        remover('99').click();
        expect(control.value).toEqual([11]);
      });

      it('is never in the form twice: a value listed twice is one chip, and turning its option off takes both', async () => {
        const { control } = await renderSearch([11, 11], [MAKERS[0]]);
        expect(chipTexts()).toEqual(['29010420 · NORTHWIND CONTROLS CORP.']);

        await openAnswered();
        options()[0].click();
        await settle();

        expect(control.value).toEqual([]);
      });

      it('takes a chip away with its button, without opening the list or asking the server', async () => {
        const { control } = await renderSearch([11, 12], [MAKERS[0], MAKERS[1]]);

        remover('29010420 · NORTHWIND CONTROLS CORP.').click();
        await settle();

        expect(control.value).toEqual([12]);
        expect(listbox()).toBeNull();
        expect(calls).toHaveLength(0);
      });

      it('takes the last chip away with Backspace, which is the last one chosen, while there is nothing in the search box to delete', async () => {
        const { control } = await renderSearch([13, 11], [MAKERS[0], MAKERS[2]]);
        await openAnswered();

        type(searchField(), 'ca');
        const withText = press(searchBox() as HTMLElement, 'Backspace');
        expect(withText.defaultPrevented).toBe(false);
        expect(control.value).toEqual([13, 11]);

        type(searchField(), '');
        const empty = press(searchBox() as HTMLElement, 'Backspace');
        await settle();

        expect(empty.defaultPrevented).toBe(true);
        expect(control.value).toEqual([13]);
      });

      it('tells objects apart with `compareWith`', async () => {
        interface Maker {
          id: number;
          name: string;
        }
        @Component({
          imports: [MultiSelect, ReactiveFormsModule],
          template: `<erp-multi-select label="Makers" [search]="search" [chosenOptions]="chosen" [compareWith]="same" [formControl]="control" />`,
        })
        class Objects {
          readonly search: MultiSelectSearch<Maker> = () => of([{ value: { id: 2, name: 'Two' }, label: 'Two' }, { value: { id: 3, name: 'Three' }, label: 'Three' }]);
          readonly chosen: SelectOption<Maker>[] = [{ value: { id: 2, name: 'Two' }, label: 'Two' }];
          readonly same = (a: Maker, b: Maker) => a.id === b.id;
          // Another object with the same id: what a record loaded from the server looks like.
          readonly control = new FormControl<readonly Maker[] | null>([{ id: 2, name: 'Two, loaded' }]);
        }
        const fixture = TestBed.createComponent(Objects);
        fixture.detectChanges();
        await settle();
        expect(chipTexts()).toEqual(['Two']);

        await open();
        expect(checked()).toEqual([true, false]);
        options()[1].click();
        await settle();
        expect(chipTexts()).toEqual(['Two', 'Three']);

        options()[0].click();
        await settle();
        expect(chipTexts()).toEqual(['Three']);
        expect(fixture.componentInstance.control.value).toEqual([{ id: 3, name: 'Three' }]);
      });

      it('follows the form as it changes from outside, and starts over when it is reset', async () => {
        const { control, host, fixture } = await renderSearch([], MAKERS);

        control.setValue([13, 12]);
        fixture.detectChanges();
        await settle();
        expect(chipTexts()).toEqual(['Zeta Valves', '29010421 · Acme Fasteners']);

        control.reset([]);
        fixture.detectChanges();
        await settle();
        expect(chipTexts()).toEqual([]);
        expect(host.control.pristine).toBe(true);
      });

      it('holds back a value that nothing names while the screen says its options are on their way', async () => {
        const { host, fixture } = await renderSearch([99]);
        expect(chipTexts()).toEqual(['99']);

        host.loading.set(true);
        fixture.detectChanges();
        await settle();

        expect(chips()).toHaveLength(0);
        expect(trigger().textContent).toContain(DEFAULT_UI_TEXT.loading);
      });
    });

    describe('Select all shown, and Clear', () => {
      it('offers "Select all shown", which says what it does, and "Clear", with nothing to clear yet', async () => {
        await renderSearch();
        await openAnswered();

        expect(document.querySelector('.cdk-overlay-container .actions')?.getAttribute('role')).toBe('group');
        expect(actionButton('Select all shown').disabled).toBe(false);
        expect(actionButton('Select all')).toBeUndefined();
        expect(actionButton('Clear').disabled).toBe(true);
      });

      it('chooses every option that is shown, in the order shown and after what is chosen, and names them in their chips', async () => {
        const { control } = await renderSearch([13], [MAKERS[2]]);
        await openAnswered();

        actionButton('Select all shown').click();
        await settle();

        expect(control.value).toEqual([13, 11, 12]);
        expect(chipTexts()).toEqual(['Zeta Valves', '29010420 · NORTHWIND CONTROLS CORP.', '29010421 · Acme Fasteners']);
        expect(checked()).toEqual([true, true, true]);
        expect(control.dirty).toBe(true);
        expect(actionButton('Select all shown').disabled).toBe(true);
        expect(actionButton('Clear').disabled).toBe(false);
      });

      it('chooses what a search found and keeps what was chosen before, though the list no longer shows it', async () => {
        const { control } = await renderSearch();
        await openAnswered();
        options()[2].click();
        await settle();

        type(searchField(), 'ca');
        await pause();
        calls[1].reply([MAKERS[0], MAKERS[1]]);
        await settle();
        actionButton('Select all shown').click();
        await settle();

        expect(control.value).toEqual([13, 11, 12]);
        expect(chipTexts()).toEqual(['Zeta Valves', '29010420 · NORTHWIND CONTROLS CORP.', '29010421 · Acme Fasteners']);
      });

      it('chooses nothing it is not shown, and nothing twice', async () => {
        const { control } = await renderSearch([12], [MAKERS[1]]);
        await openAnswered([MAKERS[0], MAKERS[1], MAKERS[0]]);

        actionButton('Select all shown').click();
        await settle();

        expect(control.value).toEqual([12, 11]);
      });

      it('is off while the server is being asked, and when it answered with nothing', async () => {
        await renderSearch();
        await open();
        expect(actionButton('Select all shown').disabled).toBe(true);

        calls[0].reply(MAKERS);
        await settle();
        expect(actionButton('Select all shown').disabled).toBe(false);

        type(searchField(), 'ca');
        await pause();
        expect(status()).toBe(DEFAULT_UI_TEXT.loading);
        expect(actionButton('Select all shown').disabled).toBe(true);

        calls[1].reply([]);
        await settle();
        expect(actionButton('Select all shown').disabled).toBe(true);
      });

      it('is off when what is shown would pass the limit', async () => {
        const { host, fixture, control } = await renderSearch();
        host.maxSelected.set(2);
        fixture.detectChanges();
        await openAnswered();

        expect(actionButton('Select all shown').disabled).toBe(true);
        press(trigger(), 'a', { ctrlKey: true });
        await settle();
        expect(control.value).toEqual([]);
      });

      it('clears everything that is chosen, what the list does not show too, and keeps what cannot be changed', async () => {
        const { control } = await renderSearch([11, 12, 99], [MAKERS[0], { ...MAKERS[1], disabled: true }]);
        await openAnswered([MAKERS[2]]);

        actionButton('Clear').click();
        await settle();

        expect(control.value).toEqual([12]);
        expect(chipTexts()).toEqual(['29010421 · Acme Fasteners']);
        expect(actionButton('Clear').disabled).toBe(true);
      });

      it('has Ctrl+A choose what is shown, and leave everything else alone once all of it is chosen', async () => {
        const { control } = await renderSearch([99]);
        await openAnswered();

        const first = press(trigger(), 'a', { ctrlKey: true });
        await settle();
        expect(first.defaultPrevented).toBe(true);
        expect(control.value).toEqual([99, 11, 12, 13]);

        press(trigger(), 'a', { ctrlKey: true });
        await settle();
        expect(control.value).toEqual([99, 11, 12, 13]);
      });

      it('leaves Ctrl+A in the search box to the text', async () => {
        const { control } = await renderSearch();
        await openAnswered();

        const event = press(searchBox() as HTMLElement, 'a', { ctrlKey: true });
        await settle();

        expect(event.defaultPrevented).toBe(false);
        expect(control.value).toEqual([]);
      });

      it('gives the focus back to the search box when "Select all shown" was pressed with the keyboard', async () => {
        await renderSearch();
        await openAnswered();
        press(searchBox() as HTMLElement, 'Tab');
        expect(document.activeElement).toBe(actionButton('Select all shown'));

        actionButton('Select all shown').click();
        await settle();

        expect(document.activeElement).toBe(searchBox());
      });

      it('is not there when it is left out, and Ctrl+A chooses nothing', async () => {
        const { host, fixture, control } = await renderSearch([11], MAKERS);
        host.showSelectAll.set(false);
        fixture.detectChanges();
        await openAnswered();

        expect(document.querySelector('.cdk-overlay-container .actions')).toBeNull();
        const event = press(trigger(), 'a', { ctrlKey: true });
        await settle();

        expect(event.defaultPrevented).toBe(false);
        expect(control.value).toEqual([11]);
      });
    });

    describe('what is not offered', () => {
      it('stops at the limit: what is not chosen is switched off, and the list says why', async () => {
        const { host, fixture, control } = await renderSearch();
        host.maxSelected.set(1);
        fixture.detectChanges();
        await openAnswered();

        options()[0].click();
        await settle();

        expect(options().map((option) => option.getAttribute('aria-disabled'))).toEqual([null, 'true', 'true']);
        expect(status()).toContain('Choose at most 1.');
        options()[1].click();
        await settle();
        expect(control.value).toEqual([11]);
      });

      it('is only its chips when it is read-only, named by what names them, and asks the server nothing', async () => {
        const { host, fixture } = await renderSearch([11, 13], [MAKERS[0], MAKERS[2]]);

        host.readonly.set(true);
        fixture.detectChanges();
        await settle();

        const flat = [...document.querySelectorAll('erp-multi-select .chips[data-readonly] .chip .label')].map((label) => label.textContent?.trim());
        expect(flat).toEqual(['29010420 · NORTHWIND CONTROLS CORP.', 'Zeta Valves']);
        expect(trigger()).toBeUndefined();
        expect(calls).toHaveLength(0);
      });

      it('does not open when it is disabled', async () => {
        const { control } = await renderSearch();

        control.disable();
        await settle();
        trigger().click();
        await settle();

        expect(listbox()).toBeNull();
        expect(calls).toHaveLength(0);
      });
    });

    describe('the keyboard', () => {
      it('starts on the first option that is chosen, and moves with the arrows, turning the active option on and off with Enter, while the list stays open', async () => {
        const { control } = await renderSearch([12], [MAKERS[1]]);
        await openAnswered();
        expect(activeLabel()).toBe('29010421 · Acme Fasteners');

        press(searchBox() as HTMLElement, 'ArrowDown');
        press(searchBox() as HTMLElement, 'Enter');
        await settle();
        expect(control.value).toEqual([12, 13]);
        expect(listbox()).not.toBeNull();

        press(searchBox() as HTMLElement, 'Enter');
        await settle();
        expect(control.value).toEqual([12]);
      });

      it('starts again at the top of the list when the server answers for what was typed', async () => {
        await renderSearch();
        await openAnswered();
        expect(activeLabel()).toBe('29010420 · NORTHWIND CONTROLS CORP.');
        press(searchBox() as HTMLElement, 'ArrowDown');
        await settle();
        expect(activeLabel()).toBe('29010421 · Acme Fasteners');

        type(searchField(), 'z');
        await pause();
        calls[1].reply([MAKERS[1], MAKERS[2]]);
        await settle();

        expect(active()).toBe(options()[0]);
        expect(activeLabel()).toBe('29010421 · Acme Fasteners');
      });

      it('starts where the key that opened the list said, once the server has answered', async () => {
        await renderSearch();
        trigger().focus();

        press(trigger(), 'End');
        await settle();
        calls[0].reply(MAKERS);
        await settle();

        expect(activeLabel()).toBe('Zeta Valves');
      });

      it('closes on Escape without changing anything, and gives the focus back to the control', async () => {
        const { control } = await renderSearch();
        await openAnswered();
        type(searchField(), 'ca');

        press(searchBox() as HTMLElement, 'Escape');
        await settle();

        expect(listbox()).toBeNull();
        expect(control.value).toEqual([]);
        expect(document.activeElement).toBe(trigger());
      });

      it('names the active option through the search box, which keeps the focus, and not through the control', async () => {
        await renderSearch();
        await openAnswered();

        expect(searchBox()?.getAttribute('aria-activedescendant')).toBe(active()?.id);
        expect(trigger().hasAttribute('aria-activedescendant')).toBe(false);
        expect(trigger().getAttribute('aria-expanded')).toBe('true');
      });
    });

    describe('when it cannot be answered', () => {
      it('says the search failed, ends in a row that tries again that the keyboard reaches, and asks the same question again', async () => {
        await renderSearch();
        await open();
        type(searchField(), 'ca');
        await pause();

        calls[1].fail();
        await settle();

        expect(status()).toBe(DEFAULT_UI_TEXT.lookupError);
        expect(options().map((option) => option.textContent?.trim())).toEqual([DEFAULT_UI_TEXT.lookupRetry]);
        expect(active()).toBe(options()[0]);
        expect(listbox()?.hasAttribute('hidden')).toBe(false);

        press(searchBox() as HTMLElement, 'Enter');
        await settle();
        expect(asked()).toEqual(['', 'ca', 'ca']);
        expect(status()).toBe(DEFAULT_UI_TEXT.loading);

        calls[2].reply([MAKERS[0]]);
        await settle();
        expect(labels()).toEqual([MAKERS[0].label]);
        expect(status()).toBe(DEFAULT_UI_TEXT.lookupOneResult);
      });

      it('tries again when the row is pressed, and says so again when it fails again', async () => {
        await renderSearch();
        await open();
        calls[0].fail();
        await settle();

        options()[0].click();
        await settle();
        expect(asked()).toEqual(['', '']);

        calls[1].fail();
        await settle();
        expect(status()).toBe(DEFAULT_UI_TEXT.lookupError);
        expect(options()).toHaveLength(1);
      });

      it('takes a search that throws as a search that failed', async () => {
        const { host, fixture } = await renderSearch();
        host.search.set(() => {
          throw new Error('The function is broken.');
        });
        fixture.detectChanges();

        await open();

        expect(status()).toBe(DEFAULT_UI_TEXT.lookupError);
      });

      it('keeps what was chosen when the search fails', async () => {
        const { control } = await renderSearch([11], [MAKERS[0]]);
        await open();

        calls[0].fail();
        await settle();

        expect(control.value).toEqual([11]);
        expect(chipTexts()).toEqual(['29010420 · NORTHWIND CONTROLS CORP.']);
      });

      it('says nothing was found for what was typed, and, for nothing typed, says what the screen says', async () => {
        const { host, fixture } = await renderSearch();
        host.emptyText.set('No manufacturers yet');
        fixture.detectChanges();
        await open();
        calls[0].reply([]);
        await settle();
        expect(status()).toBe('No manufacturers yet');
        expect(listbox()?.hasAttribute('hidden')).toBe(true);

        type(searchField(), 'zzz');
        await pause();
        calls[1].reply([]);
        await settle();
        expect(status()).toBe(DEFAULT_UI_TEXT.multiSelectSearchNothing);
      });
    });

    describe('closing', () => {
      it('forgets the search, asks again for nothing in particular when it opens again, and shows nothing of the last time meanwhile', async () => {
        await renderSearch();
        await open();
        type(searchField(), 'ca');
        await pause();
        calls[1].reply([MAKERS[0]]);
        await settle();
        press(searchBox() as HTMLElement, 'Escape');
        await settle();

        await open();

        expect(searchBox()?.value).toBe('');
        expect(asked()).toEqual(['', 'ca', '']);
        expect(options()).toHaveLength(0);
        expect(status()).toBe(DEFAULT_UI_TEXT.loading);
      });

      it('asks nothing that was about to be asked when the list closed', async () => {
        await renderSearch();
        await open();
        type(searchField(), 'ca');

        press(searchBox() as HTMLElement, 'Escape');
        await settle();
        await pause(1000);

        expect(asked()).toEqual(['']);
      });

      it('stops waiting for a question that is out when the list closes, and shows nothing of its answer', async () => {
        await renderSearch();
        await open();

        press(searchBox() as HTMLElement, 'Escape');
        await settle();
        expect(calls[0].unsubscribed).toBe(true);

        calls[0].reply(MAKERS);
        await settle();
        await open();
        expect(options()).toHaveLength(0);
      });

      it('marks the control touched when it closes', async () => {
        const { control } = await renderSearch();
        await openAnswered();
        expect(control.touched).toBe(false);

        press(searchBox() as HTMLElement, 'Escape');
        await settle();

        expect(control.touched).toBe(true);
      });
    });

    describe('in a modal', () => {
      @Component({
        imports: [MultiSelect, ReactiveFormsModule],
        template: `<erp-multi-select label="Manufacturers" [search]="search" [chosenOptions]="chosen" [formControl]="control" />`,
      })
      class SearchInModal {
        readonly search = askServer;
        readonly chosen: readonly SelectOption<number>[] = [MAKERS[0]];
        readonly control = new FormControl<readonly number[] | null>([11]);
      }

      it('asks above the modal, and turns options on without closing it', async () => {
        const modals = TestBed.inject(ModalService);
        const ref = modals.open(SearchInModal, { mode: 'edit', title: 'A record', size: 'md' });
        await settle();
        const dialogs = () => document.querySelectorAll('[role="dialog"]');
        expect(dialogs()).toHaveLength(1);

        trigger().click();
        await settle();
        calls[0].reply(MAKERS);
        await settle();
        options()[1].click();
        await settle();

        expect(chipTexts()).toEqual(['29010420 · NORTHWIND CONTROLS CORP.', '29010421 · Acme Fasteners']);
        expect(dialogs()).toHaveLength(1);
        ref.close();
        await settle();
      });
    });

    describe('accessibility', () => {
      it('has no axe violations closed, with a chip that is named and one that is not', async () => {
        await renderSearch([11, 99], [MAKERS[0]]);

        vi.useRealTimers(); // axe waits on timers of its own
        await expectNoAxeViolations(document.body);
      });

      it('has no axe violations while it waits for the server', async () => {
        await renderSearch();
        await open();

        vi.useRealTimers(); // axe waits on timers of its own
        await expectNoAxeViolations(document.body);
      });

      it('has no axe violations with what the server answered, and something chosen', async () => {
        await renderSearch([12], [MAKERS[1]]);
        await openAnswered();
        press(searchBox() as HTMLElement, 'ArrowDown');
        await settle();

        vi.useRealTimers(); // axe waits on timers of its own
        await expectNoAxeViolations(document.body);
      });

      it('has no axe violations when it is at its limit', async () => {
        const { host, fixture } = await renderSearch([12], [MAKERS[1]]);
        host.maxSelected.set(1);
        fixture.detectChanges();
        await openAnswered();

        vi.useRealTimers(); // axe waits on timers of its own
        await expectNoAxeViolations(document.body);
      });

      it('has no axe violations when the search failed', async () => {
        await renderSearch();
        await open();
        calls[0].fail();
        await settle();

        vi.useRealTimers(); // axe waits on timers of its own
        await expectNoAxeViolations(document.body);
      });

      it('has no axe violations when nothing was found', async () => {
        await renderSearch();
        await openAnswered([]);

        vi.useRealTimers(); // axe waits on timers of its own
        await expectNoAxeViolations(document.body);
      });
    });
  });

  describe('accessibility', () => {
    it.each<[string, (host: FieldHost) => void]>([
      ['empty', () => undefined],
      ['with chips', (host) => host.control.setValue([1, 3, 4])],
      ['with a value that no option has', (host) => host.control.setValue([2, 99])],
      ['with a chip that cannot be taken away', (host) => host.control.setValue([5])],
      ['required and touched', (host) => (host.control.addValidators(Validators.required), host.control.markAsTouched(), host.control.updateValueAndValidity())],
      ['disabled', (host) => (host.control.setValue([1]), host.control.disable())],
      ['read-only', (host) => (host.control.setValue([1, 2]), host.readonly.set(true))],
      ['read-only and empty', (host) => host.readonly.set(true)],
      ['loading', (host) => host.loading.set(true)],
      ['without room for a message', (host) => host.reserve.set(false)],
    ])('has no axe violations: %s', async (_, arrange) => {
      const { fixture, host } = await render();
      arrange(host);
      fixture.detectChanges();
      await settle();

      await expectNoAxeViolations(document.body);
    });

    it.each<[string, (host: FieldHost) => void]>([
      ['open', () => undefined],
      ['open with options chosen', (host) => host.control.setValue([2, 3])],
      ['open and searchable', (host) => host.options.set(MANY)],
      ['open with the buttons', (host) => host.showSelectAll.set(true)],
      ['open at the limit', (host) => (host.maxSelected.set(1), host.control.setValue([1]))],
      ['open and empty', (host) => host.options.set([])],
      ['open and loading', (host) => host.loading.set(true)],
    ])('has no axe violations: %s', async (_, arrange) => {
      const { fixture, host } = await render();
      arrange(host);
      fixture.detectChanges();
      await open();
      press(trigger(), 'ArrowDown');
      await settle();

      await expectNoAxeViolations(document.body);
    });

    it('has no axe violations as a chip, closed and open', async () => {
      const fixture = TestBed.createComponent(SignalHost);
      fixture.detectChanges();
      await settle();
      await expectNoAxeViolations(document.body);

      trigger().click();
      await settle();

      await expectNoAxeViolations(document.body);
    });
  });
});
