import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { FormSection } from './form-section';

@Component({
  imports: [FormSection],
  template: `
    <erp-form-section heading="Identity" [description]="description()" [headingLevel]="level()" [columns]="columns()">
      <p class="field">Name</p>
      <p class="field">Code</p>
    </erp-form-section>
    <erp-form-section heading="Details"><p class="field">Country</p></erp-form-section>
  `,
})
class Host {
  readonly description = signal<string | undefined>(undefined);
  readonly level = signal<2 | 3 | 4 | 5 | 6>(3);
  readonly columns = signal<'auto' | 1 | 2>('auto');
}

describe('FormSection', () => {
  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const first = () => element.querySelector('erp-form-section') as HTMLElement;
    return { fixture, host: fixture.componentInstance, element, first, $: (selector: string) => first().querySelector(selector) as HTMLElement | null };
  }

  it('is a heading, over what the section holds in a form grid', () => {
    const { $, first } = render();

    expect($('.heading')?.textContent?.trim()).toBe('Identity');
    expect($('.heading')?.getAttribute('role')).toBe('heading');
    expect($('.heading')?.getAttribute('aria-level')).toBe('3');
    expect([...first().querySelectorAll('erp-form-grid .field')].map((field) => field.textContent)).toEqual(['Name', 'Code']);
  });

  it('is a named group of fields', () => {
    const { $ } = render();

    expect($('.section')?.getAttribute('role')).toBe('group');
    expect($('.section')?.getAttribute('aria-labelledby')).toBe($('.heading')?.id);
  });

  it('takes its place in the outline', () => {
    const { fixture, host, $ } = render();

    host.level.set(4);
    fixture.detectChanges();

    expect($('.heading')?.getAttribute('aria-level')).toBe('4');
  });

  it('can say a sentence under the heading', () => {
    const { fixture, host, $ } = render();
    expect($('.description')).toBeNull();

    host.description.set('How the company appears on documents.');
    fixture.detectChanges();

    expect($('.description')?.textContent).toBe('How the company appears on documents.');
  });

  it('passes the number of columns to its grid', () => {
    const { fixture, host, $ } = render();

    host.columns.set(1);
    fixture.detectChanges();

    expect($('.grid')?.getAttribute('data-columns')).toBe('1');
  });

  it('gives each section its own id', () => {
    const { element } = render();
    const ids = [...element.querySelectorAll('.heading')].map((heading) => heading.id);

    expect(new Set(ids).size).toBe(2);
  });

  it('has no accessibility violations', async () => {
    const { fixture, host, element } = render();
    host.description.set('How the company appears on documents.');
    fixture.detectChanges();

    await expectNoAxeViolations(element);
  });
});
