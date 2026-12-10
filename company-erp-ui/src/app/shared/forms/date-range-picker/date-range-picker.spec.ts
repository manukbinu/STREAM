import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { afterEach, beforeEach } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { ModalRef } from '../../modal/modal-ref';
import type { DateRange } from './date-range';
import { DateRangePicker } from './date-range-picker';

@Component({
  imports: [ReactiveFormsModule, DateRangePicker],
  template: `
    <erp-date-range-picker
      [label]="label()"
      [ariaLabel]="ariaLabel()"
      [hint]="hint()"
      [size]="size()"
      [today]="today()"
      [presets]="presets()"
      [readonly]="readonly()"
      [formControl]="control"
    />
  `,
})
class Host {
  readonly control = new FormControl<DateRange | null>(null, { validators: [Validators.required] });
  readonly label = signal<string | undefined>('Date range');
  readonly ariaLabel = signal<string | undefined>(undefined);
  readonly hint = signal<string | undefined>(undefined);
  readonly size = signal<'sm' | 'md' | 'lg'>('md');
  readonly today = signal<string | null>('2026-12-10');
  readonly presets = signal(true);
  readonly readonly = signal(false);
}

/** With no form: the value is bound both ways. */
@Component({ imports: [DateRangePicker], template: `<erp-date-range-picker ariaLabel="Dates" [today]="'2026-12-10'" [(value)]="range" [reserve]="false" />` })
class PlainHost {
  readonly range = signal<DateRange | null>({ from: '2026-12-01', to: '2026-12-05' });
}

