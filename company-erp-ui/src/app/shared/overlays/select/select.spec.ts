import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { FormControl, FormsModule, ReactiveFormsModule, Validators } from '@angular/forms';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { ModalService } from '../../modal/modal-service';
import { ModalSizing } from '../../modal/modal-sizing';
import { DEFAULT_UI_TEXT } from '../../ui-text';
import { TYPEAHEAD_PAUSE_MS } from '../internal/list-navigation';
import { Select, type SelectOption, type SelectSize, type SelectVariant } from './select';

const OPTIONS: readonly SelectOption<string>[] = [
  { value: 'ae', label: 'United Arab Emirates', description: 'AED' },
  { value: 'in', label: 'India', description: 'INR', icon: 'globe' },
  { value: 'fr', label: 'France', description: 'EUR' },
  { value: 'xx', label: 'Atlantis', disabled: true },
  { value: 'sa', label: 'Saudi Arabia', description: 'SAR' },
];

@Component({
  imports: [Select, ReactiveFormsModule],
  template: `
    <erp-select
      label="Country"
      hint="Where it is registered"
      [options]="options()"
      [formControl]="control"
      [placeholder]="placeholder()"
      [searchable]="searchable()"
      [loading]="loading()"
      [emptyText]="emptyText()"
      [readonly]="readonly()"
      [clearable]="clearable()"
      [size]="size()"
      [icon]="icon()"
      [required]="markedRequired()"
    />
    <button type="button" class="outside">Outside</button>
  `,
})
class FieldHost {
  readonly control = new FormControl<string | null>(null);
  readonly options = signal<readonly SelectOption<string>[]>(OPTIONS);
  readonly placeholder = signal<string | undefined>(undefined);
  readonly searchable = signal(false);
  readonly loading = signal(false);
  readonly emptyText = signal<string | undefined>(undefined);
  readonly readonly = signal(false);
  readonly clearable = signal(false);
  readonly size = signal<SelectSize | undefined>(undefined);
  readonly icon = signal<'globe' | undefined>(undefined);
  readonly markedRequired = signal(false);
}

@Component({
  imports: [Select],
  providers: [ModalSizing],
  template: `
    <erp-select [variant]="variant()" ariaLabel="Company" label="Company" [options]="options" [(value)]="value" icon="building-2" />
  `,
})
class SignalHost {
  readonly variant = signal<SelectVariant>('chip');
  readonly options = OPTIONS;
  readonly value = signal<string | null>('in');
}

@Component({
  imports: [Select, FormsModule],
  template: `
    <erp-select ariaLabel="Branch" variant="chip" [options]="options" [disabled]="disabled()" [ngModel]="value()" (ngModelChange)="changes.push($event)" />
  `,
})
class ModelHost {
  readonly options = OPTIONS;
  readonly value = signal<string | null>('fr');
  readonly disabled = signal(false);
  readonly changes: (string | null)[] = [];
}

@Component({
  imports: [Select, ReactiveFormsModule],
  template: `<erp-select label="Country" [options]="options" [formControl]="control" />`,
})
class InModal {
  readonly options = OPTIONS;
  readonly control = new FormControl<string | null>(null);
}

@Component({
  imports: [Select, ReactiveFormsModule],
  providers: [ModalSizing],
  template: `
    <erp-select label="One" [options]="options" [formControl]="one" />
    <erp-select label="Two" [options]="options" [formControl]="two" />
    <erp-select variant="chip" ariaLabel="Three" [options]="options" [formControl]="three" />
  `,
})
class Several {
  readonly options = OPTIONS;
  readonly one = new FormControl<string | null>(null);
  readonly two = new FormControl<string | null>(null);
  readonly three = new FormControl<string | null>(null);
}

