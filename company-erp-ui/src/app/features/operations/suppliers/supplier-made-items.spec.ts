import { TestBed } from '@angular/core/testing';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { textOf } from '../../../../testing/dom';
import { SupplierMadeItems } from './supplier-made-items';
import type { SupplierMadeItem } from './supplier-models';

const ITEMS: readonly SupplierMadeItem[] = [
  { id: 31, code: 'ITM-00031', name: 'Hex bolt M8', isActive: true, partNumber: 'AF-100' },
  { id: 32, code: 'ITM-00032', name: 'Old gasket', isActive: false, partNumber: null },
];

describe('SupplierMadeItems', () => {
  function render(items: readonly SupplierMadeItem[]) {
    const fixture = TestBed.createComponent(SupplierMadeItems);
    fixture.componentRef.setInput('items', items);
    fixture.detectChanges();
    return { fixture, element: fixture.nativeElement as HTMLElement };
  }

  const rowsOf = (element: HTMLElement) => [...element.querySelectorAll('tbody tr')].map((row) => [...row.querySelectorAll('th, td')].map((cell) => textOf(cell)));

  it('shows each item by its ID and name, the part number its line for the manufacturer gives, and whether it is in use', () => {
    const { element } = render(ITEMS);

    expect([...element.querySelectorAll('thead th')].map((heading) => textOf(heading))).toEqual(['Item ID', 'Name', 'Part number', 'Status']);
    expect(rowsOf(element)).toEqual([
      ['ITM-00031', 'Hex bolt M8', 'AF-100', 'Active'],
      ['ITM-00032', 'Old gasket', '', 'Inactive'],
    ]);
  });

  it('says a status in words, so that it is never colour alone', () => {
    const { element } = render(ITEMS);

    const badges = [...element.querySelectorAll('erp-status-badge')].map((badge) => textOf(badge));
    expect(badges).toEqual(['Active', 'Inactive']);
  });

  it('keeps the order the server gave', () => {
    const { element } = render([...ITEMS].reverse());

    expect(rowsOf(element).map((row) => row[0])).toEqual(['ITM-00032', 'ITM-00031']);
  });

  it('says what to do when no item lists the manufacturer, and shows no row', () => {
    const { element } = render([]);

    expect(textOf(element)).toContain("No item lists this manufacturer yet. Add it on the item's Manufacturer part numbers tab.");
    expect(rowsOf(element)).toEqual([]);
  });

  it('only shows: it has nothing to press or to type in', () => {
    const { element } = render(ITEMS);

    expect(element.querySelectorAll('button, input, select, textarea, a').length).toBe(0);
  });

  it('is a table with a name of its own for a screen reader', () => {
    const { element } = render(ITEMS);

    expect(element.querySelector('table')?.getAttribute('aria-label')).toBe('Items this manufacturer makes');
  });

  it('shows what it is given again when the manufacturer is changed', () => {
    const { fixture, element } = render(ITEMS);

    fixture.componentRef.setInput('items', [{ id: 40, code: 'ITM-00040', name: 'Valve', isActive: true, partNumber: 'V-1' }]);
    fixture.detectChanges();

    expect(rowsOf(element)).toEqual([['ITM-00040', 'Valve', 'V-1', 'Active']]);
  });

  it('has no accessibility violations, with items and without', async () => {
    await expectNoAxeViolations(render(ITEMS).element);
    await expectNoAxeViolations(render([]).element);
  });
});
