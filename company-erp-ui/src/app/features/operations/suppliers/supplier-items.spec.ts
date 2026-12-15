import { TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
import { beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, textOf, typeInto } from '../../../../testing/dom';
import { SupplierItems } from './supplier-items';
import type { ItemChoice, SupplierItem } from './supplier-models';
import { SuppliersApi } from './suppliers-api';

const NAMED: SupplierItem = {
  id: 31,
  code: 'ITM-00031',
  name: 'Hex bolt M8',
  isActive: true,
  approvals: [
    { manufacturerId: 6, manufacturer: '29010420 · Acme Fasteners', remarks: 'Migrated' },
    { manufacturerId: null, manufacturer: null, remarks: null },
  ],
};
const SWITCHED_OFF: SupplierItem = { id: 32, code: 'ITM-00032', name: 'Old gasket', isActive: false, approvals: [] };

// What a search finds: the item the supplier is already named for is among it, and has to be left out.
const FOUND: readonly ItemChoice[] = [
  { id: 31, code: 'ITM-00031', name: 'Hex bolt M8' },
  { id: 33, code: 'ITM-00033', name: 'Hex bolt M10' },
  { id: 34, code: 'ITM-00034', name: 'Hex nut M10' },
];

describe('SupplierItems', () => {
  const findItems = vi.fn();

  beforeEach(() => {
    findItems.mockReset().mockReturnValue(of(FOUND));
    TestBed.configureTestingModule({ providers: [{ provide: SuppliersApi, useValue: { findItems } }] });
  });

  function render(items: readonly SupplierItem[] = [], editable = true) {
    const fixture = TestBed.createComponent(SupplierItems);
    fixture.componentRef.setInput('items', items);
    fixture.componentRef.setInput('editable', editable);
    const changed = vi.fn();
    fixture.componentInstance.itemsChange.subscribe(changed);
    fixture.detectChanges();
    return { fixture, element: fixture.nativeElement as HTMLElement, changed };
  }

  const lookup = (element: HTMLElement) => element.querySelector('erp-lookup input') as HTMLInputElement | null;
  const options = () => [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="option"]')];

  async function pick(element: HTMLElement, typed: string, option: string) {
    typeInto(lookup(element) as HTMLInputElement, typed);
    await vi.waitFor(() => expect(options().length).toBeGreaterThan(0));
    const found = options().find((candidate) => textOf(candidate).includes(option));
    if (found === undefined) {
      throw new Error(`No option "${option}". Options: ${options().map((candidate) => textOf(candidate)).join(' | ')}`);
    }
    found.click();
  }

  it('says what it means to be named for no item', () => {
    const { element } = render();

    expect(textOf(element)).toContain('No items named');
    expect(textOf(element)).toContain(
      'Items this supplier is not named for are asked of it through their manufacturer, sub group or main group.',
    );
  });

  it('shows each item by its ID and name, and says so for one that is switched off', () => {
    const { element } = render([NAMED, SWITCHED_OFF]);

    for (const text of ['Item ID', 'Name', 'ITM-00031', 'Hex bolt M8', 'ITM-00032', 'Old gasket', 'Switched off']) {
      expect(textOf(element)).toContain(text);
    }
    expect(textOf(element).match(/Switched off/g)).toHaveLength(1);
  });

  describe('what the supplier is approved for on each item', () => {
    it('has a column for it, "Approved for", after the item\'s name', () => {
      const { element } = render([NAMED]);

      expect([...element.querySelectorAll('thead th')].map((heading) => textOf(heading))).toEqual(['Item ID', 'Name', 'Approved for', 'Status', 'Actions']);
    });

    it('says each manufacturer by its label, local manufacture, and each remark', () => {
      const { element } = render([NAMED]);

      expect([...element.querySelectorAll('ul.approvals li')].map((item) => textOf(item))).toEqual(['29010420 · Acme Fasteners Migrated', 'Local manufacture']);
      expect(element.querySelector('ul.approvals')?.getAttribute('aria-label')).toBe('Approved for, ITM-00031');
    });

    it('says "Not stated" for an item it is approved for nothing on', () => {
      const { element } = render([SWITCHED_OFF]);

      expect(textOf(element)).toContain('Not stated');
      expect(element.querySelector('ul.approvals')).toBeNull();
    });

    it('only shows it: there is nothing here to change it with, in either case', () => {
      const { element } = render([NAMED], true);
      const inputs = [...element.querySelectorAll('input')].filter((input) => !input.closest('erp-lookup'));
      expect(inputs).toHaveLength(0);

      const { element: looked } = render([NAMED], false);
      expect(textOf(looked)).toContain('29010420 · Acme Fasteners');
    });
  });

  it('adds the item that is picked in the search, leaves out the ones it is already named for, and empties the box for the next', async () => {
    const { element, changed } = render([NAMED]);

    typeInto(lookup(element) as HTMLInputElement, 'bolt');
    await vi.waitFor(() => expect(options().length).toBeGreaterThan(0));
    expect(findItems).toHaveBeenCalledWith('bolt');
    expect(options().map((option) => textOf(option))).toEqual(['ITM-00033 — Hex bolt M10', 'ITM-00034 — Hex nut M10']);

    options()[0].click();

    await vi.waitFor(() => expect(changed).toHaveBeenCalledWith([NAMED, { id: 33, code: 'ITM-00033', name: 'Hex bolt M10', isActive: true, approvals: [] }]));
    await vi.waitFor(() => expect((lookup(element) as HTMLInputElement).value).toBe(''));
    expect(changed).toHaveBeenCalledTimes(1);
  });

  it('adds an item to a supplier that is named for none', async () => {
    const { element, changed } = render();

    await pick(element, 'nut', 'Hex nut M10');

    await vi.waitFor(() => expect(changed).toHaveBeenCalledWith([{ id: 34, code: 'ITM-00034', name: 'Hex nut M10', isActive: true, approvals: [] }]));
  });

  it('takes an item away with its action and keeps the others', () => {
    const { element, changed } = render([NAMED, SWITCHED_OFF]);

    buttonByName(element, 'Remove, ITM-00031').click();

    expect(changed).toHaveBeenCalledWith([SWITCHED_OFF]);
  });

  it('only shows the items when it cannot be changed', () => {
    const { element } = render([NAMED], false);

    expect(textOf(element)).toContain('ITM-00031');
    expect(lookup(element)).toBeNull();
    expect(() => buttonByName(element, 'Remove, ITM-00031')).toThrow();
  });

  it('has no accessibility violations', async () => {
    const { element } = render([NAMED, SWITCHED_OFF]);

    await expectNoAxeViolations(element);
  });
});
