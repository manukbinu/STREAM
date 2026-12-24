import { TestBed } from '@angular/core/testing';
import type { ApprovalDetail } from '@erp/core';
import { ModalService } from '@erp/ui';
import { of } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf } from '../../../../testing/dom';
import { chooseOption } from '../../../../testing/financial';
import { chooseFromLookup } from '../../../../testing/lookup';
import type { ItemSupplierDetail } from './item-models';
import { ItemSupplierRows } from './item-supplier-rows';
import { ItemsApi } from './items-api';

const ACME: ApprovalDetail = { manufacturerId: 6, manufacturer: '29010420 · Acme Fasteners', remarks: 'Migrated' };
const LOCAL: ApprovalDetail = { manufacturerId: null, manufacturer: null, remarks: null };

const FIRST: ItemSupplierDetail = { id: 3, code: 'SED-S003', name: 'Example Supplies LLC', approvals: [ACME, { ...LOCAL, remarks: 'Our yard' }] };
const SECOND: ItemSupplierDetail = { id: 9, code: 'SED-S009', name: 'Ninth Trading', approvals: [] };

const FOUND = [
  { id: 3, code: 'SED-S003', name: 'Example Supplies LLC' },
  { id: 4, code: 'SED-S004', name: 'Sample Traders' },
  { id: 9, code: 'SED-S009', name: 'Ninth Trading' },
];

const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;

