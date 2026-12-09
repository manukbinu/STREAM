import { Directionality } from '@angular/cdk/bidi';
import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { FormControl, FormsModule, ReactiveFormsModule, Validators } from '@angular/forms';
import { afterEach, beforeEach } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { DEFAULT_UI_TEXT } from '../../ui-text';
import { SegmentedControl, type SegmentedOption } from './segmented-control';

type Mode = 'light' | 'dark' | 'system';

const MODES: readonly SegmentedOption<Mode>[] = [
  { value: 'light', label: 'Light', icon: 'sun' },
  { value: 'dark', label: 'Dark', icon: 'moon' },
  { value: 'system', label: 'Match my device', icon: 'monitor' },
];

@Component({
  imports: [ReactiveFormsModule, SegmentedControl],
  template: `
    <erp-segmented-control
      [label]="label()"
      [ariaLabel]="ariaLabel()"
      [showLabel]="showLabel()"
      [options]="options()"
      [iconOnly]="iconOnly()"
      [stretch]="stretch()"
      [size]="size()"
      [readonly]="readonly()"
      [hint]="hint()"
      [formControl]="control"
    />
  `,
})
class Host {
  readonly control = new FormControl<Mode | null>('dark');
  readonly label = signal<string | undefined>('Colour theme');
  readonly ariaLabel = signal<string | undefined>(undefined);
  readonly showLabel = signal(true);
  readonly options = signal<readonly SegmentedOption<Mode>[]>(MODES);
  readonly iconOnly = signal(false);
  readonly stretch = signal(false);
  readonly size = signal<'sm' | 'md' | 'lg'>('md');
  readonly readonly = signal(false);
  readonly hint = signal<string | undefined>(undefined);
}

@Component({
  imports: [FormsModule, SegmentedControl],
  template: `<erp-segmented-control label="Colour theme" [options]="modes" [ngModel]="mode()" (ngModelChange)="mode.set($event)" />`,
})
class NgModelHost {
  readonly modes = MODES;
  readonly mode = signal<Mode>('light');
}

@Component({
  imports: [SegmentedControl],
  template: `<erp-segmented-control label="Colour theme" [options]="modes" [(value)]="mode" />`,
})
class PlainHost {
  readonly modes = MODES;
  readonly mode = signal<Mode | null>('light');
}