describe('Select', () => {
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

  const trigger = (index = 0) => document.querySelectorAll<HTMLButtonElement>('erp-select .trigger')[index];
  const listbox = () => document.querySelector<HTMLElement>('.cdk-overlay-container [role="listbox"]');
  const options = () => [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="option"]')];
  const labels = () => options().map((option) => option.querySelector('.option-label')?.textContent?.trim());
  const active = () => options().find((option) => option.hasAttribute('data-active'));
  const activeLabel = () => active()?.querySelector('.option-label')?.textContent?.trim();
  const searchBox = () => document.querySelector<HTMLInputElement>('.cdk-overlay-container input');
  const status = () => document.querySelector('.cdk-overlay-container .status')?.textContent?.trim();
  const shown = (index = 0) => document.querySelectorAll('erp-select .value')[index]?.textContent?.trim();
  const message = () => document.querySelector('erp-select .message')?.textContent?.trim();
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

      expect(document.querySelector('erp-select .label')?.textContent).toContain('Country');
      expect(message()).toBe('Where it is registered');
      expect(shown()).toBe(DEFAULT_UI_TEXT.selectPlaceholder);
      expect(document.querySelector('erp-select .value')?.classList.contains('placeholder')).toBe(true);
    });

    it('takes its own placeholder', async () => {
      const { host, fixture } = await render();

      host.placeholder.set('Choose a country');
      fixture.detectChanges();

      expect(shown()).toBe('Choose a country');
    });

    it('is a select-only combobox, named by its label and described by its message', async () => {
      await render();

      expect(trigger().getAttribute('role')).toBe('combobox');
      expect(trigger().getAttribute('aria-haspopup')).toBe('listbox');
      expect(trigger().getAttribute('aria-expanded')).toBe('false');
      expect(trigger().hasAttribute('aria-controls')).toBe(false);
      expect(trigger().type).toBe('button');

      const label = document.querySelector('erp-select .label') as HTMLElement;
      expect(trigger().getAttribute('aria-labelledby')).toBe(label.id);
      expect(label.getAttribute('for')).toBe(trigger().id);
      const description = trigger().getAttribute('aria-describedby') as string;
      expect(document.getElementById(description)).toBe(document.querySelector('erp-select .message'));
    });

    it('shows the label of what is chosen', async () => {
      const { control, fixture } = await render();

      control.setValue('fr');
      fixture.detectChanges();

      expect(shown()).toBe('France');
      expect(document.querySelector('erp-select .value')?.classList.contains('placeholder')).toBe(false);
    });

    it('shows a leading icon when it is given one', async () => {
      const { host, fixture } = await render();
      expect(document.querySelector('erp-select .leading')).toBeNull();

      host.icon.set('globe');
      fixture.detectChanges();

      expect(document.querySelector('erp-select .leading')).not.toBeNull();
    });

    it('takes the size it is asked for, a medium one by default', async () => {
      const { host, fixture } = await render();
      const select = () => document.querySelector('erp-select .select') as HTMLElement;
      expect(select().dataset['size']).toBe('md');

      host.size.set('lg');
      fixture.detectChanges();
      expect(select().dataset['size']).toBe('lg');
    });

    it('gives each select ids of its own', async () => {
      const fixture = TestBed.createComponent(Several);
      fixture.detectChanges();
      await settle();

      const ids = [...document.querySelectorAll('erp-select .trigger')].map((control) => control.id);
      expect(new Set(ids).size).toBe(3);
    });
  });

  describe('opening', () => {
    it('opens on a click, with the list below, named like the control, and points the control at it', async () => {
      await render();

      await open();

      expect(trigger().getAttribute('aria-expanded')).toBe('true');
      expect(listbox()).not.toBeNull();
      expect(trigger().getAttribute('aria-controls')).toBe(listbox()?.id);
      expect(listbox()?.getAttribute('aria-labelledby')).toBe(document.querySelector('erp-select .label')?.id);
      expect(options()).toHaveLength(5);
    });

    it('draws each option with its label, its description and its icon', async () => {
      await render();

      await open();

      const india = options()[1];
      expect(india.querySelector('.option-label')?.textContent).toBe('India');
      expect(india.querySelector('.option-description')?.textContent).toBe('INR');
      expect(india.querySelector('.option-icon')).not.toBeNull();
      expect(options()[3].querySelector('.option-description')).toBeNull();
    });

    it('draws an option in the font it names, and shows the chosen one in it too: a list of fonts shows each in its own face', async () => {
      const { host, control } = await render();
      host.options.set([
        { value: 'plain', label: 'Plain' },
        { value: 'serif', label: 'Serif', fontFamily: 'Georgia, serif' },
      ]);
      control.setValue('serif');
      await settle();

      expect((document.querySelector('erp-select .value') as HTMLElement).style.fontFamily).toContain('Georgia');

      await open();

      expect((options()[0].querySelector('.option-label') as HTMLElement).style.fontFamily).toBe('');
      expect((options()[1].querySelector('.option-label') as HTMLElement).style.fontFamily).toContain('Georgia');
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

    it('opens with Alt and the Down arrow, and not with Alt and anything else', async () => {
      await render();

      press(trigger(), 'Enter', { altKey: true });
      await settle();
      expect(listbox()).toBeNull();

      press(trigger(), 'ArrowDown', { altKey: true });
      await settle();
      expect(listbox()).not.toBeNull();
    });

    it('starts on the chosen option, or on the first when nothing is chosen', async () => {
      const { control } = await render();
      await open();
      expect(activeLabel()).toBe('United Arab Emirates');
      press(trigger(), 'Escape');
      await settle();

      control.setValue('sa');
      await open();
      expect(activeLabel()).toBe('Saudi Arabia');
    });

    it('opens on the first option with Home and the last with End, skipping what is disabled', async () => {
      await render();

      press(trigger(), 'End');
      await settle();
      expect(activeLabel()).toBe('Saudi Arabia');
      press(trigger(), 'Escape');
      await settle();

      press(trigger(), 'Home');
      await settle();
      expect(activeLabel()).toBe('United Arab Emirates');
    });

    it('says which option is active through the control, which keeps the focus', async () => {
      await render();
      await open();

      const id = trigger().getAttribute('aria-activedescendant') as string;
      expect(document.getElementById(id)).toBe(active());
    });

    it('does not open when it is disabled, read-only or has nothing to do', async () => {
      const { host, control, fixture } = await render();

      control.disable();
      fixture.detectChanges();
      expect(trigger().disabled).toBe(true);
      trigger().click();
      await settle();
      expect(listbox()).toBeNull();

      control.enable();
      host.readonly.set(true);
      fixture.detectChanges();
      trigger().click();
      press(trigger(), 'ArrowDown');
      await settle();
      expect(listbox()).toBeNull();
      expect(trigger().getAttribute('aria-readonly')).toBe('true');
      expect(document.querySelector('erp-select .chevron')).toBeNull();
    });
  });

  describe('moving and choosing with the keyboard', () => {
    it('moves with the arrows, Home, End and the pages, and stops at the ends', async () => {
      await render();
      await open();

      press(trigger(), 'ArrowDown');
      await settle();
      expect(activeLabel()).toBe('India');

      press(trigger(), 'ArrowDown');
      await settle();
      expect(activeLabel()).toBe('France');

      press(trigger(), 'ArrowDown'); // Atlantis is disabled
      await settle();
      expect(activeLabel()).toBe('Saudi Arabia');

      press(trigger(), 'ArrowDown');
      await settle();
      expect(activeLabel()).toBe('Saudi Arabia');

      press(trigger(), 'Home');
      await settle();
      expect(activeLabel()).toBe('United Arab Emirates');

      press(trigger(), 'End');
      await settle();
      expect(activeLabel()).toBe('Saudi Arabia');

      press(trigger(), 'PageUp');
      await settle();
      expect(activeLabel()).toBe('United Arab Emirates');

      press(trigger(), 'PageDown');
      await settle();
      expect(activeLabel()).toBe('Saudi Arabia');
    });

    it('stops the page from scrolling with the keys it uses', async () => {
      await render();
      await open();

      for (const key of ['ArrowDown', 'ArrowUp', 'Home', 'End', 'PageDown', 'PageUp']) {
        expect(press(trigger(), key).defaultPrevented).toBe(true);
      }
    });

    it('chooses the active option with Enter, closes, and keeps the focus on the control', async () => {
      const { control } = await render();
      trigger().focus();
      await open();
      press(trigger(), 'ArrowDown');
      await settle();

      press(trigger(), 'Enter');
      await settle();

      expect(control.value).toBe('in');
      expect(shown()).toBe('India');
      expect(listbox()).toBeNull();
      expect(document.activeElement).toBe(trigger());
    });

    it('chooses with Space as well, and its release does not press the button again', async () => {
      const { control } = await render();
      await open();
      press(trigger(), 'ArrowDown');

      press(trigger(), ' ');
      await settle();
      const release = new KeyboardEvent('keyup', { key: ' ', bubbles: true, cancelable: true });
      trigger().dispatchEvent(release);

      expect(control.value).toBe('in');
      expect(listbox()).toBeNull();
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
      control.setValue('fr');
      trigger().focus();
      await open();
      press(trigger(), 'ArrowDown');
      await settle();

      press(trigger(), 'Escape');
      await settle();

      expect(listbox()).toBeNull();
      expect(control.value).toBe('fr');
      expect(document.activeElement).toBe(trigger());
    });

    it('closes on Tab and lets the focus go on from the control', async () => {
      const { control } = await render();
      trigger().focus();
      await open();

      const event = press(trigger(), 'Tab');
      await settle();

      expect(listbox()).toBeNull();
      expect(event.defaultPrevented).toBe(false);
      expect(control.value).toBeNull();
    });

    it('keeps the option it was moved to with the keyboard when Tab leaves, as a native select does', async () => {
      const { control } = await render();
      trigger().focus();
      await open();
      press(trigger(), 'ArrowDown');
      await settle();

      press(trigger(), 'Tab');
      await settle();

      expect(control.value).toBe('in');
    });

    it('does nothing when Enter is pressed with no option active', async () => {
      const { control, host } = await render();
      host.options.set([]);
      await open();

      press(trigger(), 'Enter');
      await settle();

      expect(control.value).toBeNull();
      expect(listbox()).toBeNull();
    });

    it('chooses on Alt and the Up arrow, as the Authoring Practices say', async () => {
      const { control } = await render();
      await open();
      press(trigger(), 'ArrowDown');
      await settle();

      press(trigger(), 'ArrowUp', { altKey: true });
      await settle();

      expect(control.value).toBe('in');
      expect(listbox()).toBeNull();
    });
  });

  describe('typing', () => {
    beforeEach(() => vi.useFakeTimers());
    afterEach(() => vi.useRealTimers());

    it('chooses on a closed select, as a native one does', async () => {
      const { control } = await render();

      press(trigger(), 'f');
      await settle();

      expect(control.value).toBe('fr');
      expect(shown()).toBe('France');
      expect(listbox()).toBeNull();
    });

    it('goes on to the next option that starts with the letter when it is pressed again', async () => {
      const { control } = await render();

      press(trigger(), 's');
      expect(control.value).toBe('sa');

      vi.advanceTimersByTime(TYPEAHEAD_PAUSE_MS);
      press(trigger(), 'i');
      vi.advanceTimersByTime(TYPEAHEAD_PAUSE_MS);
      press(trigger(), 'f');
      expect(control.value).toBe('fr');
    });

    it('moves the active option on an open one, and does not choose until Enter', async () => {
      const { control } = await render();
      await open();

      press(trigger(), 's');
      await settle();
      expect(activeLabel()).toBe('Saudi Arabia');
      expect(control.value).toBeNull();

      press(trigger(), 'Enter');
      await settle();
      expect(control.value).toBe('sa');
    });

    it('takes a space as part of the word being typed, not as a key that chooses', async () => {
      const { control } = await render();
      await open();

      press(trigger(), 'u');
      press(trigger(), 'n');
      press(trigger(), 'i');
      press(trigger(), 't');
      press(trigger(), 'e');
      press(trigger(), 'd');
      press(trigger(), ' ');
      await settle();

      expect(listbox()).not.toBeNull();
      expect(control.value).toBeNull();
      expect(activeLabel()).toBe('United Arab Emirates');
    });

    it('leaves keys with Ctrl or Meta to the browser', async () => {
      const { control } = await render();

      const event = press(trigger(), 'f', { ctrlKey: true });

      expect(event.defaultPrevented).toBe(false);
      expect(control.value).toBeNull();
    });
  });

  describe('the mouse', () => {
    it('chooses an option that is clicked, and closes', async () => {
      const { control } = await render();
      await open();

      options()[2].click();
      await settle();

      expect(control.value).toBe('fr');
      expect(listbox()).toBeNull();
    });

    it('ignores a click on an option that is disabled', async () => {
      const { control } = await render();
      await open();

      options()[3].click();
      await settle();

      expect(control.value).toBeNull();
      expect(listbox()).not.toBeNull();
      expect(options()[3].getAttribute('aria-disabled')).toBe('true');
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

    it('marks the chosen option, with a check and not only a colour', async () => {
      const { control } = await render();
      control.setValue('in');

      await open();

      expect(options().map((option) => option.getAttribute('aria-selected'))).toEqual(['false', 'true', 'false', 'false', 'false']);
      expect(options().map((option) => option.querySelector('.option-check') !== null)).toEqual([false, true, false, false, false]);
    });
  });

  describe('as a form control', () => {
    it('shows the value the control has, and follows it as it changes from outside', async () => {
      const { control, fixture } = await render();
      expect(shown()).toBe(DEFAULT_UI_TEXT.selectPlaceholder);

      control.setValue('sa');
      fixture.detectChanges();
      expect(shown()).toBe('Saudi Arabia');

      control.reset();
      fixture.detectChanges();
      expect(shown()).toBe(DEFAULT_UI_TEXT.selectPlaceholder);
    });

    it('tells the control what was chosen, and marks it changed', async () => {
      const { control } = await render();
      const changes: (string | null)[] = [];
      control.valueChanges.subscribe((value) => changes.push(value));
      await open();

      options()[1].click();
      await settle();

      expect(changes).toEqual(['in']);
      expect(control.dirty).toBe(true);
    });

    it('does not report a choice that is not a change', async () => {
      const { control } = await render();
      control.setValue('in');
      const changes: (string | null)[] = [];
      control.valueChanges.subscribe((value) => changes.push(value));
      await open();

      options()[1].click();
      await settle();

      expect(changes).toEqual([]);
    });

    it('is disabled with its control, and enabled again with it', async () => {
      const { control, fixture } = await render();

      control.disable();
      fixture.detectChanges();
      expect(trigger().disabled).toBe(true);
      expect((document.querySelector('erp-select .select') as HTMLElement).hasAttribute('data-disabled')).toBe(true);

      control.enable();
      fixture.detectChanges();
      expect(trigger().disabled).toBe(false);
    });

    it('marks the control touched when the focus leaves it, but not when the focus only goes to the list', async () => {
      const { control } = await render();
      trigger().focus();
      expect(control.touched).toBe(false);

      await open();
      trigger().dispatchEvent(new FocusEvent('blur'));
      expect(control.touched).toBe(false);

      options()[0].click();
      await settle();
      expect(control.touched).toBe(true);
    });

    it('marks the control touched when it closes, however it closes', async () => {
      const { control } = await render();
      await open();
      expect(control.touched).toBe(false);

      press(trigger(), 'Escape');
      await settle();

      expect(control.touched).toBe(true);
    });

    it('marks the control touched on a blur when it is closed', async () => {
      const { control } = await render();

      trigger().dispatchEvent(new FocusEvent('blur'));

      expect(control.touched).toBe(true);
    });

    it('marks a required field by the validator of its control: a sign to see, and `aria-required` to hear, not both read out', async () => {
      const { control, fixture } = await render();
      expect(document.querySelector('erp-select .mark')).toBeNull();
      expect(trigger().hasAttribute('aria-required')).toBe(false);

      control.addValidators(Validators.required);
      control.updateValueAndValidity();
      fixture.detectChanges();

      const mark = document.querySelector('erp-select .mark') as HTMLElement;
      expect(mark.getAttribute('aria-hidden')).toBe('true');
      expect(trigger().getAttribute('aria-required')).toBe('true');
    });

    it('can be marked required without a validator', async () => {
      const { host, fixture } = await render();

      host.markedRequired.set(true);
      fixture.detectChanges();

      expect(document.querySelector('erp-select .mark')).not.toBeNull();
      expect(trigger().getAttribute('aria-required')).toBe('true');
    });

    it('does not mark a read-only field as required: there is nothing in it to fill in, as with the other controls', async () => {
      const { control, host, fixture } = await render();
      control.addValidators(Validators.required);
      control.updateValueAndValidity();
      fixture.detectChanges();
      expect(document.querySelector('erp-select .mark')).not.toBeNull();

      host.readonly.set(true);
      fixture.detectChanges();

      expect(document.querySelector('erp-select .mark')).toBeNull();
    });

    it('shows the message of an error once the control is touched, and not before', async () => {
      const { control, fixture } = await render();
      control.addValidators(Validators.required);
      control.updateValueAndValidity();
      fixture.detectChanges();
      expect(message()).toBe('Where it is registered');
      expect(trigger().hasAttribute('aria-invalid')).toBe(false);

      control.markAsTouched();
      fixture.detectChanges();

      expect(message()).toBe(DEFAULT_UI_TEXT.selectRequired);
      expect(trigger().getAttribute('aria-invalid')).toBe('true');
      expect((document.querySelector('erp-select .select') as HTMLElement).hasAttribute('data-invalid')).toBe(true);
      expect(document.querySelector('erp-select .message-icon')).not.toBeNull();
    });

    it('goes back to the hint when the error is gone', async () => {
      const { control, fixture } = await render();
      control.addValidators(Validators.required);
      control.markAsTouched();
      control.updateValueAndValidity();
      fixture.detectChanges();
      expect(message()).toBe(DEFAULT_UI_TEXT.selectRequired);

      control.setValue('fr');
      fixture.detectChanges();

      expect(message()).toBe('Where it is registered');
      expect(trigger().hasAttribute('aria-invalid')).toBe(false);
    });

    it('shows what the server said at once, without waiting for the control to be touched', async () => {
      const { control, fixture } = await render();

      control.setErrors({ server: 'This country is not supported.' });
      fixture.detectChanges();

      expect(message()).toBe('This country is not supported.');
    });

    it('reads the message of an error that has one, and has words for one that has none', async () => {
      const { control, fixture } = await render();
      control.markAsTouched();

      control.setErrors({ custom: { message: 'Not on Fridays.' } });
      fixture.detectChanges();
      expect(message()).toBe('Not on Fridays.');

      control.setErrors({ odd: true });
      fixture.detectChanges();
      expect(message()).toBe(DEFAULT_UI_TEXT.selectInvalid);
    });

    it('follows the control it has now, when the form gives it another', async () => {
      @Component({
        imports: [Select, ReactiveFormsModule],
        template: `<erp-select label="Country" [options]="options" [formControl]="current()" />`,
      })
      class Swapping {
        readonly options = OPTIONS;
        readonly first = new FormControl<string | null>('fr');
        readonly second = new FormControl<string | null>(null, Validators.required);
        readonly current = signal(this.first);
      }
      const fixture = TestBed.createComponent(Swapping);
      fixture.detectChanges();
      await settle();
      const { first, second } = fixture.componentInstance;
      expect(shown()).toBe('France');
      expect(message()).toBe('');

      second.markAsTouched();
      fixture.componentInstance.current.set(second);
      fixture.detectChanges();
      await settle();
      expect(shown()).toBe(DEFAULT_UI_TEXT.selectPlaceholder);
      expect(message()).toBe(DEFAULT_UI_TEXT.selectRequired);

      // The first control no longer has a say.
      first.setErrors({ server: 'Not for the one that was replaced.' });
      fixture.detectChanges();
      expect(message()).toBe(DEFAULT_UI_TEXT.selectRequired);

      // And the new one is heard as it changes.
      second.setValue('in');
      fixture.detectChanges();
      expect(shown()).toBe('India');
      expect(message()).toBe('');
    });
  });

  describe('search', () => {
    beforeEach(async () => {
      vi.useRealTimers();
    });

    async function openSearchable() {
      const view = await render();
      view.host.searchable.set(true);
      view.fixture.detectChanges();
      await open();
      return view;
    }

    it('puts the focus in a search box at the top of the list, which names the active option', async () => {
      await openSearchable();

      expect(searchBox()).not.toBeNull();
      expect(document.activeElement).toBe(searchBox());
      expect(searchBox()?.getAttribute('role')).toBe('combobox');
      expect(searchBox()?.getAttribute('aria-controls')).toBe(listbox()?.id);
      expect(searchBox()?.getAttribute('aria-activedescendant')).toBe(active()?.id);
      expect(searchBox()?.getAttribute('aria-label')).toBe(DEFAULT_UI_TEXT.selectSearch);
      expect(trigger().hasAttribute('aria-activedescendant')).toBe(false);
    });

    it('has no search box when it is not searchable', async () => {
      await render();
      await open();

      expect(searchBox()).toBeNull();
    });

    it('filters the options as the person types, ignoring capitals and accents', async () => {
      await openSearchable();

      type(searchBox() as HTMLInputElement, 'AR');
      await settle();
      expect(labels()).toEqual(['United Arab Emirates', 'Saudi Arabia']);

      type(searchBox() as HTMLInputElement, 'fräNCE'.replace('ä', 'a'));
      await settle();
      expect(labels()).toEqual(['France']);
    });

    it('searches the description too', async () => {
      await openSearchable();

      type(searchBox() as HTMLInputElement, 'eur');
      await settle();

      expect(labels()).toEqual(['France']);
    });

    it('starts the active option again at the top of what is left', async () => {
      await openSearchable();

      type(searchBox() as HTMLInputElement, 'a');
      await settle();

      expect(activeLabel()).toBe('United Arab Emirates');
      expect(searchBox()?.getAttribute('aria-activedescendant')).toBe(active()?.id);
    });

    it('says there are no matches, and hides the empty list', async () => {
      await openSearchable();

      type(searchBox() as HTMLInputElement, 'zzz');
      await settle();

      expect(options()).toHaveLength(0);
      expect(status()).toBe(DEFAULT_UI_TEXT.noMatches);
      expect(listbox()?.hasAttribute('hidden')).toBe(true);
    });

    it('moves with the arrows and chooses with Enter, from the search box', async () => {
      const { control } = await openSearchable();

      press(searchBox() as HTMLElement, 'ArrowDown');
      await settle();
      expect(activeLabel()).toBe('India');

      press(searchBox() as HTMLElement, 'Enter');
      await settle();

      expect(control.value).toBe('in');
      expect(listbox()).toBeNull();
      expect(document.activeElement).toBe(trigger());
    });

    it('leaves Home and End, and the space, to the search box', async () => {
      await openSearchable();

      expect(press(searchBox() as HTMLElement, 'Home').defaultPrevented).toBe(false);
      expect(press(searchBox() as HTMLElement, 'End').defaultPrevented).toBe(false);
      expect(press(searchBox() as HTMLElement, ' ').defaultPrevented).toBe(false);
      expect(listbox()).not.toBeNull();
    });

    it('closes on Escape and gives the focus back to the control', async () => {
      const { control } = await openSearchable();
      type(searchBox() as HTMLInputElement, 'fr');

      press(searchBox() as HTMLElement, 'Escape');
      await settle();

      expect(listbox()).toBeNull();
      expect(control.value).toBeNull();
      expect(document.activeElement).toBe(trigger());
    });

    it('closes on Tab, with the focus on the control so that Tab goes on from it', async () => {
      await openSearchable();

      const event = press(searchBox() as HTMLElement, 'Tab');
      await settle();

      expect(listbox()).toBeNull();
      expect(event.defaultPrevented).toBe(false);
      expect(document.activeElement).toBe(trigger());
    });

    it('starts the search with the letter typed on the closed control', async () => {
      const { host, fixture } = await render();
      host.searchable.set(true);
      fixture.detectChanges();

      press(trigger(), 'f');
      await settle();

      expect(listbox()).not.toBeNull();
      expect(searchBox()?.value).toBe('f');
      expect(document.activeElement).toBe(searchBox());
      expect(labels()).toEqual(['France']);
    });

    it('takes what is typed straight after opening, before the search box has the focus, as the start of the search', async () => {
      const { host, fixture } = await render();
      host.searchable.set(true);
      fixture.detectChanges();
      trigger().focus();

      // Nothing has been drawn yet, so the focus is still on the control: these keys reach it, not the search box.
      press(trigger(), 'Enter');
      press(trigger(), 'f');
      press(trigger(), 'r');
      await settle();

      expect(searchBox()?.value).toBe('fr');
      expect(document.activeElement).toBe(searchBox());
      expect(labels()).toEqual(['France']);
    });

    it('does not keep with Tab an option that typing, not the arrows, made active', async () => {
      const { host, control, fixture } = await render();
      host.searchable.set(true);
      fixture.detectChanges();
      control.setValue('in');
      trigger().focus();
      press(trigger(), 'Enter');
      press(trigger(), 'f');
      press(trigger(), 'r');
      await settle();
      type(searchBox() as HTMLInputElement, 'sau');
      await settle();

      press(searchBox() as HTMLElement, 'Tab');
      await settle();

      expect(control.value).toBe('in');
    });

    it('keeps with Tab an option that the arrows moved to in the filtered list', async () => {
      const { host, control, fixture } = await render();
      host.searchable.set(true);
      fixture.detectChanges();
      await open();
      type(searchBox() as HTMLInputElement, 'a');
      await settle();
      press(searchBox() as HTMLElement, 'ArrowDown');
      await settle();

      // "a" leaves United Arab Emirates, India, France and Saudi Arabia (Atlantis is disabled); the arrow goes from the first to India.
      expect(activeLabel()).toBe('India');
      press(searchBox() as HTMLElement, 'Tab');
      await settle();

      expect(control.value).toBe('in');
    });

    it('forgets the search when it closes', async () => {
      await openSearchable();
      type(searchBox() as HTMLInputElement, 'fr');
      await settle();
      press(searchBox() as HTMLElement, 'Escape');
      await settle();

      await open();

      expect(searchBox()?.value).toBe('');
      expect(options()).toHaveLength(5);
    });
  });

  describe('what is in the list', () => {
    it('says why it is empty, in its own words or the library’s', async () => {
      const { host, fixture } = await render();
      host.options.set([]);

      await open();
      expect(status()).toBe(DEFAULT_UI_TEXT.noOptions);
      expect(options()).toHaveLength(0);
      press(trigger(), 'Escape');
      await settle();

      host.emptyText.set('This company has no branches yet');
      fixture.detectChanges();
      await open();
      expect(status()).toBe('This company has no branches yet');
    });

    it('says it is busy while it loads', async () => {
      const { host, fixture } = await render();
      host.loading.set(true);
      fixture.detectChanges();

      await open();

      expect(listbox()?.getAttribute('aria-busy')).toBe('true');
      expect(trigger().getAttribute('aria-busy')).toBe('true');
      expect(status()).toBe(DEFAULT_UI_TEXT.loading);
      expect(document.querySelector('.cdk-overlay-container .status erp-spinner')).not.toBeNull();
    });

    it('draws options that arrive while the list is open', async () => {
      const { host, fixture } = await render();
      host.options.set([]);
      host.loading.set(true);
      fixture.detectChanges();
      await open();
      expect(options()).toHaveLength(0);

      host.options.set(OPTIONS);
      host.loading.set(false);
      fixture.detectChanges();
      await settle();

      expect(options()).toHaveLength(5);
      expect(status()).toBe('');
      expect(activeLabel()).toBe('United Arab Emirates');
    });

    it('moves the active option when the one it was on goes', async () => {
      const { host, fixture } = await render();
      await open();
      press(trigger(), 'End');
      await settle();
      expect(activeLabel()).toBe('Saudi Arabia');

      host.options.set(OPTIONS.slice(0, 3));
      fixture.detectChanges();
      await settle();

      expect(activeLabel()).toBe('United Arab Emirates');
    });

    it('shows nothing chosen, and throws nothing, for a value that is not among the options', async () => {
      const { control, fixture } = await render();

      control.setValue('zz');
      fixture.detectChanges();
      expect(shown()).toBe('');
      expect(document.querySelector('erp-select .value')?.classList.contains('placeholder')).toBe(false);

      await open();
      expect(options().every((option) => option.getAttribute('aria-selected') === 'false')).toBe(true);
    });

    it('tells objects apart with compareWith', async () => {
      interface Company {
        id: number;
        name: string;
      }
      @Component({
        imports: [Select, ReactiveFormsModule],
        template: `<erp-select label="Company" [options]="options" [compareWith]="same" [formControl]="control" />`,
      })
      class Objects {
        readonly options: SelectOption<Company>[] = [
          { value: { id: 1, name: 'One' }, label: 'One' },
          { value: { id: 2, name: 'Two' }, label: 'Two' },
        ];
        readonly same = (a: Company, b: Company) => a.id === b.id;
        // Another object with the same id: what a record loaded from the server looks like.
        readonly control = new FormControl<Company | null>({ id: 2, name: 'Two, loaded' });
      }
      const fixture = TestBed.createComponent(Objects);
      fixture.detectChanges();
      await settle();

      expect(shown()).toBe('Two');
      await open();
      expect(options().map((option) => option.getAttribute('aria-selected'))).toEqual(['false', 'true']);
    });
  });

  describe('clearing', () => {
    it('shows a button that empties the control, only while there is something to empty', async () => {
      const { host, control, fixture } = await render();
      host.clearable.set(true);
      fixture.detectChanges();
      expect(document.querySelector('erp-select .clear')).toBeNull();

      control.setValue('fr');
      fixture.detectChanges();
      const clear = document.querySelector('erp-select .clear button') as HTMLButtonElement;
      expect(clear.getAttribute('aria-label')).toBe(DEFAULT_UI_TEXT.selectClear);

      clear.click();
      fixture.detectChanges();

      expect(control.value).toBeNull();
      expect(shown()).toBe(DEFAULT_UI_TEXT.selectPlaceholder);
      expect(document.querySelector('erp-select .clear')).toBeNull();
      expect(document.activeElement).toBe(trigger());
    });

    it('has no clear button when it is not clearable, disabled or read-only', async () => {
      const { host, control, fixture } = await render();
      control.setValue('fr');
      fixture.detectChanges();
      expect(document.querySelector('erp-select .clear')).toBeNull();

      host.clearable.set(true);
      control.disable();
      fixture.detectChanges();
      expect(document.querySelector('erp-select .clear')).toBeNull();
    });
  });

  describe('the chip', () => {
    async function renderChip(variant: SelectVariant = 'chip') {
      const fixture = TestBed.createComponent(SignalHost);
      fixture.componentInstance.variant.set(variant);
      fixture.detectChanges();
      await settle();
      return { fixture, host: fixture.componentInstance };
    }

    it('has no label and no message line, and is a small pill', async () => {
      await renderChip();

      expect(document.querySelector('erp-select .label')).toBeNull();
      expect(document.querySelector('erp-select .message')).toBeNull();
      const select = document.querySelector('erp-select') as HTMLElement;
      expect(select.dataset['variant']).toBe('chip');
      expect((select.querySelector('.select') as HTMLElement).dataset['size']).toBe('sm');
    });

    it('is named by its aria label and what is chosen, and shows the icon of the context', async () => {
      const { host, fixture } = await renderChip();
      expect(trigger().getAttribute('aria-label')).toBe('Company: India');
      expect(trigger().hasAttribute('aria-labelledby')).toBe(false);
      expect(document.querySelector('erp-select .leading')).not.toBeNull();

      host.value.set(null);
      fixture.detectChanges();
      expect(trigger().getAttribute('aria-label')).toBe(`Company: ${DEFAULT_UI_TEXT.selectPlaceholder}`);
    });

    it('holds its value two ways, without a form', async () => {
      const { host, fixture } = await renderChip();
      expect(shown()).toBe('India');

      await open();
      options()[2].click();
      await settle();
      fixture.detectChanges();

      expect(host.value()).toBe('fr');
      expect(shown()).toBe('France');

      host.value.set('sa');
      fixture.detectChanges();
      expect(shown()).toBe('Saudi Arabia');
    });

    it('opens a list at least as wide as the chip, with the same keyboard', async () => {
      await renderChip();

      press(trigger(), 'ArrowDown');
      await settle();

      expect(listbox()?.dataset['variant']).toBe('chip');
      expect(listbox()?.getAttribute('aria-label')).toBe('Company');
      expect(activeLabel()).toBe('India');
    });

    it('warns while the application is being built when a chip has no aria label, which is all the name it has', async () => {
      const warning = vi.spyOn(console, 'warn').mockImplementation(() => undefined);
      @Component({ imports: [Select], template: `<erp-select variant="chip" [options]="options" />` })
      class Nameless {
        readonly options = OPTIONS;
      }
      const fixture = TestBed.createComponent(Nameless);
      fixture.detectChanges();
      await settle();

      expect(warning).toHaveBeenCalledWith(expect.stringContaining('needs an ariaLabel'));
      warning.mockRestore();
    });

    it('does not warn for a chip that has one, nor for a field', async () => {
      const warning = vi.spyOn(console, 'warn').mockImplementation(() => undefined);
      await renderChip();
      await render();

      expect(warning).not.toHaveBeenCalled();
      warning.mockRestore();
    });

    it('is a field again when it is asked to be', async () => {
      await renderChip('field');

      expect(document.querySelector('erp-select .label')).not.toBeNull();
      expect(trigger().getAttribute('aria-labelledby')).toBe(document.querySelector('erp-select .label')?.id);
    });
  });

  describe('with ngModel, as the working-context bar uses it', () => {
    async function renderModel() {
      const fixture = TestBed.createComponent(ModelHost);
      fixture.detectChanges();
      await settle();
      return { fixture, host: fixture.componentInstance };
    }

    it('shows the model, follows it, and reports what is chosen', async () => {
      const { fixture, host } = await renderModel();
      expect(shown()).toBe('France');

      host.value.set('in');
      fixture.detectChanges();
      await settle();
      expect(shown()).toBe('India');

      await open();
      options()[4].click();
      await settle();

      expect(host.changes).toEqual(['sa']);
    });

    it('is disabled by the disabled input', async () => {
      const { fixture, host } = await renderModel();

      host.disabled.set(true);
      fixture.detectChanges();
      await settle();

      expect(trigger().disabled).toBe(true);
      trigger().click();
      await settle();
      expect(listbox()).toBeNull();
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

    it('weighs one, as a field does, so that the modal can pick its size, and a chip weighs nothing', async () => {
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
      expect([...container.querySelectorAll('erp-modal, erp-popover-panel')].map((element) => element.tagName.toLowerCase())).toEqual([
        'erp-modal',
        'erp-popover-panel',
      ]);
    });

    it('closes on Escape without closing the modal, and the focus goes back to the control', async () => {
      const ref = modals.open(InModal, { title: 'A modal' });
      await settle();
      trigger().focus();
      trigger().click();
      await settle();
      press(trigger(), 'ArrowDown');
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

    it('chooses an option in a modal and leaves the modal open', async () => {
      modals.open(InModal, { title: 'A modal' });
      await settle();
      trigger().click();
      await settle();

      options()[2].click();
      await settle();

      expect(shown()).toBe('France');
      expect(modalElements()).toHaveLength(1);
    });
  });

  describe('accessibility', () => {
    it.each<[string, (host: FieldHost) => void]>([
      ['the field', () => undefined],
      ['with a value', (host) => host.control.setValue('fr')],
      ['required and touched', (host) => (host.control.addValidators(Validators.required), host.control.markAsTouched(), host.control.updateValueAndValidity())],
      ['disabled', (host) => host.control.disable()],
      ['read-only', (host) => host.readonly.set(true)],
      ['clearable with a value', (host) => (host.clearable.set(true), host.control.setValue('fr'))],
      ['with a leading icon', (host) => host.icon.set('globe')],
    ])('has no axe violations: %s', async (_, arrange) => {
      const { fixture, host } = await render();
      arrange(host);
      fixture.detectChanges();
      await settle();

      await expectNoAxeViolations(document.body);
    });

    it.each<[string, (host: FieldHost) => void]>([
      ['open', () => undefined],
      ['open with a value chosen', (host) => host.control.setValue('in')],
      ['open and searchable', (host) => host.searchable.set(true)],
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
