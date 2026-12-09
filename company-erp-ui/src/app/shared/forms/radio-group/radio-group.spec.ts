import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { FormControl, FormsModule, ReactiveFormsModule, Validators } from '@angular/forms';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { DEFAULT_UI_TEXT } from '../../ui-text';
import { RadioGroup, type RadioGroupVariant, type RadioOption } from './radio-group';

const CHANNELS: readonly RadioOption<string>[] = [
  { value: 'email', label: 'Email', description: 'A summary every morning.' },
  { value: 'push', label: 'Push', description: 'As things happen.' },
  { value: 'none', label: 'Nothing' },
];

const COLOURS: readonly RadioOption<string>[] = [
  { value: '#2563eb', label: 'Blue', color: '#2563eb' },
  { value: '#0d9488', label: 'Teal', color: '#0d9488' },
  { value: '#7c3aed', label: 'Violet', color: 'rebeccapurple' },
];

@Component({
  imports: [ReactiveFormsModule, RadioGroup],
  template: `
    <erp-radio-group
      [label]="label()"
      [variant]="variant()"
      [options]="options()"
      [showLabel]="showLabel()"
      [readonly]="readonly()"
      [hint]="hint()"
      [formControl]="control"
    />
  `,
})
class Host {
  readonly control = new FormControl<string | null>('push');
  readonly label = signal<string | undefined>('Notify me by');
  readonly variant = signal<RadioGroupVariant>('list');
  readonly options = signal<readonly RadioOption<string>[]>(CHANNELS);
  readonly showLabel = signal(true);
  readonly readonly = signal(false);
  readonly hint = signal<string | undefined>(undefined);
}

@Component({
  imports: [FormsModule, RadioGroup],
  template: `<erp-radio-group variant="swatch" label="Brand colour" [options]="colours" [ngModel]="colour()" (ngModelChange)="colour.set($event)" />`,
})
class NgModelHost {
  readonly colours = COLOURS;
  readonly colour = signal('#2563eb');
}

