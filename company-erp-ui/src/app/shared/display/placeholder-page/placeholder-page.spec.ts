import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { DEFAULT_UI_TEXT, UI_TEXT } from '../../ui-text';
import { EmptyState } from '../empty-state/empty-state';
import { PlaceholderPage } from './placeholder-page';

@Component({
  imports: [PlaceholderPage],
  template: '<erp-placeholder-page [heading]="heading()" [description]="description()" />',
})
class Host {
  readonly heading = signal('Roles');
  readonly description = signal<string | undefined>(undefined);
}

describe('PlaceholderPage', () => {
  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const $ = (selector: string) => element.querySelector<HTMLElement>(selector);
    return { fixture, host: fixture.componentInstance, element, $, empty: () => fixture.debugElement.query(By.directive(EmptyState)).componentInstance as EmptyState };
  }

  it('has the name of the menu entry as the title of the page', () => {
    const { $, element } = render();

    expect($('h1')?.textContent?.trim()).toBe('Roles');
    expect(element.querySelectorAll('h1')).toHaveLength(1);
  });

  it('follows the name', () => {
    const { fixture, host, $ } = render();

    host.heading.set('Activity Log');
    fixture.detectChanges();

    expect($('h1')?.textContent?.trim()).toBe('Activity Log');
  });

  it('says plainly that the area is not built yet, with the construction sign', () => {
    const { $, empty } = render();

    expect(empty().icon()).toBe('construction');
    expect(empty().size()).toBe('lg');
    expect($('.heading')?.textContent?.trim()).toBe(DEFAULT_UI_TEXT.placeholderTitle);
    expect($('.description')?.textContent?.trim()).toBe(DEFAULT_UI_TEXT.placeholderDescription);
    expect(DEFAULT_UI_TEXT.placeholderDescription).toContain('not built yet');
  });

  it('can say something else under it', () => {
    const { fixture, host, $ } = render();

    host.description.set('Roles arrive with the permission screens.');
    fixture.detectChanges();

    expect($('.description')?.textContent?.trim()).toBe('Roles arrive with the permission screens.');
  });

  it('is below the title in the outline of the page', () => {
    const { $ } = render();

    expect($('.heading')?.getAttribute('aria-level')).toBe('2');
  });

  it('uses the words of UI_TEXT, so another language is one provider away', () => {
    TestBed.overrideProvider(UI_TEXT, { useValue: { ...DEFAULT_UI_TEXT, placeholderTitle: 'Noch nicht gebaut', placeholderDescription: 'Kommt später.' } });
    const { $ } = render();

    expect($('.heading')?.textContent?.trim()).toBe('Noch nicht gebaut');
    expect($('.description')?.textContent?.trim()).toBe('Kommt später.');
  });

  it('is built of the page, the page header and the empty state', () => {
    const { $ } = render();

    expect($('erp-page erp-page-header')).not.toBeNull();
    expect($('erp-page erp-empty-state')).not.toBeNull();
  });

  it('has no accessibility violations', async () => {
    await expectNoAxeViolations(render().element);
  });
});
