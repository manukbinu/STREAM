import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { FormControl, FormsModule, ReactiveFormsModule, Validators } from '@angular/forms';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { ModalService } from '../../modal/modal-service';
import { ModalSizing } from '../../modal/modal-sizing';
import { TYPEAHEAD_PAUSE_MS } from '../../overlays/internal/list-navigation';
import type { SelectOption } from '../../overlays/select/select';
import { DEFAULT_UI_TEXT } from '../../ui-text';
import { MultiSelect, type MultiSelectVariant } from './multi-select';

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

    it('has no buttons unless it is asked for them', async () => {
      await render();
      await open();

      expect(document.querySelector('.cdk-overlay-container .actions')).toBeNull();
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

    it('leaves Ctrl+A alone when there are no buttons, and in the search box', async () => {
      await render();
      await open();
      expect(press(trigger(), 'a', { ctrlKey: true }).defaultPrevented).toBe(false);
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