describe('RadioGroup', () => {
  function render(variant: RadioGroupVariant = 'list', options: readonly RadioOption<string>[] = CHANNELS, value: string | null = 'push') {
    const fixture = TestBed.createComponent(Host);
    fixture.componentInstance.variant.set(variant);
    fixture.componentInstance.options.set(options);
    fixture.componentInstance.control.setValue(value);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const natives = () => [...element.querySelectorAll<HTMLInputElement>('input[type="radio"]')];
    const swatches = () => [...element.querySelectorAll<HTMLButtonElement>('button[role="radio"]')];
    const press = (target: HTMLElement, key: string) => {
      const event = new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true });
      target.dispatchEvent(event);
      fixture.detectChanges();
      return event;
    };
    return { fixture, host: fixture.componentInstance, element, natives, swatches, press, $: (selector: string) => element.querySelector(selector) as HTMLElement | null };
  }

  describe('the list', () => {
    it('is a group named by its label, of native radios that share a name, with the chosen one checked', () => {
      const { element, natives, $ } = render();
      const group = element.querySelector('[role="radiogroup"]') as HTMLElement;

      expect(group.getAttribute('aria-labelledby')).toBe($('label')?.id);
      expect(natives()).toHaveLength(3);
      expect(new Set(natives().map((radio) => radio.name)).size).toBe(1);
      expect(natives().map((radio) => radio.checked)).toEqual([false, true, false]);
    });

    it('shows each option`s label, and its description which the radio is described by', () => {
      const { natives, element } = render();
      const descriptions = [...element.querySelectorAll('.description')];

      expect(descriptions.map((description) => description.textContent)).toEqual(['A summary every morning.', 'As things happen.']);
      expect(natives()[0].getAttribute('aria-describedby')).toBe(descriptions[0].id);
      expect(natives()[2].hasAttribute('aria-describedby')).toBe(false);
    });

    it('is chosen from by clicking a radio or its words, and tells the form', () => {
      const { fixture, host, natives, element } = render();

      natives()[0].click();
      fixture.detectChanges();
      expect(host.control.value).toBe('email');

      (element.querySelectorAll('.name')[2] as HTMLElement).click();
      fixture.detectChanges();
      expect(host.control.value).toBe('none');
      expect(host.control.dirty).toBe(true);
    });

    it('shows what the form holds', () => {
      const { fixture, host, natives } = render();

      host.control.setValue('email');
      fixture.detectChanges();

      expect(natives().map((radio) => radio.checked)).toEqual([true, false, false]);
    });

    it('cannot choose an option that is disabled', () => {
      const { fixture, host, natives } = render('list', [CHANNELS[0], { ...CHANNELS[1], disabled: true }, CHANNELS[2]], 'email');

      expect(natives()[1].disabled).toBe(true);
      natives()[1].click();
      fixture.detectChanges();

      expect(host.control.value).toBe('email');
    });

    it('is off when the control is', () => {
      const { fixture, host, natives } = render();

      host.control.disable();
      fixture.detectChanges();

      expect(natives().every((radio) => radio.disabled)).toBe(true);
    });

    it('has the chosen radio, or else the first, for focus() to find', () => {
      const { fixture, natives } = render('list', CHANNELS, null);
      document.body.append(fixture.nativeElement);

      fixture.debugElement.children[0].componentInstance.focus();

      expect(document.activeElement).toBe(natives()[0]);
      (fixture.nativeElement as HTMLElement).remove();
    });
  });

  describe('the swatches', () => {
    it('are radios, each named by its label (never by its colour), with the chosen one marked', () => {
      const { swatches, element } = render('swatch', COLOURS, '#0d9488');

      expect(element.querySelector('[role="radiogroup"]')?.getAttribute('data-variant')).toBe('swatch');
      expect(swatches().map((swatch) => swatch.getAttribute('aria-label'))).toEqual(['Blue', 'Teal', 'Violet']);
      expect(swatches().map((swatch) => swatch.getAttribute('aria-checked'))).toEqual(['false', 'true', 'false']);
    });

    it('paint themselves from the colour of the option, given as a custom property', () => {
      const { element } = render('swatch', COLOURS);
      const colours = [...element.querySelectorAll<HTMLElement>('.swatch')].map((swatch) => swatch.style.getPropertyValue('--erp-swatch-color'));

      expect(colours).toEqual(['#2563eb', '#0d9488', 'rebeccapurple']);
    });

    it('take only a colour: anything else is data that must not reach the page', () => {
      const evil: readonly RadioOption<string>[] = [
        { value: 'a', label: 'A', color: 'url(https://example.com/pixel.png)' },
        { value: 'b', label: 'B', color: 'red; background: url(x)' },
        { value: 'c', label: 'C' },
      ];
      const { element } = render('swatch', evil, 'a');

      const colours = [...element.querySelectorAll<HTMLElement>('.swatch')].map((swatch) => swatch.style.getPropertyValue('--erp-swatch-color'));
      expect(colours).toEqual(['', '', '']);
    });

    it('show a ring and a tick on the chosen one, and a tick on that one only', () => {
      const { swatches } = render('swatch', COLOURS, '#7c3aed');

      expect(swatches().map((swatch) => swatch.querySelector('.tick') !== null)).toEqual([false, false, true]);
    });

    it('have one in the tab order, and are chosen by pressing, and by the arrows, round the ends', () => {
      const { fixture, host, swatches, press } = render('swatch', COLOURS, '#2563eb');
      document.body.append(fixture.nativeElement);
      expect(swatches().filter((swatch) => swatch.tabIndex === 0)).toEqual([swatches()[0]]);

      swatches()[2].click();
      fixture.detectChanges();
      expect(host.control.value).toBe('#7c3aed');

      press(swatches()[2], 'ArrowRight');
      expect(host.control.value).toBe('#2563eb');
      expect(document.activeElement).toBe(swatches()[0]);

      press(swatches()[0], 'ArrowUp');
      expect(host.control.value).toBe('#7c3aed');
      press(swatches()[2], 'Home');
      expect(host.control.value).toBe('#2563eb');
      (fixture.nativeElement as HTMLElement).remove();
    });

    it('work with ngModel, as the theme page uses it', async () => {
      const fixture = TestBed.createComponent(NgModelHost);
      fixture.detectChanges();
      await fixture.whenStable();
      fixture.detectChanges();
      const swatches = [...(fixture.nativeElement as HTMLElement).querySelectorAll<HTMLButtonElement>('[role="radio"]')];
      expect(swatches.map((swatch) => swatch.getAttribute('aria-checked'))).toEqual(['true', 'false', 'false']);

      swatches[1].click();
      fixture.detectChanges();

      expect(fixture.componentInstance.colour()).toBe('#0d9488');
    });

    it('skip one that is disabled', () => {
      const { fixture, host, swatches, press } = render('swatch', [COLOURS[0], { ...COLOURS[1], disabled: true }, COLOURS[2]], '#2563eb');
      document.body.append(fixture.nativeElement);

      press(swatches()[0], 'ArrowRight');

      expect(host.control.value).toBe('#7c3aed');
      (fixture.nativeElement as HTMLElement).remove();
    });
  });

  describe('the label', () => {
    it('is shown, or kept for screen readers only', () => {
      const { fixture, host, $ } = render();
      expect($('label')?.classList.contains('hidden')).toBe(false);

      host.showLabel.set(false);
      fixture.detectChanges();

      expect($('label')?.classList.contains('hidden')).toBe(true);
    });
  });

  describe('what is wrong', () => {
    it('is said once the person has been there', () => {
      const { fixture, host, element, $ } = render('list', CHANNELS, null);
      host.control.setValidators(Validators.required);
      host.control.updateValueAndValidity();
      fixture.detectChanges();
      expect($('.error')).toBeNull();

      host.control.markAsTouched();
      fixture.detectChanges();

      expect($('.error')?.textContent?.trim()).toBe('Notify me by is required.');
      expect(element.querySelector('[role="radiogroup"]')?.getAttribute('aria-invalid')).toBe('true');
    });
  });

  describe('read-only', () => {
    it('shows the chosen option as flat text, for either variant', () => {
      const { fixture, host, element, $ } = render();
      host.readonly.set(true);
      fixture.detectChanges();
      expect(element.querySelector('input')).toBeNull();
      expect($('.value')?.textContent?.trim()).toBe('Push');

      host.variant.set('swatch');
      host.options.set(COLOURS);
      host.control.setValue('#0d9488');
      fixture.detectChanges();
      expect(element.querySelector('button')).toBeNull();
      expect($('.value')?.textContent?.trim()).toBe('Teal');
    });

    it('says there is nothing when nothing is chosen', () => {
      const { fixture, host, $ } = render('list', CHANNELS, null);

      host.readonly.set(true);
      fixture.detectChanges();

      expect($('.value .hidden')?.textContent).toBe(DEFAULT_UI_TEXT.noValue);
    });
  });

  it.each([
    ['list', 'list', CHANNELS, 'push', () => undefined],
    ['list with nothing chosen and a hint', 'list', CHANNELS, null, (host: Host) => host.hint.set('You can change it later.')],
    ['list with an option disabled', 'list', [CHANNELS[0], { ...CHANNELS[1], disabled: true }, CHANNELS[2]], 'email', () => undefined],
    ['list, disabled', 'list', CHANNELS, 'push', (host: Host) => host.control.disable()],
    ['list, read-only', 'list', CHANNELS, 'push', (host: Host) => host.readonly.set(true)],
    ['swatches', 'swatch', COLOURS, '#2563eb', () => undefined],
    ['swatches with nothing chosen', 'swatch', COLOURS, null, () => undefined],
    ['swatches, disabled', 'swatch', COLOURS, '#2563eb', (host: Host) => host.control.disable()],
  ] as const)('has no accessibility violations: %s', async (_name, variant, options, value, arrange) => {
    const { fixture, host, element } = render(variant, options, value);
    arrange(host);
    fixture.detectChanges();

    await expectNoAxeViolations(element);
  });
});