describe('SegmentedControl', () => {
  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const radios = () => [...element.querySelectorAll<HTMLButtonElement>('[role="radio"]')];
    const checked = () => radios().map((radio) => radio.getAttribute('aria-checked'));
    const tabStops = () => radios().filter((radio) => radio.tabIndex === 0).map((radio) => radio.textContent?.trim());
    const press = (target: HTMLElement, key: string) => {
      const event = new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true });
      target.dispatchEvent(event);
      fixture.detectChanges();
      return event;
    };
    return { fixture, host: fixture.componentInstance, element, radios, checked, tabStops, press, $: (selector: string) => element.querySelector(selector) as HTMLElement | null };
  }

  describe('as a radio group', () => {
    it('is named by its label, and each option is a radio that says whether it is the chosen one', () => {
      const { element, radios, checked, $ } = render();
      const group = element.querySelector('[role="radiogroup"]') as HTMLElement;

      expect(group.getAttribute('aria-labelledby')).toBe($('label')?.id);
      expect(radios().map((radio) => radio.textContent?.trim())).toEqual(['Light', 'Dark', 'Match my device']);
      expect(checked()).toEqual(['false', 'true', 'false']);
    });

    it('has one option in the tab order: the chosen one', () => {
      const { tabStops } = render();

      expect(tabStops()).toEqual(['Dark']);
    });

    it('has the first option that can be chosen in the tab order when none is chosen', () => {
      const { fixture, host, tabStops } = render();
      host.options.set([{ value: 'light', label: 'Light', disabled: true }, ...MODES.slice(1)]);
      host.control.setValue(null);
      fixture.detectChanges();

      expect(tabStops()).toEqual(['Dark']);
    });

    it('is named by its accessible name when it has no label', () => {
      const { fixture, host, element } = render();

      host.label.set(undefined);
      host.ariaLabel.set('Colour theme');
      fixture.detectChanges();

      const group = element.querySelector('[role="radiogroup"]') as HTMLElement;
      expect(group.getAttribute('aria-label')).toBe('Colour theme');
      expect(group.hasAttribute('aria-labelledby')).toBe(false);
    });
  });

  describe('the label', () => {
    it('is shown above the control', () => {
      const { $ } = render();

      expect($('label')?.textContent?.trim()).toBe('Colour theme');
      expect($('label')?.classList.contains('hidden')).toBe(false);
    });

    it('is kept for screen readers when it is not to be shown', () => {
      const { fixture, host, $, element } = render();

      host.showLabel.set(false);
      fixture.detectChanges();

      expect($('label')?.classList.contains('hidden')).toBe(true);
      expect(element.querySelector('[role="radiogroup"]')?.getAttribute('aria-labelledby')).toBe($('label')?.id);
    });
  });

  describe('choosing', () => {
    it('is done by pressing an option, and tells the form', () => {
      const { fixture, host, radios, checked } = render();

      radios()[2].click();
      fixture.detectChanges();

      expect(host.control.value).toBe('system');
      expect(host.control.dirty).toBe(true);
      expect(checked()).toEqual(['false', 'false', 'true']);
    });

    it('shows what the form holds', () => {
      const { fixture, host, checked } = render();

      host.control.setValue('light');
      fixture.detectChanges();

      expect(checked()).toEqual(['true', 'false', 'false']);
    });

    it('does not choose an option that is disabled', () => {
      const { fixture, host, radios } = render();
      host.options.set([MODES[0], { ...MODES[1], disabled: true }, MODES[2]]);
      host.control.setValue('light');
      fixture.detectChanges();

      expect(radios()[1].disabled).toBe(true);
      radios()[1].click();

      expect(host.control.value).toBe('light');
    });

    it('is off for every option when the control is', () => {
      const { fixture, host, radios, $ } = render();

      host.control.disable();
      fixture.detectChanges();

      expect(radios().every((radio) => radio.disabled)).toBe(true);
      expect($('.track')?.hasAttribute('data-disabled')).toBe(true);
    });

    it('works with ngModel, as the settings pages use it', async () => {
      const fixture = TestBed.createComponent(NgModelHost);
      fixture.detectChanges();
      await fixture.whenStable();
      fixture.detectChanges();
      const radios = [...(fixture.nativeElement as HTMLElement).querySelectorAll<HTMLButtonElement>('[role="radio"]')];
      expect(radios.map((radio) => radio.getAttribute('aria-checked'))).toEqual(['true', 'false', 'false']);

      radios[1].click();
      fixture.detectChanges();

      expect(fixture.componentInstance.mode()).toBe('dark');
    });

    it('works with no form, as a value that can be bound both ways', () => {
      const fixture = TestBed.createComponent(PlainHost);
      fixture.detectChanges();

      ((fixture.nativeElement as HTMLElement).querySelectorAll('[role="radio"]')[2] as HTMLButtonElement).click();

      expect(fixture.componentInstance.mode()).toBe('system');
    });
  });

  describe('the keyboard', () => {
    it('moves to the next option with the right and down arrows, chooses it and puts the focus on it', () => {
      const { fixture, host, radios, press } = render();
      document.body.append(fixture.nativeElement);
      radios()[1].focus();

      const event = press(radios()[1], 'ArrowRight');

      expect(event.defaultPrevented).toBe(true);
      expect(host.control.value).toBe('system');
      expect(document.activeElement).toBe(radios()[2]);

      press(radios()[2], 'ArrowDown');
      expect(host.control.value).toBe('light');
      expect(document.activeElement).toBe(radios()[0]);
      (fixture.nativeElement as HTMLElement).remove();
    });

    it('moves back with the left and up arrows, round the end', () => {
      const { fixture, host, radios, press } = render();
      document.body.append(fixture.nativeElement);
      host.control.setValue('light');
      fixture.detectChanges();

      press(radios()[0], 'ArrowLeft');
      expect(host.control.value).toBe('system');

      press(radios()[2], 'ArrowUp');
      expect(host.control.value).toBe('dark');
      (fixture.nativeElement as HTMLElement).remove();
    });

    it('goes to the first and the last with Home and End', () => {
      const { fixture, host, radios, press } = render();
      document.body.append(fixture.nativeElement);

      press(radios()[1], 'Home');
      expect(host.control.value).toBe('light');
      press(radios()[0], 'End');
      expect(host.control.value).toBe('system');
      (fixture.nativeElement as HTMLElement).remove();
    });

    it('passes over an option that is disabled', () => {
      const { fixture, host, radios, press } = render();
      document.body.append(fixture.nativeElement);
      host.options.set([MODES[0], { ...MODES[1], disabled: true }, MODES[2]]);
      host.control.setValue('light');
      fixture.detectChanges();

      press(radios()[0], 'ArrowRight');

      expect(host.control.value).toBe('system');
      (fixture.nativeElement as HTMLElement).remove();
    });

    it('leaves other keys to the browser', () => {
      const { radios, press } = render();

      expect(press(radios()[1], 'Tab').defaultPrevented).toBe(false);
      expect(press(radios()[1], 'a').defaultPrevented).toBe(false);
    });

    describe('in a language written right to left', () => {
      beforeEach(() => TestBed.configureTestingModule({ providers: [{ provide: Directionality, useValue: { value: 'rtl', change: { subscribe: () => undefined } } }] }));

      it('swaps the horizontal arrows', () => {
        const { fixture, host, radios, press } = render();
        document.body.append(fixture.nativeElement);

        press(radios()[1], 'ArrowLeft');
        expect(host.control.value).toBe('system');

        press(radios()[2], 'ArrowRight');
        expect(host.control.value).toBe('dark');
        (fixture.nativeElement as HTMLElement).remove();
      });
    });
  });

  describe('being touched', () => {
    afterEach(() => document.body.replaceChildren());

    it('is when the focus leaves the whole control, not when it moves from one option to another', () => {
      const { fixture, host, radios } = render();
      document.body.append(fixture.nativeElement);
      const group = radios()[0].parentElement as HTMLElement;

      group.dispatchEvent(new FocusEvent('focusout', { bubbles: true, relatedTarget: radios()[1] }));
      expect(host.control.touched).toBe(false);

      group.dispatchEvent(new FocusEvent('focusout', { bubbles: true, relatedTarget: document.body }));
      expect(host.control.touched).toBe(true);
    });
  });

  describe('icons', () => {
    it('shows the icon with the words, or alone, in which case the words name it', () => {
      const { fixture, host, radios } = render();
      expect(radios()[0].querySelector('erp-icon')).not.toBeNull();
      expect(radios()[0].querySelector('.label')).not.toBeNull();

      host.iconOnly.set(true);
      fixture.detectChanges();

      expect(radios()[0].querySelector('.label')).toBeNull();
      expect(radios()[0].getAttribute('aria-label')).toBe('Light');
      expect(radios()[0].getAttribute('title')).toBe('Light');
    });

    it('keeps the words of an option that has no icon, even when the rest are icons', () => {
      const { fixture, host, radios } = render();
      host.options.set([MODES[0], { value: 'dark', label: 'Dark' }]);
      host.iconOnly.set(true);
      fixture.detectChanges();

      expect(radios()[1].querySelector('.label')?.textContent).toBe('Dark');
      expect(radios()[1].hasAttribute('aria-label')).toBe(false);
    });
  });

  describe('the layout', () => {
    it('can take the width it is given, and any of three sizes', () => {
      const { fixture, host, $ } = render();

      host.stretch.set(true);
      host.size.set('sm');
      fixture.detectChanges();

      expect($('.track')?.hasAttribute('data-stretch')).toBe(true);
      expect($('.track')?.getAttribute('data-size')).toBe('sm');
    });

    it('draws each label a second time, hidden, in the heavier weight, so that choosing an option does not change its width', () => {
      const { radios } = render();

      expect(radios().map((radio) => radio.querySelector('.label')?.getAttribute('data-label'))).toEqual(['Light', 'Dark', 'Match my device']);
    });
  });

  describe('what is wrong', () => {
    it('is said after the person has been there, and the group says it is invalid', () => {
      const { fixture, host, element, $ } = render();
      host.control.setValidators(Validators.required);
      host.control.setValue(null);
      fixture.detectChanges();
      expect($('.error')).toBeNull();
      expect($('.mark')).not.toBeNull();

      host.control.markAsTouched();
      fixture.detectChanges();

      const group = element.querySelector('[role="radiogroup"]') as HTMLElement;
      expect($('.error')?.textContent?.trim()).toBe('Colour theme is required.');
      expect(group.getAttribute('aria-invalid')).toBe('true');
      expect(group.getAttribute('aria-required')).toBe('true');
      expect(group.getAttribute('aria-describedby')).toBe($('.errors')?.id);
      expect($('.track')?.hasAttribute('data-invalid')).toBe(true);
    });
  });

  describe('read-only', () => {
    it('says which one is chosen, flat, with no options to press', () => {
      const { fixture, host, element, $ } = render();

      host.readonly.set(true);
      fixture.detectChanges();

      expect(element.querySelector('[role="radio"]')).toBeNull();
      expect($('.value')?.textContent?.trim()).toBe('Dark');
    });

    it('says there is nothing when nothing is chosen', () => {
      const { fixture, host, $ } = render();
      host.control.setValue(null);
      host.readonly.set(true);
      fixture.detectChanges();

      expect($('.value .hidden')?.textContent).toBe(DEFAULT_UI_TEXT.noValue);
    });
  });

  describe('focus', () => {
    it('goes to the option in the tab order', () => {
      const { fixture, radios } = render();
      document.body.append(fixture.nativeElement);

      fixture.debugElement.children[0].componentInstance.focus();

      expect(document.activeElement).toBe(radios()[1]);
      (fixture.nativeElement as HTMLElement).remove();
    });
  });

  it.each([
    ['with words and icons', () => undefined],
    ['with icons only', (host: Host) => (host.iconOnly.set(true), host.label.set(undefined), host.ariaLabel.set('Colour theme'))],
    ['stretched, small, with a hint', (host: Host) => (host.stretch.set(true), host.size.set('sm'), host.hint.set('Applies at once.'))],
    ['with a label that is not shown', (host: Host) => host.showLabel.set(false)],
    ['with an option disabled', (host: Host) => host.options.set([MODES[0], { ...MODES[1], disabled: true }, MODES[2]])],
    ['disabled', (host: Host) => host.control.disable()],
    ['read-only', (host: Host) => host.readonly.set(true)],
    ['with nothing chosen', (host: Host) => host.control.setValue(null)],
  ] as const)('has no accessibility violations %s', async (_name, arrange) => {
    const { fixture, host, element } = render();
    arrange(host);
    fixture.detectChanges();

    await expectNoAxeViolations(element);
  });

  it('has no accessibility violations when it is required and wrong', async () => {
    const { fixture, host, element } = render();
    host.control.setValidators(Validators.required);
    host.control.setValue(null);
    host.control.markAsTouched();
    fixture.detectChanges();

    await expectNoAxeViolations(element);
  });
});