describe('ItemSupplierRows', () => {
  const supplierIds = vi.fn();
  const manufacturersOfSupplier = vi.fn();

  beforeEach(() => {
    supplierIds.mockReset().mockImplementation((search = '') => of(FOUND.filter((supplier) => `${supplier.code} ${supplier.name}`.toLowerCase().includes(search.toLowerCase()))));
    manufacturersOfSupplier.mockReset().mockReturnValue(of([{ id: 6, code: '29010420', name: 'Acme Fasteners', countryCode: 'DE' }]));
    TestBed.configureTestingModule({ providers: [{ provide: ItemsApi, useValue: { supplierIds, manufacturersOfSupplier } }] });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  function render(suppliers: readonly ItemSupplierDetail[] = [], editable = true, problem: string | null = null) {
    const fixture = TestBed.createComponent(ItemSupplierRows);
    fixture.componentRef.setInput('suppliers', suppliers);
    fixture.componentRef.setInput('editable', editable);
    fixture.componentRef.setInput('problem', problem);
    const changed = vi.fn();
    fixture.componentInstance.suppliersChange.subscribe(changed);
    fixture.detectChanges();
    return { fixture, element: fixture.nativeElement as HTMLElement, changed };
  }

  const lookup = (element: HTMLElement) => element.querySelector('erp-lookup input') as HTMLInputElement | null;

  describe('what it shows', () => {
    it('says what it means to name no supplier', () => {
      const { element } = render();

      expect(textOf(element)).toContain('No supplier named');
      expect(textOf(element)).toContain(
        'An item that names no supplier is asked of its own manufacturers that have an email address and of the suppliers that deal in them; if that leaves nobody, of those that deal in its sub group or main group.',
      );
    });

    it('shows each supplier by its ID and name, with the columns Supplier and Approved for', () => {
      const { element } = render([FIRST, SECOND]);

      expect([...element.querySelectorAll('thead th')].map((heading) => textOf(heading))).toEqual(['Supplier', 'Approved for', 'Actions']);
      const ids = [...element.querySelectorAll('tbody tr')].map((row) => textOf(row.querySelector('th, td') as Element));
      expect(ids).toEqual(['SED-S003 · Example Supplies LLC', 'SED-S009 · Ninth Trading']);
    });

    it('says what a supplier is approved for: each manufacturer by its label, local manufacture, and each remark', () => {
      const { element } = render([FIRST]);

      const items = [...element.querySelectorAll('ul.approvals li')].map((item) => textOf(item));
      expect(items).toEqual(['29010420 · Acme Fasteners Migrated', 'Local manufacture Our yard']);
    });

    it('says "Not stated" for a supplier that has nothing approved', () => {
      const { element } = render([SECOND]);

      expect(textOf(element)).toContain('Not stated');
      expect(element.querySelector('ul.approvals')).toBeNull();
    });

    it('says one manufacturer with no remark as just its label', () => {
      const { element } = render([{ id: 3, code: 'SED-S003', name: 'Example Supplies LLC', approvals: [{ ...ACME, remarks: null }] }]);

      expect([...element.querySelectorAll('ul.approvals li')].map((item) => textOf(item))).toEqual(['29010420 · Acme Fasteners']);
    });

    it('says what the server said about the suppliers, above the table', () => {
      const { element } = render([FIRST], true, 'SED-S003 does not deal in 29010421 · Bolt & Co.');

      const alert = element.querySelector('erp-alert') as Element;
      expect(textOf(alert)).toContain('SED-S003 does not deal in 29010421 · Bolt & Co.');
      expect(alert.compareDocumentPosition(element.querySelector('erp-data-table') as Element) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    });

    it('says nothing of a problem when there is none', () => {
      const { element } = render([FIRST]);

      expect(element.querySelector('erp-alert')).toBeNull();
    });
  });

  describe('naming a supplier', () => {
    it('asks nothing until the person types or opens the list, then asks for what they typed, offers each by ID and name, and puts the one picked at the top', async () => {
      const { element, changed } = render([FIRST, SECOND]);
      expect(supplierIds).not.toHaveBeenCalled();

      await chooseFromLookup(element, 'Name a supplier for this item', 'sample', 'SED-S004 · Sample Traders');

      expect(supplierIds).toHaveBeenCalledWith('sample');
      await vi.waitFor(() => expect(changed).toHaveBeenCalledOnce());
      expect(changed).toHaveBeenCalledWith([{ id: 4, code: 'SED-S004', name: 'Sample Traders', approvals: [] }, FIRST, SECOND]);
    });

    it('leaves out the suppliers that are named already, and empties the box for the next', async () => {
      const { element, changed } = render([FIRST, SECOND]);

      await chooseFromLookup(element, 'Name a supplier for this item', 'sed', 'SED-S004 · Sample Traders');

      const offered = [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="option"]')].map((option) => textOf(option));
      expect(offered).not.toContain('SED-S003 · Example Supplies LLC');
      expect(offered).not.toContain('SED-S009 · Ninth Trading');
      await vi.waitFor(() => expect(changed).toHaveBeenCalledOnce());
      await vi.waitFor(() => expect((lookup(element) as HTMLInputElement).value).toBe(''));
    });

    it('is told what the list is for', () => {
      const { element } = render();

      expect(textOf(element)).toContain('An enquiry for this item goes to these suppliers.');
    });
  });

  describe('changing a row', () => {
    it('takes a supplier away with its action, which says whose it is, and keeps the others', () => {
      const { element, changed } = render([FIRST, SECOND]);

      buttonByName(element, 'Remove, SED-S003 · Example Supplies LLC').click();

      expect(changed).toHaveBeenCalledExactlyOnceWith([SECOND]);
    });

    it('opens a small window for what a supplier is approved for, started with what it is approved for now', async () => {
      const { element } = render([FIRST, SECOND]);

      buttonByName(element, 'Approved for…, SED-S003 · Example Supplies LLC').click();

      await vi.waitFor(() => expect(dialog()?.querySelector('form')).toBeTruthy());
      expect(textOf(dialog())).toContain('Approved for: SED-S003 · Example Supplies LLC');
      expect(manufacturersOfSupplier).toHaveBeenCalledWith(3);
      expect([...dialog().querySelectorAll('tbody tr th')].map((cell) => textOf(cell))).toEqual(['29010420 · Acme Fasteners', 'Local manufacture']);
    });

    it('puts what the window says on that supplier\'s row and on no other', async () => {
      const { element, changed } = render([FIRST, SECOND]);

      buttonByName(element, 'Approved for…, SED-S009 · Ninth Trading').click();
      await vi.waitFor(() => expect(dialog()?.querySelector('form')).toBeTruthy());
      await chooseOption(dialog(), 'Add what it is approved for', 'Local manufacture');
      await vi.waitFor(() => expect(dialog().querySelectorAll('tbody tr').length).toBe(1));
      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(changed).toHaveBeenCalledOnce());
      expect(changed).toHaveBeenCalledWith([FIRST, { ...SECOND, approvals: [{ manufacturerId: null, manufacturer: null, remarks: null }] }]);
    });

    it('leaves the row as it was when the window is dismissed', async () => {
      const { element, changed } = render([FIRST]);

      buttonByName(element, 'Approved for…, SED-S003 · Example Supplies LLC').click();
      await vi.waitFor(() => expect(dialog()?.querySelector('form')).toBeTruthy());
      buttonByName(dialog(), 'Cancel').click();

      await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).toBeNull());
      expect(changed).not.toHaveBeenCalled();
    });
  });

  describe('when it can only be looked at', () => {
    it('shows the suppliers and what they are approved for, with no box to name one in and nothing to do to a row', () => {
      const { element } = render([FIRST], false);

      expect(textOf(element)).toContain('SED-S003');
      expect(textOf(element)).toContain('29010420 · Acme Fasteners');
      expect(lookup(element)).toBeNull();
      expect(element.querySelector('erp-row-actions')).toBeNull();
      expect(() => fieldByLabel(element, 'Name a supplier for this item')).toThrow();
    });
  });

  describe('accessibility', () => {
    it('has no violations with suppliers, approved for something and for nothing', async () => {
      const { element } = render([FIRST, SECOND]);

      await expectNoAxeViolations(element);
    });

    it('has no violations while empty, with the box to name one in', async () => {
      const { element } = render();

      await expectNoAxeViolations(element);
    });

    it('has no violations with what the server said above the table, and when it can only be looked at', async () => {
      const { element } = render([FIRST], true, 'One of the suppliers cannot be chosen.');
      await expectNoAxeViolations(element);

      const { element: looked } = render([FIRST, SECOND], false);
      await expectNoAxeViolations(looked);
    });
  });
});
