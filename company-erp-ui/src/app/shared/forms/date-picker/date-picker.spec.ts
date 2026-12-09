import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { afterEach, beforeEach } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { ModalRef } from '../../modal/modal-ref';
import { DEFAULT_UI_TEXT } from '../../ui-text';
import { DatePicker } from './date-picker';

@Component({
  imports: [ReactiveFormsModule, DatePicker],
  template: `
    <erp-date-picker
      label="Start date"
      [hint]="hint()"
      [min]="min()"
      [max]="max()"
      [size]="size()"
      [readonly]="readonly()"
      [formControl]="control"
    />
  `,
})
class Host {
  readonly control = new FormControl<string | null>(null, { validators: [Validators.required] });
  readonly hint = signal<string | undefined>(undefined);
  readonly min = signal<string | null>(null);
  readonly max = signal<string | null>(null);
  readonly size = signal<'sm' | 'md' | 'lg'>('md');
  readonly readonly = signal(false);
}

/** Two pickers of one form: the end cannot come before the start. */
@Component({
  imports: [ReactiveFormsModule, DatePicker],
  template: `
    <erp-date-picker label="Start" [formControl]="form.controls.start" />
    <erp-date-picker label="End" [min]="start()" [formControl]="form.controls.end" />
  `,
})
class Pair {
  readonly form = new FormGroup({ start: new FormControl<string | null>('2026-03-01'), end: new FormControl<string | null>('2026-03-31') });
  readonly start = signal<string | null>('2026-03-01');
}

@Component({ imports: [DatePicker], template: `<erp-date-picker ariaLabel="From" [(value)]="date" />` })
class PlainHost {
  readonly date = signal<string | null>('2026-05-05');
}

