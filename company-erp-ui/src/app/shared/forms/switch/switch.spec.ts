import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { Switch } from './switch';

@Component({
  imports: [ReactiveFormsModule, Switch],
  template: `<erp-switch label="Status" onText="Active" offText="Inactive" [readonly]="readonly()" [formControl]="control" />`,
})
class Host {
  readonly control = new FormControl(true, { nonNullable: true });
  readonly readonly = signal(false);
}

describe('Switch', () => {
  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const native = () => element.querySelector('input') as HTMLInputElement;
    const state = () => element.querySelector('.state')?.textContent?.trim();
    return { fixture, host: fixture.componentInstance, element, native, state };
  }

  it('is a switch named by its label, whichever way it stands', () => {
    const { fixture, native } = render();
    expect(native().getAttribute('role')).toBe('switch');
    expect(native().getAttribute('aria-label')).toBe('Status');

    native().click();
    fixture.detectChanges();

    expect(native().getAttribute('aria-label')).toBe('Status');
  });

  it('shows what the form holds, says it in words, and tells the form when it is pressed', () => {
    const { fixture, host, native, state } = render();
    expect(native().checked).toBe(true);
    expect(state()).toBe('Active');

    native().click();
    fixture.detectChanges();

    expect(host.control.value).toBe(false);
    expect(host.control.dirty).toBe(true);
    expect(state()).toBe('Inactive');
  });

  it('follows a value the form sets', () => {
    const { fixture, host, native, state } = render();

    host.control.setValue(false);
    fixture.detectChanges();

    expect(native().checked).toBe(false);
    expect(state()).toBe('Inactive');
  });

  it('cannot be changed while read-only, without being disabled', () => {
    const { fixture, host, native } = render();
    host.readonly.set(true);
    fixture.detectChanges();

    native().click();
    fixture.detectChanges();

    expect(host.control.value).toBe(true);
    expect(native().checked).toBe(true);
    expect(native().disabled).toBe(false);
    expect(native().getAttribute('aria-readonly')).toBe('true');
  });

  it('is disabled with its form control', () => {
    const { fixture, host, native } = render();

    host.control.disable();
    fixture.detectChanges();

    expect(native().disabled).toBe(true);
  });

  it('has no accessibility violations', async () => {
    const { element } = render();

    await expectNoAxeViolations(element);
  });
});
