import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { DEFAULT_UI_TEXT } from '../../ui-text';
import { PasswordInput } from './password-input';

@Component({
  imports: [ReactiveFormsModule, PasswordInput],
  template: `
    <erp-password-input label="Password" [autocomplete]="autocomplete()" [hint]="hint()" [readonly]="readonly()" [formControl]="control" />
  `,
})
class Host {
  readonly control = new FormControl('', { nonNullable: true, validators: [Validators.required] });
  readonly autocomplete = signal<string | undefined>(undefined);
  readonly hint = signal<string | undefined>(undefined);
  readonly readonly = signal(false);
}

describe('PasswordInput', () => {
  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const native = () => element.querySelector('input') as HTMLInputElement;
    const toggle = () => element.querySelector('.toggle button') as HTMLButtonElement;
    const type = (text: string) => {
      native().value = text;
      native().dispatchEvent(new Event('input', { bubbles: true }));
      fixture.detectChanges();
    };
    return { fixture, host: fixture.componentInstance, element, native, toggle, type };
  }

  it('hides what is typed, and fills a password manager in as one that is already known', () => {
    const { native } = render();

    expect(native().type).toBe('password');
    expect(native().getAttribute('autocomplete')).toBe('current-password');
    expect(native().getAttribute('autocapitalize')).toBe('off');
    expect(native().getAttribute('spellcheck')).toBe('false');
  });

  it('is told when the person is choosing a new one', () => {
    const { fixture, host, native } = render();

    host.autocomplete.set('new-password');
    fixture.detectChanges();

    expect(native().getAttribute('autocomplete')).toBe('new-password');
  });

  it('puts what is typed in the form', () => {
    const { host, type } = render();

    type('correct horse battery staple');

    expect(host.control.value).toBe('correct horse battery staple');
  });

  describe('the button that shows it', () => {
    it('is named for what it does, and its name changes with it', () => {
      const { fixture, toggle } = render();
      expect(toggle().getAttribute('aria-label')).toBe(DEFAULT_UI_TEXT.showPassword);
      expect(toggle().hasAttribute('aria-pressed')).toBe(false);

      toggle().click();
      fixture.detectChanges();

      expect(toggle().getAttribute('aria-label')).toBe(DEFAULT_UI_TEXT.hidePassword);
    });

    it('shows the password and hides it again, without losing what was typed', () => {
      const { fixture, native, toggle, type } = render();
      type('hunter2');

      toggle().click();
      fixture.detectChanges();
      expect(native().type).toBe('text');
      expect(native().value).toBe('hunter2');

      toggle().click();
      fixture.detectChanges();
      expect(native().type).toBe('password');
      expect(native().value).toBe('hunter2');
    });

    it('draws the eye the person would press, and the crossed-out one when it is shown', () => {
      const { fixture, element, toggle } = render();
      const drawing = () => element.querySelector('.toggle svg')?.innerHTML;
      const hiddenState = drawing();

      toggle().click();
      fixture.detectChanges();

      expect(drawing()).not.toBe(hiddenState);
    });

    it('does not take the cursor out of the field when it is pressed with the mouse', () => {
      const { element } = render();
      const press = new MouseEvent('mousedown', { bubbles: true, cancelable: true });

      element.querySelector('.toggle button')?.dispatchEvent(press);

      expect(press.defaultPrevented).toBe(true);
    });

    it('is off when the field is', () => {
      const { fixture, host, toggle } = render();

      host.control.disable();
      fixture.detectChanges();

      expect(toggle().disabled).toBe(true);
    });
  });

  it('never writes the password into the page: it is a property of the field, not an attribute or text', () => {
    const { element, type } = render();

    type('s3cret-value');

    expect(element.innerHTML).not.toContain('s3cret-value');
    expect(element.textContent).not.toContain('s3cret-value');
  });

  it('says what is wrong with it like any field', () => {
    const { fixture, native, element } = render();

    native().dispatchEvent(new Event('blur'));
    fixture.detectChanges();

    expect(element.querySelector('.error')?.textContent?.trim()).toBe('Password is required.');
    expect(native().getAttribute('aria-invalid')).toBe('true');
  });

  describe('read-only', () => {
    it('says that there is a password and nothing about it', () => {
      const { fixture, host, element } = render();
      host.control.setValue('hunter2');
      host.readonly.set(true);
      fixture.detectChanges();

      expect(element.querySelector('input')).toBeNull();
      expect(element.querySelector('.toggle')).toBeNull();
      expect(element.querySelector('.value')?.textContent?.trim()).toBe('•'.repeat(8));
      expect(element.textContent).not.toContain('hunter2');
    });

    it('is a dash when there is none', () => {
      const { fixture, host, element } = render();
      host.readonly.set(true);
      fixture.detectChanges();

      expect(element.querySelector('.value')?.textContent).toContain('—');
    });
  });

  it.each([
    ['empty', () => undefined],
    ['with a value and a hint', (host: Host) => (host.control.setValue('hunter2'), host.hint.set('Choose a long one.'))],
    ['disabled', (host: Host) => host.control.disable()],
    ['read-only', (host: Host) => host.readonly.set(true)],
  ] as const)('has no accessibility violations when %s', async (_name, arrange) => {
    const { fixture, host, element } = render();
    arrange(host);
    fixture.detectChanges();

    await expectNoAxeViolations(element);
  });

  it('has no accessibility violations when invalid, or when the password is shown', async () => {
    const { fixture, native, element, toggle } = render();
    native().dispatchEvent(new Event('blur'));
    toggle().click();
    fixture.detectChanges();

    await expectNoAxeViolations(element);
  });
});
