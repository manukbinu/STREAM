import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { Button } from '../../components/button/button';
import type { IconName } from '../../components/icon/icons';
import { EmptyState, type EmptyStateSize } from './empty-state';

@Component({
  imports: [EmptyState, Button],
  template: `
    <erp-empty-state [icon]="icon()" [heading]="heading()" [description]="description()" [size]="size()" [headingLevel]="level()">
      @if (extra()) {
        <p class="extra-content">Ask an administrator to give you access.</p>
      }
      @if (withAction()) {
        <erp-button erpEmptyStateActions (action)="presses.update((n) => n + 1)">Add a branch</erp-button>
      }
    </erp-empty-state>
  `,
})
class Host {
  readonly icon = signal<IconName>('inbox');
  readonly heading = signal('No branches yet');
  readonly description = signal<string | undefined>('A branch is a place where the company trades.');
  readonly size = signal<EmptyStateSize>('md');
  readonly level = signal<1 | 2 | 3 | 4 | 5 | 6>(2);
  readonly extra = signal(false);
  readonly withAction = signal(false);
  readonly presses = signal(0);
}

@Component({ imports: [EmptyState], template: '<erp-empty-state heading="Nothing here" />' })
class Plain {}

describe('EmptyState', () => {
  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const $ = (selector: string) => element.querySelector<HTMLElement>(selector);
    return { fixture, host: fixture.componentInstance, element, $, state: $('erp-empty-state') as HTMLElement };
  }

  it('says what is missing, as a heading, and why or what to do, under it', () => {
    const { $ } = render();

    expect($('.heading')?.textContent?.trim()).toBe('No branches yet');
    expect($('.heading')?.getAttribute('role')).toBe('heading');
    expect($('.description')?.textContent?.trim()).toBe('A branch is a place where the company trades.');
  });

  it('is a heading of level 2 unless the page says otherwise', () => {
    const { fixture, host, $ } = render();
    expect($('.heading')?.getAttribute('aria-level')).toBe('2');

    host.level.set(1);
    fixture.detectChanges();
    expect($('.heading')?.getAttribute('aria-level')).toBe('1');

    host.level.set(4);
    fixture.detectChanges();
    expect($('.heading')?.getAttribute('aria-level')).toBe('4');
  });

  it('needs no description', () => {
    const { fixture, host, $ } = render();

    host.description.set(undefined);
    fixture.detectChanges();

    expect($('.description')).toBeNull();
  });

  describe('the glyph', () => {
    it('is an icon in a well, and the inbox unless told otherwise', () => {
      const fixture = TestBed.createComponent(Plain);
      fixture.detectChanges();

      expect(fixture.debugElement.query(By.directive(EmptyState)).componentInstance.icon()).toBe('inbox');
      expect((fixture.nativeElement as HTMLElement).querySelector('.glyph erp-icon svg')).not.toBeNull();
    });

    it('follows its icon', () => {
      const { fixture, host, $ } = render();
      const before = $('.glyph svg')?.innerHTML;

      host.icon.set('construction');
      fixture.detectChanges();

      expect($('.glyph svg')?.innerHTML).not.toBe(before);
    });

    it('is decoration: the words say it', () => {
      const { $ } = render();

      expect($('.glyph erp-icon')?.getAttribute('aria-hidden')).toBe('true');
    });

    it('is bigger in a large empty state', () => {
      const { fixture, host, $ } = render();
      expect($('.glyph erp-icon')?.getAttribute('data-size')).toBe('lg');

      host.size.set('lg');
      fixture.detectChanges();

      expect($('.glyph erp-icon')?.getAttribute('data-size')).toBe('xl');
    });
  });

  describe('the size', () => {
    it('is medium unless told otherwise', () => {
      expect(render().state.getAttribute('data-size')).toBe('md');
    });

    it('can be large, for a whole page', () => {
      const { fixture, host, state } = render();

      host.size.set('lg');
      fixture.detectChanges();

      expect(state.getAttribute('data-size')).toBe('lg');
    });
  });

  describe('the way out', () => {
    it('takes up no room when there is none', () => {
      const { $ } = render();

      expect($('.actions')?.matches(':empty')).toBe(true);
      expect($('.extra')?.matches(':empty')).toBe(true);
    });

    it('shows the actions it is given, and they work', () => {
      const { fixture, host, $ } = render();
      host.withAction.set(true);
      fixture.detectChanges();

      expect($('.actions')?.matches(':empty')).toBe(false);
      ($('.actions button') as HTMLButtonElement).click();

      expect(host.presses()).toBe(1);
    });

    it('shows anything else written inside the tag between the sentence and the actions', () => {
      const { fixture, host, $ } = render();
      host.extra.set(true);
      host.withAction.set(true);
      fixture.detectChanges();

      expect($('.extra .extra-content')?.textContent).toContain('administrator');
      const order = [...($('.empty') as HTMLElement).children].map((child) => child.className);
      expect(order.indexOf('extra')).toBeGreaterThan(order.indexOf('description'));
      expect(order.indexOf('extra')).toBeLessThan(order.indexOf('actions'));
    });
  });

  describe('accessibility', () => {
    it('has no violations, medium', async () => {
      await expectNoAxeViolations(render().element);
    });

    it('has no violations, large, as the heading of a page, with an action', async () => {
      const { fixture, host, element } = render();
      host.size.set('lg');
      host.level.set(1);
      host.extra.set(true);
      host.withAction.set(true);
      fixture.detectChanges();

      await expectNoAxeViolations(element);
    });
  });
});
