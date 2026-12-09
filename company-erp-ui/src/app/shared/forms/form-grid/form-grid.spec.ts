import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { FormGrid, FormSpan, type FormGridColumns } from './form-grid';

@Component({
  imports: [FormGrid, FormSpan],
  template: `
    <erp-form-grid [columns]="columns()">
      <div class="first">One</div>
      <div class="second" erpFormSpan="full">Two</div>
      <div class="third" erpFormSpan="2">Three</div>
      <div class="fourth" [erpFormSpan]="span()">Four</div>
    </erp-form-grid>
  `,
})
class Host {
  readonly columns = signal<FormGridColumns | '1' | '2'>('auto');
  readonly span = signal<'full' | 2 | '2'>('full');
}

@Component({ imports: [FormGrid], template: '<erp-form-grid columns="2"><p>One</p></erp-form-grid><erp-form-grid columns="1"><p>One</p></erp-form-grid>' })
class AttributeHost {}

describe('FormGrid', () => {
  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    return { fixture, host: fixture.componentInstance, element, grid: () => element.querySelector('.grid') as HTMLElement };
  }

  it('holds its children in a grid, and works the number of columns out from its own width unless it is told', () => {
    const { grid, element } = render();

    expect(grid().getAttribute('data-columns')).toBe('auto');
    expect([...grid().children].map((child) => child.textContent)).toEqual(['One', 'Two', 'Three', 'Four']);
    expect(element.querySelector('erp-form-grid')).not.toBeNull();
  });

  it('can be pinned to one column or to two', () => {
    const { fixture, host, grid } = render();

    host.columns.set(2);
    fixture.detectChanges();
    expect(grid().getAttribute('data-columns')).toBe('2');

    host.columns.set(1);
    fixture.detectChanges();
    expect(grid().getAttribute('data-columns')).toBe('1');
  });

  it('takes the number as an attribute too: it is the string "2"', () => {
    const fixture = TestBed.createComponent(AttributeHost);
    fixture.detectChanges();

    const grids = [...(fixture.nativeElement as HTMLElement).querySelectorAll('.grid')];
    expect(grids.map((grid) => grid.getAttribute('data-columns'))).toEqual(['2', '1']);
  });

  it('gives a child the whole row with erpFormSpan, in either spelling', () => {
    const { element } = render();
    const column = (selector: string) => (element.querySelector(selector) as HTMLElement).style.gridColumn;

    expect(column('.first')).toBe('');
    expect(column('.second')).toBe('1 / -1');
    expect(column('.third')).toBe('1 / -1');
  });

  it('adds nothing to the page that a screen reader would meet: it is a layout, with no role of its own', async () => {
    const { element } = render();

    expect(element.querySelector('erp-form-grid')?.hasAttribute('role')).toBe(false);
    await expectNoAxeViolations(element);
  });

  it('follows a span that changes', () => {
    const { fixture, host, element } = render();
    const fourth = element.querySelector('.fourth') as HTMLElement;
    expect(fourth.style.gridColumn).toBe('1 / -1');

    host.span.set('2');
    fixture.detectChanges();
    expect(fourth.style.gridColumn).toBe('1 / -1');
  });
});
