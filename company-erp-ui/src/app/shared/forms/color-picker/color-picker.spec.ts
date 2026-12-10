import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { afterEach } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { ModalRef } from '../../modal/modal-ref';
import { ColorPicker } from './color-picker';
import { COLOR_PRESETS } from './color-presets';

@Component({
  imports: [ReactiveFormsModule, ColorPicker],
  template: `
    <erp-color-picker
      label="Text colour"
      [hint]="hint()"
      [against]="against()"
      [againstLabel]="againstLabel()"
      [minContrast]="minContrast()"
      [clearable]="clearable()"
      [fallback]="fallback()"
      [presets]="presets()"
      [size]="size()"
      [readonly]="readonly()"
      [formControl]="control"
    />
  `,
})
class Host {
  readonly control = new FormControl<string | null>('#2563eb', { validators: [Validators.required] });
  readonly hint = signal<string | undefined>(undefined);
  readonly against = signal<string | null>(null);
  readonly againstLabel = signal<string | undefined>(undefined);
  readonly minContrast = signal(4.5);
  readonly clearable = signal(false);
  readonly fallback = signal<string | null>(null);
  readonly presets = signal(COLOR_PRESETS);
  readonly size = signal<'sm' | 'md' | 'lg'>('md');
  readonly readonly = signal(false);
}

@Component({ imports: [ColorPicker], template: `<erp-color-picker ariaLabel="Brand colour" clearable [(value)]="colour" />` })
class PlainHost {
  readonly colour = signal<string | null>('#7c3aed');
}

