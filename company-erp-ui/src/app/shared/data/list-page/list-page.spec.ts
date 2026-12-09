import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { expectNoAxeViolations } from '../../../../testing/axe';
import type { PageWidth } from '../../display/page/page';
import { ListPage } from './list-page';

@Component({
  imports: [ListPage],
  template: `
    <erp-list-page heading="Companies" [description]="description()" [width]="width()">
      <button erpListActions type="button" class="add">Add company</button>
      @if (withFilters()) {
        <div erpListFilters class="filters-content">The filters</div>
      }
      <p class="table">The table</p>
      @if (withFooter()) {
        <div erpListFooter class="pager">The paginator</div>
      }
    </erp-list-page>
  `,
})
class Host {
  readonly description = signal<string | undefined>('The companies you work for.');
  readonly width = signal<PageWidth>('default');
  readonly withFilters = signal(true);
  readonly withFooter = signal(true);
}

@Component({ imports: [ListPage], template: `<erp-list-page heading="Roles"><p class="table">Only a table</p></erp-list-page>` })
class Bare {}

describe('ListPage', () => {
  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const $ = <E extends HTMLElement = HTMLElement>(selector: string) => element.querySelector<E>(selector);
    return { fixture, host: fixture.componentInstance, element, $ };
  }

  describe('the header', () => {
    it('has the page title, once, as the only h1, with its sentence under it', () => {
      const { element, $ } = render();

      expect(element.querySelectorAll('h1')).toHaveLength(1);
      expect($('h1')?.textContent?.trim()).toBe('Companies');
      expect($('.description')?.textContent?.trim()).toBe('The companies you work for.');
    });

    it('does not set a tooltip on the whole page: it is the heading, not a title attribute', () => {
      const { $ } = render();

      expect($('erp-list-page')?.hasAttribute('title')).toBe(false);
    });

    it('puts what is written as its actions in the actions of the header, where the one filled action of the view belongs', () => {
      const { $ } = render();

      expect($('erp-page-header .actions .add')?.textContent).toBe('Add company');
      expect($('erp-page-header .title-row .add')).toBeNull();
    });

    it('has no place for actions that is not empty, when it has none', () => {
      const fixture = TestBed.createComponent(Bare);
      fixture.detectChanges();

      expect((fixture.nativeElement as HTMLElement).querySelector('erp-page-header .actions')?.matches(':empty')).toBe(true);
    });

    it('follows its description, and goes without one', () => {
      const { fixture, host, $ } = render();

      host.description.set(undefined);
      fixture.detectChanges();

      expect($('.description')).toBeNull();
    });
  });

  describe('the list', () => {
    it('puts the filters above the panel, on the page', () => {
      const { $ } = render();

      expect($('.filters .filters-content')?.textContent).toBe('The filters');
      expect($('.panel .filters-content')).toBeNull();
      const order = [...($('.list') as HTMLElement).children].map((child) => child.className);
      expect(order).toEqual(['filters', 'panel']);
    });

    it('puts what is not in a slot, the table, on the panel', () => {
      const { $ } = render();

      expect($('.panel .body .table')?.textContent).toBe('The table');
    });

    it('puts the paginator at the foot of the panel, under the table', () => {
      const { $ } = render();

      const panel = [...($('.panel') as HTMLElement).children].map((child) => child.className);
      expect(panel).toEqual(['body', 'footer']);
      expect($('.panel .footer .pager')?.textContent).toBe('The paginator');
    });

    it('has no strip at the foot, and no place for filters, when there is nothing to put in them', () => {
      const { fixture, host, $ } = render();

      host.withFilters.set(false);
      host.withFooter.set(false);
      fixture.detectChanges();

      expect($('.filters')?.matches(':empty')).toBe(true);
      expect($('.footer')?.matches(':empty')).toBe(true);
      expect($('.table')).not.toBeNull();
    });

    it('is a page of the width it is told, the usual one unless it says otherwise', () => {
      const { fixture, host, $ } = render();
      expect($('erp-page')?.getAttribute('data-width')).toBe('default');

      host.width.set('full');
      fixture.detectChanges();

      expect($('erp-page')?.getAttribute('data-width')).toBe('full');
    });
  });

  it('has no accessibility violations, whole and bare', async () => {
    const { element } = render();
    await expectNoAxeViolations(element);

    const bare = TestBed.createComponent(Bare);
    bare.detectChanges();
    await expectNoAxeViolations(bare.nativeElement);
  });
});
