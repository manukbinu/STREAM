import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { of, throwError } from 'rxjs';
import { beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { textOf } from '../../../../testing/dom';
import type { ItemSupplierResolution } from './item-models';
import { ItemSuppliers } from './item-suppliers';
import { ItemsApi } from './items-api';

const SUPPLIERS = [
  { id: 3, code: 'SED-S003', name: 'Example Supplies LLC' },
  { id: 8, code: 'SED-S008', name: 'Eighth Trading' },
];

describe('ItemSuppliers', () => {
  const suppliersOf = vi.fn<ItemsApi['suppliersOf']>();

  beforeEach(() => {
    suppliersOf.mockReset().mockReturnValue(of({ basis: 'item', suppliers: SUPPLIERS }));
    TestBed.configureTestingModule({ providers: [{ provide: ItemsApi, useValue: { suppliersOf } }] });
  });

  async function render(inputs: { reload?: number; unsaved?: boolean } = {}) {
    const fixture = TestBed.createComponent(ItemSuppliers);
    fixture.componentRef.setInput('itemId', 7);
    if (inputs.reload !== undefined) {
      fixture.componentRef.setInput('reload', inputs.reload);
    }
    if (inputs.unsaved !== undefined) {
      fixture.componentRef.setInput('unsaved', inputs.unsaved);
    }
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    return { fixture, element };
  }

  const answer = (resolution: ItemSupplierResolution) => suppliersOf.mockReturnValue(of(resolution));

  it('asks who is asked about the saved item, and shows its suppliers by their IDs and names, named on the item', async () => {
    const { element } = await render();

    await vi.waitFor(() => expect(textOf(element)).toContain('SED-S003'));
    expect(suppliersOf).toHaveBeenCalledWith(7);
    expect(textOf(element)).toContain('Who is asked about this item');
    expect(textOf(element)).toContain('SED-S008');
    expect(textOf(element)).toContain('These are the suppliers named on this item.');
    expect([...element.querySelectorAll('li')].map((entry) => textOf(entry))).toEqual(['SED-S003 · Example Supplies LLC', 'SED-S008 · Eighth Trading']);
  });

  it('says that the suppliers of the manufacturer are asked when none is named on the item', async () => {
    answer({ basis: 'manufacturer', suppliers: SUPPLIERS });
    const { element } = await render();

    await vi.waitFor(() => expect(textOf(element)).toContain('SED-S003'));
    expect(textOf(element)).toContain('No supplier is named on this item, so these are the suppliers that deal in one of its manufacturers.');
  });

  it('says that the item\'s own manufacturers are asked as well when they are in the list beside the suppliers named on the item', async () => {
    answer({ basis: 'item', suppliers: [...SUPPLIERS, { id: 5, code: 'SED-V921', name: 'COMEM S.p.A.' }], manufacturerSupplierIds: [5] });
    const { element } = await render();

    await vi.waitFor(() => expect(textOf(element)).toContain('SED-V921'));
    expect(textOf(element)).toContain("These are the suppliers named on this item. The item's own manufacturers that have an email address are asked as well, and are in this list.");
  });

  it('says nothing of manufacturers when none of the item\'s own is in the list', async () => {
    answer({ basis: 'item', suppliers: SUPPLIERS, manufacturerSupplierIds: [] });
    const { element } = await render();

    await vi.waitFor(() => expect(textOf(element)).toContain('SED-S003'));
    expect(textOf(element)).not.toContain('are asked as well');
  });

  it('says that the item\'s own manufacturers are asked, directly, when nobody is named on the item and none deals in its manufacturers', async () => {
    answer({ basis: 'manufacturer_self', suppliers: [{ id: 5, code: 'SED-V921', name: 'COMEM S.p.A.' }], manufacturerSupplierIds: [5] });
    const { element } = await render();

    await vi.waitFor(() => expect(textOf(element)).toContain('SED-V921'));
    expect(textOf(element)).toContain(
      'No supplier is named on this item and none deals in its manufacturers, so these are its own manufacturers, each asked directly because it has an email address.',
    );
    expect([...element.querySelectorAll('li')].map((entry) => textOf(entry))).toEqual(['SED-V921 · COMEM S.p.A.']);
  });

  it('shows a supplier by its ID and name when it is the item\'s own manufacturer too, and says nothing else of it', async () => {
    suppliersOf.mockReturnValue(
      of({ basis: 'manufacturer_self', suppliers: [{ id: 5, code: 'SED-V921', name: 'COMEM S.p.A.', email: 'sales@comem.test' }], manufacturerSupplierIds: [5] } as unknown as ItemSupplierResolution),
    );
    const { element } = await render();

    await vi.waitFor(() => expect(textOf(element)).toContain('SED-V921'));
    expect(textOf(element)).toContain('SED-V921 · COMEM S.p.A.');
    expect(element.innerHTML).not.toContain('sales@comem.test');
  });

  it('says that the suppliers of the sub group are asked when neither the item nor its manufacturers have any', async () => {
    answer({ basis: 'sub_group', suppliers: SUPPLIERS });
    const { element } = await render();

    await vi.waitFor(() => expect(textOf(element)).toContain('SED-S003'));
    expect(textOf(element)).toContain(
      'No supplier is named on this item or its manufacturers, so these are the suppliers that deal in its sub group.',
    );
  });

  it('says that the suppliers of the main group are asked when nobody is named on the item, its manufacturers or its sub group', async () => {
    answer({ basis: 'main_group', suppliers: SUPPLIERS });
    const { element } = await render();

    await vi.waitFor(() => expect(textOf(element)).toContain('SED-S003'));
    expect(textOf(element)).toContain(
      'No supplier is named on this item, its manufacturers or its sub group, so these are the suppliers that deal in its main group.',
    );
  });

  it('says what to do when nobody is found, and lists nobody', async () => {
    answer({ basis: null, suppliers: [] });
    const { element } = await render();

    await vi.waitFor(() =>
      expect(textOf(element)).toContain('No supplier is found for this item yet.'),
    );
    expect(textOf(element)).toContain(
      'Name a supplier here, or link suppliers to the manufacturer or to a main group or sub group on the Supplier window.',
    );
    expect(element.querySelectorAll('li').length).toBe(0);
  });

  it('shows a supplier by its ID alone when no name came with it', async () => {
    suppliersOf.mockReturnValue(of({ basis: 'item', suppliers: [{ id: 3, code: 'SED-S003', name: null }] }));
    const { element } = await render();

    await vi.waitFor(() => expect([...element.querySelectorAll('li')].map((entry) => textOf(entry))).toEqual(['SED-S003']));
  });

  it('says why when it cannot be worked out, and shows no suppliers', async () => {
    suppliersOf.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 500, error: { code: 'server.error', detail: 'Something went wrong on our side.' } })));
    const { element } = await render();

    await vi.waitFor(() => expect(textOf(element)).toContain('Something went wrong on our side.'));
    expect(textOf(element)).toContain('Who is asked could not be worked out');
    expect(element.querySelectorAll('li').length).toBe(0);
  });

  it('asks again when the item has been saved', async () => {
    const { fixture, element } = await render({ reload: 0 });
    await vi.waitFor(() => expect(textOf(element)).toContain('SED-S003'));
    expect(suppliersOf).toHaveBeenCalledTimes(1);

    answer({ basis: 'item', suppliers: [{ id: 9, code: 'SED-S009', name: 'Ninth Trading' }] });
    fixture.componentRef.setInput('reload', 1);
    fixture.detectChanges();

    await vi.waitFor(() => expect(textOf(element)).toContain('SED-S009'));
    expect(suppliersOf).toHaveBeenCalledTimes(2);
  });

  it('says that what it shows is as the item was last saved, while the suppliers named above have been changed', async () => {
    const { fixture, element } = await render({ unsaved: false });
    await vi.waitFor(() => expect(textOf(element)).toContain('SED-S003'));
    expect(textOf(element)).not.toContain('as the item was last saved');

    fixture.componentRef.setInput('unsaved', true);
    fixture.detectChanges();

    expect(textOf(element)).toContain('This is as the item was last saved. It changes when you save.');
  });

  it('has no accessibility violations', async () => {
    const { element } = await render();
    await vi.waitFor(() => expect(textOf(element)).toContain('SED-S003'));

    await expectNoAxeViolations(element);
  });
});
