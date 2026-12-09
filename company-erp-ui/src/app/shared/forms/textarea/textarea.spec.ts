import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { ModalSizing } from '../../modal/modal-sizing';
import { DEFAULT_UI_TEXT } from '../../ui-text';
import { Textarea } from './textarea';

@Component({
  imports: [ReactiveFormsModule, Textarea],
  template: `
    <erp-textarea
      label="Notes"
      [rows]="rows()"
      [maxlength]="maxlength()"
      [counter]="counter()"
      [placeholder]="placeholder()"
      [hint]="hint()"
      [readonly]="readonly()"
      [formControl]="control"
    />
  `,
})
class Host {
  readonly control = new FormControl('', { nonNullable: true, validators: [Validators.required] });
  readonly rows = signal<number | string>(3);
  readonly maxlength = signal<number | null>(null);
  readonly counter = signal(false);
  readonly placeholder = signal<string | undefined>(undefined);
  readonly hint = signal<string | undefined>(undefined);
  readonly readonly = signal(false);
}

describe('Textarea', () => {
  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const native = () => element.querySelector('textarea') as HTMLTextAreaElement;
    const type = (text: string) => {
      native().value = text;
      native().dispatchEvent(new Event('input', { bubbles: true }));
      fixture.detectChanges();
    };
    return { fixture, host: fixture.componentInstance, element, native, type, $: (selector: string) => element.querySelector(selector) as HTMLElement | null };
  }

  it('is a native text area named by its label, as tall as its rows, with the form control behind it', () => {
    const { fixture, host, native, element } = render();
    host.control.setValue('Line one\nLine two');
    host.rows.set(5);
    fixture.detectChanges();

    expect(native().rows).toBe(5);
    expect(native().value).toBe('Line one\nLine two');
    expect(element.querySelector('label')?.htmlFor).toBe(native().id);
  });

  it('takes `rows` written as an attribute, and has three when it is told nothing sensible', () => {
    const { fixture, host, native } = render();
    expect(native().rows).toBe(3);

    host.rows.set('6');
    fixture.detectChanges();
    expect(native().rows).toBe(6);

    host.rows.set('many');
    fixture.detectChanges();
    expect(native().rows).toBe(3);
  });

  it('tells the form what is typed, and takes a new line on Enter without any of it being intercepted', () => {
    const { host, type, native } = render();

    type('One\nTwo');
    const enter = new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true });
    native().dispatchEvent(enter);

    expect(host.control.value).toBe('One\nTwo');
    expect(enter.defaultPrevented).toBe(false);
  });

  it('says what is wrong once the person has left it, like any field', () => {
    const { fixture, native, $ } = render();

    native().dispatchEvent(new Event('blur'));
    fixture.detectChanges();

    expect($('.error')?.textContent?.trim()).toBe('Notes is required.');
    expect(native().getAttribute('aria-invalid')).toBe('true');
    expect($('.well')?.hasAttribute('data-invalid')).toBe(true);
  });

  it('passes on the limit and the placeholder', () => {
    const { fixture, host, native } = render();

    host.maxlength.set(200);
    host.placeholder.set('Anything worth knowing');
    fixture.detectChanges();

    expect(native().getAttribute('maxlength')).toBe('200');
    expect(native().placeholder).toBe('Anything worth knowing');
  });

  describe('the counter', () => {
    it('is not there unless it is asked for, and needs a limit', () => {
      const { fixture, host, $ } = render();
      host.maxlength.set(200);
      fixture.detectChanges();
      expect($('.counter')).toBeNull();

      host.maxlength.set(null);
      host.counter.set(true);
      fixture.detectChanges();
      expect($('.counter')).toBeNull();
    });

    it('shows how much is used, which a screen reader hears in words when it reads the field', () => {
      const { fixture, host, type, native, $ } = render();
      host.maxlength.set(200);
      host.counter.set(true);
      fixture.detectChanges();

      type('Twelve chars');

      expect($('.counter [aria-hidden="true"]')?.textContent).toBe('12 / 200');
      expect($('.counter .hidden')?.textContent).toBe(`12 of 200 ${DEFAULT_UI_TEXT.characters}`);
      expect(native().getAttribute('aria-describedby')).toContain($('.counter')?.id ?? 'missing');
      expect($('.counter')?.hasAttribute('aria-live')).toBe(false);
    });

    it('sits in the line under the field, at its end, and does not push the hint out', () => {
      const { fixture, host, $ } = render();
      host.maxlength.set(200);
      host.counter.set(true);
      host.hint.set('Anything worth knowing.');
      fixture.detectChanges();

      expect($('.message .counter')).not.toBeNull();
      expect($('.hint')?.textContent).toBe('Anything worth knowing.');
    });
  });

  it('weighs 2 in a modal, because it is a tall control, and takes it away when it goes', () => {
    const sizing = new ModalSizing();
    TestBed.configureTestingModule({ providers: [{ provide: ModalSizing, useValue: sizing }] });
    const { fixture } = render();
    expect(sizing.weight()).toBe(2);

    fixture.destroy();
    expect(sizing.weight()).toBe(0);
  });

  it('keeps its line breaks when it is read-only, and wraps', () => {
    const { fixture, host, element, $ } = render();
    host.control.setValue('Line one\nLine two');
    host.readonly.set(true);
    fixture.detectChanges();

    expect(element.querySelector('textarea')).toBeNull();
    expect($('.value')?.hasAttribute('data-multiline')).toBe(true);
    expect($('.value')?.textContent).toBe('Line one\nLine two');
  });

  it.each([
    ['empty', () => undefined],
    ['filled, with a counter and a hint', (host: Host) => (host.control.setValue('Some text'), host.maxlength.set(100), host.counter.set(true), host.hint.set('A hint.'))],
    ['disabled', (host: Host) => host.control.disable()],
    ['read-only', (host: Host) => (host.control.setValue('Some text'), host.readonly.set(true))],
  ] as const)('has no accessibility violations when %s', async (_name, arrange) => {
    const { fixture, host, element } = render();
    arrange(host);
    fixture.detectChanges();

    await expectNoAxeViolations(element);
  });

  it('has no accessibility violations when invalid', async () => {
    const { fixture, native, element } = render();
    native().dispatchEvent(new Event('blur'));
    fixture.detectChanges();

    await expectNoAxeViolations(element);
  });
});
