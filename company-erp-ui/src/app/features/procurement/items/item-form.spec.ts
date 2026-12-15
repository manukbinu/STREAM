import { HttpErrorResponse } from '@angular/common/http';
import { Injector } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ManufacturerSearch, type ManufacturerChoice, type NewItemRequest } from '@erp/core';
import { ModalService, PERMISSION_CHECKER, type RecordModalData, type SelectOption } from '@erp/ui';
import { Subject, lastValueFrom, of, throwError, type Observable } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { chooseOption } from '../../../../testing/financial';
import { chooseFromLookup } from '../../../../testing/lookup';
import { chipsOf, chooseAll, chooseMany, clearAll, multiSelectByLabel, optionsOf } from '../../../../testing/multi-select';
import { ItemForm } from './item-form';
import { itemModal } from './item-modal';
import type { ItemDetail } from './item-models';
import { ITEM_START } from './item-start';
import { ItemsApi } from './items-api';

const ITEM: ItemDetail = {
  id: 7,
  code: 'SED-I001',
  productGroupCode: '122010',
  adnocMaterialNumber: '120013162014',
  name: 'Hex bolt M8',
  specification: 'Stainless steel, 40 mm.',
  productGroupId: 8,
  mainGroup: { id: 4, number: '12', description: 'Fasteners' },
  subGroup: { id: 8, number: '1210', description: 'Bolts' },
  unitId: 2,
  unit: 'PCS',
  manufacturerIds: [6],
  manufacturers: [{ id: 6, name: '29010420 · Acme Fasteners' }],
  manufacturerPartNumber: 'AF-100',
  isActive: true,
  customerCodes: [{ id: 31, customerId: 11, customerCode: 'SED-C001', customerName: 'Acme Energy LLC', materialNumber: 'AE-100' }],
  suppliers: [{ id: 3, code: 'SED-S003', approvals: [{ manufacturerId: 6, manufacturer: '29010420 · Acme Fasteners', remarks: 'Migrated' }] }],
  isDeleted: false,
  createdAt: '2026-12-01T09:00:00Z',
  modifiedAt: null,
  version: 41,
};

/** The main groups and sub groups the company offers, as the server lists them. */
const GROUPS = [
  { id: 4, level: 'main', number: '12', description: 'Fasteners', mainGroup: null },
  { id: 5, level: 'main', number: '14', description: 'Pipes', mainGroup: null },
  {
    id: 8,
    level: 'sub',
    number: '1210',
    description: 'Bolts',
    mainGroup: { id: 4, number: '12', description: 'Fasteners' },
  },
  {
    id: 9,
    level: 'sub',
    number: '1220',
    description: 'Nuts',
    mainGroup: { id: 4, number: '12', description: 'Fasteners' },
  },
  {
    id: 10,
    level: 'sub',
    number: '1410',
    description: 'Steel pipes',
    mainGroup: { id: 5, number: '14', description: 'Pipes' },
  },
];

const refusal = (status: number, error: unknown) =>
  throwError(() => new HttpErrorResponse({ status, error }));

/** What a customer's file said of an item the company does not have: the item's window is opened with it by another screen. */
const START: NewItemRequest = {
  title: 'Add item 2 of 5',
  description: "For line 3 of the customer's RFQ 6000158172. Fill in what is missing, then save.",
  name: 'BREATHER, OLTC, POWER TRANSFORMER',
  specification: 'Class: BREATHER\nDehydrating breather, 2.5 kg.',
  unitId: 3,
  manufacturerId: 7,
  manufacturerName: 'Bolt & Co: ITALY',
  manufacturerPartNumber: 'EC2DA',
  customerNumber: { customerId: 11, customerCode: 'SED-C001', customerName: 'Acme Energy LLC', materialNumber: '120013161910' },
};

