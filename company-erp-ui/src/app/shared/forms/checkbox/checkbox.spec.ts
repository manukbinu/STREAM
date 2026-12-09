import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { DEFAULT_UI_TEXT } from '../../ui-text';
import { Checkbox } from './checkbox';

@Component({
  imports: [ReactiveFormsModule, Checkbox],
  template: `
    <erp-checkbox
      [label]="label()"
      [hint]="hint()"
      [indeterminate]="indeterminate()"
      [readonly]="readonly()"
      [size]="size()"
      [formControl]="control"
      (indeterminateChange)="indeterminate.set($event)"
      >{{ projected() }}</erp-checkbox
    >
  `,
})
class Host {
  readonly control = new FormControl(false, { nonNullable: true });
  readonly label = signal<string | undefined>('Remember me on this computer');
  readonly hint = signal<string | undefined>(undefined);
  readonly projected = signal('');
  readonly indeterminate = signal(false);
  readonly readonly = signal(false);
  readonly size = signal<'sm' | 'md' | 'lg'>('md');
}

@Component({ imports: [Checkbox], template: `<erp-checkbox label="Active" [(value)]="on" />` })
class PlainHost {
  readonly on = signal<boolean | null>(true);
}

describe('Checkbox', () => {
  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const native = () => element.querySelector('input') as HTMLInputElement;
    return { fixture, host: fixture.componentInstance, element, native, $: (selector: string) => element.querySelector(selector) as HTMLElement | null };
  }

  describe('the native checkbox', () => {
    it('is a real checkbox, named by its label', () => {
      const { native, element } = render();

      expect(native().type).toBe('checkbox');
      expect(element.querySelector('label')?.textContent?.trim()).toBe('Remember me on this computer');
    });

    it('takes its label from what is put between its tags too, after the label input', () => {
      const { fixture, host, $ } = render();

      host.projected.set(' (this device)');
      fixture.detectChanges();

      expect($('.text')?.textContent?.trim()).toBe('Remember me on this computer (this device)');
    });

    it('shows what the form holds, and tells the form when it is clicked', () => {
      const { fixture, host, native } = render();
      expect(native().checked).toBe(false);

      host.control.setValue(true);
      fixture.detectChanges();
      expect(native().checked).toBe(true);

      native().click();
      fixture.detectChanges();
      expect(host.control.value).toBe(false);
      expect(host.control.dirty).toBe(true);
    });

    it('is toggled by a click on its words', () => {
      const { host, $ } = render();

      ($('.text') as HTMLElement).click();

      expect(host.control.value).toBe(true);
    });

    it('works with no form, as a boolean that can be bound both ways', () => {
      const fixture = TestBed.createComponent(PlainHost);
      fixture.detectChanges();
      const native = (fixture.nativeElement as HTMLElement).querySelector('input') as HTMLInputElement;
      expect(native.checked).toBe(true);

      native.click();
      fixture.detectChanges();

      expect(fixture.componentInstance.on()).toBe(false);
    });

    it('is touched when it loses the focus', () => {
      const { host, native } = render();

      native().dispatchEvent(new Event('blur'));

      expect(host.control.touched).toBe(true);
    });

    it('is not tied to the size of its box: the line is as tall as a control', () => {
      const { fixture, host, $ } = render();
      expect($('.choice')?.getAttribute('data-size')).toBe('md');

      host.size.set('sm');
      fixture.detectChanges();

      expect($('.choice')?.getAttribute('data-size')).toBe('sm');
    });
  });

  describe('the tick', () => {
    it('is an icon that stands for a check, or for a dash when it is neither on nor off', () => {
      const { fixture, host, $ } = render();
      const checkDrawing = $('.mark svg')?.innerHTML;

      host.indeterminate.set(true);
      fixture.detectChanges();

      expect($('.mark svg')?.innerHTML).not.toBe(checkDrawing);
      expect(($('input') as HTMLInputElement).indeterminate).toBe(true);
    });

    it('is cleared by the person`s click, and the page is told', () => {
      const { fixture, host, native } = render();
      host.indeterminate.set(true);
      fixture.detectChanges();

      native().click();
      fixture.detectChanges();

      expect(host.indeterminate()).toBe(false);
      expect(native().indeterminate).toBe(false);
      expect(host.control.value).toBe(true);
    });
  });

  describe('what is wrong', () => {
    it('is said when it has to be on and is not, once the person has been there', () => {
      const { fixture, host, native, $ } = render();
      host.control.setValidators(Validators.requiredTrue);
      host.control.updateValueAndValidity();
      fixture.detectChanges();
      expect($('.error')).toBeNull();
      expect($('.required')?.getAttribute('aria-hidden')).toBe('true');
      expect($('.hidden')?.textContent?.trim()).toBe(DEFAULT_UI_TEXT.required);
      expect(native().getAttribute('aria-required')).toBe('true');

      native().dispatchEvent(new Event('blur'));
      fixture.detectChanges();

      expect($('.error')?.textContent?.trim()).toBe('Remember me on this computer is required.');
      expect(native().getAttribute('aria-invalid')).toBe('true');
      expect(native().getAttribute('aria-describedby')).toBe($('.errors')?.id);
    });

    it('has a hint under it', () => {
      const { fixture, host, $, native } = render();

      host.hint.set('Not on a shared computer.');
      fixture.detectChanges();

      expect($('.hint')?.textContent).toBe('Not on a shared computer.');
      expect(native().getAttribute('aria-describedby')).toBe($('.hint')?.id);
    });
  });

  describe('the line under it', () => {
    it('is not kept when there is nothing it could say: a checkbox with no rule and no hint', () => {
      const { $ } = render();

      expect($('.message')?.hasAttribute('data-collapsed')).toBe(true);
    });

    it('is kept when there is a hint, or a rule that could be broken, so that a message moves nothing', () => {
      const { fixture, host, $ } = render();

      host.hint.set('A hint.');
      fixture.detectChanges();
      expect($('.message')?.hasAttribute('data-collapsed')).toBe(false);

      host.hint.set(undefined);
      host.control.setValidators(Validators.requiredTrue);
      host.control.updateValueAndValidity();
      fixture.detectChanges();
      expect($('.message')?.hasAttribute('data-collapsed')).toBe(false);
    });
  });

  describe('disabled and read-only', () => {
    it('does not toggle when it is disabled', () => {
      const { fixture, host, native, $ } = render();
      host.control.disable();
      fixture.detectChanges();

      native().click();

      expect(native().disabled).toBe(true);
      expect(host.control.value).toBe(false);
      expect($('.choice')?.hasAttribute('data-disabled')).toBe(true);
    });

    it('shows what it holds and cannot be changed, without being disabled', () => {
      const { fixture, host, native, $ } = render();
      host.control.setValue(true);
      host.readonly.set(true);
      fixture.detectChanges();

      native().click();
      fixture.detectChanges();

      expect(native().disabled).toBe(false);
      expect(native().getAttribute('aria-readonly')).toBe('true');
      expect(native().checked).toBe(true);
      expect(host.control.value).toBe(true);
      expect($('.choice')?.hasAttribute('data-readonly')).toBe(true);
    });

    it('does not point at a hint it does not show when it is read-only', () => {
      const { fixture, host, native } = render();
      host.hint.set('Not on a shared computer.');
      host.readonly.set(true);
      fixture.detectChanges();

      expect(native().hasAttribute('aria-describedby')).toBe(false);
    });
  });

  it.each([
    ['unchecked', () => undefined],
    ['checked, with a hint', (host: Host) => (host.control.setValue(true), host.hint.set('A hint.'))],
    ['indeterminate', (host: Host) => host.indeterminate.set(true)],
    ['disabled', (host: Host) => host.control.disable()],
    ['read-only', (host: Host) => host.readonly.set(true)],
  ] as const)('has no accessibility violations when %s', async (_name, arrange) => {
    const { fixture, host, element } = render();
    arrange(host);
    fixture.detectChanges();

    await expectNoAxeViolations(element);
  });

  it('has no accessibility violations when it is required and wrong', async () => {
    const { fixture, host, native, element } = render();
    host.control.setValidators(Validators.requiredTrue);
    host.control.updateValueAndValidity();
    native().dispatchEvent(new Event('blur'));
    fixture.detectChanges();

    await expectNoAxeViolations(element);
  });
});