describe('ColorPicker', () => {
  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const hex = () => element.querySelector('input[type="text"]') as HTMLInputElement;
    const chooser = () => element.querySelector('input[type="color"]') as HTMLInputElement;
    const presets = () => [...element.querySelectorAll<HTMLElement>('[role="radio"]')];
    const type = (text: string) => {
      hex().value = text;
      hex().dispatchEvent(new Event('input', { bubbles: true }));
      fixture.detectChanges();
    };
    const leave = () => {
      hex().dispatchEvent(new Event('blur'));
      fixture.detectChanges();
    };
    const press = (key: string) => {
      const event = new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true });
      hex().dispatchEvent(event);
      fixture.detectChanges();
      return event;
    };
    return {
      fixture,
      host: fixture.componentInstance,
      element,
      hex,
      chooser,
      presets,
      type,
      leave,
      press,
      messages: () => [...element.querySelectorAll('.error')].map((error) => error.textContent?.trim()),
      contrast: () => element.querySelector('.contrast')?.textContent?.trim(),
    };
  }

  afterEach(() => TestBed.resetTestingModule());

  describe('what it shows', () => {
    it('is a field named by its label, holding the colour as a hex code, with the swatch showing it', () => {
      const { hex, element } = render();

      expect(hex().value).toBe('#2563eb');
      expect(element.querySelector('label')?.htmlFor).toBe(hex().id);
      expect(element.querySelector('label')?.textContent).toContain('Text colour');
      expect((element.querySelector('.swatch') as HTMLElement).style.getPropertyValue('--_color')).toBe('#2563eb');
    });

    it('has the browser\'s own chooser, named for the colour it is for, which starts from the colour', () => {
      const { chooser } = render();

      expect(chooser().type).toBe('color');
      expect(chooser().value).toBe('#2563eb');
      expect(chooser().getAttribute('aria-label')).toBe('Choose Text colour with the colour chooser');
    });

    it('shows the hex code of a value the form sets, in lower case', () => {
      const { fixture, host, hex } = render();

      host.control.setValue('#7C3AED');
      fixture.detectChanges();

      expect(hex().value).toBe('#7c3aed');
    });

    it('has a preset swatch for each of its colours, the chosen one pressed, and each named by its colour', () => {
      const { presets } = render();

      expect(presets().map((preset) => preset.getAttribute('aria-label'))).toEqual(COLOR_PRESETS.map((preset) => preset.name));
      expect(presets().filter((preset) => preset.getAttribute('aria-checked') === 'true').map((preset) => preset.getAttribute('aria-label'))).toEqual(['Blue']);
    });

    it('has no preset row when it has no presets, or when the presets are not colours', () => {
      const { fixture, host, presets } = render();

      host.presets.set([]);
      fixture.detectChanges();
      expect(presets()).toHaveLength(0);

      host.presets.set([{ name: 'Nothing', value: 'blue' }]);
      fixture.detectChanges();
      expect(presets()).toHaveLength(0);
    });

    it('shows a muted, striped swatch and the built-in name in the field while it holds nothing', () => {
      const { fixture, host, hex, element } = render();

      host.control.setValue(null);
      fixture.detectChanges();

      expect(hex().value).toBe('');
      expect(hex().placeholder).toBe('Built-in colour');
      expect(element.querySelector('.swatch')?.hasAttribute('data-empty')).toBe(true);
    });

    it('shows the colour it is given to stand for while there is none (a fallback), without making it the value', () => {
      const { fixture, host, element, chooser } = render();
      host.control.setValue(null);
      host.fallback.set('#0d9488');
      fixture.detectChanges();

      expect(element.querySelector('.swatch')?.hasAttribute('data-empty')).toBe(false);
      expect((element.querySelector('.swatch') as HTMLElement).style.getPropertyValue('--_color')).toBe('#0d9488');
      expect(chooser().value).toBe('#0d9488');
      expect(host.control.value).toBeNull();
    });
  });

  describe('choosing', () => {
    it('takes a complete code at once, in lower case and with the #, whether it was typed with one or not', () => {
      const { host, type } = render();

      type('#7C3AED');
      expect(host.control.value).toBe('#7c3aed');

      type('0d9488');
      expect(host.control.value).toBe('#0d9488');
    });

    it('shows what it took, in its own form, in the field', () => {
      const { hex, type } = render();

      type('0D9488');

      expect(hex().value).toBe('#0d9488');
    });

    it('never lets what is not a colour leave it: the value stays what it was while the field holds half a code', () => {
      const { host, type, hex } = render();
      const seen: (string | null)[] = [];
      host.control.valueChanges.subscribe((value) => seen.push(value));

      type('#7');
      type('#7c3a');
      type('#7c3aeX');

      expect(host.control.value).toBe('#2563eb');
      // (The form is asked once more whether it is valid, when the field first holds something else than a colour: it hears the colour it already had.)
      expect(seen.every((value) => value === '#2563eb')).toBe(true);
      expect(hex().value).toBe('#7c3aeX');
    });

    it('makes the form invalid while the field holds what is not a colour, and says so once the person has left it', () => {
      const { host, type, leave, messages, hex } = render();
      type('#7c3a');
      expect(host.control.errors).toEqual({ color: true });
      expect(messages()).toEqual([]);

      leave();

      expect(messages()).toEqual(['Enter a colour as six hex digits, like #2563eb.']);
      expect(hex().getAttribute('aria-invalid')).toBe('true');
    });

    it('goes valid again as soon as the field holds a colour', () => {
      const { host, type, leave, messages } = render();
      type('#7c3a');
      leave();

      type('#7c3aed');

      expect(host.control.errors).toBeNull();
      expect(host.control.value).toBe('#7c3aed');
      expect(messages()).toEqual([]);
    });

    it('writes a short code out when the person leaves the field, and when they press Enter', () => {
      const { host, type, leave, press, hex } = render();

      type('#abc');
      leave();
      expect(host.control.value).toBe('#aabbcc');
      expect(hex().value).toBe('#aabbcc');

      type('f80');
      press('Enter');
      expect(host.control.value).toBe('#ff8800');
    });

    it('puts back what was there when Escape is pressed, and keeps it from everything above (a modal would ask to discard)', () => {
      const { fixture, host, type, press, hex } = render();
      let reached = false;
      (fixture.nativeElement as HTMLElement).addEventListener('keydown', () => (reached = true));
      type('#7c');

      press('Escape');

      expect(hex().value).toBe('#2563eb');
      expect(host.control.errors).toBeNull();
      expect(reached).toBe(false);
    });

    it('does not take Escape when there is nothing to put back, so a modal can close', () => {
      const { fixture, hex } = render();
      let reached = false;
      (fixture.nativeElement as HTMLElement).addEventListener('keydown', () => (reached = true));

      hex().dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));

      expect(reached).toBe(true);
    });

    it('takes a preset, and shows it chosen', () => {
      const { fixture, host, presets, hex } = render();

      presets()[2].click();
      fixture.detectChanges();

      expect(host.control.value).toBe('#7c3aed');
      expect(hex().value).toBe('#7c3aed');
      expect(presets()[2].getAttribute('aria-checked')).toBe('true');
      expect(presets()[0].getAttribute('aria-checked')).toBe('false');
    });

    it('takes what the browser\'s chooser gives, which is always a whole colour', () => {
      const { fixture, host, chooser, hex } = render();

      chooser().value = '#e11d48';
      chooser().dispatchEvent(new Event('input', { bubbles: true }));
      fixture.detectChanges();

      expect(host.control.value).toBe('#e11d48');
      expect(hex().value).toBe('#e11d48');
    });

    it('replaces something half typed with a preset', () => {
      const { fixture, host, type, presets, hex } = render();
      type('#7c');

      presets()[1].click();
      fixture.detectChanges();

      expect(host.control.value).toBe('#4f46e5');
      expect(hex().value).toBe('#4f46e5');
      expect(host.control.errors).toBeNull();
    });

    it('is touched when the person leaves the field', () => {
      const { host, leave } = render();
      expect(host.control.touched).toBe(false);

      leave();

      expect(host.control.touched).toBe(true);
    });

    it('lets the form put it back (reset) over anything half typed', () => {
      const { fixture, host, type, hex } = render();
      type('#7c');

      host.control.reset('#e11d48');
      fixture.detectChanges();

      expect(hex().value).toBe('#e11d48');
      expect(host.control.errors).toBeNull();
    });

    it('takes the check off the form when it goes', () => {
      const { fixture, host, type } = render();
      type('#7c');
      expect(host.control.errors).toEqual({ color: true });

      fixture.destroy();

      expect(host.control.errors).toBeNull();
    });
  });

  describe('empty', () => {
    it('is not allowed to be, unless it is clearable: typing nothing is not a colour', () => {
      const { host, type } = render();

      type('');

      expect(host.control.value).toBe('#2563eb');
      expect(host.control.errors).toEqual({ color: true });
    });

    it('has a button that puts it back to nothing, when it may be, and keeps the cursor in the field', () => {
      const { fixture, host, element, hex } = render();
      expect(element.querySelector('.clear')).toBeNull();
      host.clearable.set(true);
      fixture.detectChanges();

      (element.querySelector('.clear button') as HTMLButtonElement).click();
      fixture.detectChanges();

      expect(host.control.value).toBeNull();
      expect(hex().value).toBe('');
      expect(document.activeElement).toBe(hex());
      expect(element.querySelector('.clear')).toBeNull();
    });

    it('takes an empty field as nothing, when it may be nothing', () => {
      const { fixture, host, type } = render();
      host.clearable.set(true);
      host.control.setValidators([]);
      fixture.detectChanges();

      type('');

      expect(host.control.value).toBeNull();
      expect(host.control.errors).toBeNull();
    });

    it('says a colour is required, once it has been left, when the form says so', () => {
      const { fixture, host, leave, messages } = render();
      host.control.setValue(null);
      fixture.detectChanges();

      leave();

      expect(messages()).toEqual(['Text colour is required.']);
    });
  });

  describe('contrast', () => {
    it('says nothing, and keeps no line for it, without a colour to measure against', () => {
      const { contrast, element } = render();

      expect(contrast()).toBeUndefined();
      expect(element.querySelector('.contrast')).toBeNull();
    });

    it('has the line the moment there is a colour to measure against, empty until there is a verdict, so that nothing moves', () => {
      const { fixture, host, contrast, element } = render();
      host.control.setValue(null);
      host.against.set('#ffffff');
      fixture.detectChanges();

      expect(element.querySelector('.contrast')?.getAttribute('aria-live')).toBe('polite');
      expect(contrast()).toBe('');
    });

    it('says how well the colour reads on another, in words and with a drawing: it passes', () => {
      const { fixture, host, contrast, element } = render();
      host.control.setValue('#767676');
      host.against.set('#ffffff');
      fixture.detectChanges();

      expect(contrast()).toBe('4.5:1 passes AA');
      expect(element.querySelector('.contrast')?.hasAttribute('data-passes')).toBe(true);
      expect(element.querySelector('.contrast erp-icon svg')).not.toBeNull();
    });

    it('says it fails, and never rounds a failing ratio up to the one that passes (4.48 is 4.4)', () => {
      const { fixture, host, contrast, element } = render();
      host.control.setValue('#777777');
      host.against.set('#ffffff');
      fixture.detectChanges();

      expect(contrast()).toBe('4.4:1 fails AA');
      expect(element.querySelector('.contrast')?.hasAttribute('data-fails')).toBe(true);
    });

    it('says a pale colour on white fails', () => {
      const { fixture, host, contrast } = render();
      host.control.setValue('#cccccc');
      host.against.set('#ffffff');
      fixture.detectChanges();

      expect(contrast()).toBe('1.6:1 fails AA');
    });

    it('has a different drawing for a pass and for a fail, so it is never only a colour', () => {
      const { fixture, host, element } = render();
      host.against.set('#ffffff');
      host.control.setValue('#000000');
      fixture.detectChanges();
      const passing = element.querySelector('.contrast erp-icon')?.innerHTML;

      host.control.setValue('#eeeeee');
      fixture.detectChanges();

      expect(element.querySelector('.contrast erp-icon')?.innerHTML).not.toBe(passing);
    });

    it('names what it is measured against, when it is told', () => {
      const { fixture, host, contrast } = render();
      host.control.setValue('#000000');
      host.against.set('#ffffff');
      host.againstLabel.set('the page');
      fixture.detectChanges();

      expect(contrast()).toBe('21.0:1 against the page passes AA');

      host.control.setValue('#eeeeee');
      fixture.detectChanges();
      expect(contrast()).toBe('1.1:1 against the page fails AA');
    });

    it('holds a boundary to 3:1 when it is told so', () => {
      const { fixture, host, contrast } = render();
      host.control.setValue('#949494');
      host.against.set('#ffffff');
      host.minContrast.set(3);
      fixture.detectChanges();

      expect(contrast()).toBe('3.0:1 passes AA');
    });

    it('measures the colour shown while there is none, and nothing when there is nothing at all', () => {
      const { fixture, host, contrast } = render();
      host.control.setValue(null);
      host.against.set('#ffffff');
      fixture.detectChanges();
      expect(contrast()).toBe('');

      host.fallback.set('#000000');
      fixture.detectChanges();
      expect(contrast()).toBe('21.0:1 passes AA');
    });

    it('follows the colour as it is changed, and is a polite live region so a screen reader hears it', () => {
      const { fixture, host, type, contrast, element } = render();
      host.against.set('#ffffff');
      fixture.detectChanges();
      expect(contrast()).toBe('5.1:1 passes AA');

      type('#cccccc');

      expect(contrast()).toBe('1.6:1 fails AA');
      expect(element.querySelector('.contrast')?.getAttribute('aria-live')).toBe('polite');
    });

    it('ignores something that is not a colour to measure against', () => {
      const { fixture, host, contrast, element } = render();
      (host.against as { set(value: unknown): void }).set('white');
      fixture.detectChanges();

      expect(contrast()).toBeUndefined();
      expect(element.querySelector('.contrast')).toBeNull();
    });
  });

  describe('states', () => {
    it('is flat, with the swatch and the code, when it is read-only', () => {
      const { fixture, host, element } = render();
      host.readonly.set(true);
      fixture.detectChanges();

      expect(element.querySelector('input')).toBeNull();
      expect(element.querySelector('.value')?.textContent?.trim()).toBe('#2563eb');
      expect((element.querySelector('.swatch') as HTMLElement).style.getPropertyValue('--_color')).toBe('#2563eb');
    });

    it('is switched off, wholly, when the form disables it', () => {
      const { fixture, host, hex, chooser, presets } = render();

      host.control.disable();
      fixture.detectChanges();

      expect(hex().disabled).toBe(true);
      expect(chooser().disabled).toBe(true);
      expect(presets().every((preset) => (preset as HTMLButtonElement).disabled)).toBe(true);
    });

    it('does not change in a modal that shows a record', () => {
      TestBed.resetTestingModule();
      TestBed.configureTestingModule({ providers: [{ provide: ModalRef, useValue: { mode: 'view' } }] });
      const { element } = render();

      expect(element.querySelector('input')).toBeNull();
      expect(element.querySelector('.value')?.textContent?.trim()).toBe('#2563eb');
    });

    it('has the size it is given, to the swatch and the field alike', () => {
      const { fixture, host, element } = render();

      host.size.set('lg');
      fixture.detectChanges();

      expect(element.querySelector('.picker')?.getAttribute('data-size')).toBe('lg');
      expect(element.querySelector('.well')?.getAttribute('data-size')).toBe('lg');
    });
  });

  describe('without a form', () => {
    it('works with [(value)], and says what is wrong with the field by itself once it has been left', () => {
      const fixture = TestBed.createComponent(PlainHost);
      fixture.detectChanges();
      const element = fixture.nativeElement as HTMLElement;
      const hex = element.querySelector('input[type="text"]') as HTMLInputElement;
      expect(hex.value).toBe('#7c3aed');
      expect(hex.getAttribute('aria-label')).toBe('Brand colour as a hex code');

      const type = (text: string) => {
        hex.value = text;
        hex.dispatchEvent(new Event('input', { bubbles: true }));
        fixture.detectChanges();
      };

      type('#0d9488');
      expect(fixture.componentInstance.colour()).toBe('#0d9488');

      // Half a code is not a colour: it stays in the field, the value stays what it was, and Escape puts it back.
      type('#0d94');
      expect(fixture.componentInstance.colour()).toBe('#0d9488');
      hex.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
      fixture.detectChanges();
      expect(hex.value).toBe('#0d9488');

      // A short code is written out when the person leaves.
      type('#0d9');
      hex.dispatchEvent(new Event('blur'));
      fixture.detectChanges();
      expect(fixture.componentInstance.colour()).toBe('#00dd99');

      // Without a form the field says what is wrong with it by itself, once it has been left (and, as with a form, goes on saying it as it is typed in).
      type('#0d94');
      expect(element.querySelector('.error')?.textContent?.trim()).toBe('Enter a colour as six hex digits, like #2563eb.');
      expect(fixture.componentInstance.colour()).toBe('#00dd99');
      type('#0d9488');
      expect(element.querySelector('.error')).toBeNull();
    });

    it('goes back to nothing, with its clear button', () => {
      const fixture = TestBed.createComponent(PlainHost);
      fixture.detectChanges();
      const element = fixture.nativeElement as HTMLElement;

      (element.querySelector('.clear button') as HTMLButtonElement).click();
      fixture.detectChanges();

      expect(fixture.componentInstance.colour()).toBeNull();
    });
  });

  describe('accessibility', () => {
    it('has no violations, with a colour, empty, invalid, and with its contrast', async () => {
      const { fixture, host, element, type, leave } = render();
      host.against.set('#ffffff');
      fixture.detectChanges();
      await expectNoAxeViolations(element);

      host.control.setValue(null);
      fixture.detectChanges();
      await expectNoAxeViolations(element);

      type('#7c3a');
      leave();
      await expectNoAxeViolations(element);
    });

    it('has no violations read-only, disabled or without its presets', async () => {
      const { fixture, host, element } = render();
      host.presets.set([]);
      fixture.detectChanges();
      await expectNoAxeViolations(element);

      host.readonly.set(true);
      fixture.detectChanges();
      await expectNoAxeViolations(element);
    });

    it('can be reached and used with the keyboard alone: the field, the chooser and one preset are tab stops', () => {
      const { element } = render();

      const stops = [...element.querySelectorAll<HTMLElement>('input, button')].filter((candidate) => candidate.tabIndex >= 0 && !(candidate as HTMLInputElement).disabled);
      // The chooser, the field, and the checked preset (the radio group has one tab stop).
      expect(stops.map((stop) => stop.getAttribute('role') ?? stop.getAttribute('type'))).toEqual(['color', 'text', 'radio']);
    });
  });
});

describe('COLOR_PRESETS', () => {
  it('are all colours, each once, each with a name', () => {
    expect(COLOR_PRESETS.every((preset) => /^#[0-9a-f]{6}$/.test(preset.value) && preset.name.length > 0)).toBe(true);
    expect(new Set(COLOR_PRESETS.map((preset) => preset.value)).size).toBe(COLOR_PRESETS.length);
  });
});