describe('ItemForm', () => {
  const create = vi.fn();
  const update = vi.fn();
  const nextCode = vi.fn();
  const productGroups = vi.fn();
  const units = vi.fn();
  /**
   * What `ManufacturerSearch` does for the Manufacturers box: the options of its list for what was typed, the manufacturers the window started with named by their ids, and the plain
   * search that tells whether two go by one name.
   */
  const findManufacturers = vi.fn<(term: string) => Observable<readonly SelectOption<number>[]>>();
  const manufacturerByIds = vi.fn<(ids: readonly number[]) => Observable<readonly ManufacturerChoice[]>>();
  const searchManufacturers = vi.fn();
  const customers = vi.fn();
  /** The suppliers a person can name, as the server finds them for what was typed, by ID only. */
  const supplierIds = vi.fn();
  /** The manufacturers a supplier deals in, which is what it can be approved for. */
  const manufacturersOfSupplier = vi.fn();
  const suppliersOf = vi.fn();

  beforeEach(() => {
    create.mockReset();
    update.mockReset();
    nextCode.mockReset().mockReturnValue(of('SED-I002'));
    productGroups.mockReset().mockReturnValue(of(GROUPS));
    units.mockReset().mockReturnValue(
      of([
        { id: 2, code: 'PCS', name: 'Pieces' },
        { id: 3, code: 'KG', name: 'Kilogram' },
      ]),
    );
    const MAKERS: readonly ManufacturerChoice[] = [
      { id: 6, code: '29010420', name: 'Acme Fasteners', countryCode: 'DE' },
      { id: 7, code: null, name: 'Bolt & Co', countryCode: null },
    ];
    const optionOf = (maker: ManufacturerChoice): SelectOption<number> => ({ value: maker.id, label: maker.code ? `${maker.code} · ${maker.name}` : maker.name });
    findManufacturers.mockReset().mockImplementation((term) => of(MAKERS.filter((maker) => maker.name.toLowerCase().includes(term.toLowerCase())).map(optionOf)));
    manufacturerByIds.mockReset().mockImplementation((ids) => of(MAKERS.filter((maker) => ids.includes(maker.id))));
    searchManufacturers.mockReset().mockReturnValue(of([]));
    customers.mockReset().mockReturnValue(
      of([
        { id: 11, code: 'SED-C001', name: 'Acme Energy LLC' },
        { id: 12, code: 'SED-C002', name: 'Northwind Power' },
      ]),
    );
    const SUPPLIER_IDS = [
      { id: 3, code: 'SED-S003' },
      { id: 4, code: 'SED-S004' },
    ];
    supplierIds.mockReset().mockImplementation((search = '') => of(SUPPLIER_IDS.filter((supplier) => supplier.code.toLowerCase().includes(search.toLowerCase()))));
    manufacturersOfSupplier.mockReset().mockReturnValue(
      of([
        { id: 6, code: '29010420', name: 'Acme Fasteners', countryCode: 'DE' },
        { id: 7, code: null, name: 'Bolt & Co', countryCode: null },
      ]),
    );
    suppliersOf.mockReset().mockReturnValue(of({ basis: 'item', suppliers: [{ id: 3, code: 'SED-S003' }] }));
    TestBed.configureTestingModule({
      providers: [
        {
          provide: ItemsApi,
          useValue: {
            create,
            update,
            nextCode,
            productGroups,
            units,
            customers,
            supplierIds,
            manufacturersOfSupplier,
            suppliersOf,
          },
        },
        { provide: ManufacturerSearch, useValue: { selectSearch: findManufacturers, byIds: manufacturerByIds, search: searchManufacturers } },
        { provide: PERMISSION_CHECKER, useValue: { can: () => true } },
      ],
    });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  /** The window on top: the small one over the item's, while one is open. */
  const topDialog = () => [...document.querySelectorAll<HTMLElement>('[role="dialog"]')].at(-1) as HTMLElement;
  const field = (label: string) => fieldByLabel(dialog(), label);
  const toggle = () => dialog().querySelector<HTMLInputElement>('input[role="switch"]') as HTMLInputElement;
  const tab = (name: string) => [...dialog().querySelectorAll<HTMLButtonElement>('[role="tab"]')].find((each) => textOf(each).startsWith(name)) as HTMLButtonElement;
  const showTab = (name: string) => tab(name).click();
  const selectedTab = () => textOf(dialog().querySelector('[role="tab"][aria-selected="true"]') as Element);

  async function open(mode: 'create' | 'edit' | 'view', record: ItemDetail | null = null, saveAndNew = false) {
    const ref = TestBed.inject(ModalService).open<ItemForm, ItemDetail, RecordModalData<ItemDetail>>(ItemForm, {
      title: 'Item',
      mode,
      size: 'xl',
      saveAndNew,
      data: { id: record?.id ?? null, record },
    });
    await vi.waitFor(() => expect(dialog().querySelector('form')).not.toBeNull());
    return ref;
  }

  /** The window as another screen opens it for an item a customer's file named: the same form, started with what the file said. */
  async function openStarted(start: NewItemRequest) {
    const injector = Injector.create({ providers: [{ provide: ITEM_START, useValue: start }], parent: TestBed.inject(Injector) });
    const ref = TestBed.inject(ModalService).open<ItemForm, ItemDetail, RecordModalData<ItemDetail>>(ItemForm, {
      title: start.title,
      mode: 'create',
      size: 'xl',
      data: { id: null, record: null },
      injector,
    });
    await vi.waitFor(() => expect(dialog().querySelector('form')).not.toBeNull());
    return ref;
  }

  it('is a window for tabs, with Save and New offered when an item is added from the list', () => {
    expect(itemModal.size).toBe('xl');
    expect(itemModal.saveAndNew).toBe(true);
    expect(itemModal.header('view', ITEM)).toMatchObject({ title: 'Item', recordLabel: 'SED-I001' });
    expect(itemModal.header('create', null).title).toBe('Add item');
  });

  describe('a new item', () => {
    it('starts active, with the next free ID filled in, on three tabs', async () => {
      await open('create');

      expect(toggle().checked).toBe(true);
      await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));
      expect(textOf(dialog())).toContain('The next free number. You can change it.');
      for (const name of ['Details', 'Customer part numbers', 'Suppliers']) {
        expect(textOf(dialog())).toContain(name);
      }
      expect(selectedTab()).toContain('Details');
      expect(nextCode).toHaveBeenCalledTimes(1);
    });

    it('leaves the ID to be typed when there is none to follow yet', async () => {
      nextCode.mockReturnValue(of(null));
      await open('create');

      expect(field('Item ID').value).toBe('');
      expect(textOf(dialog())).toContain('Up to 30 letters, digits, hyphens or underscores.');
    });

    it('leaves the ID to be typed when the proposal cannot be had', async () => {
      nextCode.mockReturnValue(refusal(500, { code: 'server.error', detail: 'Failed.' }));
      await open('create');

      expect(field('Item ID').value).toBe('');
    });

    it('does not overwrite an ID that has been typed while the proposal was on its way', async () => {
      const proposal = new Subject<string | null>();
      nextCode.mockReturnValue(proposal);
      await open('create');

      typeInto(field('Item ID'), 'MY-ITEM');
      proposal.next('SED-I002');

      expect(field('Item ID').value).toBe('MY-ITEM');
    });

    it('asks for an ID and a name, and shows the tab that holds what is missing', async () => {
      nextCode.mockReturnValue(of(null));
      await open('create');
      showTab('Suppliers');

      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(textOf(dialog())).toContain('Item ID is required.'));
      expect(textOf(dialog())).toContain('Name is required.');
      expect(selectedTab()).toContain('Details');
      expect(create).not.toHaveBeenCalled();
    });

    it('does not take an ID with a space in it, or one that is too long', async () => {
      nextCode.mockReturnValue(of(null));
      await open('create');
      typeInto(field('Name'), 'Hex bolt');

      typeInto(field('Item ID'), 'SED I1');
      buttonByName(dialog(), 'Save').click();
      await vi.waitFor(() => expect(textOf(dialog())).toContain('Item ID is not in the expected format.'));

      typeInto(field('Item ID'), 'A'.repeat(31));
      await vi.waitFor(() => expect(textOf(dialog())).toContain('Item ID must be at most 30 characters.'));
      expect(create).not.toHaveBeenCalled();
    });

    it('does not take a name, a part number or a specification that is too long', async () => {
      await open('create');

      typeInto(field('Name'), 'N'.repeat(201));
      typeInto(field('Manufacturer part number'), 'P'.repeat(101));
      typeInto(field('Specification'), 'S'.repeat(4001));
      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(textOf(dialog())).toContain('Name must be at most 200 characters.'));
      expect(textOf(dialog())).toContain('Manufacturer part number must be at most 100 characters.');
      expect(textOf(dialog())).toContain('Specification must be at most 4000 characters.');
      expect(create).not.toHaveBeenCalled();
    });

    it('sends an item with nothing chosen: no group or unit, and every list empty', async () => {
      create.mockReturnValue(of(ITEM));
      const ref = await open('create');
      await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));

      typeInto(field('Name'), '  Hex bolt  ');
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(create).toHaveBeenCalledWith({
        code: 'SED-I002',
        productGroupCode: null,
        adnocMaterialNumber: null,
        name: 'Hex bolt',
        specification: null,
        productGroupId: null,
        unitId: null,
        manufacturerIds: [],
        manufacturerPartNumber: null,
        isActive: true,
        customerCodes: [],
        suppliers: [],
      });
    });

    it('offers the main groups, the sub groups of the one chosen, the units and the manufacturers, and sends the sub group chosen', async () => {
      create.mockReturnValue(of(ITEM));
      const ref = await open('create');
      await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));

      typeInto(field('Name'), 'Hex bolt');
      typeInto(field('Specification'), '  Stainless steel.\nM8 x 40.  ');
      await chooseOption(dialog(), 'Main group', 'Pipes');
      await chooseOption(dialog(), 'Sub group', 'Steel pipes');
      await chooseOption(dialog(), 'Unit of measure', 'KG');
      await chooseMany(dialog(), 'Manufacturers', 'Bolt & Co');
      typeInto(field('Manufacturer part number'), ' BC-9 ');
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(create.mock.calls[0][0]).toMatchObject({
        specification: 'Stainless steel.\nM8 x 40.',
        productGroupId: 10,
        unitId: 3,
        manufacturerIds: [7],
        manufacturerPartNumber: 'BC-9',
      });
    });

    const subGroupTrigger = () =>
      [...dialog().querySelectorAll<HTMLButtonElement>('button[role="combobox"]')].find((each) =>
        textOf(each.closest('erp-select') as HTMLElement).startsWith('Sub group'),
      );
    const shownOptions = () =>
      [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="option"]')].map(
        (option) => textOf(option),
      );

    it('offers the sub groups of the main group chosen and no others', async () => {
      await open('create');
      await chooseOption(dialog(), 'Main group', 'Fasteners');

      subGroupTrigger()?.click();

      await vi.waitFor(() => expect(shownOptions()).toHaveLength(2));
      expect(shownOptions()).toEqual(['1210 — Bolts', '1220 — Nuts']);
    });

    it('offers no sub group until a main group is chosen, and says so', async () => {
      await open('create');

      subGroupTrigger()?.click();

      await vi.waitFor(() =>
        expect(textOf(document.querySelector('.cdk-overlay-container') as HTMLElement)).toContain(
          'Choose a main group first.',
        ),
      );
      expect(shownOptions()).toEqual([]);
    });

    it('sends the main group alone when no sub group is chosen', async () => {
      create.mockReturnValue(of(ITEM));
      const ref = await open('create');
      await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));

      typeInto(field('Name'), 'Hex bolt');
      await chooseOption(dialog(), 'Main group', 'Pipes');
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(create.mock.calls[0][0]).toMatchObject({ productGroupId: 5 });
    });

    it('leaves the sub group empty when another main group is chosen', async () => {
      create.mockReturnValue(of(ITEM));
      const ref = await open('create');
      await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));

      typeInto(field('Name'), 'Hex bolt');
      await chooseOption(dialog(), 'Main group', 'Fasteners');
      await chooseOption(dialog(), 'Sub group', 'Nuts');
      await chooseOption(dialog(), 'Main group', 'Pipes');
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(create.mock.calls[0][0]).toMatchObject({ productGroupId: 5 });
    });

    it('offers a unit by its code, with its name beside it', async () => {
      await open('create');

      const trigger = [...dialog().querySelectorAll<HTMLButtonElement>('button[role="combobox"]')].find((each) => textOf(each.closest('erp-select') as HTMLElement).startsWith('Unit of measure'));
      trigger?.click();
      await vi.waitFor(() => expect(document.querySelectorAll('.cdk-overlay-container [role="option"]').length).toBe(2));

      const options = [...document.querySelectorAll('.cdk-overlay-container [role="option"]')];
      expect(options.map((option) => textOf(option.querySelector('.option-label') as Element))).toEqual(['PCS', 'KG']);
      expect(options.map((option) => textOf(option.querySelector('.option-description') as Element))).toEqual(['Pieces', 'Kilogram']);
    });

    it('starts over after Save and New, on its first tab, with the next ID', async () => {
      create.mockReturnValue(of(ITEM));
      nextCode.mockReturnValueOnce(of('SED-I002')).mockReturnValue(of('SED-I003'));
      await open('create', null, true);
      await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));

      typeInto(field('Name'), 'Hex bolt');
      await chooseMany(dialog(), 'Manufacturers', 'Bolt & Co');
      showTab('Suppliers');
      // A person's typing is on the screen before they can press anything.
      TestBed.tick();
      buttonByName(dialog(), 'Save and New').click();

      await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I003'));
      expect(field('Name').value).toBe('');
      expect(chipsOf(dialog(), 'Manufacturers')).toEqual([]);
      expect(selectedTab()).toContain('Details');
      expect(create).toHaveBeenCalledTimes(1);
      expect(create.mock.calls[0][0].manufacturerIds).toEqual([7]);
    });

    it('does not say who would be asked about an item that is not saved', async () => {
      await open('create');

      expect(textOf(dialog())).not.toContain('Who is asked about this item');
      expect(suppliersOf).not.toHaveBeenCalled();
    });

    it('finds a supplier by searching its ID, asks for no more than it is searched for, and shows it by its ID and nothing else', async () => {
      await open('create');
      expect(supplierIds).not.toHaveBeenCalled();

      await chooseFromLookup(dialog(), 'Name a supplier for this item', 's004', 'SED-S004');

      expect(supplierIds).toHaveBeenCalledWith('s004');
      await vi.waitFor(() => expect(textOf(dialog().querySelector('erp-item-supplier-rows') as Element)).toContain('SED-S004'));
      expect(textOf(dialog().querySelector('erp-item-supplier-rows') as Element)).toContain('Not stated');
    });

    it('sends the suppliers that were named, each with the whole list of what it is approved for (none yet), in the order they were named', async () => {
      create.mockReturnValue(of(ITEM));
      const ref = await open('create');
      await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));
      typeInto(field('Name'), 'Hex bolt');

      await chooseFromLookup(dialog(), 'Name a supplier for this item', 'S004', 'SED-S004');
      await vi.waitFor(() => expect(textOf(tab('Suppliers'))).toBe('Suppliers 1'));
      await chooseFromLookup(dialog(), 'Name a supplier for this item', 'S003', 'SED-S003');
      await vi.waitFor(() => expect(textOf(tab('Suppliers'))).toBe('Suppliers 2'));
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(create.mock.calls[0][0].suppliers).toEqual([
        { supplierId: 4, approvals: [] },
        { supplierId: 3, approvals: [] },
      ]);
      // The plain list of ids is not sent any more: the server would take the other for it.
      expect('supplierIds' in create.mock.calls[0][0]).toBe(false);
    });

    it('is told how many suppliers and customer part numbers it has, on their tabs', async () => {
      await open('create');
      expect(textOf(tab('Suppliers'))).toBe('Suppliers');

      await chooseFromLookup(dialog(), 'Name a supplier for this item', 'S003', 'SED-S003');

      await vi.waitFor(() => expect(textOf(tab('Suppliers'))).toBe('Suppliers 1'));
    });
  });

  describe('an item a customer\'s file named', () => {
    it('starts with what the file said, the next free ID, and nothing else chosen, and sends it as it is when it is saved', async () => {
      create.mockReturnValue(of(ITEM));
      const ref = await openStarted(START);
      await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));

      expect(field('Name').value).toBe('BREATHER, OLTC, POWER TRANSFORMER');
      expect(field('Specification').value).toBe('Class: BREATHER\nDehydrating breather, 2.5 kg.');
      expect(field('Manufacturer part number').value).toBe('EC2DA');
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(create).toHaveBeenCalledWith({
        code: 'SED-I002',
        productGroupCode: null,
        adnocMaterialNumber: null,
        name: 'BREATHER, OLTC, POWER TRANSFORMER',
        specification: 'Class: BREATHER\nDehydrating breather, 2.5 kg.',
        productGroupId: null,
        unitId: 3,
        manufacturerIds: [7],
        manufacturerPartNumber: 'EC2DA',
        isActive: true,
        customerCodes: [{ customerId: 11, materialNumber: '120013161910' }],
        suppliers: [],
      });
    });

    it('shows the unit and the manufacturer it was started with once they are offered', async () => {
      await openStarted(START);

      await vi.waitFor(() => expect(textOf(dialog())).toContain('KG'));
      await vi.waitFor(() => expect(chipsOf(dialog(), 'Manufacturers')).toEqual(['Bolt & Co']));
      // The file's manufacturer is named by asking the server for its id, once.
      expect(manufacturerByIds).toHaveBeenCalledExactlyOnceWith([7]);
    });

    it('says that the manufacturer is loading while the server is naming it, and not its bare id', async () => {
      const naming = new Subject<readonly ManufacturerChoice[]>();
      manufacturerByIds.mockReturnValue(naming);
      await openStarted(START);
      await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));

      expect(chipsOf(dialog(), 'Manufacturers')).toEqual([]);
      expect(textOf(multiSelectByLabel(dialog(), 'Manufacturers'))).toContain('Loading');
      expect(textOf(multiSelectByLabel(dialog(), 'Manufacturers'))).not.toMatch(/(^|\s)7(\s|$)/);

      naming.next([{ id: 7, code: null, name: 'Bolt & Co', countryCode: null }]);
      naming.complete();

      await vi.waitFor(() => expect(chipsOf(dialog(), 'Manufacturers')).toEqual(['Bolt & Co']));
      expect(textOf(multiSelectByLabel(dialog(), 'Manufacturers'))).not.toContain('Loading');
    });

    it('goes on with the manufacturer of the file, by its id, when the server cannot name it, and saves it', async () => {
      create.mockReturnValue(of(ITEM));
      manufacturerByIds.mockReturnValue(refusal(500, { code: 'server.error', detail: 'Failed.' }));
      const ref = await openStarted(START);
      await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));

      await vi.waitFor(() => expect(chipsOf(dialog(), 'Manufacturers')).toEqual(['7']));
      expect(multiSelectByLabel(dialog(), 'Manufacturers').querySelector('li.chip')?.hasAttribute('data-unknown')).toBe(true);
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(create.mock.calls[0][0]).toMatchObject({ manufacturerIds: [7] });
    });

    it('lets the person add manufacturers to the one the file named, which stays first, and take it away', async () => {
      create.mockReturnValue(of(ITEM));
      const ref = await openStarted(START);
      await vi.waitFor(() => expect(chipsOf(dialog(), 'Manufacturers')).toEqual(['Bolt & Co']));

      await chooseMany(dialog(), 'Manufacturers', 'Acme Fasteners');
      expect(chipsOf(dialog(), 'Manufacturers')).toEqual(['Bolt & Co', '29010420 · Acme Fasteners']);
      dialog().querySelector<HTMLButtonElement>('button[aria-label="Remove Bolt & Co"]')?.click();
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(create.mock.calls[0][0]).toMatchObject({ manufacturerIds: [6] });
    });

    it('lists the customer\'s number for the item on the tab of the customers\' part numbers', async () => {
      await openStarted(START);

      showTab('Customer part numbers');

      await vi.waitFor(() => expect(textOf(dialog())).toContain('120013161910'));
      expect(textOf(dialog())).toContain('SED-C001');
      expect(textOf(tab('Customer part numbers'))).toContain('1');
    });

    it('leaves the suppliers, and the groups, for the person to choose', async () => {
      await openStarted(START);
      await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));

      showTab('Suppliers');

      await vi.waitFor(() => expect(textOf(dialog())).toContain('Name a supplier for this item'));
      expect(textOf(dialog())).toContain('No supplier named');
    });

    it('keeps what the person types over what the file said', async () => {
      create.mockReturnValue(of(ITEM));
      const ref = await openStarted(START);
      await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));

      typeInto(field('Name'), 'Dehydrating breather');
      await chooseOption(dialog(), 'Main group', 'Pipes');
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(create.mock.calls[0][0]).toMatchObject({
        name: 'Dehydrating breather',
        productGroupId: 5,
        unitId: 3,
        manufacturerIds: [7],
      });
    });

    it('says nothing of the manufacturer when one of the company\'s was found for it', async () => {
      await openStarted(START);
      await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));

      expect(textOf(dialog())).not.toContain('The file names the manufacturer');
    });

    it('says above the form when the file names a manufacturer that none of the company\'s goes by, and chooses none', async () => {
      create.mockReturnValue(of(ITEM));
      const ref = await openStarted({ ...START, manufacturerId: null, manufacturerName: 'Nobody Ltd' });
      await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));

      expect(textOf(dialog())).toContain('The file names the manufacturer "Nobody Ltd", which none of your manufacturers goes by, so none is chosen.');
      expect(chipsOf(dialog(), 'Manufacturers')).toEqual([]);
      // It asked the server for the name, to tell none from several; nothing is named by its id, because none was found.
      expect(searchManufacturers).toHaveBeenCalledWith('Nobody Ltd');
      expect(manufacturerByIds).not.toHaveBeenCalled();
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);
      expect(create.mock.calls[0][0]).toMatchObject({ manufacturerIds: [] });
    });

    it('says that more than one of the company\'s manufacturers goes by the name when two have exactly that name, and chooses none', async () => {
      create.mockReturnValue(of(ITEM));
      searchManufacturers.mockReturnValue(
        of([
          { id: 21, code: '29019001', name: 'Nobody Ltd', countryCode: 'GB' },
          { id: 22, code: '29019002', name: 'NOBODY  ltd', countryCode: 'IN' },
          { id: 23, code: '29019003', name: 'Nobody Ltd Holdings', countryCode: null },
        ]),
      );
      const ref = await openStarted({ ...START, manufacturerId: null, manufacturerName: 'Nobody Ltd' });

      await vi.waitFor(() => expect(textOf(dialog())).toContain('more than one of your manufacturers goes by this name'));
      expect(textOf(dialog())).toContain('The file names the manufacturer "Nobody Ltd", and more than one of your manufacturers goes by this name, so none is chosen. Choose one, or leave it empty.');
      expect(textOf(dialog())).not.toContain('which none of your manufacturers goes by');
      expect(chipsOf(dialog(), 'Manufacturers')).toEqual([]);

      await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);
      expect(create.mock.calls[0][0]).toMatchObject({ manufacturerIds: [] });
    });

    it('goes on saying that none goes by the name when the server finds one with exactly that name, or only others that contain it', async () => {
      searchManufacturers.mockReturnValue(
        of([
          { id: 21, code: '29019001', name: 'Nobody Ltd', countryCode: 'GB' },
          { id: 23, code: '29019003', name: 'Nobody Ltd Holdings', countryCode: null },
        ]),
      );
      await openStarted({ ...START, manufacturerId: null, manufacturerName: 'Nobody Ltd' });
      await vi.waitFor(() => expect(searchManufacturers).toHaveBeenCalled());

      expect(textOf(dialog())).toContain('which none of your manufacturers goes by');
      expect(textOf(dialog())).not.toContain('more than one');
    });

    it('goes on saying that none goes by the name when the server cannot be asked', async () => {
      searchManufacturers.mockReturnValue(refusal(500, { code: 'server.error', detail: 'Failed.' }));
      await openStarted({ ...START, manufacturerId: null, manufacturerName: 'Nobody Ltd' });
      await vi.waitFor(() => expect(searchManufacturers).toHaveBeenCalled());

      expect(textOf(dialog())).toContain('which none of your manufacturers goes by');
    });

    it('does not ask the server for a name when the file\'s manufacturer was found, or when the file names none', async () => {
      await openStarted(START);
      await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));
      TestBed.inject(ModalService).closeAll();
      await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).toBeNull());
      manufacturerByIds.mockClear();

      await openStarted({ ...START, manufacturerId: null, manufacturerName: null });
      await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));

      expect(searchManufacturers).not.toHaveBeenCalled();
      // Nor is a manufacturer named by its id when there is none to name.
      expect(manufacturerByIds).not.toHaveBeenCalled();
    });

    it('says nothing of the manufacturer when the file names none', async () => {
      await openStarted({ ...START, manufacturerId: null, manufacturerName: null });
      await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));

      expect(textOf(dialog())).not.toContain('The file names the manufacturer');
    });

    it('starts with no customer number when the file gave none, and with empty boxes where it said nothing', async () => {
      create.mockReturnValue(of(ITEM));
      const ref = await openStarted({ ...START, specification: null, unitId: null, manufacturerPartNumber: null, customerNumber: null });
      await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));

      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(create.mock.calls[0][0]).toMatchObject({ specification: null, unitId: null, manufacturerPartNumber: null, customerCodes: [] });
    });

    it('does not count what the file said as typed: it closes without asking whether to throw it away', async () => {
      const ref = await openStarted(START);
      await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));

      void ref.requestClose();

      await lastValueFrom(ref.closed, { defaultValue: undefined });
      expect(document.querySelector('[role="alertdialog"]')).toBeNull();
    });

    it('is not started with anything when it is opened from the list: there is nothing to start it with', async () => {
      await open('create');
      await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));

      expect(field('Name').value).toBe('');
      expect(textOf(dialog())).not.toContain('The file names the manufacturer');
    });
  });

  describe('a saved item', () => {
    it('shows what it holds, and does not propose an ID', async () => {
      await open('edit', ITEM);

      expect(field('Item ID').value).toBe('SED-I001');
      expect(field('Name').value).toBe('Hex bolt M8');
      expect(field('Specification').value).toBe('Stainless steel, 40 mm.');
      expect(field('Manufacturer part number').value).toBe('AF-100');
      expect(toggle().checked).toBe(true);
      for (const text of ['Fasteners', 'PCS']) {
        expect(textOf(dialog())).toContain(text);
      }
      // The manufacturers are named by the labels the server wrote with the item: nothing is asked.
      expect(chipsOf(dialog(), 'Manufacturers')).toEqual(['29010420 · Acme Fasteners']);
      expect(manufacturerByIds).not.toHaveBeenCalled();
      expect(findManufacturers).not.toHaveBeenCalled();
      const suppliers = textOf(dialog().querySelector('erp-item-supplier-rows') as Element);
      expect(suppliers).toContain('SED-S003');
      expect(suppliers).toContain('29010420 · Acme Fasteners');
      expect(suppliers).toContain('Migrated');
      expect(nextCode).not.toHaveBeenCalled();
    });

    it('sends the whole item with its version', async () => {
      update.mockReturnValue(of(ITEM));
      const ref = await open('edit', ITEM);

      typeInto(field('Name'), 'Hex bolt M8 x 40');
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(update).toHaveBeenCalledWith(7, {
        code: 'SED-I001',
        productGroupCode: '122010',
        adnocMaterialNumber: '120013162014',
        name: 'Hex bolt M8 x 40',
        specification: 'Stainless steel, 40 mm.',
        productGroupId: 8,
        unitId: 2,
        manufacturerIds: [6],
        manufacturerPartNumber: 'AF-100',
        isActive: true,
        customerCodes: [{ customerId: 11, materialNumber: 'AE-100' }],
        suppliers: [{ supplierId: 3, approvals: [{ manufacturerId: 6, remarks: 'Migrated' }] }],
        version: 41,
      });
    });

    it('shows the product group ID apart from the item ID, and saves a change to it without touching the item ID', async () => {
      update.mockReturnValue(of(ITEM));
      const ref = await open('edit', ITEM);

      expect(field('Item ID').value).toBe('SED-I001');
      expect(field('Product group ID').value).toBe('122010');

      typeInto(field('Product group ID'), '122011');
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(update.mock.calls[0][1]).toMatchObject({ code: 'SED-I001', productGroupCode: '122011' });
    });

    it('shows the ADNOC material number as a plain text field and saves a change to it', async () => {
      update.mockReturnValue(of(ITEM));
      const ref = await open('edit', ITEM);

      expect(field('ADNOC Material Number').value).toBe('120013162014');

      typeInto(field('ADNOC Material Number'), '  120013162999 ');
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(update.mock.calls[0][1]).toMatchObject({ adnocMaterialNumber: '120013162999' });
    });

    it('sends an item that was switched off as inactive, and one whose choices were cleared with none', async () => {
      update.mockReturnValue(of(ITEM));
      const ref = await open('edit', ITEM);

      toggle().click();
      for (const clear of dialog().querySelectorAll<HTMLButtonElement>('erp-select .clear button')) {
        clear.click();
      }
      await clearAll(dialog(), 'Manufacturers');
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(update.mock.calls[0][1]).toMatchObject({
        isActive: false,
        productGroupId: null,
        unitId: null,
        manufacturerIds: [],
      });
    });

    it('keeps the groups, unit and manufacturer it has even when they are no longer offered', async () => {
      update.mockReturnValue(of(ITEM));
      const ref = await open('edit', {
        ...ITEM,
        productGroupId: 19,
        mainGroup: { id: 17, number: '90', description: 'Retired main group' },
        subGroup: { id: 19, number: '9010', description: 'Retired sub group' },
        unitId: 8,
        unit: 'OLD',
        manufacturerIds: [12],
        manufacturers: [{ id: 12, name: 'Retired Maker' }],
      });

      for (const text of ['Retired main group', 'Retired sub group', 'OLD']) {
        expect(textOf(dialog())).toContain(text);
      }
      expect(chipsOf(dialog(), 'Manufacturers')).toEqual(['Retired Maker']);
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(update.mock.calls[0][1]).toMatchObject({
        productGroupId: 19,
        unitId: 8,
        manufacturerIds: [12],
      });
    });

    it('keeps the suppliers the item names with what each is approved for, by ID, even when they are no longer active', async () => {
      update.mockReturnValue(of(ITEM));
      const ref = await open('edit', {
        ...ITEM,
        suppliers: [
          { id: 3, code: 'SED-S003', approvals: [{ manufacturerId: null, manufacturer: null, remarks: null }] },
          { id: 9, code: 'SED-S009', approvals: [] },
        ],
      });

      const suppliers = textOf(dialog().querySelector('erp-item-supplier-rows') as Element);
      expect(suppliers).toContain('SED-S003');
      expect(suppliers).toContain('SED-S009');
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(update.mock.calls[0][1].suppliers).toEqual([
        { supplierId: 3, approvals: [{ manufacturerId: null, remarks: null }] },
        { supplierId: 9, approvals: [] },
      ]);
    });

    it('takes every supplier and every customer part number away by sending empty lists', async () => {
      update.mockReturnValue(of(ITEM));
      const ref = await open('edit', ITEM);

      buttonByName(dialog(), 'Remove, SED-S003').click();
      buttonByName(dialog(), 'Remove, SED-C001 AE-100').click();
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(update.mock.calls[0][1]).toMatchObject({ customerCodes: [], suppliers: [] });
    });

    it('says what a supplier is approved for in a small window of its own, and sends it with the item', async () => {
      update.mockReturnValue(of(ITEM));
      const ref = await open('edit', ITEM);

      buttonByName(dialog(), 'Approved for…, SED-S003').click();
      await vi.waitFor(() => expect(document.querySelectorAll('[role="dialog"]').length).toBe(2));
      expect(manufacturersOfSupplier).toHaveBeenCalledWith(3);
      await chooseOption(topDialog(), 'Add what it is approved for', 'Local manufacture');
      const remark = await vi.waitFor(() => {
        const box = topDialog().querySelector<HTMLInputElement>('input[aria-label="Remarks for Local manufacture"]');
        expect(box).not.toBeNull();
        return box as HTMLInputElement;
      });
      typeInto(remark, 'Made in our yard');
      buttonByName(topDialog(), 'Save').click();
      await vi.waitFor(() => expect(document.querySelectorAll('[role="dialog"]').length).toBe(1));

      const suppliers = textOf(dialog().querySelector('erp-item-supplier-rows') as Element);
      expect(suppliers).toContain('Local manufacture');
      expect(suppliers).toContain('Made in our yard');
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(update.mock.calls[0][1].suppliers).toEqual([
        {
          supplierId: 3,
          approvals: [
            { manufacturerId: 6, remarks: 'Migrated' },
            { manufacturerId: null, remarks: 'Made in our yard' },
          ],
        },
      ]);
    });

    it('does not say who is asked again when only what a supplier is approved for was changed: the same suppliers are asked', async () => {
      update.mockReturnValue(of(ITEM));
      await open('edit', ITEM);
      showTab('Suppliers');
      await vi.waitFor(() => expect(textOf(dialog())).toContain('These are the suppliers named on this item.'));

      buttonByName(dialog(), 'Approved for…, SED-S003').click();
      await vi.waitFor(() => expect(document.querySelectorAll('[role="dialog"]').length).toBe(2));
      buttonByName(topDialog(), 'Remove, 29010420 · Acme Fasteners').click();
      buttonByName(topDialog(), 'Save').click();
      await vi.waitFor(() => expect(document.querySelectorAll('[role="dialog"]').length).toBe(1));

      expect(textOf(dialog())).not.toContain('This is as the item was last saved.');
    });

    it('adds a customer part number in its own window, and sends it with the item', async () => {
      update.mockReturnValue(of(ITEM));
      const ref = await open('edit', ITEM);
      showTab('Customer part numbers');

      buttonByName(dialog(), 'Add customer part number').click();
      await vi.waitFor(() => expect(document.querySelectorAll('[role="dialog"]').length).toBe(2));
      await chooseOption(topDialog(), 'Customer', 'SED-C002');
      typeInto(fieldByLabel(topDialog(), 'Customer\'s part number'), 'NW-7');
      buttonByName(topDialog(), 'Save').click();
      await vi.waitFor(() => expect(document.querySelectorAll('[role="dialog"]').length).toBe(1));

      expect(textOf(dialog())).toContain('SED-C002 — Northwind Power');
      expect(textOf(tab('Customer part numbers'))).toBe('Customer part numbers 2');
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(update.mock.calls[0][1].customerCodes).toEqual([
        { customerId: 11, materialNumber: 'AE-100' },
        { customerId: 12, materialNumber: 'NW-7' },
      ]);
    });

    it('asks who is asked about the saved item only when the Suppliers tab is shown', async () => {
      await open('edit', ITEM);

      expect(suppliersOf).not.toHaveBeenCalled();
      expect(textOf(dialog())).not.toContain('Who is asked about this item');

      showTab('Suppliers');

      await vi.waitFor(() => expect(textOf(dialog())).toContain('These are the suppliers named on this item.'));
      expect(suppliersOf).toHaveBeenCalledTimes(1);
      expect(suppliersOf).toHaveBeenCalledWith(7);
      expect(textOf(dialog())).toContain('Who is asked about this item');
    });

    it('says that the answer is as the item was saved once the suppliers named have been changed', async () => {
      await open('edit', ITEM);
      showTab('Suppliers');
      await vi.waitFor(() => expect(textOf(dialog())).toContain('These are the suppliers named on this item.'));
      expect(textOf(dialog())).not.toContain('as the item was last saved');

      await chooseFromLookup(dialog(), 'Name a supplier for this item', 'S004', 'SED-S004');

      await vi.waitFor(() => expect(textOf(dialog())).toContain('This is as the item was last saved. It changes when you save.'));
    });

    it('puts a taken ID beside its box', async () => {
      update.mockReturnValue(refusal(409, { code: 'item.code_taken', detail: 'Another item already has this ID.' }));
      await open('edit', ITEM);

      typeInto(field('Item ID'), 'SED-I009');
      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(textOf(dialog())).toContain('Another item already has this ID.'));
      expect(field('Item ID').getAttribute('aria-invalid')).toBe('true');
    });

    it('puts what the server says about the group, the unit or the manufacturer beside the one it is about, and marks the tab that holds it', async () => {
      update.mockReturnValue(
        refusal(400, {
          code: 'item.product_group_unavailable',
          errors: { productGroupId: ['This group cannot be chosen.'] },
        }),
      );
      await open('edit', ITEM);
      showTab('Suppliers');

      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(textOf(dialog())).toContain('This group cannot be chosen.'));
      await vi.waitFor(() => expect(tab('Details').hasAttribute('data-error')).toBe(true));
      expect(tab('Suppliers').hasAttribute('data-error')).toBe(false);
    });

    it('shows the tab that holds a text field the server refused', async () => {
      update.mockReturnValue(refusal(409, { code: 'item.code_taken', detail: 'Another item already has this ID.' }));
      await open('edit', ITEM);
      showTab('Customer part numbers');

      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(selectedTab()).toContain('Details'));
      expect(document.activeElement).toBe(field('Item ID'));
    });

    it('says above the form what the server says about the customers\' part numbers', async () => {
      update.mockReturnValue(refusal(400, { code: 'item.customer_code_taken', errors: { customerCodes: ['Another item already has one of these numbers for the customer.'] } }));
      await open('edit', ITEM);

      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(textOf(dialog().querySelector('[role="alert"]') as Element)).toContain('Another item already has one of these numbers for the customer.'));
    });

    it('says above the table of suppliers what the server says about them, and shows their tab', async () => {
      update.mockReturnValue(refusal(400, { code: 'item.supplier_unavailable', errors: { supplierIds: ['One of the suppliers cannot be chosen.'] } }));
      await open('edit', ITEM);
      expect(selectedTab()).toContain('Details');

      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(selectedTab()).toContain('Suppliers'));
      const table = dialog().querySelector('erp-item-supplier-rows') as Element;
      await vi.waitFor(() => expect(textOf(table)).toContain('One of the suppliers cannot be chosen.'));
      expect(tab('Suppliers').hasAttribute('data-error')).toBe(true);
      // Only there: it is not said a second time above the form.
      expect(textOf(dialog()).split('One of the suppliers cannot be chosen.')).toHaveLength(2);
    });

    it('says above the table that a manufacturer is not one the supplier deals in, whether the server says it by field or only by code', async () => {
      update.mockReturnValueOnce(
        refusal(400, { code: 'item.approval_manufacturer_not_dealt', errors: { suppliers: ['SED-S003 does not deal in 29010421 · Bolt & Co.'] } }),
      );
      await open('edit', ITEM);

      buttonByName(dialog(), 'Save').click();
      await vi.waitFor(() => expect(textOf(dialog().querySelector('erp-item-supplier-rows') as Element)).toContain('SED-S003 does not deal in 29010421 · Bolt & Co.'));
      await vi.waitFor(() => expect(selectedTab()).toContain('Suppliers'));

      // The same, with the code only.
      update.mockReturnValueOnce(refusal(400, { code: 'item.approval_manufacturer_not_dealt', detail: 'A manufacturer it does not deal in was named.' }));
      showTab('Details');
      await vi.waitFor(() => expect(selectedTab()).toContain('Details'));
      buttonByName(dialog(), 'Save').click();
      await vi.waitFor(() => expect(textOf(dialog().querySelector('erp-item-supplier-rows') as Element)).toContain('A manufacturer it does not deal in was named.'));
      await vi.waitFor(() => expect(selectedTab()).toContain('Suppliers'));
    });

    it('takes what the server said off the table once the suppliers are changed', async () => {
      update.mockReturnValueOnce(refusal(400, { code: 'item.supplier_unavailable', errors: { suppliers: ['One of the suppliers cannot be chosen.'] } }));
      await open('edit', ITEM);
      buttonByName(dialog(), 'Save').click();
      await vi.waitFor(() => expect(textOf(dialog().querySelector('erp-item-supplier-rows') as Element)).toContain('One of the suppliers cannot be chosen.'));

      buttonByName(dialog(), 'Remove, SED-S003').click();

      await vi.waitFor(() => expect(textOf(dialog().querySelector('erp-item-supplier-rows') as Element)).not.toContain('One of the suppliers cannot be chosen.'));
    });
  });

  describe('the manufacturers of an item', () => {
    const ACME = '29010420 · Acme Fasteners';
    /** The manufacturers of a company that has hundreds, as the server names them: sorted by name, so that the ids, which it hands out in another order, run the other way. */
    const makers = (count: number) => Array.from({ length: count }, (_, index) => ({ id: 500 - index, name: `${29010001 + index} · Maker ${String(index + 1).padStart(3, '0')}` }));
    const withMakers = (list: readonly { id: number; name: string }[]): ItemDetail => ({ ...ITEM, manufacturerIds: list.map((maker) => maker.id), manufacturers: list });
    const box = () => multiSelectByLabel(dialog(), 'Manufacturers');
    const trigger = () => box().querySelector<HTMLButtonElement>('button[role="combobox"]');
    const shownOptions = () => [...document.querySelectorAll('.cdk-overlay-container [role="option"]')].map((option) => textOf(option));
    /** Opens the list, types into its search box, and waits until what the server answered is shown. */
    async function search(typed: string) {
      trigger()?.click();
      await vi.waitFor(() => expect(document.querySelector('input.search-input')).not.toBeNull());
      typeInto(document.querySelector('input.search-input') as HTMLInputElement, typed);
    }

    it('is one box, labelled Manufacturers, where the single Manufacturer was: between the unit of measure and the part number', async () => {
      await open('create');

      expect(textOf(box())).toContain('Open the list and search by ID, name or other name.');
      expect(textOf(box().previousElementSibling as Element)).toContain('Unit of measure');
      expect(textOf(box().nextElementSibling as Element)).toContain('Manufacturer part number');
      expect([...dialog().querySelectorAll('erp-lookup')].some((lookup) => textOf(lookup).startsWith('Manufacturer'))).toBe(false);
      expect(box().querySelector('[role="combobox"]')?.getAttribute('aria-haspopup')).toBe('listbox');
    });

    it('names the manufacturers the item has at once, as the server wrote them (ID and name), and asks the server nothing until the list is opened', async () => {
      await open('edit', ITEM);

      expect(chipsOf(dialog(), 'Manufacturers')).toEqual([ACME]);
      expect(findManufacturers).not.toHaveBeenCalled();
      expect(manufacturerByIds).not.toHaveBeenCalled();
    });

    it('offers what the server finds, as a list, when it is opened, and never holds the company\'s manufacturers itself', async () => {
      await open('edit', ITEM);

      expect(await optionsOf(dialog(), 'Manufacturers')).toEqual([ACME, 'Bolt & Co']);
      expect(findManufacturers).toHaveBeenCalledExactlyOnceWith('');
    });

    it('searches the server as the person types, by what is typed, and shows what it answers as it answers it', async () => {
      await open('create');
      expect(findManufacturers).not.toHaveBeenCalled();

      await search('acme');

      // The list waits for a pause in the typing before it asks, which takes real time.
      await vi.waitFor(() => expect(findManufacturers).toHaveBeenCalledWith('acme'), { timeout: 3000 });
      await vi.waitFor(() => expect(shownOptions()).toEqual([ACME]), { timeout: 3000 });
    });

    it('sends what was chosen, in the order it was chosen, as the whole list', async () => {
      create.mockReturnValue(of(ITEM));
      const ref = await open('create');
      await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));
      typeInto(field('Name'), 'Hex bolt');

      await chooseMany(dialog(), 'Manufacturers', 'Bolt & Co');
      await chooseMany(dialog(), 'Manufacturers', 'Acme Fasteners');
      expect(chipsOf(dialog(), 'Manufacturers')).toEqual(['Bolt & Co', ACME]);
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(create.mock.calls[0][0].manufacturerIds).toEqual([7, 6]);
      // The single manufacturer is not sent any more: the server would not know it.
      expect('manufacturerId' in create.mock.calls[0][0]).toBe(false);
    });

    it('shows a hundred and more of them, as the item has them, and saves them all, in the order the server named them', async () => {
      update.mockReturnValue(of(ITEM));
      const many = makers(180);
      const ref = await open('edit', withMakers(many));

      expect(chipsOf(dialog(), 'Manufacturers')).toEqual(many.map((maker) => maker.name));
      typeInto(field('Name'), 'Hex bolt M8 x 40');
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(update.mock.calls[0][1].manufacturerIds).toEqual(many.map((maker) => maker.id));
      expect(update.mock.calls[0][1]).toMatchObject({ name: 'Hex bolt M8 x 40', version: 41 });
    });

    it('sends the list as it was loaded when the person changed nothing there, whatever the order of the ids', async () => {
      update.mockReturnValue(of(ITEM));
      const ref = await open(
        'edit',
        withMakers([
          { id: 9, name: 'A · Alpha' },
          { id: 4, name: 'B · Beta' },
          { id: 6, name: ACME },
        ]),
      );

      typeInto(field('Name'), 'Hex bolt M8 x 40');
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(update.mock.calls[0][1]).toMatchObject({ name: 'Hex bolt M8 x 40', manufacturerIds: [9, 4, 6] });
    });

    it('sends the item\'s manufacturers, as they are, when it is saved with nothing else changed', async () => {
      update.mockReturnValue(of(ITEM));
      const ref = await open('edit', ITEM);

      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(update.mock.calls[0][1].manufacturerIds).toEqual([6]);
    });

    it('sends a manufacturer that is taken away no more, and the one that is chosen after it goes last', async () => {
      update.mockReturnValue(of(ITEM));
      const three = makers(3);
      const ref = await open('edit', withMakers(three));

      dialog().querySelector<HTMLButtonElement>(`button[aria-label="Remove ${three[0].name}"]`)?.click();
      await chooseMany(dialog(), 'Manufacturers', 'Bolt & Co');
      expect(chipsOf(dialog(), 'Manufacturers')).toEqual([three[1].name, three[2].name, 'Bolt & Co']);
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(update.mock.calls[0][1].manufacturerIds).toEqual([three[1].id, three[2].id, 7]);
    });

    it('has "Select all shown", which chooses what the list shows after what is held', async () => {
      update.mockReturnValue(of(ITEM));
      const ref = await open('edit', ITEM);

      await chooseAll(dialog(), 'Manufacturers');

      expect(chipsOf(dialog(), 'Manufacturers')).toEqual([ACME, 'Bolt & Co']);
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(update.mock.calls[0][1].manufacturerIds).toEqual([6, 7]);
    });

    it('takes everything off with "Clear", the manufacturers the list is not showing too, and sends an empty list to take them all away', async () => {
      update.mockReturnValue(of(ITEM));
      const ref = await open('edit', withMakers([...makers(2), { id: 6, name: ACME }]));
      findManufacturers.mockReturnValue(of([{ value: 9, label: '29010999 · Zeta Valves' }]));

      await clearAll(dialog(), 'Manufacturers');

      expect(chipsOf(dialog(), 'Manufacturers')).toEqual([]);
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(update.mock.calls[0][1].manufacturerIds).toEqual([]);
    });

    it('shows a manufacturer the item has that is switched off, by the label the server wrote, so that it can be seen and taken away', async () => {
      update.mockReturnValue(of(ITEM));
      const ref = await open(
        'edit',
        withMakers([
          { id: 6, name: ACME },
          { id: 99, name: 'Old Maker' },
        ]),
      );
      expect(chipsOf(dialog(), 'Manufacturers')).toEqual([ACME, 'Old Maker']);
      expect(findManufacturers).not.toHaveBeenCalled();

      dialog().querySelector<HTMLButtonElement>('button[aria-label="Remove Old Maker"]')?.click();
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(update.mock.calls[0][1].manufacturerIds).toEqual([6]);
    });

    it('does not stop a save because the server cannot be asked: what the item has is kept', async () => {
      findManufacturers.mockReturnValue(refusal(500, { code: 'server.error', detail: 'Failed.' }));
      update.mockReturnValue(of(ITEM));
      const ref = await open('edit', ITEM);

      trigger()?.click();
      await vi.waitFor(() => expect(textOf(document.querySelector('.cdk-overlay-container') as HTMLElement)).toContain('The search failed.'));
      document.body.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));

      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(update.mock.calls[0][1].manufacturerIds).toEqual([6]);
    });

    it('puts what the server says about them beside their box, takes the person to it, and marks the tab that holds it', async () => {
      update.mockReturnValue(refusal(400, { code: 'item.manufacturer_unavailable', errors: { manufacturerIds: ['Some of these manufacturers cannot be chosen.'] } }));
      await open('edit', ITEM);
      showTab('Customer part numbers');

      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(textOf(box())).toContain('Some of these manufacturers cannot be chosen.'));
      expect(trigger()?.getAttribute('aria-invalid')).toBe('true');
      await vi.waitFor(() => expect(selectedTab()).toContain('Details'));
      expect(document.activeElement).toBe(trigger());
      expect(tab('Details').hasAttribute('data-error')).toBe(true);
      expect(tab('Customer part numbers').hasAttribute('data-error')).toBe(false);
      // Only there: it is not said a second time above the form.
      expect(textOf(dialog()).split('Some of these manufacturers cannot be chosen.')).toHaveLength(2);
    });

    it('puts it beside their box too when the server says only the code', async () => {
      update.mockReturnValue(refusal(400, { code: 'item.manufacturer_unavailable', detail: 'Some of these manufacturers cannot be chosen.' }));
      await open('edit', ITEM);

      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(textOf(box())).toContain('Some of these manufacturers cannot be chosen.'));
      expect(trigger()?.getAttribute('aria-invalid')).toBe('true');
      expect(textOf(dialog()).split('Some of these manufacturers cannot be chosen.')).toHaveLength(2);
    });

    it('takes what the server said off the box once the person changes it', async () => {
      update.mockReturnValueOnce(refusal(400, { code: 'item.manufacturer_unavailable', errors: { manufacturerIds: ['Some of these manufacturers cannot be chosen.'] } }));
      await open('edit', ITEM);
      buttonByName(dialog(), 'Save').click();
      await vi.waitFor(() => expect(textOf(box())).toContain('Some of these manufacturers cannot be chosen.'));

      dialog().querySelector<HTMLButtonElement>(`button[aria-label="Remove ${ACME}"]`)?.click();

      await vi.waitFor(() => expect(textOf(box())).not.toContain('Some of these manufacturers cannot be chosen.'));
      expect(trigger()?.getAttribute('aria-invalid')).toBeNull();
    });

    it('counts a manufacturer taken away or chosen as a change, so that closing asks first, and what was only loaded as none', async () => {
      const ref = await open('edit', ITEM);
      buttonByName(dialog(), 'Cancel').click();
      await lastValueFrom(ref.closed, { defaultValue: undefined });
      expect(document.querySelector('[role="alertdialog"]')).toBeNull();

      await open('edit', ITEM);
      await chooseMany(dialog(), 'Manufacturers', 'Bolt & Co');
      buttonByName(dialog(), 'Cancel').click();

      await vi.waitFor(() => expect(document.querySelector('[role="alertdialog"]')).not.toBeNull());
      expect(textOf(document.querySelector('[role="alertdialog"]') as Element)).toContain('Discard changes?');
    });
  });

  describe('a view', () => {
    it('shows the item and offers nothing to change, and asks for no choices because there is none to make', async () => {
      await open('view', ITEM);

      for (const text of [
        'Hex bolt M8',
        'Stainless steel, 40 mm.',
        'Fasteners',
        'Bolts',
        'PCS',
        'Acme Fasteners',
        'AF-100',
        'SED-S003',
      ]) {
        expect(textOf(dialog())).toContain(text);
      }
      // The manufacturers are the chips alone: no list to open, and no button to take one away.
      expect(chipsOf(dialog(), 'Manufacturers')).toEqual(['29010420 · Acme Fasteners']);
      expect(multiSelectByLabel(dialog(), 'Manufacturers').querySelector('button')).toBeNull();
      expect(textOf(dialog().querySelector('erp-item-supplier-rows') as Element)).toContain('SED-S003');
      // Only looked at: no box to name a supplier in, and nothing to do to a row.
      expect(textOf(dialog())).not.toContain('Name a supplier for this item');
      expect(() => buttonByName(dialog(), 'Remove, SED-S003')).toThrow();
      expect(() => buttonByName(dialog(), 'Approved for…, SED-S003')).toThrow();
      expect(textOf(dialog())).not.toContain('Add customer part number');
      expect(() => buttonByName(dialog(), 'Save')).toThrow();
      for (const call of [productGroups, units, findManufacturers, manufacturerByIds, searchManufacturers, customers, supplierIds, manufacturersOfSupplier, nextCode]) {
        expect(call).not.toHaveBeenCalled();
      }
    });

    it('says who is asked about it, once the Suppliers tab is shown', async () => {
      await open('view', ITEM);
      showTab('Suppliers');

      await vi.waitFor(() => expect(textOf(dialog())).toContain('These are the suppliers named on this item.'));
    });

    it('asks nobody about an item that has been deleted: the server does not know it', async () => {
      await open('view', { ...ITEM, isDeleted: true });
      showTab('Suppliers');

      expect(textOf(dialog())).toContain('Hex bolt M8');
      expect(textOf(dialog())).not.toContain('Who is asked about this item');
      expect(suppliersOf).not.toHaveBeenCalled();
    });

    it('still lists its customers\' part numbers, by customer ID and name', async () => {
      await open('view', ITEM);

      expect(textOf(dialog())).toContain('SED-C001 — Acme Energy LLC');
      expect(textOf(dialog())).toContain('AE-100');
    });
  });

  it('keeps the choices it offers when something it asks for cannot be had', async () => {
    productGroups.mockReturnValue(refusal(500, { code: 'server.error', detail: 'Failed.' }));
    await open('edit', ITEM);

    // The groups the item has are still shown, from the item itself.
    expect(textOf(dialog())).toContain('Fasteners');
    expect(textOf(dialog())).toContain('Bolts');
  });

  it('has no accessibility violations', async () => {
    await open('edit', ITEM);
    showTab('Suppliers');
    await vi.waitFor(() => expect(textOf(dialog())).toContain('These are the suppliers named on this item.'));

    await expectNoAxeViolations(dialog());
  });

  it('has no accessibility violations on the first tab, with a hundred manufacturers in its box, as it is changed and as it is looked at', async () => {
    const many = Array.from({ length: 100 }, (_, index) => ({ id: 500 - index, name: `${29010001 + index} · Maker ${String(index + 1).padStart(3, '0')}` }));
    const record = { ...ITEM, manufacturerIds: many.map((maker) => maker.id), manufacturers: many };
    await open('edit', record);

    await expectNoAxeViolations(dialog());
    TestBed.inject(ModalService).closeAll();
    await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).toBeNull());

    await open('view', record);

    await expectNoAxeViolations(dialog());
  });

  it('has no accessibility violations while the list of manufacturers is open', async () => {
    await open('edit', ITEM);
    multiSelectByLabel(dialog(), 'Manufacturers').querySelector<HTMLButtonElement>('button[role="combobox"]')?.click();
    await vi.waitFor(() => expect(document.querySelectorAll('.cdk-overlay-container [role="option"]').length).toBe(2));

    await expectNoAxeViolations(dialog());
    await expectNoAxeViolations(document.querySelector('.cdk-overlay-container') as Element);
  });

  it('has no accessibility violations while the server is being asked what the manufacturer a file named is called', async () => {
    manufacturerByIds.mockReturnValue(new Subject<readonly ManufacturerChoice[]>());
    await openStarted(START);
    await vi.waitFor(() => expect(textOf(multiSelectByLabel(dialog(), 'Manufacturers'))).toContain('Loading'));

    await expectNoAxeViolations(dialog());
  });
});
