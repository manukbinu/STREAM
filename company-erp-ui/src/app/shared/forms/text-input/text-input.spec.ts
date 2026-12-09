import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { afterEach, beforeEach } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { ModalRef } from '../../modal/modal-ref';
import type { IconName } from '../../components/icon/icons';
import { DEFAULT_UI_TEXT } from '../../ui-text';
import { TextInput, type TextInputMode, type TextInputType } from './text-input';

@Component({
  imports: [ReactiveFormsModule, TextInput],
  template: `
    <erp-text-input
      label="Company name"
      [hint]="hint()"
      [type]="type()"
      [size]="size()"
      [placeholder]="placeholder()"
      [autocomplete]="autocomplete()"
      [inputmode]="inputmode()"
      [maxlength]="maxlength() ?? null"
      [icon]="icon()"
      [readonly]="readonly()"
      [formControl]="control"
    />
  `,
})
class Host {
  readonly control = new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.minLength(3)] });
  readonly hint = signal<string | undefined>(undefined);
  readonly type = signal<TextInputType>('text');
  readonly size = signal<'sm' | 'md' | 'lg'>('md');
  readonly placeholder = signal<string | undefined>(undefined);
  readonly autocomplete = signal<string | undefined>(undefined);
  readonly inputmode = signal<TextInputMode | undefined>(undefined);
  readonly maxlength = signal<number | undefined>(undefined);
  readonly icon = signal<IconName | undefined>(undefined);
  readonly readonly = signal(false);
}

@Component({
  imports: [TextInput],
  template: `<erp-text-input ariaLabel="Search" type="search" icon="search" [(value)]="text" (valueChange)="changes.update((n) => n + 1)" />`,
})
class PlainHost {
  readonly text = signal<string | null>('abc');
  readonly changes = signal(0);
}

