import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { DEFAULT_UI_TEXT } from '../../ui-text';
import { FormField } from './form-field';

@Component({
  imports: [FormField],
  template: `
    <erp-form-field
      [label]="label()"
      [labelId]="labelId()"
      [controlId]="controlId()"
      [labelHidden]="labelHidden()"
      [required]="required()"
      [hint]="hint()"
      [messages]="messages()"
      [invalid]="invalid()"
      [readonly]="readonly()"
      [reserve]="reserve()"
    >
      <input class="inner" aria-label="inner" />
      <span erpFieldAside class="aside">12 / 200</span>
    </erp-form-field>
  `,
})
class Host {
  readonly label = signal<string | undefined>('Company name');
  readonly labelId = signal<string | undefined>(undefined);
  readonly controlId = signal<string | undefined>('company-name');
  readonly labelHidden = signal(false);
  readonly required = signal(false);
  readonly hint = signal<string | undefined>(undefined);
  readonly messages = signal<readonly string[]>([]);
  readonly invalid = signal(false);
  readonly readonly = signal(false);
  readonly reserve = signal(true);
}

describe('FormField', () => {
  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const $ = <T extends HTMLElement = HTMLElement>(selector: string) => element.querySelector(selector) as T | null;
    return { fixture, host: fixture.componentInstance, element, $ };
  }

  describe('the label', () => {
    it('names the control it is for', () => {
      const { $ } = render();

      expect($<HTMLLabelElement>('label')?.htmlFor).toBe('company-name');
      expect($('label')?.textContent?.trim()).toBe('Company name');
    });

    it('can name a group instead: no control to point at, an id to be referred to by', () => {
      const { fixture, host, $ } = render();

      host.controlId.set(undefined);
      host.labelId.set('group-label');
      fixture.detectChanges();

      expect($('label')?.hasAttribute('for')).toBe(false);
      expect($('label')?.id).toBe('group-label');
    });

    it('is kept for screen readers when it is hidden', () => {
      const { fixture, host, $ } = render();

      host.labelHidden.set(true);
      fixture.detectChanges();

      expect($('label')?.classList.contains('hidden')).toBe(true);
      expect($('.field')?.hasAttribute('data-unlabelled')).toBe(true);
    });

    it('has no label element when there is no label', () => {
      const { fixture, host, $ } = render();

      host.label.set(undefined);
      fixture.detectChanges();

      expect($('label')).toBeNull();
      expect($('.field')?.hasAttribute('data-unlabelled')).toBe(true);
    });

    it('marks a required field with an asterisk screen readers skip, and says "required" for them instead', () => {
      const { fixture, host, $ } = render();
      expect($('.mark')).toBeNull();

      host.required.set(true);
      fixture.detectChanges();

      expect($('.mark')?.getAttribute('aria-hidden')).toBe('true');
      expect($('.mark')?.textContent).toBe('*');
      expect($('label .hidden')?.textContent?.trim()).toBe(DEFAULT_UI_TEXT.required);
    });
  });

  describe('the line under the control', () => {
    it('is always there, with a live region for the messages that is on the page before they are', () => {
      const { $ } = render();

      expect($('.message')).not.toBeNull();
      expect($('.errors')?.getAttribute('aria-live')).toBe('polite');
      expect($('.errors')?.children).toHaveLength(0);
    });

    it('shows the hint until there is something wrong, and then what is wrong', () => {
      const { fixture, host, $ } = render();
      host.hint.set('As it appears on invoices.');
      fixture.detectChanges();
      expect($('.hint')?.textContent).toBe('As it appears on invoices.');

      host.messages.set(['Company name is required.']);
      fixture.detectChanges();

      expect($('.hint')).toBeNull();
      expect($('.error')?.textContent?.trim()).toBe('Company name is required.');
      expect($('.field')?.hasAttribute('data-invalid')).toBe(true);

      host.messages.set([]);
      fixture.detectChanges();
      expect($('.hint')?.textContent).toBe('As it appears on invoices.');
      expect($('.field')?.hasAttribute('data-invalid')).toBe(false);
    });

    it('gives each message an icon, so that it is never colour alone', () => {
      const { fixture, host, element } = render();

      host.messages.set(['First problem.', 'Second problem.']);
      fixture.detectChanges();

      const errors = [...element.querySelectorAll('.error')];
      expect(errors).toHaveLength(2);
      expect(errors.every((error) => error.querySelector('erp-icon svg') !== null)).toBe(true);
    });

    it('can be marked invalid without saying why', () => {
      const { fixture, host, $ } = render();

      host.invalid.set(true);
      fixture.detectChanges();

      expect($('.field')?.hasAttribute('data-invalid')).toBe(true);
    });

    it('has its own ids, for the control to point aria-describedby at', () => {
      const { fixture, host, $ } = render();
      host.hint.set('A hint.');
      fixture.detectChanges();

      expect($('.hint')?.id).toMatch(/^erp-field-\d+-hint$/);
      expect($('.errors')?.id).toMatch(/^erp-field-\d+-messages$/);
    });

    it('can give the line up when there is nothing to say, and has it back as soon as there is', () => {
      const { fixture, host, $ } = render();
      expect($('.message')?.hasAttribute('data-collapsed')).toBe(false);

      host.reserve.set(false);
      fixture.detectChanges();
      expect($('.message')?.hasAttribute('data-collapsed')).toBe(true);
      expect($('.errors')?.getAttribute('aria-live')).toBe('polite');

      host.hint.set('A hint.');
      fixture.detectChanges();
      expect($('.message')?.hasAttribute('data-collapsed')).toBe(false);

      host.hint.set(undefined);
      host.messages.set(['Wrong.']);
      fixture.detectChanges();
      expect($('.message')?.hasAttribute('data-collapsed')).toBe(false);
    });

    it('takes something more at its end, such as a count', () => {
      const { $ } = render();

      expect($('.message .aside')?.textContent).toBe('12 / 200');
    });
  });

  describe('read-only', () => {
    it('is the label and the value and nothing else: no mark, no line', () => {
      const { fixture, host, $ } = render();
      host.required.set(true);
      host.hint.set('A hint.');
      host.messages.set(['Wrong.']);
      host.readonly.set(true);
      fixture.detectChanges();

      expect($('label')?.textContent?.trim()).toBe('Company name');
      expect($('label')?.hasAttribute('for')).toBe(false);
      expect($('.mark')).toBeNull();
      expect($('.message')).toBeNull();
      expect($('.inner')).not.toBeNull();
    });
  });

  it.each([
    ['plain', () => undefined],
    ['required with a hint', (host: Host) => (host.required.set(true), host.hint.set('Short and unique.'))],
    ['invalid', (host: Host) => host.messages.set(['Company name is required.', 'Use at least 3 characters.'])],
    ['with a hidden label', (host: Host) => host.labelHidden.set(true)],
    ['read-only', (host: Host) => host.readonly.set(true)],
  ] as const)('has no accessibility violations when %s', async (_name, arrange) => {
    const { fixture, host, element } = render();
    arrange(host);
    fixture.detectChanges();

    await expectNoAxeViolations(element);
  });
});
