import { HttpErrorResponse } from '@angular/common/http';
import { Injector } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ManufacturerSearch, type NewItemRequest } from '@erp/core';
import { ModalService, PERMISSION_CHECKER } from '@erp/ui';
import { of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf } from '../../../../testing/dom';
import { chipsOf } from '../../../../testing/multi-select';
import { createItem } from './item-creator';
import { itemModal } from './item-modal';
import type { ItemDetail } from './item-models';
import { ItemsApi } from './items-api';

const SAVED: ItemDetail = {
  id: 41,
  code: 'ITM-00007',
  productGroupCode: '122010',
  adnocMaterialNumber: null,
  name: 'BREATHER, OLTC, POWER TRANSFORMER',
  specification: 'Class: BREATHER',
  productGroupId: null,
  mainGroup: null,
  subGroup: null,
  unitId: 3,
  unit: 'KG',
  manufacturerIds: [7],
  manufacturers: [{ id: 7, name: 'Bolt & Co' }],
  manufacturerPartNumber: 'EC2DA',
  isActive: true,
  customerCodes: [{ id: 5, customerId: 11, customerCode: 'SED-C001', customerName: 'Acme Energy LLC', materialNumber: '120013161910' }],
  suppliers: [],
  isDeleted: false,
  createdAt: '2026-12-13T09:00:00Z',
  modifiedAt: null,
  version: 1,
};

const request = (overrides: Partial<NewItemRequest> = {}): NewItemRequest => ({
  title: 'Add item 2 of 5',
  description: "For line 3 of the customer's RFQ 6000158172. Fill in what is missing, then save.",
  name: 'BREATHER, OLTC, POWER TRANSFORMER',
  specification: 'Class: BREATHER',
  unitId: 3,
  manufacturerId: 7,
  manufacturerName: 'COMEM S.p.A.: ITALY',
  manufacturerPartNumber: 'EC2DA',
  customerNumber: { customerId: 11, customerCode: 'SED-C001', customerName: 'Acme Energy LLC', materialNumber: '120013161910' },
  ...overrides,
});