describe('DateRangePicker', () => {
  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const from = () => element.querySelector('input[type="date"]') as HTMLInputElement;
    const to = () => element.querySelectorAll<HTMLInputElement>('input[type="date"]')[1];
    const type = (field: HTMLInputElement, value: string) => {
      field.value = value;
      field.dispatchEvent(new Event('input', { bubbles: true }));
      fixture.detectChanges();
    };
    /** What the browser does when the person has typed some of a day: nothing to read yet, and the field knows it is not empty. */
    const typePartOfADay = (field: HTMLInputElement) => {
      field.value = '';
      Object.defineProperty(field, 'validity', { configurable: true, value: { badInput: true } });
      field.dispatchEvent(new Event('input', { bubbles: true }));
      fixture.detectChanges();
    };
    const leave = (field: HTMLInputElement) => {
      field.dispatchEvent(new Event('blur'));
      fixture.detectChanges();
    };
    const choice = (name: string) => [...element.querySelectorAll<HTMLButtonElement>('.presets button')].find((button) => button.textContent?.trim() === name) as HTMLButtonElement;
    const messages = () => [...element.querySelectorAll('.error')].map((error) => error.textContent?.trim());
    return { fixture, host: fixture.componentInstance, element, from, to, type, typePartOfADay, leave, choice, messages, $: (selector: string) => element.querySelector(selector) as HTMLElement | null };
  }

  describe('the two fields', () => {
    it('are date fields named by the words in front of them', () => {
      const { from, to, element } = render();

      expect(from().type).toBe('date');
      expect(to().type).toBe('date');
      const labels = [...element.querySelectorAll('label.prefix')];
      expect(labels.map((label) => label.textContent?.trim())).toEqual(['From', 'To']);
      expect(labels.map((label) => (label as HTMLLabelElement).htmlFor)).toEqual([from().id, to().id]);
    });

    it('are a group named by the label of the control', () => {
      const { element, $ } = render();

      const group = $('.range') as HTMLElement;
      expect(group.getAttribute('role')).toBe('group');
      expect(group.getAttribute('aria-labelledby')).toBe(element.querySelector('label:not(.prefix)')?.id);
      expect(group.hasAttribute('aria-label')).toBe(false);
    });

    it('are a group named by what the screen says when there is no label, and by the library\'s own words when it says nothing', () => {
      const { fixture, host, $ } = render();
      host.label.set(undefined);
      host.ariaLabel.set('Dates');
      fixture.detectChanges();
      expect($('.range')?.getAttribute('aria-label')).toBe('Dates');

      host.ariaLabel.set(undefined);
      fixture.detectChanges();
      expect($('.range')?.getAttribute('aria-label')).toBe('Date range');
    });

    it('show what the form holds, and follow it when it sets the value again', () => {
      const { fixture, host, from, to } = render();

      host.control.setValue({ from: '2026-12-01', to: '2026-12-31' });
      fixture.detectChanges();
      expect([from().value, to().value]).toEqual(['2026-12-01', '2026-12-31']);

      host.control.setValue({ from: '2027-01-01', to: null });
      fixture.detectChanges();
      expect([from().value, to().value]).toEqual(['2027-01-01', '']);

      host.control.reset();
      fixture.detectChanges();
      expect([from().value, to().value]).toEqual(['', '']);
    });

    it('limit each other for the calendar: the first day is not offered after the last', () => {
      const { fixture, host, from, to } = render();
      expect(from().hasAttribute('max')).toBe(false);
      expect(to().hasAttribute('min')).toBe(false);

      host.control.setValue({ from: '2026-12-01', to: '2026-12-31' });
      fixture.detectChanges();

      expect(from().getAttribute('max')).toBe('2026-12-31');
      expect(to().getAttribute('min')).toBe('2026-12-01');
    });

    it('are muted while nothing is chosen, as a placeholder is', () => {
      const { fixture, host, from, to } = render();
      expect(from().hasAttribute('data-empty')).toBe(true);
      expect(to().hasAttribute('data-empty')).toBe(true);

      host.control.setValue({ from: '2026-12-01', to: null });
      fixture.detectChanges();

      expect(from().hasAttribute('data-empty')).toBe(false);
      expect(to().hasAttribute('data-empty')).toBe(true);
    });

    it('are the size they are asked to be', () => {
      const { fixture, host, element } = render();
      expect([...element.querySelectorAll('.well')].map((well) => well.getAttribute('data-size'))).toEqual(['md', 'md']);

      host.size.set('lg');
      fixture.detectChanges();
      expect([...element.querySelectorAll('.well')].map((well) => well.getAttribute('data-size'))).toEqual(['lg', 'lg']);
    });
  });

  describe('what it holds', () => {
    it('is a first and a last day as yyyy-MM-dd, handed to the form as the person completes them, and the form is changed', () => {
      const { host, from, to, type } = render();

      type(from(), '2026-12-01');
      expect(host.control.value).toEqual({ from: '2026-12-01', to: null });
      expect(host.control.dirty).toBe(true);

      type(to(), '2026-12-31');
      expect(host.control.value).toEqual({ from: '2026-12-01', to: '2026-12-31' });
    });

    it('keeps one end when the other is emptied, and is a range with neither when both are', () => {
      const { host, from, to, type } = render();
      type(from(), '2026-12-01');
      type(to(), '2026-12-31');

      type(from(), '');
      expect(host.control.value).toEqual({ from: null, to: '2026-12-31' });

      type(to(), '');
      expect(host.control.value).toEqual({ from: null, to: null });
    });

    it('is never a time: whatever the browser gives is a day or nothing', () => {
      const { host, from, type } = render();

      type(from(), '2026-02-30');

      expect(host.control.value).toBeNull();
    });

    it('works with no form, as a value that can be bound both ways', () => {
      const fixture = TestBed.createComponent(PlainHost);
      fixture.detectChanges();
      const [from, to] = [...(fixture.nativeElement as HTMLElement).querySelectorAll<HTMLInputElement>('input[type="date"]')];
      expect([from.value, to.value]).toEqual(['2026-12-01', '2026-12-05']);

      to.value = '2026-12-09';
      to.dispatchEvent(new Event('input', { bubbles: true }));
      fixture.detectChanges();

      expect(fixture.componentInstance.range()).toEqual({ from: '2026-12-01', to: '2026-12-09' });
    });
  });

  describe('the quick choices', () => {
    it('are Today, Last 7 days, Last 30 days and This month, and Clear, in a group of their own', () => {
      const { element, $ } = render();

      expect([...element.querySelectorAll('.presets button')].map((button) => button.textContent?.trim())).toEqual(['Today', 'Last 7 days', 'Last 30 days', 'This month', 'Clear']);
      expect($('.presets')?.getAttribute('role')).toBe('group');
      expect($('.presets')?.getAttribute('aria-label')).toBe('Quick choices');
    });

    it('set the range, counting from today, and tell the form', () => {
      const { host, choice } = render();

      choice('Today').click();
      expect(host.control.value).toEqual({ from: '2026-12-10', to: '2026-12-10' });

      choice('Last 7 days').click();
      expect(host.control.value).toEqual({ from: '2026-12-04', to: '2026-12-10' });

      choice('Last 30 days').click();
      expect(host.control.value).toEqual({ from: '2026-11-11', to: '2026-12-10' });

      choice('This month').click();
      expect(host.control.value).toEqual({ from: '2026-12-01', to: '2026-12-10' });
    });

    it('put the days into the fields', () => {
      const { fixture, from, to, choice } = render();

      choice('Last 7 days').click();
      fixture.detectChanges();

      expect([from().value, to().value]).toEqual(['2026-12-04', '2026-12-10']);
    });

    it('say which of them is on, as toggles do, and none when the range is the person\'s own', () => {
      const { fixture, from, type, choice } = render();
      const pressed = () => ['Today', 'Last 7 days', 'Last 30 days', 'This month'].filter((name) => choice(name).getAttribute('aria-pressed') === 'true');
      expect(pressed()).toEqual([]);

      choice('Today').click();
      fixture.detectChanges();
      expect(pressed()).toEqual(['Today']);

      type(from(), '2026-12-02');
      expect(pressed()).toEqual([]);
    });

    it('take the range away when the one that is on is pressed again, and so does Clear', () => {
      const { fixture, host, from, to, choice } = render();
      choice('Today').click();
      fixture.detectChanges();

      choice('Today').click();
      fixture.detectChanges();
      expect(host.control.value).toEqual({ from: null, to: null });
      expect([from().value, to().value]).toEqual(['', '']);

      choice('Last 7 days').click();
      fixture.detectChanges();
      choice('Clear').click();
      fixture.detectChanges();
      expect(host.control.value).toEqual({ from: null, to: null });
    });

    it('have a Clear that is switched off while there is nothing to clear', () => {
      const { fixture, choice, type, from } = render();
      expect(choice('Clear').getAttribute('aria-disabled') ?? String(choice('Clear').disabled)).toMatch(/true/);

      type(from(), '2026-12-02');
      fixture.detectChanges();
      expect(choice('Clear').disabled).toBe(false);
    });

    it('count from the day the screen says it is, and from the person\'s own today when it says nothing', () => {
      const { fixture, host, choice } = render();
      host.today.set('2027-03-01');
      fixture.detectChanges();

      choice('Today').click();
      expect(host.control.value).toEqual({ from: '2027-03-01', to: '2027-03-01' });

      host.today.set(null);
      fixture.detectChanges();
      host.control.reset();
      fixture.detectChanges();
      choice('Today').click();
      const day = (host.control.value as DateRange).from as string;
      expect(day).toMatch(/^\d{4}-\d{2}-\d{2}$/);
      expect((host.control.value as DateRange).to).toBe(day);
    });

    it('can be left out', () => {
      const { fixture, host, $ } = render();
      host.presets.set(false);
      fixture.detectChanges();

      expect($('.presets')).toBeNull();
    });
  });

  describe('a first day after the last', () => {
    it('is the error dateOrder, makes the form invalid, and says so under the control once the person has been there', () => {
      const { host, from, to, type, leave, messages, $ } = render();
      type(from(), '2026-12-31');
      type(to(), '2026-12-01');
      expect(host.control.errors).toEqual({ dateOrder: true });
      expect(host.control.invalid).toBe(true);
      expect(messages()).toEqual([]);

      leave(to());

      expect(messages()).toEqual(['The first day must not be after the last day.']);
      expect(from().getAttribute('aria-invalid')).toBe('true');
      expect(to().getAttribute('aria-invalid')).toBe('true');
      expect($('.error')?.closest('.message')?.querySelector('.errors')?.id).toBe(from().getAttribute('aria-describedby'));
    });

    it('goes when either day is put right', () => {
      const { host, from, to, type, leave, messages } = render();
      type(from(), '2026-12-31');
      type(to(), '2026-12-01');
      leave(to());

      type(to(), '2027-01-05');

      expect(host.control.errors).toBeNull();
      expect(messages()).toEqual([]);
      expect(from().hasAttribute('aria-invalid')).toBe(false);
    });

    it('is fine for a range of one day', () => {
      const { host, from, to, type } = render();

      type(from(), '2026-12-10');
      type(to(), '2026-12-10');

      expect(host.control.errors).toBeNull();
    });

    it('is not asked of a range that is open at one end', () => {
      const { host, from, type } = render();

      type(from(), '2026-12-31');

      expect(host.control.errors).toBeNull();
    });

    it('is said at once, with no form: nothing needs to be touched for a range that is the wrong way round', () => {
      const fixture = TestBed.createComponent(PlainHost);
      fixture.componentInstance.range.set({ from: '2026-12-31', to: '2026-12-01' });
      fixture.detectChanges();

      const element = fixture.nativeElement as HTMLElement;
      expect([...element.querySelectorAll('.error')].map((error) => error.textContent?.trim())).toEqual(['The first day must not be after the last day.']);
      expect([...element.querySelectorAll('input[type="date"]')].map((field) => field.getAttribute('aria-invalid'))).toEqual(['true', 'true']);
    });
  });

  describe('a day that cannot be read', () => {
    it('is nothing, and says so once the person has left the field', () => {
      const { host, from, typePartOfADay, leave, messages, to } = render();

      typePartOfADay(from());
      leave(from());

      expect(host.control.value).toBeNull();
      expect(host.control.errors).toMatchObject({ date: true });
      expect(messages()).toContain('Enter a valid date.');
      expect(from().getAttribute('aria-invalid')).toBe('true');
      expect(to().hasAttribute('aria-invalid')).toBe(false);
    });

    it('goes when a whole day is typed', () => {
      const { host, from, typePartOfADay, type, leave, element } = render();
      typePartOfADay(from());
      leave(from());

      Object.defineProperty(from(), 'validity', { configurable: true, value: { badInput: false } });
      type(from(), '2026-12-01');

      expect(host.control.errors).toBeNull();
      expect([...element.querySelectorAll('.error')]).toHaveLength(0);
    });

    it('goes when the form puts a value there, which is what reset is for', () => {
      const { fixture, host, from, typePartOfADay } = render();
      typePartOfADay(from());
      expect(host.control.errors).toMatchObject({ date: true });

      host.control.setValue({ from: '2026-12-01', to: null });
      fixture.detectChanges();

      expect(host.control.errors).toBeNull();
    });

    it('is the form\'s to refuse: a value the form holds that is not a day is an error too', () => {
      const { fixture, host } = render();

      host.control.setValue({ from: 'March', to: null } as unknown as DateRange);
      fixture.detectChanges();

      expect(host.control.errors).toMatchObject({ date: true });
    });

    it('is cleared by Clear, which also empties the field that was half typed', () => {
      const { fixture, host, from, typePartOfADay, choice } = render();
      typePartOfADay(from());
      expect(choice('Clear').disabled).toBe(false);

      Object.defineProperty(from(), 'validity', { configurable: true, value: { badInput: false } });
      choice('Clear').click();
      fixture.detectChanges();

      expect(host.control.errors).toEqual({ required: true });
      expect(from().value).toBe('');
    });
  });

  describe('what is said about the control', () => {
    it('is the hint, until there is something wrong, and the messages are what the fields are described by then', () => {
      const { fixture, host, $, from, leave } = render();
      host.hint.set('The days the entries are from.');
      fixture.detectChanges();
      expect($('.hint')?.textContent).toBe('The days the entries are from.');
      expect(from().getAttribute('aria-describedby')).toBe($('.hint')?.id);

      host.control.markAsTouched();
      leave(from());
      expect($('.hint')).toBeNull();
    });

    it('marks the control as required, with the word for a screen reader, when the form says so', () => {
      const { $, from } = render();

      expect($('.mark')?.getAttribute('aria-hidden')).toBe('true');
      expect(from().getAttribute('aria-required')).toBe('true');
    });
  });

  describe('disabled', () => {
    it('switches off the fields and the quick choices, and looks it', () => {
      const { fixture, host, element, from, to, choice } = render();

      host.control.disable();
      fixture.detectChanges();

      expect(from().disabled).toBe(true);
      expect(to().disabled).toBe(true);
      expect([...element.querySelectorAll('.well')].every((well) => well.hasAttribute('data-disabled'))).toBe(true);
      expect(choice('Today').disabled).toBe(true);
      expect(choice('Clear').disabled).toBe(true);
    });
  });

  describe('read-only', () => {
    it('is the range in words, flat, with no field to choose in', () => {
      const { fixture, host, element, $ } = render();
      host.control.setValue({ from: '2026-12-01', to: '2026-12-31' });
      host.readonly.set(true);
      fixture.detectChanges();

      expect(element.querySelector('input')).toBeNull();
      expect($('.well')).toBeNull();
      expect($('.presets')).toBeNull();
      expect($('.value')?.textContent?.trim()).toBe('1 Dec to 31 Dec 2026');
      expect($('.mark')).toBeNull();
      expect($('.message')).toBeNull();
    });

    it('says a single day once, and an open range with one end in words', () => {
      const { fixture, host, $ } = render();
      host.readonly.set(true);

      host.control.setValue({ from: '2026-12-10', to: '2026-12-10' });
      fixture.detectChanges();
      expect($('.value')?.textContent?.trim()).toBe('10 December 2026');

      host.control.setValue({ from: '2026-12-01', to: null });
      fixture.detectChanges();
      expect($('.value')?.textContent?.trim()).toBe('From 1 December 2026');

      host.control.setValue({ from: null, to: '2026-12-31' });
      fixture.detectChanges();
      expect($('.value')?.textContent?.trim()).toBe('Until 31 December 2026');
    });

    it('shows a dash for no range, which a screen reader hears as "not set"', () => {
      const { fixture, host, $ } = render();
      host.readonly.set(true);
      fixture.detectChanges();

      expect($('.value')?.textContent).toContain('—');
      expect($('.value .hidden')?.textContent).toBe('Not set');
    });
  });

  describe('in a modal that shows a record', () => {
    beforeEach(() => TestBed.configureTestingModule({ providers: [{ provide: ModalRef, useValue: { mode: 'view' } }] }));

    it('is read-only without being told', () => {
      const fixture = TestBed.createComponent(Host);
      fixture.componentInstance.control.setValue({ from: '2026-12-01', to: '2026-12-31' });
      fixture.detectChanges();
      const element = fixture.nativeElement as HTMLElement;

      expect(element.querySelector('input')).toBeNull();
      expect(element.querySelector('.value')?.textContent?.trim()).toBe('1 Dec to 31 Dec 2026');
    });
  });

  describe('the check it puts on the form', () => {
    it('is taken away with the control, so that the form is not held to a control that is gone', () => {
      const { fixture, host, from, to, type } = render();
      type(from(), '2026-12-31');
      type(to(), '2026-12-01');
      expect(host.control.errors).toEqual({ dateOrder: true });

      fixture.destroy();

      expect(host.control.errors).toBeNull();
    });

    it('is put once however often the view is checked', () => {
      const { fixture, host, from, to, type } = render();
      fixture.detectChanges();
      fixture.detectChanges();
      type(from(), '2026-12-31');
      type(to(), '2026-12-01');

      expect(Object.keys(host.control.errors ?? {})).toEqual(['dateOrder']);
    });
  });

  describe('focus', () => {
    let attached: HTMLElement;
    afterEach(() => attached?.remove());

    it('goes to the first day when the form asks for it, as it does for the first invalid field', () => {
      const { fixture, element, from } = render();
      attached = element;
      document.body.append(element);

      fixture.debugElement.children[0].componentInstance.focus();

      expect(document.activeElement).toBe(from());
    });
  });

  describe('accessibility', () => {
    let attached: HTMLElement;
    afterEach(() => attached?.remove());

    it.each([
      ['empty', () => undefined],
      ['with a range and a hint', (host: Host) => (host.control.setValue({ from: '2026-12-01', to: '2026-12-31' }), host.hint.set('A hint.'))],
      ['without the quick choices', (host: Host) => host.presets.set(false)],
      ['small', (host: Host) => host.size.set('sm')],
      ['large', (host: Host) => host.size.set('lg')],
      ['disabled', (host: Host) => host.control.disable()],
      ['read-only', (host: Host) => (host.control.setValue({ from: '2026-12-01', to: '2026-12-31' }), host.readonly.set(true))],
      ['with no label, named by the screen', (host: Host) => (host.label.set(undefined), host.ariaLabel.set('Dates'))],
    ] as const)('has no violations when %s', async (_name, arrange) => {
      const { fixture, host, element } = render();
      arrange(host);
      fixture.detectChanges();
      attached = element;

      await expectNoAxeViolations(element);
    });

    it('has no violations when the range is the wrong way round', async () => {
      const { fixture, element, from, to, type, leave } = render();
      type(from(), '2026-12-31');
      type(to(), '2026-12-01');
      leave(to());
      fixture.detectChanges();
      attached = element;

      await expectNoAxeViolations(element);
    });

    it('has no violations with a day that cannot be read', async () => {
      const { element, from, typePartOfADay, leave } = render();
      typePartOfADay(from());
      leave(from());
      attached = element;

      await expectNoAxeViolations(element);
    });
  });
});
