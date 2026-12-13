import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { ModalRef } from '../../modal/modal-ref';
import { ModalSizing } from '../../modal/modal-sizing';
import { FormField } from '../field/form-field';
import { provideValidationMessages } from '../validation/validation-messages';
import { ErpControl } from './erp-control';
import { focusFirstInvalid } from './focus-first-invalid';
import { provideLiveControls } from './live-controls';

/** The smallest control there can be: a native input in the field chrome, wired the way every control of the library is. */
@Component({
  selector: 'erp-test-control',
  imports: [FormField],
  template: `
    <erp-form-field
      [label]="label()"
      [controlId]="id"
      [required]="isRequired()"
      [hint]="hint()"
      [hintId]="hintId"
      [messages]="errorMessages()"
      [messageId]="messageId"
      [readonly]="isReadonly()"
    >
      <input
        data-erp-focus
        [id]="id"
        [value]="value() ?? ''"
        [disabled]="isDisabled()"
        [attr.aria-label]="label() ? null : ariaLabel()"
        [attr.aria-invalid]="showErrors() ? 'true' : null"
        [attr.aria-required]="isRequired() ? 'true' : null"
        [attr.aria-describedby]="describedBy()"
        (input)="onInput($event)"
        (blur)="touch()"
      />
    </erp-form-field>
  `,
})
class TestControl extends ErpControl<string> {
  protected onInput(event: Event): void {
    this.commit((event.target as HTMLInputElement).value);
  }

  describedByIds() {
    return this.describedBy();
  }
}

@Component({ imports: [TestControl], template: `<erp-test-control label="Name" [readonly]="true" />` })
class ReadonlyHost {}

@Component({
  imports: [ReactiveFormsModule, TestControl],
  template: `
    <form [formGroup]="form" (ngSubmit)="submits.update((count) => count + 1)">
      <erp-test-control #name label="Name" hint="As it appears on invoices." formControlName="name" />
      <erp-test-control #code label="Code" formControlName="code" />
      @if (late()) {
        <erp-test-control label="Late" formControlName="late" />
      }
      <button type="submit">Save</button>
    </form>
  `,
})
class FormHost {
  readonly form = new FormGroup({
    name: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.minLength(3)] }),
    code: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
    late: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
  });
  readonly late = signal(false);
  readonly submits = signal(0);
}

@Component({
  imports: [ReactiveFormsModule, TestControl],
  template: `<erp-test-control label="Standalone" [formControl]="control()" />`,
})
class ControlHost {
  readonly control = signal<FormControl<string | boolean>>(new FormControl('first', { nonNullable: true, validators: [Validators.required] }));
}

@Component({ imports: [TestControl], template: '<erp-test-control />' })
class NamelessHost {}

@Component({
  imports: [TestControl],
  template: `<erp-test-control ariaLabel="Search" [(value)]="text" [disabled]="disabled()" [required]="required()" [readonly]="readonly()" />`,
})
class PlainHost {
  readonly text = signal<string | null>('start');
  readonly disabled = signal(false);
  readonly required = signal(false);
  readonly readonly = signal(false);
}