describe('TextInput', () => {
  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const native = () => element.querySelector('input') as HTMLInputElement;
    const type = (text: string) => {
      native().value = text;
      native().dispatchEvent(new Event('input', { bubbles: true }));
      fixture.detectChanges();
    };
    const leave = () => {
      native().dispatchEvent(new Event('blur'));
      fixture.detectChanges();
    };
    return { fixture, host: fixture.componentInstance, element, native, type, leave, $: (selector: string) => element.querySelector(selector) as HTMLElement | null };
  }

  describe('the native field', () => {
    it('is a text input named by its label, with the form control behind it', () => {
      const { host, fixture, native, element } = render();
      host.control.setValue('Acme');
      fixture.detectChanges();

      expect(native().type).toBe('text');
      expect(native().value).toBe('Acme');
      expect(element.querySelector('label')?.htmlFor).toBe(native().id);
    });

    it('passes on what the page says about it: placeholder, autocomplete, inputmode and the limit', () => {
      const { fixture, host, native } = render();

      host.placeholder.set('Northwind Trading');
      host.autocomplete.set('organization');
      host.inputmode.set('search');
      host.maxlength.set(40);
      fixture.detectChanges();

      expect(native().placeholder).toBe('Northwind Trading');
      expect(native().getAttribute('autocomplete')).toBe('organization');
      expect(native().getAttribute('inputmode')).toBe('search');
      expect(native().getAttribute('maxlength')).toBe('40');
    });

    it.each(['text', 'email', 'search', 'tel', 'url'] as const)('can be of type %s', (kind) => {
      const { fixture, host, native } = render();

      host.type.set(kind);
      fixture.detectChanges();

      expect(native().type).toBe(kind);
    });

    it('keeps a keyboard from capitalising, and a spell checker from underlining, what is not prose', () => {
      const { fixture, host, native } = render();
      expect(native().hasAttribute('autocapitalize')).toBe(false);
      expect(native().hasAttribute('spellcheck')).toBe(false);

      host.type.set('email');
      fixture.detectChanges();
      expect([native().getAttribute('autocapitalize'), native().getAttribute('spellcheck')]).toEqual(['off', 'false']);

      host.type.set('text');
      host.autocomplete.set('username');
      fixture.detectChanges();
      expect([native().getAttribute('autocapitalize'), native().getAttribute('spellcheck')]).toEqual(['off', 'false']);
    });

    it('shows an icon at the start of the well, as decoration', () => {
      const { fixture, host, $ } = render();
      expect($('.icon')).toBeNull();

      host.icon.set('search');
      fixture.detectChanges();

      expect($('.well .icon')?.getAttribute('aria-hidden')).toBe('true');
    });

    it('is of the size it is asked to be', () => {
      const { fixture, host, $ } = render();
      expect($('.well')?.getAttribute('data-size')).toBe('md');

      host.size.set('sm');
      fixture.detectChanges();

      expect($('.well')?.getAttribute('data-size')).toBe('sm');
    });
  });

  describe('typing', () => {
    it('tells the form, which marks the field changed', () => {
      const { host, type } = render();

      type('Acme Trading');

      expect(host.control.value).toBe('Acme Trading');
      expect(host.control.dirty).toBe(true);
    });

    it('waits for a composition to end: a person writing Japanese is not interrupted', () => {
      const { host, native, fixture } = render();

      native().dispatchEvent(new Event('compositionstart'));
      native().value = 'に';
      native().dispatchEvent(new Event('input', { bubbles: true }));
      fixture.detectChanges();
      expect(host.control.value).toBe('');

      native().value = '日本';
      native().dispatchEvent(new Event('compositionend'));
      fixture.detectChanges();
      expect(host.control.value).toBe('日本');
    });

    it('works with no form, as a value that can be bound both ways', () => {
      const fixture = TestBed.createComponent(PlainHost);
      fixture.detectChanges();
      const native = (fixture.nativeElement as HTMLElement).querySelector('input') as HTMLInputElement;
      expect(native.value).toBe('abc');

      native.value = 'abcd';
      native.dispatchEvent(new Event('input', { bubbles: true }));
      fixture.detectChanges();

      expect(fixture.componentInstance.text()).toBe('abcd');
      expect(fixture.componentInstance.changes()).toBe(1);
    });
  });

  describe('what is wrong', () => {
    it('is said once the person has left the field, and the field says it is invalid', () => {
      const { $, native, leave } = render();
      expect($('.error')).toBeNull();

      leave();

      expect($('.error')?.textContent?.trim()).toBe('Company name is required.');
      expect($('.well')?.hasAttribute('data-invalid')).toBe(true);
      expect(native().getAttribute('aria-invalid')).toBe('true');
      expect(native().getAttribute('aria-describedby')).toBe($('.errors')?.id);
      expect(native().getAttribute('aria-required')).toBe('true');
    });

    it('goes when it is put right', () => {
      const { $, type, leave, native } = render();
      type('ab');
      leave();
      expect($('.error')?.textContent?.trim()).toBe('Company name must be at least 3 characters.');

      type('abc');

      expect($('.error')).toBeNull();
      expect(native().hasAttribute('aria-invalid')).toBe(false);
    });

    it('is not shown while the person is still typing in a field they have not left', () => {
      const { $, type } = render();

      type('a');

      expect($('.error')).toBeNull();
    });

    it('shows the hint until then, and points aria-describedby at it', () => {
      const { fixture, host, $, native, leave } = render();
      host.hint.set('As it appears on invoices.');
      fixture.detectChanges();
      expect($('.hint')?.textContent).toBe('As it appears on invoices.');
      expect(native().getAttribute('aria-describedby')).toBe($('.hint')?.id);

      leave();

      expect($('.hint')).toBeNull();
    });

    it('marks the required field with a mark that is not read out, and the word that is', () => {
      const { $ } = render();

      expect($('.mark')?.getAttribute('aria-hidden')).toBe('true');
      expect($('label .hidden')?.textContent?.trim()).toBe(DEFAULT_UI_TEXT.required);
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
    it('is the label and the value, flat, with no field to type in', () => {
      const { fixture, host, element, $ } = render();
      host.control.setValue('Northwind Trading');
      host.readonly.set(true);
      fixture.detectChanges();

      expect(element.querySelector('input')).toBeNull();
      expect($('.well')).toBeNull();
      expect($('.value')?.textContent?.trim()).toBe('Northwind Trading');
      expect($('.mark')).toBeNull();
      expect($('.message')).toBeNull();
    });

    it('shows a dash for nothing, which a screen reader hears as "not set"', () => {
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

    it('is read-only without being told, and says nothing is wrong', () => {
      const { element, $ } = render();

      expect(element.querySelector('input')).toBeNull();
      expect($('.field[data-readonly]')).not.toBeNull();
      expect($('.message')).toBeNull();
    });
  });

  describe('accessibility', () => {
    let fixtureElement: HTMLElement;
    afterEach(() => fixtureElement?.remove());

    it.each([
      ['empty', () => undefined],
      ['filled, with a hint and an icon', (host: Host) => (host.control.setValue('Acme'), host.hint.set('A hint.'), host.icon.set('search'))],
      ['with a placeholder', (host: Host) => host.placeholder.set('Northwind')],
      ['small', (host: Host) => host.size.set('sm')],
      ['large', (host: Host) => host.size.set('lg')],
      ['disabled', (host: Host) => host.control.disable()],
      ['read-only', (host: Host) => host.readonly.set(true)],
    ] as const)('has no violations when %s', async (_name, arrange) => {
      const { fixture, host, element } = render();
      arrange(host);
      fixture.detectChanges();
      fixtureElement = element;

      await expectNoAxeViolations(element);
    });

    it('has no violations when invalid', async () => {
      const { fixture, host, element, leave } = render();
      host.hint.set('A hint.');
      leave();
      fixture.detectChanges();

      await expectNoAxeViolations(element);
    });
  });
});
