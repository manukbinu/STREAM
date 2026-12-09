import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { Button } from '../../components/button/button';
import { DEFAULT_UI_TEXT, UI_TEXT } from '../../ui-text';
import { EmptyState } from '../empty-state/empty-state';
import { ErrorPage, type ErrorPageKind } from './error-page';

@Component({
  imports: [ErrorPage, Button],
  template: `
    <erp-error-page [kind]="kind()" [heading]="heading()" [description]="description()" [correlationId]="correlationId()">
      @if (withActions()) {
        <erp-button erpErrorPageActions (action)="presses.update((n) => n + 1)">Go to the start</erp-button>
      }
    </erp-error-page>
  `,
})
class Host {
  readonly kind = signal<ErrorPageKind>('not-found');
  readonly heading = signal<string | undefined>(undefined);
  readonly description = signal<string | undefined>(undefined);
  readonly correlationId = signal<string | undefined>(undefined);
  readonly withActions = signal(false);
  readonly presses = signal(0);
}

@Component({ imports: [ErrorPage], template: '<erp-error-page />' })
class Bare {}

const KINDS: readonly (readonly [ErrorPageKind, string, string, string])[] = [
  ['not-found', 'file-question', 'Page not found', 'The page you asked for does not exist or has moved.'],
  ['forbidden', 'ban', 'Not allowed', 'You do not have permission to open this page.'],
  ['error', 'triangle-alert', 'Something went wrong', 'This page could not be shown. Try again in a moment.'],
  ['offline', 'wifi-off', 'You are offline', 'Check your connection. This page works again as soon as you are back online.'],
];

describe('ErrorPage', () => {
  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const $ = (selector: string) => element.querySelector<HTMLElement>(selector);
    return { fixture, host: fixture.componentInstance, element, $, empty: () => fixture.debugElement.query(By.directive(EmptyState)).componentInstance as EmptyState };
  }

  describe.each(KINDS)('%s', (kind, icon, title, sentence) => {
    it('says what it is, in words, with its own icon', () => {
      const { fixture, host, $, empty } = render();

      host.kind.set(kind);
      fixture.detectChanges();

      expect($('.heading')?.textContent?.trim()).toBe(title);
      expect($('.description')?.textContent?.trim()).toBe(sentence);
      expect(empty().icon()).toBe(icon);
    });

    it('has no accessibility violations', async () => {
      const { fixture, host, element } = render();
      host.kind.set(kind);
      host.correlationId.set('8f2a-91c4');
      host.withActions.set(true);
      fixture.detectChanges();

      await expectNoAxeViolations(element);
    });
  });

  it('never shows two kinds the same way: each has its own icon and its own words', () => {
    expect(new Set(KINDS.map(([, icon]) => icon)).size).toBe(KINDS.length);
    expect(new Set(KINDS.map(([, , title]) => title)).size).toBe(KINDS.length);
    expect(new Set(KINDS.map(([, , , sentence]) => sentence)).size).toBe(KINDS.length);
  });

  it('is an error unless told otherwise', () => {
    const fixture = TestBed.createComponent(Bare);
    fixture.detectChanges();

    expect((fixture.nativeElement as HTMLElement).querySelector('.heading')?.textContent?.trim()).toBe('Something went wrong');
  });

  it('follows its kind while it is shown', () => {
    const { fixture, host, $ } = render();
    expect($('.heading')?.textContent?.trim()).toBe('Page not found');

    host.kind.set('offline');
    fixture.detectChanges();

    expect($('.heading')?.textContent?.trim()).toBe('You are offline');
  });

  it('is the heading of the page: an h1, and the only one, in a narrow page', () => {
    const { $, element } = render();

    expect($('.heading')?.getAttribute('role')).toBe('heading');
    expect($('.heading')?.getAttribute('aria-level')).toBe('1');
    expect(element.querySelectorAll('h1, [role="heading"][aria-level="1"]')).toHaveLength(1);
    expect($('erp-page')?.getAttribute('data-width')).toBe('narrow');
  });

  describe('words of its own', () => {
    it('can replace the title and the sentence of the kind', () => {
      const { fixture, host, $ } = render();

      host.heading.set('Company not found');
      host.description.set('Company 42 does not exist.');
      fixture.detectChanges();

      expect($('.heading')?.textContent?.trim()).toBe('Company not found');
      expect($('.description')?.textContent?.trim()).toBe('Company 42 does not exist.');
    });

    it('can replace one without the other', () => {
      const { fixture, host, $ } = render();

      host.heading.set('Company not found');
      fixture.detectChanges();

      expect($('.heading')?.textContent?.trim()).toBe('Company not found');
      expect($('.description')?.textContent?.trim()).toBe(DEFAULT_UI_TEXT.notFoundDescription);
    });

    it('goes back to the words of the kind when they are taken away', () => {
      const { fixture, host, $ } = render();
      host.heading.set('Company not found');
      fixture.detectChanges();

      host.heading.set(undefined);
      fixture.detectChanges();

      expect($('.heading')?.textContent?.trim()).toBe('Page not found');
    });

    it('uses UI_TEXT, so another language is one provider away', () => {
      TestBed.overrideProvider(UI_TEXT, { useValue: { ...DEFAULT_UI_TEXT, notFoundTitle: 'Seite nicht gefunden', referenceLabel: 'Referenz' } });
      const { fixture, host, $ } = render();
      host.correlationId.set('abc');
      fixture.detectChanges();

      expect($('.heading')?.textContent?.trim()).toBe('Seite nicht gefunden');
      expect($('.reference')?.textContent?.trim()).toBe('Referenz: abc');
    });
  });

  describe('the reference for support', () => {
    it('is not shown when there is none', () => {
      expect(render().$('.reference')).toBeNull();
    });

    it('is shown, in small muted fixed-width text, so it can be read out', () => {
      const { fixture, host, $ } = render();

      host.correlationId.set('8f2a-91c4');
      fixture.detectChanges();

      expect($('.reference')?.textContent?.trim()).toBe('Reference: 8f2a-91c4');
      expect($('.reference .code')?.textContent).toBe('8f2a-91c4');
    });

    it('goes when it is taken away', () => {
      const { fixture, host, $ } = render();
      host.correlationId.set('x');
      fixture.detectChanges();

      host.correlationId.set(undefined);
      fixture.detectChanges();

      expect($('.reference')).toBeNull();
    });
  });

  describe('the way out', () => {
    it('is the application\'s: with nothing given, there is no button and no room for one', () => {
      const { $ } = render();

      expect($('.actions button')).toBeNull();
      expect($('.actions')?.matches(':empty')).toBe(true);
    });

    it('shows what the application puts there, and it works', () => {
      const { fixture, host, $ } = render();
      host.withActions.set(true);
      fixture.detectChanges();

      expect($('.actions')?.matches(':empty')).toBe(false);
      ($('.actions button') as HTMLButtonElement).click();

      expect(host.presses()).toBe(1);
    });

    it('comes after the sentence and the reference', () => {
      const { fixture, host, $ } = render();
      host.withActions.set(true);
      host.correlationId.set('x');
      fixture.detectChanges();

      const order = [...($('.empty') as HTMLElement).children].map((child) => child.className);
      expect(order.indexOf('description')).toBeLessThan(order.indexOf('extra'));
      expect(order.indexOf('extra')).toBeLessThan(order.indexOf('actions'));
    });
  });
});