describe('DatePicker', () => {
  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const native = () => element.querySelector('input') as HTMLInputElement;
    /** What the browser does when a person completes the date in the field: the value is `yyyy-MM-dd`, or empty. */
    const type = (value: string) => {
      native().value = value;
      native().dispatchEvent(new Event('input', { bubbles: true }));
      fixture.detectChanges();
    };
    /** What it does when the person has typed some of a date: nothing to read yet, and the browser knows the field is not empty. */
    const typePartOfADate = () => {
      native().value = '';
      Object.defineProperty(native(), 'validity', { configurable: true, value: { badInput: true } });
      native().dispatchEvent(new Event('input', { bubbles: true }));
      fixture.detectChanges();
    };
    const leave = () => {
      native().dispatchEvent(new Event('blur'));
      fixture.detectChanges();
    };
    return { fixture, host: fixture.componentInstance, element, native, type, typePartOfADate, leave, $: (selector: string) => element.querySelector(selector) as HTMLElement | null };
  }

  const messages = (element: HTMLElement) => [...element.querySelectorAll('.error')].map((error) => error.textContent?.trim());

  describe('the native field', () => {
    it('is a date input named by its label, holding what the form holds', () => {
      const { fixture, host, native, element } = render();
      host.control.setValue('2026-03-05');
      fixture.detectChanges();

      expect(native().type).toBe('date');
      expect(native().value).toBe('2026-03-05');
      expect(element.querySelector('label')?.htmlFor).toBe(native().id);
    });

    it('passes the limits on, so that the calendar greys out what cannot be chosen', () => {
      const { fixture, host, native } = render();
      expect(native().hasAttribute('min')).toBe(false);

      host.min.set('2026-01-01');
      host.max.set('2026-12-31');
      fixture.detectChanges();

      expect(native().getAttribute('min')).toBe('2026-01-01');
      expect(native().getAttribute('max')).toBe('2026-12-31');
    });

    it('takes a limit that is not a date for no limit', () => {
      const { fixture, host, native } = render();

      host.min.set('soon');
      fixture.detectChanges();

      expect(native().hasAttribute('min')).toBe(false);
    });

    it('is of the size it is asked to be', () => {
      const { fixture, host, $ } = render();
      expect($('.well')?.getAttribute('data-size')).toBe('md');

      host.size.set('lg');
      fixture.detectChanges();

      expect($('.well')?.getAttribute('data-size')).toBe('lg');
    });

    it('is muted while nothing is chosen, as a placeholder is', () => {
      const { fixture, host, native } = render();
      expect(native().hasAttribute('data-empty')).toBe(true);

      host.control.setValue('2026-03-05');
      fixture.detectChanges();

      expect(native().hasAttribute('data-empty')).toBe(false);
    });

    it('follows the form when the form sets the value again', () => {
      const { fixture, host, native } = render();
      host.control.setValue('2026-03-05');
      fixture.detectChanges();

      host.control.setValue('2026-12-31');
      fixture.detectChanges();
      expect(native().value).toBe('2026-12-31');

      host.control.reset();
      fixture.detectChanges();
      expect(native().value).toBe('');
    });
  });

  describe('what it holds', () => {
    it('is the date as yyyy-MM-dd, handed to the form as the person completes it, and the form is changed', () => {
      const { host, type } = render();

      type('2026-03-05');

      expect(host.control.value).toBe('2026-03-05');
      expect(host.control.dirty).toBe(true);
    });

    it('is null when the person empties the field', () => {
      const { host, type } = render();
      type('2026-03-05');

      type('');

      expect(host.control.value).toBeNull();
    });

    it('is never a time: whatever the browser gives is a date or nothing', () => {
      const { host, type } = render();

      type('2026-02-30');

      expect(host.control.value).toBeNull();
    });

    it('works with no form, as a value that can be bound both ways', () => {
      const fixture = TestBed.createComponent(PlainHost);
      fixture.detectChanges();
      const native = (fixture.nativeElement as HTMLElement).querySelector('input') as HTMLInputElement;
      expect(native.value).toBe('2026-05-05');

      native.value = '2026-06-06';
      native.dispatchEvent(new Event('input', { bubbles: true }));
      fixture.detectChanges();

      expect(fixture.componentInstance.date()).toBe('2026-06-06');
    });
  });

  describe('a date that cannot be read', () => {
    it('is nothing, and says so once the person has left the field, instead of saying that the date is missing', () => {
      const { host, typePartOfADate, leave, $, element, native } = render();

      typePartOfADate();
      leave();

      expect(host.control.value).toBeNull();
      expect(host.control.errors).toMatchObject({ date: true });
      expect(messages(element)).toEqual(['Enter a valid date.']);
      expect($('.well')?.hasAttribute('data-invalid')).toBe(true);
      expect(native().getAttribute('aria-invalid')).toBe('true');
    });

    it('notices it on leaving the field even when nothing was reported while typing', () => {
      const { host, native, leave, fixture } = render();
      Object.defineProperty(native(), 'validity', { configurable: true, value: { badInput: true } });

      leave();
      fixture.detectChanges();

      expect(host.control.errors).toMatchObject({ date: true });
    });

    it('goes when a whole date is typed', () => {
      const { host, typePartOfADate, type, leave, element } = render();
      typePartOfADate();
      leave();

      Object.defineProperty(element.querySelector('input'), 'validity', { configurable: true, value: { badInput: false } });
      type('2026-03-05');

      expect(host.control.errors).toBeNull();
      expect(messages(element)).toEqual([]);
    });

    it('goes when the form puts a value there, which is what reset is for', () => {
      const { host, typePartOfADate, fixture, element } = render();
      typePartOfADate();
      expect(host.control.errors).toMatchObject({ date: true });

      host.control.setValue('2026-03-05');
      fixture.detectChanges();

      expect(host.control.errors).toBeNull();
      expect(messages(element)).toEqual([]);
    });

    it('is the form\'s to refuse: a value the form holds that is not a date is an error too', () => {
      const { host, fixture } = render();

      host.control.setValue('March');
      fixture.detectChanges();

      expect(host.control.errors).toMatchObject({ date: true });
    });
  });

  describe('a date outside its limits', () => {
    it('is the error dateRange, and the message names both limits as people write dates', () => {
      const { fixture, host, type, leave, element } = render();
      host.min.set('2026-01-01');
      host.max.set('2026-12-31');
      fixture.detectChanges();

      type('2027-02-01');
      leave();

      expect(host.control.errors).toMatchObject({ dateRange: { min: '2026-01-01', max: '2026-12-31', actual: '2027-02-01' } });
      expect(host.control.invalid).toBe(true);
      expect(messages(element)).toEqual(['Choose a date from 1 Jan 2026 to 31 Dec 2026.']);
    });

    it('is fine on the day of either limit', () => {
      const { fixture, host, type } = render();
      host.min.set('2026-01-01');
      host.max.set('2026-12-31');
      fixture.detectChanges();

      type('2026-01-01');
      expect(host.control.errors).toBeNull();
      type('2026-12-31');
      expect(host.control.errors).toBeNull();
    });

    it('says what is wanted with one limit only', () => {
      const { fixture, host, type, leave, element } = render();
      host.min.set('2026-06-01');
      fixture.detectChanges();
      type('2026-05-31');
      leave();
      expect(messages(element)).toEqual(['Choose a date on or after 1 Jun 2026.']);

      host.min.set(null);
      host.max.set('2026-03-01');
      fixture.detectChanges();
      type('2026-05-31');
      expect(messages(element)).toEqual(['Choose a date on or before 1 Mar 2026.']);
    });

    it('is looked at again when a limit moves, with no change to the date', () => {
      const { fixture, host, type } = render();
      type('2026-03-05');
      expect(host.control.valid).toBe(true);

      host.min.set('2026-06-01');
      fixture.detectChanges();
      expect(host.control.errors).toMatchObject({ dateRange: { min: '2026-06-01' } });

      host.min.set('2026-01-01');
      fixture.detectChanges();
      expect(host.control.valid).toBe(true);
    });

    it('is not asked of nothing: an empty date is the form\'s to require', () => {
      const { fixture, host } = render();
      host.min.set('2026-01-01');
      fixture.detectChanges();

      expect(host.control.errors).toEqual({ required: true });
    });

    it('lets one date follow another: the end cannot come before the start', () => {
      const fixture = TestBed.createComponent(Pair);
      fixture.detectChanges();
      const pair = fixture.componentInstance;
      expect(pair.form.controls.end.valid).toBe(true);

      pair.start.set('2026-04-01');
      fixture.detectChanges();

      expect(pair.form.controls.end.errors).toMatchObject({ dateRange: { min: '2026-04-01' } });
      expect(pair.form.valid).toBe(false);
    });

    it('keeps the form invalid, so that Save is refused', () => {
      const { fixture, host, type } = render();
      host.max.set('2026-12-31');
      fixture.detectChanges();

      type('2027-01-01');

      expect(host.control.invalid).toBe(true);
    });
  });

  describe('the check it puts on the form', () => {
    it('is taken away with the control, so that the form is not held to a date picker that is gone', () => {
      const { fixture, host, type } = render();
      host.max.set('2026-12-31');
      fixture.detectChanges();
      type('2027-01-01');
      expect(host.control.errors).toMatchObject({ dateRange: expect.anything() });

      fixture.destroy();

      expect(host.control.errors).toBeNull();
    });

    it('is put once however often the view is checked', () => {
      const { fixture, host, type } = render();
      fixture.detectChanges();
      fixture.detectChanges();
      host.max.set('2026-12-31');
      fixture.detectChanges();

      type('2027-01-01');

      expect(Object.keys(host.control.errors ?? {})).toEqual(['dateRange']);
    });
  });

  describe('what is said about the field', () => {
    it('is the hint, until there is something wrong', () => {
      const { fixture, host, $, native, leave } = render();
      host.hint.set('The first day of the year.');
      fixture.detectChanges();
      expect($('.hint')?.textContent).toBe('The first day of the year.');
      expect(native().getAttribute('aria-describedby')).toBe($('.hint')?.id);

      leave();

      expect($('.hint')).toBeNull();
      expect($('.error')?.textContent?.trim()).toBe('Start date is required.');
      expect(native().getAttribute('aria-describedby')).toBe($('.errors')?.id);
    });

    it('is not said while the person is still working on the field', () => {
      const { type, $ } = render();

      type('2026-03-05');
      type('');

      expect($('.error')).toBeNull();
    });

    it('marks the field as required with a mark that is not read out, and the word that is', () => {
      const { $, native } = render();

      expect($('.mark')?.getAttribute('aria-hidden')).toBe('true');
      expect($('label .hidden')?.textContent?.trim()).toBe(DEFAULT_UI_TEXT.required);
      expect(native().getAttribute('aria-required')).toBe('true');
    });
  });

  describe('disabled', () => {
    it('is disabled by the form, and looks it', () => {
      const { fixture, host, native, $ } = render();

      host.control.disable();
      fixture.detectChanges();

      expect(native().disabled).toBe(true);
      expect($('.well')?.hasAttribute('data-disabled')).toBe(true);
    });
  });

  describe('read-only', () => {
    it('is the label and the date in full, flat, with no field to choose in', () => {
      const { fixture, host, element, $ } = render();
      host.control.setValue('2026-01-01');
      host.readonly.set(true);
      fixture.detectChanges();

      expect(element.querySelector('input')).toBeNull();
      expect($('.well')).toBeNull();
      expect($('.value')?.textContent?.trim()).toBe('1 January 2026');
      expect($('.mark')).toBeNull();
      expect($('.message')).toBeNull();
    });

    it('shows a dash for no date, which a screen reader hears as "not set"', () => {
      const { fixture, host, $ } = render();
      host.readonly.set(true);
      fixture.detectChanges();

      expect($('.value')?.textContent).toContain('—');
      expect($('.value .hidden')?.textContent).toBe(DEFAULT_UI_TEXT.noValue);
    });

    it('can still be focused by script, for a page that moves focus to the field', () => {
      const { fixture, host, $ } = render();
      host.readonly.set(true);
      fixture.detectChanges();
      document.body.append(fixture.nativeElement);

      fixture.debugElement.children[0].componentInstance.focus();

      expect(document.activeElement).toBe($('.value'));
      (fixture.nativeElement as HTMLElement).remove();
    });
  });

  describe('in a modal that shows a record', () => {
    beforeEach(() => TestBed.configureTestingModule({ providers: [{ provide: ModalRef, useValue: { mode: 'view' } }] }));

    it('is read-only without being told, and in full', () => {
      const fixture = TestBed.createComponent(Host);
      fixture.componentInstance.control.setValue('2026-12-31');
      fixture.detectChanges();
      const element = fixture.nativeElement as HTMLElement;

      expect(element.querySelector('input')).toBeNull();
      expect(element.querySelector('.value')?.textContent?.trim()).toBe('31 December 2026');
      expect(element.querySelector('.message')).toBeNull();
    });
  });

  describe('focus', () => {
    let attached: HTMLElement;
    afterEach(() => attached?.remove());

    it('goes to the field when the form asks for it, as it does for the first invalid one', () => {
      const { fixture, element, native } = render();
      attached = element;
      document.body.append(element);

      fixture.debugElement.children[0].componentInstance.focus();

      expect(document.activeElement).toBe(native());
    });
  });

  describe('accessibility', () => {
    let attached: HTMLElement;
    afterEach(() => attached?.remove());

    it.each([
      ['empty', () => undefined],
      ['with a date and a hint', (host: Host) => (host.control.setValue('2026-03-05'), host.hint.set('A hint.'))],
      ['with limits', (host: Host) => (host.control.setValue('2026-03-05'), host.min.set('2026-01-01'), host.max.set('2026-12-31'))],
      ['small', (host: Host) => host.size.set('sm')],
      ['large', (host: Host) => host.size.set('lg')],
      ['disabled', (host: Host) => host.control.disable()],
      ['read-only', (host: Host) => (host.control.setValue('2026-03-05'), host.readonly.set(true))],
    ] as const)('has no violations when %s', async (_name, arrange) => {
      const { fixture, host, element } = render();
      arrange(host);
      fixture.detectChanges();
      attached = element;

      await expectNoAxeViolations(element);
    });

    it('has no violations when invalid', async () => {
      const { fixture, host, element, type, leave } = render();
      host.max.set('2026-12-31');
      host.hint.set('A hint.');
      fixture.detectChanges();
      type('2027-01-01');
      leave();
      attached = element;

      await expectNoAxeViolations(element);
    });
  });
});