describe('createItem', () => {
  const create = vi.fn();
  const nextCode = vi.fn();
  /** What the server says the manufacturer the request names is called, which the window asks for by its id. */
  const byIds = vi.fn();

  beforeEach(() => {
    create.mockReset().mockReturnValue(of(SAVED));
    nextCode.mockReset().mockReturnValue(of('ITM-00007'));
    byIds.mockReset().mockReturnValue(of([{ id: 7, code: null, name: 'Bolt & Co', countryCode: null }]));
    TestBed.configureTestingModule({
      providers: [
        {
          provide: ItemsApi,
          useValue: {
            create,
            nextCode,
            productGroups: () =>
              of([
                { id: 4, level: 'main', number: '12', description: 'Fasteners', mainGroup: null },
              ]),
            units: () => of([{ id: 3, code: 'KG', name: 'Kilogram' }]),
            customers: () => of([{ id: 11, code: 'SED-C001', name: 'Acme Energy LLC' }]),
            supplierIds: () => of([{ id: 3, code: 'SED-S003' }]),
            suppliersOf: () => of({ basis: null, suppliers: [] }),
          },
        },
        {
          provide: ManufacturerSearch,
          useValue: { selectSearch: () => of([]), byIds, search: () => of([]) },
        },
        { provide: PERMISSION_CHECKER, useValue: { can: () => true } },
      ],
    });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  const opened = async () => {
    await vi.waitFor(() => expect(dialog()?.querySelector('form') ?? null).not.toBeNull());
    return dialog();
  };

  it('opens the item\'s own window, called what the request says, with where the item comes from under it', async () => {
    void createItem(TestBed.inject(Injector), request());

    const window = await opened();

    expect(textOf(window.querySelector('h2') as Element)).toContain('Add item 2 of 5');
    expect(textOf(window)).toContain("For line 3 of the customer's RFQ 6000158172. Fill in what is missing, then save.");
    for (const tab of ['Details', 'Customer part numbers', 'Suppliers']) {
      expect(textOf(window)).toContain(tab);
    }
  });

  it('starts the window with what the request says', async () => {
    void createItem(TestBed.inject(Injector), request({ name: 'Gauge, level', manufacturerPartNumber: 'LG-1' }));

    const window = await opened();

    expect(fieldByLabel(window, 'Name').value).toBe('Gauge, level');
    expect(fieldByLabel(window, 'Manufacturer part number').value).toBe('LG-1');
    await vi.waitFor(() => expect(fieldByLabel(window, 'Item ID').value).toBe('ITM-00007'));
  });

  it('starts the Manufacturers box with the one the request names, called as the server calls it, and saves it as the item\'s manufacturers', async () => {
    const made = createItem(TestBed.inject(Injector), request());
    const window = await opened();
    await vi.waitFor(() => expect(fieldByLabel(window, 'Item ID').value).toBe('ITM-00007'));

    expect(chipsOf(window, 'Manufacturers')).toEqual(['Bolt & Co']);
    expect(byIds).toHaveBeenCalledExactlyOnceWith([7]);
    expect(textOf(window)).not.toContain('The file names the manufacturer');
    buttonByName(window, 'Save').click();
    await made;

    expect(create.mock.calls[0][0]).toMatchObject({ manufacturerIds: [7], manufacturerPartNumber: 'EC2DA' });
  });

  it('starts the Manufacturers box empty, and says why, when none of the company\'s manufacturers goes by the name the request gives', async () => {
    const made = createItem(TestBed.inject(Injector), request({ manufacturerId: null, manufacturerName: 'Nobody Ltd' }));
    const window = await opened();
    await vi.waitFor(() => expect(fieldByLabel(window, 'Item ID').value).toBe('ITM-00007'));

    expect(chipsOf(window, 'Manufacturers')).toEqual([]);
    expect(textOf(window)).toContain('The file names the manufacturer "Nobody Ltd", which none of your manufacturers goes by, so none is chosen.');
    expect(byIds).not.toHaveBeenCalled();
    buttonByName(window, 'Save').click();
    await made;

    expect(create.mock.calls[0][0]).toMatchObject({ manufacturerIds: [] });
  });

  it('has no Save and New: whoever asked opens the next window', async () => {
    void createItem(TestBed.inject(Injector), request());

    const window = await opened();

    expect(() => buttonByName(window, 'Save and New')).toThrow();
    expect(buttonByName(window, 'Save')).toBeTruthy();
    expect(itemModal.saveAndNew).toBe(true);
  });

  it('resolves to the item the person saved: its id, its ID and its name', async () => {
    const made = createItem(TestBed.inject(Injector), request());
    const window = await opened();
    await vi.waitFor(() => expect(fieldByLabel(window, 'Item ID').value).toBe('ITM-00007'));

    buttonByName(window, 'Save').click();

    expect(await made).toEqual({ id: 41, code: 'ITM-00007', name: 'BREATHER, OLTC, POWER TRANSFORMER' });
    expect(create).toHaveBeenCalledTimes(1);
  });

  it('resolves to nothing when the window is closed without saving, and saves nothing', async () => {
    const made = createItem(TestBed.inject(Injector), request());
    const window = await opened();

    buttonByName(window, 'Cancel').click();

    expect(await made).toBeUndefined();
    expect(create).not.toHaveBeenCalled();
  });

  it('keeps the window open when the server refuses the item, and resolves when it is saved at last', async () => {
    create
      .mockReset()
      .mockReturnValueOnce(throwError(() => new HttpErrorResponse({ status: 409, error: { title: 'Conflict', status: 409, detail: 'The ID is taken.', code: 'item.code_taken' } })))
      .mockReturnValueOnce(of(SAVED));
    let settled = false;
    const made = createItem(TestBed.inject(Injector), request()).then((item) => {
      settled = true;
      return item;
    });
    const window = await opened();
    await vi.waitFor(() => expect(fieldByLabel(window, 'Item ID').value).toBe('ITM-00007'));

    buttonByName(window, 'Save').click();
    await vi.waitFor(() => expect(create).toHaveBeenCalledTimes(1));
    await vi.waitFor(() => expect(textOf(window)).toContain('The ID is taken.'));
    expect(settled).toBe(false);
    expect(dialog()).not.toBeNull();

    buttonByName(window, 'Save').click();
    expect(await made).toMatchObject({ id: 41 });
    expect(create).toHaveBeenCalledTimes(2);
  });

  it('starts each window with its own request, so that the next item is not the one before', async () => {
    const first = createItem(TestBed.inject(Injector), request({ name: 'First item' }));
    const one = await opened();
    expect(fieldByLabel(one, 'Name').value).toBe('First item');
    buttonByName(one, 'Cancel').click();
    await first;
    await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).toBeNull());

    void createItem(TestBed.inject(Injector), request({ title: 'Add item 3 of 5', name: 'Second item' }));

    const two = await opened();
    expect(fieldByLabel(two, 'Name').value).toBe('Second item');
    expect(textOf(two.querySelector('h2') as Element)).toContain('Add item 3 of 5');
  });

  it('has no accessibility violations', async () => {
    void createItem(TestBed.inject(Injector), request());

    await expectNoAxeViolations(await opened());
  });
});
