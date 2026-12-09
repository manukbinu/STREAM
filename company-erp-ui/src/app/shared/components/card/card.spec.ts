import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { IconButton } from '../button/icon-button';
import { Card } from './card';

@Component({
  imports: [Card, IconButton],
  template: `
    <erp-card [heading]="heading()" [subheading]="subheading()" [headingLevel]="level()" [padding]="padding()">
      <erp-icon-button erpCardActions icon="pencil" label="Edit company" />
      <p class="content">Registered in 2024.</p>
      @if (withFooter()) {
        <div erpCardFooter class="footer-content">Last saved today</div>
      }
    </erp-card>
  `,
})
class Host {
  readonly heading = signal<string | undefined>('Company');
  readonly subheading = signal<string | undefined>('Legal details');
  readonly level = signal<2 | 3 | 4>(2);
  readonly padding = signal<'md' | 'none'>('md');
  readonly withFooter = signal(true);
}

describe('Card', () => {
  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    return { fixture, host: fixture.componentInstance, element, $: (selector: string) => element.querySelector(selector) as HTMLElement | null };
  }

  it('shows the heading as a heading of the right level, with its subheading', () => {
    const { $ } = render();

    expect($('.title')?.textContent?.trim()).toBe('Company');
    expect($('.title')?.getAttribute('role')).toBe('heading');
    expect($('.title')?.getAttribute('aria-level')).toBe('2');
    expect($('.subtitle')?.textContent?.trim()).toBe('Legal details');
  });

  it('takes its place in the page outline', () => {
    const { fixture, host, $ } = render();

    host.level.set(3);
    fixture.detectChanges();

    expect($('.title')?.getAttribute('aria-level')).toBe('3');
  });

  it('puts the content in the body, the actions in the header and the footer at the bottom', () => {
    const { $ } = render();

    expect($('.body .content')).not.toBeNull();
    expect($('.header .actions erp-icon-button')).not.toBeNull();
    expect($('.footer .footer-content')?.textContent).toBe('Last saved today');
  });

  it('has no header without a heading, and nothing in the footer without one', () => {
    const { fixture, host, $ } = render();

    host.heading.set(undefined);
    host.withFooter.set(false);
    fixture.detectChanges();

    expect($('.header')).toBeNull();
    expect($('.footer')?.childElementCount).toBe(0);
    expect($('.body .content')).not.toBeNull();
  });

  it('can drop its padding for content that brings its own edges', () => {
    const { fixture, host, $ } = render();
    expect($('.card')?.getAttribute('data-padding')).toBe('md');

    host.padding.set('none');
    fixture.detectChanges();

    expect($('.card')?.getAttribute('data-padding')).toBe('none');
  });

  it('is accessible', async () => {
    const { element } = render();

    await expectNoAxeViolations(element);
  });
});
