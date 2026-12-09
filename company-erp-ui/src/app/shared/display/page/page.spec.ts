import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { Button } from '../../components/button/button';
import { StatusBadge } from '../status-badge/status-badge';
import { Page, type PageWidth } from './page';
import { PageHeader } from './page-header';

@Component({
  imports: [Page, PageHeader, Button, StatusBadge],
  template: `
    <erp-page [width]="width()">
      <erp-page-header [heading]="heading()" [description]="description()">
        @if (withStatus()) {
          <erp-status-badge tone="success" label="Active" />
        }
        <erp-button erpPageActions variant="primary" (action)="presses.update((n) => n + 1)">Add company</erp-button>
        @if (secondAction()) {
          <erp-button erpPageActions>Export</erp-button>
        }
      </erp-page-header>
      <p class="content">The list is here.</p>
    </erp-page>
  `,
})
class Host {
  readonly width = signal<PageWidth>('default');
  readonly heading = signal('Companies');
  readonly description = signal<string | undefined>('The companies you work for.');
  readonly withStatus = signal(false);
  readonly secondAction = signal(false);
  readonly presses = signal(0);
}

@Component({ imports: [Page], template: '<erp-page><p>Hello</p></erp-page>' })
class PlainPage {}

@Component({ imports: [PageHeader], template: '<erp-page-header heading="Roles" />' })
class PlainHeader {}

describe('Page', () => {
  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const $ = (selector: string) => element.querySelector<HTMLElement>(selector);
    return { fixture, host: fixture.componentInstance, element, $ };
  }

  it('holds what is put in it', () => {
    const { $ } = render();

    expect($('erp-page .content')?.textContent).toBe('The list is here.');
  });

  it('has the default width unless told otherwise', () => {
    const fixture = TestBed.createComponent(PlainPage);
    fixture.detectChanges();

    expect((fixture.nativeElement as HTMLElement).querySelector('erp-page')?.getAttribute('data-width')).toBe('default');
  });

  it.each(['default', 'narrow', 'full'] as const)('can be %s', (width) => {
    const { fixture, host, $ } = render();

    host.width.set(width);
    fixture.detectChanges();

    expect($('erp-page')?.getAttribute('data-width')).toBe(width);
  });

  it('is a plain block: the shell owns the landmark, so a page adds none of its own', () => {
    const { $, element } = render();

    expect($('erp-page')?.hasAttribute('role')).toBe(false);
    expect(element.querySelector('main, [role="main"], nav, aside, section, header')).toBeNull();
  });

  it('has no accessibility violations, whole', async () => {
    const { fixture, host, element } = render();
    host.withStatus.set(true);
    host.secondAction.set(true);
    fixture.detectChanges();

    await expectNoAxeViolations(element);
  });
});

describe('PageHeader', () => {
  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const $ = (selector: string) => element.querySelector<HTMLElement>(selector);
    return { fixture, host: fixture.componentInstance, element, $ };
  }

  it('writes the heading as the page title, an h1', () => {
    const { $, element } = render();

    expect($('h1')?.textContent?.trim()).toBe('Companies');
    expect(element.querySelectorAll('h1')).toHaveLength(1);
  });

  it('follows its heading', () => {
    const { fixture, host, $ } = render();

    host.heading.set('Branches');
    fixture.detectChanges();

    expect($('h1')?.textContent?.trim()).toBe('Branches');
  });

  it('writes the description under it, when there is one', () => {
    const { fixture, host, $ } = render();
    expect($('.description')?.textContent?.trim()).toBe('The companies you work for.');

    host.description.set(undefined);
    fixture.detectChanges();

    expect($('.description')).toBeNull();
  });

  it('needs only a heading', () => {
    const fixture = TestBed.createComponent(PlainHeader);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;

    expect(element.querySelector('h1')?.textContent?.trim()).toBe('Roles');
    expect(element.querySelector('.description')).toBeNull();
    expect(element.querySelector('.actions')?.matches(':empty')).toBe(true);
  });

  it('puts the actions in their own place, and they work', () => {
    const { host, $ } = render();

    ($('.actions button') as HTMLButtonElement).click();

    expect(host.presses()).toBe(1);
    expect($('.titles button')).toBeNull();
  });

  it('keeps several actions together, in the order they were written', () => {
    const { fixture, host, $ } = render();
    host.secondAction.set(true);
    fixture.detectChanges();

    expect([...($('.actions') as HTMLElement).querySelectorAll('button')].map((button) => button.textContent?.trim())).toEqual(['Add company', 'Export']);
  });

  it('shows anything else written inside the tag beside the title, such as a status', () => {
    const { fixture, host, $ } = render();
    expect($('.title-row erp-status-badge')).toBeNull();

    host.withStatus.set(true);
    fixture.detectChanges();

    expect($('.title-row erp-status-badge')?.textContent).toContain('Active');
    expect($('.title-row h1')).not.toBeNull();
  });

  it('has no accessibility violations on its own', async () => {
    const fixture = TestBed.createComponent(PlainHeader);
    fixture.detectChanges();

    await expectNoAxeViolations(fixture.nativeElement);
  });
});