describe('ErpControl', () => {
  /** The native input of the control called `name` or `code` (in the form host), or the only one there is. */
  const input = (element: HTMLElement, name?: 'name' | 'code') =>
    (name ? element.querySelectorAll('erp-test-control')[name === 'name' ? 0 : 1] : element).querySelector('input') as HTMLInputElement;
  const messages = (element: HTMLElement, index = 0) =>
    [...element.querySelectorAll('erp-test-control')[index].querySelectorAll('.error')].map((error) => error.textContent?.trim());

  function renderForm() {
    const fixture = TestBed.createComponent(FormHost);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    return { fixture, host: fixture.componentInstance, element, form: fixture.componentInstance.form };
  }

  function type(fixture: { detectChanges(): void }, field: HTMLInputElement, text: string) {
    field.value = text;
    field.dispatchEvent(new Event('input', { bubbles: true }));
    fixture.detectChanges();
  }

  describe('as a value accessor', () => {
    it('shows the form value, and tells the form what the person types', () => {
      const { fixture, element, form } = renderForm();
      form.controls.name.setValue('Acme');
      fixture.detectChanges();
      expect(input(element, 'name').value).toBe('Acme');

      type(fixture, input(element, 'name'), 'Acme Trading');

      expect(form.controls.name.value).toBe('Acme Trading');
      expect(form.controls.name.dirty).toBe(true);
    });

    it('works with [formControl], and follows the form when it is given another control', () => {
      const fixture = TestBed.createComponent(ControlHost);
      fixture.detectChanges();
      const element = fixture.nativeElement as HTMLElement;
      expect(input(element).value).toBe('first');

      const other = new FormControl('second', { nonNullable: true, validators: [Validators.required] });
      fixture.componentInstance.control.set(other);
      fixture.detectChanges();
      expect(input(element).value).toBe('second');

      other.setValue('');
      other.markAsTouched();
      fixture.detectChanges();
      expect(messages(element)).toEqual(['Standalone is required.']);
    });

    it('works with no form at all: the value is a model', () => {
      const fixture = TestBed.createComponent(PlainHost);
      fixture.detectChanges();
      const element = fixture.nativeElement as HTMLElement;
      expect(input(element).value).toBe('start');

      type(fixture, input(element), 'changed');

      expect(fixture.componentInstance.text()).toBe('changed');
    });

    it('is disabled by the form, and by its input', () => {
      const { fixture, element, form } = renderForm();
      form.controls.name.disable();
      fixture.detectChanges();
      expect(input(element, 'name').disabled).toBe(true);

      form.controls.name.enable();
      fixture.detectChanges();
      expect(input(element, 'name').disabled).toBe(false);

      const plain = TestBed.createComponent(PlainHost);
      plain.componentInstance.disabled.set(true);
      plain.detectChanges();
      expect((plain.nativeElement as HTMLElement).querySelector('input')?.disabled).toBe(true);
    });
  });

  describe('state as signals, in a zoneless view', () => {
    it('is required when the form says so, or the input does', () => {
      const { element } = renderForm();
      expect(element.querySelector('erp-test-control .mark')).not.toBeNull();
      expect(input(element, 'name').getAttribute('aria-required')).toBe('true');

      const plain = TestBed.createComponent(PlainHost);
      plain.detectChanges();
      const field = (plain.nativeElement as HTMLElement).querySelector('input') as HTMLInputElement;
      expect(field.hasAttribute('aria-required')).toBe(false);

      plain.componentInstance.required.set(true);
      plain.detectChanges();
      expect(field.getAttribute('aria-required')).toBe('true');
    });

    it('is required for requiredTrue as well', () => {
      const fixture = TestBed.createComponent(ControlHost);
      fixture.componentInstance.control.set(new FormControl(false, { nonNullable: true, validators: [Validators.requiredTrue] }));
      fixture.detectChanges();

      expect((fixture.nativeElement as HTMLElement).querySelector('.mark')).not.toBeNull();
    });

    it('says nothing is wrong until the person has been in the field', () => {
      const { fixture, element, form } = renderForm();
      expect(messages(element)).toEqual([]);
      expect(input(element, 'name').hasAttribute('aria-invalid')).toBe(false);

      form.controls.name.markAsTouched();
      fixture.detectChanges();

      expect(messages(element)).toEqual(['Name is required.']);
      expect(input(element, 'name').getAttribute('aria-invalid')).toBe('true');
    });

    it('shows it when the person leaves the field, and stops when it is put right', () => {
      const { fixture, element } = renderForm();
      type(fixture, input(element, 'name'), 'Ac');
      input(element, 'name').dispatchEvent(new Event('blur'));
      fixture.detectChanges();
      expect(messages(element)).toEqual(['Name must be at least 3 characters.']);

      type(fixture, input(element, 'name'), 'Acme');
      expect(messages(element)).toEqual([]);
    });

    it('shows what is wrong in every field the moment the form is submitted, though nobody touched anything', () => {
      const { fixture, element } = renderForm();
      expect(messages(element, 0)).toEqual([]);

      (element.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit', { cancelable: true }));
      fixture.detectChanges();

      expect(messages(element, 0)).toEqual(['Name is required.']);
      expect(messages(element, 1)).toEqual(['Code is required.']);
      expect(fixture.componentInstance.submits()).toBe(1);
    });

    it('hides it again when the form is reset', () => {
      const { fixture, element } = renderForm();
      (element.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit', { cancelable: true }));
      fixture.detectChanges();
      expect(messages(element, 0)).toHaveLength(1);

      (element.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('reset'));
      fixture.detectChanges();

      expect(messages(element, 0)).toEqual([]);
    });

    it('says what is wrong with a field that appears after the form was submitted', () => {
      const { fixture, element, host } = renderForm();
      (element.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit', { cancelable: true }));
      fixture.detectChanges();

      host.late.set(true);
      fixture.detectChanges();

      expect(messages(element, 2)).toEqual(['Late is required.']);
    });

    it('follows a server error, which is shown as the server wrote it', () => {
      const { fixture, element, form } = renderForm();
      form.controls.code.setValue('NWT');
      form.controls.code.setErrors({ server: 'That code is taken.' });
      form.controls.code.markAsTouched();
      fixture.detectChanges();

      expect(messages(element, 1)).toEqual(['That code is taken.']);
    });

    it('uses the words of the registry, which an application can replace', () => {
      TestBed.configureTestingModule({
        providers: [provideValidationMessages({ required: (_error, { label }) => `${label} cannot be empty.` })],
      });
      const { fixture, element, form } = renderForm();

      form.controls.name.markAsTouched();
      fixture.detectChanges();

      expect(messages(element)).toEqual(['Name cannot be empty.']);
    });
  });

  describe('ids and accessibility', () => {
    it('gives every control its own ids, and points aria-describedby at the hint, then at the messages', () => {
      const { fixture, element, form } = renderForm();
      const [name, code] = [input(element, 'name'), input(element, 'code')];
      expect(name.id).not.toBe(code.id);

      const hint = element.querySelector('.hint') as HTMLElement;
      expect(name.getAttribute('aria-describedby')).toBe(hint.id);
      expect(code.hasAttribute('aria-describedby')).toBe(false);

      form.controls.name.markAsTouched();
      fixture.detectChanges();
      const region = element.querySelector('erp-test-control .errors') as HTMLElement;
      expect(name.getAttribute('aria-describedby')).toBe(region.id);
      expect(region.getAttribute('aria-live')).toBe('polite');
    });

    it('names the native element with its label', () => {
      const { element } = renderForm();
      const label = element.querySelector('label') as HTMLLabelElement;

      expect(label.htmlFor).toBe(input(element, 'name').id);
    });

    it('warns in development about a control that nothing names', async () => {
      const warn = vi.spyOn(console, 'warn').mockImplementation(() => undefined);
      const fixture = TestBed.createComponent(ControlHost);
      fixture.componentRef.changeDetectorRef.detectChanges();
      await fixture.whenStable();
      expect(warn).not.toHaveBeenCalled();

      const nameless = TestBed.createComponent(NamelessHost);
      nameless.detectChanges();
      await nameless.whenStable();

      expect(warn).toHaveBeenCalledWith(expect.stringContaining('erp-test-control'));
      warn.mockRestore();
    });

    it('has no accessibility violations, valid or invalid', async () => {
      const { fixture, element, form } = renderForm();
      await expectNoAxeViolations(element);

      form.markAllAsTouched();
      fixture.detectChanges();
      await expectNoAxeViolations(element);
    });
  });

  describe('in a modal', () => {
    it('is read-only in a modal that shows a record, however it is set up', () => {
      TestBed.configureTestingModule({ providers: [{ provide: ModalRef, useValue: { mode: 'view' } }] });
      const { fixture, element, form } = renderForm();
      form.markAllAsTouched();
      fixture.detectChanges();

      expect(element.querySelector('.field[data-readonly]')).not.toBeNull();
      expect(element.querySelector('.error')).toBeNull();
      expect(element.querySelector('.mark')).toBeNull();
    });

    it('is live in a modal that shows a record when the part it is in says it is a place to work', () => {
      TestBed.configureTestingModule({ providers: [{ provide: ModalRef, useValue: { mode: 'view' } }, provideLiveControls()] });
      const { element } = renderForm();

      expect(element.querySelector('.field[data-readonly]')).toBeNull();
    });

    it('is still read-only there when it is set read-only itself', () => {
      TestBed.configureTestingModule({ providers: [{ provide: ModalRef, useValue: { mode: 'view' } }, provideLiveControls()] });
      const fixture = TestBed.createComponent(ReadonlyHost);
      fixture.detectChanges();

      expect((fixture.nativeElement as HTMLElement).querySelector('.field[data-readonly]')).not.toBeNull();
    });

    it('is not read-only in a modal that edits one', () => {
      TestBed.configureTestingModule({ providers: [{ provide: ModalRef, useValue: { mode: 'edit' } }] });
      const { element } = renderForm();

      expect(element.querySelector('.field[data-readonly]')).toBeNull();
    });

    it('registers its weight with the modal while it exists, and takes it away when it goes', () => {
      const sizing = new ModalSizing();
      TestBed.configureTestingModule({ providers: [{ provide: ModalSizing, useValue: sizing }] });
      const { fixture, host } = renderForm();
      expect(sizing.weight()).toBe(2);

      host.late.set(true);
      fixture.detectChanges();
      expect(sizing.weight()).toBe(3);

      host.late.set(false);
      fixture.detectChanges();
      expect(sizing.weight()).toBe(2);

      fixture.destroy();
      expect(sizing.weight()).toBe(0);
    });
  });

  describe('focus', () => {
    let root: HTMLElement;

    beforeEach(() => {
      root = document.createElement('div');
      document.body.append(root);
    });

    afterEach(() => root.remove());

    it('focuses the native element', () => {
      const fixture = TestBed.createComponent(PlainHost);
      root.append(fixture.nativeElement);
      fixture.detectChanges();
      const control = fixture.debugElement.children[0].componentInstance as TestControl;

      control.focus();

      expect(document.activeElement).toBe(root.querySelector('input'));
    });

    it('lands on the first invalid control in the order of the page, not on the first control', () => {
      const fixture = TestBed.createComponent(FormHost);
      root.append(fixture.nativeElement);
      fixture.detectChanges();
      fixture.componentInstance.form.controls.name.setValue('Acme');
      fixture.detectChanges();

      expect(focusFirstInvalid(root)).toBe(true);

      expect(document.activeElement).toBe(input(fixture.nativeElement, 'code'));
    });

    it('treats a control of another kind that says it is invalid as one of the page, in its place in the order', () => {
      const fixture = TestBed.createComponent(FormHost);
      root.append(fixture.nativeElement);
      fixture.detectChanges();
      const form = fixture.nativeElement.querySelector('form') as HTMLElement;
      // A select of another group, above the fields, that is wrong; and the first field of this group is wrong too.
      const stray = document.createElement('div');
      stray.setAttribute('role', 'combobox');
      stray.setAttribute('aria-invalid', 'true');
      stray.tabIndex = 0;
      form.prepend(stray);
      fixture.componentInstance.form.markAllAsTouched();
      fixture.detectChanges();

      focusFirstInvalid(root);
      expect(document.activeElement).toBe(stray);

      // Below the fields, it comes after them: the first field goes first.
      form.append(stray);
      focusFirstInvalid(root);
      expect(document.activeElement).toBe(input(fixture.nativeElement, 'name'));
    });

    it('does not focus a control that is read-only or disabled, however invalid', () => {
      const fixture = TestBed.createComponent(FormHost);
      root.append(fixture.nativeElement);
      fixture.componentInstance.form.controls.name.disable();
      fixture.detectChanges();

      expect(focusFirstInvalid(root)).toBe(true);

      expect(document.activeElement).toBe(input(fixture.nativeElement, 'code'));
    });

    it('falls back to anything that says it is invalid, and reports when there is nothing to focus', () => {
      root.innerHTML = '<div><button>Fine</button></div><input aria-label="Stray" aria-invalid="true" />';

      expect(focusFirstInvalid(root)).toBe(true);
      expect(document.activeElement).toBe(root.querySelector('input'));

      root.innerHTML = '<button>Fine</button>';
      expect(focusFirstInvalid(root)).toBe(false);
    });
  });
});
