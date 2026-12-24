import { HttpErrorResponse } from '@angular/common/http';
import { Injector } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ManufacturerSearch, type ManufacturerChoice, type NewItemRequest } from '@erp/core';
import { ModalService, PERMISSION_CHECKER, type LookupOption, type RecordModalData } from '@erp/ui';
import { Subject, lastValueFrom, of, throwError, type Observable } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { chooseOption } from '../../../../testing/financial';
import { chooseManufacturer, manufacturerOfLine, numberOfLine, readLines, wordsUnder } from '../../../../testing/item-lines';
import { chooseFromLookup } from '../../../../testing/lookup';
import { ItemForm } from './item-form';
import { itemModal } from './item-modal';
import { MANUFACTURER_NUMBERS, type ItemDetail, type ItemManufacturer, type ManufacturerNumberValues } from './item-models';
import { ITEM_START } from './item-start';
import { ItemsApi } from './items-api';

/** The numbers of a manufacturer of an item as the server says them and as the form sends them: the ones given, and none for the others. */
const sentNumbers = (given: Partial<ManufacturerNumberValues>): ManufacturerNumberValues => Object.fromEntries(MANUFACTURER_NUMBERS.map(({ key }) => [key, given[key] ?? null])) as ManufacturerNumberValues;

/** What the cells of a line say for these numbers, in the order of the columns: nothing for a number that is none. */
const cellsOf = (given: Partial<ManufacturerNumberValues>): string[] => MANUFACTURER_NUMBERS.map(({ key }) => given[key] ?? '');

/** Seven numbers of one manufacturer that are each its own, so that a number in the wrong cell is seen: "tagNumber of 6". */
const numbersOf = (who: number | string): ManufacturerNumberValues<string> => Object.fromEntries(MANUFACTURER_NUMBERS.map(({ key }) => [key, `${key} of ${who}`])) as ManufacturerNumberValues<string>;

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
  manufacturers: [{ id: 6, name: '29010420 · Acme Fasteners', ...sentNumbers({ partNumber: 'AF-100', modelNumber: 'M-7', serialNumber: 'S-9' }) }],
  isActive: true,
  customerCodes: [{ id: 31, customerId: 11, customerCode: 'SED-C001', customerName: 'Acme Energy LLC', materialNumber: 'AE-100' }],
  suppliers: [{ id: 3, code: 'SED-S003', name: 'Example Supplies LLC', approvals: [{ manufacturerId: 6, manufacturer: '29010420 · Acme Fasteners', remarks: 'Migrated' }] }],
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
   * What `ManufacturerSearch` does for the Manufacturer cells of the table: the options of their search for what was typed, the manufacturer the window started with named by its id,
   * and the plain search that tells whether two go by one name.
   */
  const findManufacturers = vi.fn<(term: string) => Observable<readonly LookupOption<number>[]>>();
  const resolveManufacturer = vi.fn<(id: number) => Observable<LookupOption<number> | null>>();
  const searchManufacturers = vi.fn();
  const customers = vi.fn();
  /** The suppliers a person can name, as the server finds them for what was typed. */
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
      { id: 8, code: '29010999', name: 'Northwind Valves', countryCode: 'US' },
    ];
    const optionOf = (maker: ManufacturerChoice): LookupOption<number> => ({ value: maker.id, label: maker.code ? `${maker.code} · ${maker.name}` : maker.name });
    findManufacturers.mockReset().mockImplementation((term) => of(MAKERS.filter((maker) => maker.name.toLowerCase().includes(term.toLowerCase())).map(optionOf)));
    resolveManufacturer.mockReset().mockImplementation((id) => of(MAKERS.filter((maker) => maker.id === id).map(optionOf)[0] ?? null));
    searchManufacturers.mockReset().mockReturnValue(of([]));
    customers.mockReset().mockReturnValue(
      of([
        { id: 11, code: 'SED-C001', name: 'Acme Energy LLC' },
        { id: 12, code: 'SED-C002', name: 'Northwind Power' },
      ]),
    );
    const SUPPLIER_IDS = [
      { id: 3, code: 'SED-S003', name: 'Example Supplies LLC' },
      { id: 4, code: 'SED-S004', name: 'Sample Traders' },
    ];
    supplierIds.mockReset().mockImplementation((search = '') => of(SUPPLIER_IDS.filter((supplier) => supplier.code.toLowerCase().includes(search.toLowerCase()))));
    manufacturersOfSupplier.mockReset().mockReturnValue(
      of([
        { id: 6, code: '29010420', name: 'Acme Fasteners', countryCode: 'DE' },
        { id: 7, code: null, name: 'Bolt & Co', countryCode: null },
      ]),
    );
    suppliersOf.mockReset().mockReturnValue(of({ basis: 'item', suppliers: [{ id: 3, code: 'SED-S003', name: 'Example Supplies LLC' }] }));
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
        { provide: ManufacturerSearch, useValue: { lookupSearch: findManufacturers, lookupResolve: resolveManufacturer, search: searchManufacturers } },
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
    it('starts active, with the next free ID filled in, on four tabs', async () => {
      await open('create');

      expect(toggle().checked).toBe(true);
      await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));
      expect(textOf(dialog())).toContain('The next free number. You can change it.');
      for (const name of ['Details', 'Manufacturer part numbers', 'Customer part numbers', 'Suppliers']) {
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

    it('does not take a name or a specification that is too long', async () => {
      await open('create');

      typeInto(field('Name'), 'N'.repeat(201));
      typeInto(field('Specification'), 'S'.repeat(4001));
      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(textOf(dialog())).toContain('Name must be at most 200 characters.'));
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
        manufacturers: [],
        isActive: true,
        customerCodes: [],
        suppliers: [],
      });
    });

    it('offers the main groups, the sub groups of the one chosen and the units, and sends the sub group chosen', async () => {
      create.mockReturnValue(of(ITEM));
      const ref = await open('create');
      await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));

      typeInto(field('Name'), 'Hex bolt');
      typeInto(field('Specification'), '  Stainless steel.\nM8 x 40.  ');
      await chooseOption(dialog(), 'Main group', 'Pipes');
      await chooseOption(dialog(), 'Sub group', 'Steel pipes');
      await chooseOption(dialog(), 'Unit of measure', 'KG');
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(create.mock.calls[0][0]).toMatchObject({
        specification: 'Stainless steel.\nM8 x 40.',
        productGroupId: 10,
        unitId: 3,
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

    it('starts over after Save and New, on its first tab, with the next ID and no manufacturer', async () => {
      create.mockReturnValue(of(ITEM));
      nextCode.mockReturnValueOnce(of('SED-I002')).mockReturnValue(of('SED-I003'));
      await open('create', null, true);
      await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));

      typeInto(field('Name'), 'Hex bolt');
      showTab('Manufacturer part numbers');
      buttonByName(dialog(), 'Add line').click();
      await vi.waitFor(() => expect(manufacturerOfLine(dialog(), 1)).toBeTruthy());
      await chooseManufacturer(dialog(), 1, 'bolt', 'Bolt & Co');
      typeInto(numberOfLine(dialog(), 'Part number', 1), 'BC-9');
      await vi.waitFor(() => expect(textOf(tab('Manufacturer part numbers'))).toBe('Manufacturer part numbers 1'));
      showTab('Suppliers');
      // A person's typing is on the screen before they can press anything.
      TestBed.tick();
      buttonByName(dialog(), 'Save and New').click();

      await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I003'));
      expect(field('Name').value).toBe('');
      expect(readLines(dialog())).toEqual([]);
      expect(textOf(tab('Manufacturer part numbers'))).toBe('Manufacturer part numbers');
      expect(selectedTab()).toContain('Details');
      expect(create).toHaveBeenCalledTimes(1);
      expect(create.mock.calls[0][0].manufacturers).toEqual([{ manufacturerId: 7, ...sentNumbers({ partNumber: 'BC-9' }) }]);

      // The next item is a new one: what the first had is not on it, and a line added to it is its own first.
      showTab('Manufacturer part numbers');
      buttonByName(dialog(), 'Add line').click();
      await vi.waitFor(() => expect(readLines(dialog())).toEqual([{ number: '1', manufacturer: '', numbers: cellsOf({}) }]));
    });

    it('does not say who would be asked about an item that is not saved', async () => {
      await open('create');

      expect(textOf(dialog())).not.toContain('Who is asked about this item');
      expect(suppliersOf).not.toHaveBeenCalled();
    });

    it('finds a supplier by searching its ID, asks for no more than it is searched for, and shows it by its ID and nothing else', async () => {
      await open('create');
      expect(supplierIds).not.toHaveBeenCalled();

      await chooseFromLookup(dialog(), 'Name a supplier for this item', 's004', 'SED-S004 · Sample Traders');

      expect(supplierIds).toHaveBeenCalledWith('s004');
      await vi.waitFor(() => expect(textOf(dialog().querySelector('erp-item-supplier-rows') as Element)).toContain('SED-S004'));
      expect(textOf(dialog().querySelector('erp-item-supplier-rows') as Element)).toContain('Not stated');
    });

    it('sends the suppliers that were named, each with the whole list of what it is approved for (none yet), as the table has them: the one named last first', async () => {
      create.mockReturnValue(of(ITEM));
      const ref = await open('create');
      await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));
      typeInto(field('Name'), 'Hex bolt');

      await chooseFromLookup(dialog(), 'Name a supplier for this item', 'S004', 'SED-S004 · Sample Traders');
      await vi.waitFor(() => expect(textOf(tab('Suppliers'))).toBe('Suppliers 1'));
      await chooseFromLookup(dialog(), 'Name a supplier for this item', 'S003', 'SED-S003 · Example Supplies LLC');
      await vi.waitFor(() => expect(textOf(tab('Suppliers'))).toBe('Suppliers 2'));
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(create.mock.calls[0][0].suppliers).toEqual([
        { supplierId: 3, approvals: [] },
        { supplierId: 4, approvals: [] },
      ]);
      // The plain list of ids is not sent any more: the server would take the other for it.
      expect('supplierIds' in create.mock.calls[0][0]).toBe(false);
    });

    it('is told how many suppliers and customer part numbers it has, on their tabs', async () => {
      await open('create');
      expect(textOf(tab('Suppliers'))).toBe('Suppliers');

      await chooseFromLookup(dialog(), 'Name a supplier for this item', 'S003', 'SED-S003 · Example Supplies LLC');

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
      // The part number is the first number of the one line the table of manufacturers starts with, not a field of the first tab.
      expect(numberOfLine(dialog(), 'Part number', 1).value).toBe('EC2DA');
      expect(() => field('Manufacturer part number')).toThrow();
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
        manufacturers: [{ manufacturerId: 7, ...sentNumbers({ partNumber: 'EC2DA' }) }],
        isActive: true,
        customerCodes: [{ customerId: 11, materialNumber: '120013161910' }],
        suppliers: [],
      });
    });

    it('shows the unit and the manufacturer it was started with once they are offered, as one line of the table', async () => {
      await openStarted(START);

      await vi.waitFor(() => expect(textOf(dialog())).toContain('KG'));
      await vi.waitFor(() => expect(readLines(dialog())).toEqual([{ number: '1', manufacturer: 'Bolt & Co', numbers: cellsOf({ partNumber: 'EC2DA' }) }]));
      // The file's manufacturer is named by asking the server for its id, once.
      expect(resolveManufacturer).toHaveBeenCalledExactlyOnceWith(7);
      expect(textOf(tab('Manufacturer part numbers'))).toBe('Manufacturer part numbers 1');
    });

    it('says that the manufacturer is loading while the server is naming it, and not its bare id', async () => {
      const naming = new Subject<LookupOption<number> | null>();
      resolveManufacturer.mockReturnValue(naming);
      await openStarted(START);
      await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));

      expect(manufacturerOfLine(dialog(), 1).value).toBe('');
      expect(manufacturerOfLine(dialog(), 1).getAttribute('aria-busy')).toBe('true');

      naming.next({ value: 7, label: 'Bolt & Co' });
      naming.complete();

      await vi.waitFor(() => expect(manufacturerOfLine(dialog(), 1).value).toBe('Bolt & Co'));
      expect(manufacturerOfLine(dialog(), 1).getAttribute('aria-busy')).toBeNull();
    });

    it('goes on with the manufacturer of the file, by its id, when the server cannot name it, and saves it', async () => {
      create.mockReturnValue(of(ITEM));
      resolveManufacturer.mockReturnValue(refusal(500, { code: 'server.error', detail: 'Failed.' }));
      const ref = await openStarted(START);
      await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));

      await vi.waitFor(() => expect(manufacturerOfLine(dialog(), 1).value).toBe('7'));
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(create.mock.calls[0][0]).toMatchObject({ manufacturers: [{ manufacturerId: 7, partNumber: 'EC2DA' }] });
    });

    it('lets the person add manufacturers to the one the file named, which stays first, and take it away', async () => {
      create.mockReturnValue(of(ITEM));
      const ref = await openStarted(START);
      await vi.waitFor(() => expect(manufacturerOfLine(dialog(), 1).value).toBe('Bolt & Co'));

      showTab('Manufacturer part numbers');
      buttonByName(dialog(), 'Add line').click();
      await vi.waitFor(() => expect(manufacturerOfLine(dialog(), 2)).toBeTruthy());
      await chooseManufacturer(dialog(), 2, 'acme', 'Acme Fasteners');
      await vi.waitFor(() => expect(readLines(dialog()).map((line) => line.manufacturer)).toEqual(['Bolt & Co', '29010420 · Acme Fasteners']));
      buttonByName(dialog(), 'Remove line 1').click();
      await vi.waitFor(() => expect(readLines(dialog())).toHaveLength(1));
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(create.mock.calls[0][0].manufacturers).toEqual([{ manufacturerId: 6, ...sentNumbers({}) }]);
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
        manufacturers: [{ manufacturerId: 7, partNumber: 'EC2DA' }],
      });
    });

    it('keeps the part number the person types over the one the file gave', async () => {
      create.mockReturnValue(of(ITEM));
      const ref = await openStarted(START);
      await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));

      typeInto(numberOfLine(dialog(), 'Part number', 1), 'EC2DB');
      typeInto(numberOfLine(dialog(), 'Model number', 1), 'M-1');
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(create.mock.calls[0][0].manufacturers).toEqual([{ manufacturerId: 7, ...sentNumbers({ partNumber: 'EC2DB', modelNumber: 'M-1' }) }]);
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
      // No line is started, and the part number the file gave, which has no manufacturer to say whose it is, is not kept.
      expect(readLines(dialog())).toEqual([]);
      expect(textOf(dialog())).not.toContain('EC2DA');
      // It asked the server for the name, to tell none from several; nothing is named by its id, because none was found.
      expect(searchManufacturers).toHaveBeenCalledWith('Nobody Ltd');
      expect(resolveManufacturer).not.toHaveBeenCalled();
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);
      expect(create.mock.calls[0][0]).toMatchObject({ manufacturers: [] });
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
      expect(readLines(dialog())).toEqual([]);

      await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);
      expect(create.mock.calls[0][0]).toMatchObject({ manufacturers: [] });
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
      resolveManufacturer.mockClear();

      await openStarted({ ...START, manufacturerId: null, manufacturerName: null });
      await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));

      expect(searchManufacturers).not.toHaveBeenCalled();
      // Nor is a manufacturer named by its id when there is none to name.
      expect(resolveManufacturer).not.toHaveBeenCalled();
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

      // The file named the manufacturer and gave no number for it: the line has the manufacturer and none of the numbers.
      expect(create.mock.calls[0][0]).toMatchObject({ specification: null, unitId: null, manufacturers: [{ manufacturerId: 7, ...sentNumbers({}) }], customerCodes: [] });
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
      expect(toggle().checked).toBe(true);
      for (const text of ['Fasteners', 'PCS']) {
        expect(textOf(dialog())).toContain(text);
      }
      // The manufacturers are named by the labels the server wrote with the item, and each with the numbers it gives it: nothing is asked.
      await vi.waitFor(() => expect(readLines(dialog())).toEqual([{ number: '1', manufacturer: '29010420 · Acme Fasteners', numbers: cellsOf({ partNumber: 'AF-100', modelNumber: 'M-7', serialNumber: 'S-9' }) }]));
      expect(resolveManufacturer).not.toHaveBeenCalled();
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
        manufacturers: [{ manufacturerId: 6, ...sentNumbers({ partNumber: 'AF-100', modelNumber: 'M-7', serialNumber: 'S-9' }) }],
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
      showTab('Manufacturer part numbers');
      buttonByName(dialog(), 'Remove line 1').click();
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(update.mock.calls[0][1]).toMatchObject({
        isActive: false,
        productGroupId: null,
        unitId: null,
        manufacturers: [],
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
        manufacturers: [{ id: 12, name: 'Retired Maker', ...sentNumbers({ partNumber: 'RM-1' }) }],
      });

      for (const text of ['Retired main group', 'Retired sub group', 'OLD']) {
        expect(textOf(dialog())).toContain(text);
      }
      await vi.waitFor(() => expect(readLines(dialog())).toEqual([{ number: '1', manufacturer: 'Retired Maker', numbers: cellsOf({ partNumber: 'RM-1' }) }]));
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(update.mock.calls[0][1]).toMatchObject({
        productGroupId: 19,
        unitId: 8,
        manufacturers: [{ manufacturerId: 12, partNumber: 'RM-1' }],
      });
    });

    it('keeps the suppliers the item names with what each is approved for, by ID, even when they are no longer active', async () => {
      update.mockReturnValue(of(ITEM));
      const ref = await open('edit', {
        ...ITEM,
        suppliers: [
          { id: 3, code: 'SED-S003', name: 'Example Supplies LLC', approvals: [{ manufacturerId: null, manufacturer: null, remarks: null }] },
          { id: 9, code: 'SED-S009', name: 'Ninth Trading', approvals: [] },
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

      buttonByName(dialog(), 'Remove, SED-S003 · Example Supplies LLC').click();
      buttonByName(dialog(), 'Remove, SED-C001 AE-100').click();
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(update.mock.calls[0][1]).toMatchObject({ customerCodes: [], suppliers: [] });
    });

    it('says what a supplier is approved for in a small window of its own, and sends it with the item', async () => {
      update.mockReturnValue(of(ITEM));
      const ref = await open('edit', ITEM);

      buttonByName(dialog(), 'Approved for…, SED-S003 · Example Supplies LLC').click();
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

      buttonByName(dialog(), 'Approved for…, SED-S003 · Example Supplies LLC').click();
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

      await chooseFromLookup(dialog(), 'Name a supplier for this item', 'S004', 'SED-S004 · Sample Traders');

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

      buttonByName(dialog(), 'Remove, SED-S003 · Example Supplies LLC').click();

      await vi.waitFor(() => expect(textOf(dialog().querySelector('erp-item-supplier-rows') as Element)).not.toContain('One of the suppliers cannot be chosen.'));
    });
  });

  describe('the manufacturer part numbers of an item', () => {
    const ACME = '29010420 · Acme Fasteners';
    /** The manufacturers of a company that has hundreds, as the server names them: sorted by name, so that the ids, which it hands out in another order, run the other way. */
    const makers = (count: number): ItemManufacturer[] =>
      Array.from({ length: count }, (_, index) => ({
        id: 500 - index,
        name: `${29010001 + index} · Maker ${String(index + 1).padStart(3, '0')}`,
        ...sentNumbers({ partNumber: `PN-${index + 1}`, modelNumber: `MD-${index + 1}` }),
      }));
    const withMakers = (list: readonly ItemManufacturer[]): ItemDetail => ({ ...ITEM, manufacturers: list });
    /** Two manufacturers an item has: the first gives it a part number, the second none. */
    const TWO = withMakers([
      { id: 6, name: ACME, ...sentNumbers({ partNumber: 'AF-100' }) },
      { id: 7, name: 'Bolt & Co', ...sentNumbers({}) },
    ]);
    const tabNames = () => [...dialog().querySelectorAll('[role="tab"]')].map((each) => textOf(each));

    /** Adds a line at the end, as a person does, and waits until it is there. Resolves to the place of the line. */
    async function addLine(): Promise<number> {
      const before = readLines(dialog()).length;
      buttonByName(dialog(), 'Add line').click();
      await vi.waitFor(() => expect(readLines(dialog())).toHaveLength(before + 1));
      return before + 1;
    }

    /** Types each number given into its cell of line `line`. */
    function typeNumbers(line: number, numbers: Partial<ManufacturerNumberValues<string>>): void {
      for (const { key, label } of MANUFACTURER_NUMBERS) {
        const text = numbers[key];
        if (text !== undefined) {
          typeInto(numberOfLine(dialog(), label, line), text);
        }
      }
    }

    describe('the tab', () => {
      it('is a tab of its own, called Manufacturer part numbers, after Details and before the customers\' part numbers', async () => {
        await open('create');

        expect(tabNames()).toEqual(['Details', 'Manufacturer part numbers', 'Customer part numbers', 'Suppliers']);
      });

      it('takes the manufacturers and their part number off the Details tab: nothing about them is left there', async () => {
        await open('edit', ITEM);

        const details = dialog().querySelector('[role="tabpanel"]') as HTMLElement;
        expect(textOf(details)).toContain('Item ID');
        expect(textOf(details)).not.toContain('Manufacturer');
        expect(details.querySelector('erp-multi-select, erp-lookup')).toBeNull();
        expect(() => field('Manufacturers')).toThrow();
        expect(() => field('Manufacturer part number')).toThrow();
      });

      it('holds the table of the manufacturers, with Add line, and counts its lines beside its name as the customers\' part numbers are counted', async () => {
        await open('edit', withMakers(makers(2)));
        expect(textOf(tab('Manufacturer part numbers'))).toBe('Manufacturer part numbers 2');

        showTab('Manufacturer part numbers');

        await vi.waitFor(() => expect(selectedTab()).toContain('Manufacturer part numbers'));
        expect(dialog().querySelector('[role="tabpanel"][data-selected] erp-manufacturer-numbers')).not.toBeNull();
        expect(buttonByName(dialog(), 'Add line')).toBeTruthy();
        expect([...dialog().querySelectorAll('[role="tabpanel"][data-selected] thead th')].map((heading) => textOf(heading))).toEqual([
          'Sl. no.',
          'Manufacturer',
          'Part number',
          'Model number',
          'Serial number',
          'Drawing number',
          'Position number',
          'Tag number',
          'Assembly number',
          'Actions',
        ]);
      });

      it('says that an item has no manufacturers while it has none, and has no count then', async () => {
        await open('create');
        showTab('Manufacturer part numbers');

        await vi.waitFor(() => expect(textOf(dialog().querySelector('[role="tabpanel"][data-selected]') as Element)).toContain('No manufacturers yet'));
        expect(textOf(tab('Manufacturer part numbers'))).toBe('Manufacturer part numbers');

        await addLine();

        await vi.waitFor(() => expect(textOf(tab('Manufacturer part numbers'))).toBe('Manufacturer part numbers 1'));
      });
    });

    describe('what it shows', () => {
      it('names the manufacturers the item has at once, as the server wrote them (ID and name), each with the numbers it gives the item, and asks the server nothing', async () => {
        await open(
          'edit',
          withMakers([
            { id: 6, name: ACME, ...sentNumbers(numbersOf('acme')) },
            { id: 7, name: 'Bolt & Co', ...sentNumbers({ tagNumber: 'TG-4' }) },
          ]),
        );

        await vi.waitFor(() =>
          expect(readLines(dialog())).toEqual([
            { number: '1', manufacturer: ACME, numbers: cellsOf(numbersOf('acme')) },
            { number: '2', manufacturer: 'Bolt & Co', numbers: cellsOf({ tagNumber: 'TG-4' }) },
          ]),
        );
        expect(findManufacturers).not.toHaveBeenCalled();
        expect(resolveManufacturer).not.toHaveBeenCalled();
      });

      it('shows the numbers of a loaded item in the cells of their own columns, and sends them back as they were loaded when only something else is changed', async () => {
        update.mockReturnValue(of(ITEM));
        const held = withMakers([
          { id: 6, name: ACME, ...sentNumbers(numbersOf('acme')) },
          { id: 7, name: 'Bolt & Co', ...sentNumbers({ drawingNumber: 'D-4', assemblyNumber: 'AS-2' }) },
        ]);
        const ref = await open('edit', held);
        await vi.waitFor(() => expect(readLines(dialog())[0].manufacturer).toBe(ACME));
        for (const { key, label } of MANUFACTURER_NUMBERS) {
          expect(numberOfLine(dialog(), label, 1).value).toBe(`${key} of acme`);
        }

        typeInto(field('Name'), 'Hex bolt M8 x 40');
        buttonByName(dialog(), 'Save').click();
        await lastValueFrom(ref.closed);

        expect(update.mock.calls[0][1].manufacturers).toEqual([
          { manufacturerId: 6, ...numbersOf('acme') },
          { manufacturerId: 7, ...sentNumbers({ drawingNumber: 'D-4', assemblyNumber: 'AS-2' }) },
        ]);
      });

      it('shows a manufacturer the item has that is switched off, by the label the server wrote, so that it can be seen and taken away', async () => {
        update.mockReturnValue(of(ITEM));
        const ref = await open(
          'edit',
          withMakers([
            { id: 6, name: ACME, ...sentNumbers({}) },
            { id: 99, name: 'Old Maker', ...sentNumbers({ partNumber: 'OM-1' }) },
          ]),
        );
        await vi.waitFor(() => expect(readLines(dialog()).map((line) => line.manufacturer)).toEqual([ACME, 'Old Maker']));
        expect(findManufacturers).not.toHaveBeenCalled();

        buttonByName(dialog(), 'Remove line 2').click();
        buttonByName(dialog(), 'Save').click();
        await lastValueFrom(ref.closed);

        expect(update.mock.calls[0][1].manufacturers).toEqual([{ manufacturerId: 6, ...sentNumbers({}) }]);
      });
    });

    describe('what it sends', () => {
      it('sends each number from the cell it was typed in, under its own name, and the manufacturers in the order of the lines, as the whole list', async () => {
        create.mockReturnValue(of(ITEM));
        const ref = await open('create');
        await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));
        typeInto(field('Name'), 'Hex bolt');
        showTab('Manufacturer part numbers');

        await addLine();
        await chooseManufacturer(dialog(), 1, 'bolt', 'Bolt & Co');
        typeNumbers(1, numbersOf('bolt'));
        await addLine();
        await chooseManufacturer(dialog(), 2, 'acme', 'Acme Fasteners');
        typeNumbers(2, { partNumber: 'AF-1', assemblyNumber: 'AS-2' });
        buttonByName(dialog(), 'Save').click();
        await lastValueFrom(ref.closed);

        expect(create.mock.calls[0][0].manufacturers).toEqual([
          { manufacturerId: 7, ...numbersOf('bolt') },
          { manufacturerId: 6, ...sentNumbers({ partNumber: 'AF-1', assemblyNumber: 'AS-2' }) },
        ]);
        // What the form no longer has is not sent: the server would not know it.
        for (const gone of ['manufacturerId', 'manufacturerIds', 'manufacturerPartNumber']) {
          expect(gone in create.mock.calls[0][0]).toBe(false);
        }
      });

      it('sends a number as the server takes it, without the spaces round it, and none for one made of spaces', async () => {
        create.mockReturnValue(of(ITEM));
        const ref = await open('create');
        await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));
        typeInto(field('Name'), 'Hex bolt');
        showTab('Manufacturer part numbers');
        await addLine();
        await chooseManufacturer(dialog(), 1, 'bolt', 'Bolt & Co');

        typeNumbers(1, { partNumber: ' BC-9 ', modelNumber: '   ', tagNumber: ' T 4 ' });
        buttonByName(dialog(), 'Save').click();
        await lastValueFrom(ref.closed);

        expect(create.mock.calls[0][0].manufacturers).toEqual([{ manufacturerId: 7, ...sentNumbers({ partNumber: 'BC-9', tagNumber: 'T 4' }) }]);
      });

      it('sends a line that has a manufacturer and no number with none of the numbers', async () => {
        create.mockReturnValue(of(ITEM));
        const ref = await open('create');
        await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));
        typeInto(field('Name'), 'Hex bolt');
        showTab('Manufacturer part numbers');
        await addLine();
        await chooseManufacturer(dialog(), 1, 'acme', 'Acme Fasteners');

        buttonByName(dialog(), 'Save').click();
        await lastValueFrom(ref.closed);

        expect(create.mock.calls[0][0].manufacturers).toEqual([{ manufacturerId: 6, ...sentNumbers({}) }]);
      });

      it('leaves out a line that was added and not used, wherever it is, and keeps the order of the others', async () => {
        create.mockReturnValue(of(ITEM));
        const ref = await open('create');
        await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));
        typeInto(field('Name'), 'Hex bolt');
        showTab('Manufacturer part numbers');

        await addLine();
        await addLine();
        await chooseManufacturer(dialog(), 2, 'bolt', 'Bolt & Co');
        await addLine();
        await addLine();
        await chooseManufacturer(dialog(), 4, 'acme', 'Acme Fasteners');
        typeNumbers(4, { serialNumber: 'S-4' });
        await addLine();
        buttonByName(dialog(), 'Save').click();
        await lastValueFrom(ref.closed);

        expect(create.mock.calls[0][0].manufacturers).toEqual([
          { manufacturerId: 7, ...sentNumbers({}) },
          { manufacturerId: 6, ...sentNumbers({ serialNumber: 'S-4' }) },
        ]);
      });

      it('does not send a line that was taken away, and sends the others as they are, in their order', async () => {
        update.mockReturnValue(of(ITEM));
        const three = makers(3);
        const ref = await open('edit', withMakers(three));
        await vi.waitFor(() => expect(readLines(dialog())).toHaveLength(3));

        buttonByName(dialog(), 'Remove line 1').click();
        await vi.waitFor(() => expect(readLines(dialog())).toHaveLength(2));
        buttonByName(dialog(), 'Save').click();
        await lastValueFrom(ref.closed);

        expect(update.mock.calls[0][1].manufacturers).toEqual([
          { manufacturerId: three[1].id, ...sentNumbers({ partNumber: 'PN-2', modelNumber: 'MD-2' }) },
          { manufacturerId: three[2].id, ...sentNumbers({ partNumber: 'PN-3', modelNumber: 'MD-3' }) },
        ]);
      });

      it('sends an empty list to take every manufacturer away, and the list as it was loaded when nothing was changed there', async () => {
        update.mockReturnValue(of(ITEM));
        const ref = await open('edit', ITEM);

        buttonByName(dialog(), 'Save').click();
        await lastValueFrom(ref.closed);
        expect(update.mock.calls[0][1].manufacturers).toEqual([{ manufacturerId: 6, ...sentNumbers({ partNumber: 'AF-100', modelNumber: 'M-7', serialNumber: 'S-9' }) }]);

        const second = await open('edit', ITEM);
        buttonByName(dialog(), 'Remove line 1').click();
        buttonByName(dialog(), 'Save').click();
        await lastValueFrom(second.closed);
        expect(update.mock.calls[1][1].manufacturers).toEqual([]);
      });
    });

    describe('what it will not send', () => {
      it('does not send one manufacturer twice: the second line says so, nothing is sent, and the focus goes to it, on its tab', async () => {
        await open('edit', TWO);
        showTab('Manufacturer part numbers');
        await chooseManufacturer(dialog(), 2, 'acme', 'Acme Fasteners');
        await vi.waitFor(() => expect(wordsUnder(manufacturerOfLine(dialog(), 2))).toContain('This manufacturer is already on line 1.'));
        showTab('Suppliers');

        buttonByName(dialog(), 'Save').click();

        await vi.waitFor(() => expect(selectedTab()).toContain('Manufacturer part numbers'));
        expect(update).not.toHaveBeenCalled();
        expect(document.activeElement).toBe(manufacturerOfLine(dialog(), 2));
        await vi.waitFor(() => expect(tab('Manufacturer part numbers').hasAttribute('data-error')).toBe(true));
        expect(tab('Details').hasAttribute('data-error')).toBe(false);
        expect(tab('Suppliers').hasAttribute('data-error')).toBe(false);
      });

      it('lets the same manufacturer be on the item once more when the line that had it is taken away or changed', async () => {
        update.mockReturnValue(of(ITEM));
        const ref = await open('edit', TWO);
        showTab('Manufacturer part numbers');
        await chooseManufacturer(dialog(), 2, 'acme', 'Acme Fasteners');
        await vi.waitFor(() => expect(manufacturerOfLine(dialog(), 2).getAttribute('aria-invalid')).toBe('true'));

        buttonByName(dialog(), 'Remove line 1').click();
        await vi.waitFor(() => expect(manufacturerOfLine(dialog(), 1).getAttribute('aria-invalid')).toBeNull());
        await vi.waitFor(() => expect(tab('Manufacturer part numbers').hasAttribute('data-error')).toBe(false));
        buttonByName(dialog(), 'Save').click();
        await lastValueFrom(ref.closed);

        expect(update.mock.calls[0][1].manufacturers).toEqual([{ manufacturerId: 6, ...sentNumbers({}) }]);
      });

      it('does not send a number that has no manufacturer: the Manufacturer cell of its line says to choose one, and Save takes the person there from another tab', async () => {
        await open('create');
        await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));
        typeInto(field('Name'), 'Hex bolt');
        showTab('Manufacturer part numbers');
        await addLine();
        typeNumbers(1, { tagNumber: 'TG-4' });
        showTab('Suppliers');

        buttonByName(dialog(), 'Save').click();

        await vi.waitFor(() => expect(selectedTab()).toContain('Manufacturer part numbers'));
        expect(create).not.toHaveBeenCalled();
        expect(wordsUnder(manufacturerOfLine(dialog(), 1))).toContain('Choose the manufacturer.');
        expect(document.activeElement).toBe(manufacturerOfLine(dialog(), 1));
        await vi.waitFor(() => expect(tab('Manufacturer part numbers').hasAttribute('data-error')).toBe(true));
      });

      it('does not send a number of more than a hundred characters: the cell says so by its line, and Save takes the person to it', async () => {
        await open('edit', ITEM);
        showTab('Manufacturer part numbers');
        typeNumbers(1, { drawingNumber: 'D'.repeat(101) });
        showTab('Suppliers');

        buttonByName(dialog(), 'Save').click();

        await vi.waitFor(() => expect(wordsUnder(numberOfLine(dialog(), 'Drawing number', 1))).toContain('Drawing number of line 1 must be at most 100 characters.'));
        expect(update).not.toHaveBeenCalled();
        expect(selectedTab()).toContain('Manufacturer part numbers');
        expect(document.activeElement).toBe(numberOfLine(dialog(), 'Drawing number', 1));
        await vi.waitFor(() => expect(tab('Manufacturer part numbers').hasAttribute('data-error')).toBe(true));
      });

      it('marks the tab as soon as a line is wrong and its cell has been visited, and not before', async () => {
        await open('edit', TWO);
        showTab('Manufacturer part numbers');
        expect(tab('Manufacturer part numbers').hasAttribute('data-error')).toBe(false);

        await chooseManufacturer(dialog(), 2, 'acme', 'Acme Fasteners');

        await vi.waitFor(() => expect(tab('Manufacturer part numbers').hasAttribute('data-error')).toBe(true));
        expect(tab('Details').hasAttribute('data-error')).toBe(false);
      });
    });

    describe('what the server says', () => {
      const refuse = (errors: Record<string, string[]>, code = 'item.manufacturer_invalid') => update.mockReturnValue(refusal(400, { code, errors }));

      it.each(MANUFACTURER_NUMBERS.map(({ key, label }) => ({ key, label })))(
        'puts what it says about the $label of a line beside that cell, takes the person to it from another tab, and marks the tab',
        async ({ key, label }) => {
          const said = `This ${label} is not one the manufacturer gives.`;
          refuse({ [`manufacturers[1].${key}`]: [said] });
          await open('edit', TWO);
          showTab('Suppliers');

          buttonByName(dialog(), 'Save').click();

          await vi.waitFor(() => expect(wordsUnder(numberOfLine(dialog(), label, 2))).toContain(said));
          expect(numberOfLine(dialog(), label, 2).getAttribute('aria-invalid')).toBe('true');
          await vi.waitFor(() => expect(selectedTab()).toContain('Manufacturer part numbers'));
          expect(document.activeElement).toBe(numberOfLine(dialog(), label, 2));
          await vi.waitFor(() => expect(tab('Manufacturer part numbers').hasAttribute('data-error')).toBe(true));
          expect(tab('Suppliers').hasAttribute('data-error')).toBe(false);
          // Only there: it is not said a second time above the form, and no other cell has it.
          expect(textOf(dialog()).split(said)).toHaveLength(2);
          expect(numberOfLine(dialog(), label, 1).getAttribute('aria-invalid')).toBeNull();
        },
      );

      it('puts what it says about the manufacturer of a line beside the Manufacturer cell, whether it names the field or only the line', async () => {
        refuse({ 'manufacturers[0].manufacturerId': ['This manufacturer cannot be chosen.'] });
        await open('edit', TWO);
        buttonByName(dialog(), 'Save').click();

        await vi.waitFor(() => expect(wordsUnder(manufacturerOfLine(dialog(), 1))).toContain('This manufacturer cannot be chosen.'));
        expect(document.activeElement).toBe(manufacturerOfLine(dialog(), 1));

        refuse({ 'manufacturers[1]': ['This line cannot be saved.'] });
        buttonByName(dialog(), 'Save').click();
        await vi.waitFor(() => expect(wordsUnder(manufacturerOfLine(dialog(), 2))).toContain('This line cannot be saved.'));
        expect(document.activeElement).toBe(manufacturerOfLine(dialog(), 2));
      });

      it('names the lines it was sent, not the rows of the table, which has the ones that were left out as well: the cell is the one of the line it means', async () => {
        create.mockReturnValue(refusal(400, { code: 'item.manufacturer_invalid', errors: { 'manufacturers[1].partNumber': ['This part number is taken.'] } }));
        await open('create');
        await vi.waitFor(() => expect(field('Item ID').value).toBe('SED-I002'));
        typeInto(field('Name'), 'Hex bolt');
        showTab('Manufacturer part numbers');
        // Row 1 is left empty, so what is sent is rows 2 and 3, and the server's second line is the third row.
        await addLine();
        await addLine();
        await chooseManufacturer(dialog(), 2, 'bolt', 'Bolt & Co');
        await addLine();
        await chooseManufacturer(dialog(), 3, 'acme', 'Acme Fasteners');

        buttonByName(dialog(), 'Save').click();

        await vi.waitFor(() => expect(create).toHaveBeenCalledTimes(1));
        expect(create.mock.calls[0][0].manufacturers).toHaveLength(2);
        await vi.waitFor(() => expect(wordsUnder(numberOfLine(dialog(), 'Part number', 3))).toContain('This part number is taken.'));
        expect(numberOfLine(dialog(), 'Part number', 2).getAttribute('aria-invalid')).toBeNull();
        expect(numberOfLine(dialog(), 'Part number', 1).getAttribute('aria-invalid')).toBeNull();
      });

      it('takes what it said off a cell once the person changes it', async () => {
        update.mockReturnValueOnce(refusal(400, { code: 'item.manufacturer_invalid', errors: { 'manufacturers[0].tagNumber': ['This tag number is taken.'] } }));
        await open('edit', TWO);
        buttonByName(dialog(), 'Save').click();
        await vi.waitFor(() => expect(wordsUnder(numberOfLine(dialog(), 'Tag number', 1))).toContain('This tag number is taken.'));

        typeInto(numberOfLine(dialog(), 'Tag number', 1), 'TG-5');

        await vi.waitFor(() => expect(wordsUnder(numberOfLine(dialog(), 'Tag number', 1))).not.toContain('This tag number is taken.'));
        expect(numberOfLine(dialog(), 'Tag number', 1).getAttribute('aria-invalid')).toBeNull();
        await vi.waitFor(() => expect(tab('Manufacturer part numbers').hasAttribute('data-error')).toBe(false));
      });

      it('says above the form what it says about the manufacturers as a whole, takes the person to their tab, marks it, and says it once', async () => {
        refuse({ manufacturers: ['Some of these manufacturers cannot be chosen.'] }, 'item.manufacturer_unavailable');
        await open('edit', ITEM);
        buttonByName(dialog(), 'Save').click();

        await vi.waitFor(() => expect(textOf(dialog().querySelector('[role="alert"]') as Element)).toContain('Some of these manufacturers cannot be chosen.'));
        await vi.waitFor(() => expect(selectedTab()).toContain('Manufacturer part numbers'));
        await vi.waitFor(() => expect(tab('Manufacturer part numbers').hasAttribute('data-error')).toBe(true));
        expect(tab('Details').hasAttribute('data-error')).toBe(false);
        expect(textOf(dialog()).split('Some of these manufacturers cannot be chosen.')).toHaveLength(2);
        // No cell is wrong: the person is told, and chooses.
        expect(dialog().querySelector('erp-manufacturer-numbers [aria-invalid="true"]')).toBeNull();
      });

      it.each([
        ['item.manufacturer_unavailable', 'Some of these manufacturers cannot be chosen.'],
        ['item.manufacturer_duplicate', 'A manufacturer is on an item once.'],
      ])('says the same when it says only the code %s', async (code, detail) => {
        update.mockReturnValue(refusal(400, { code, detail }));
        await open('edit', ITEM);

        buttonByName(dialog(), 'Save').click();

        await vi.waitFor(() => expect(textOf(dialog().querySelector('[role="alert"]') as Element)).toContain(detail));
        await vi.waitFor(() => expect(selectedTab()).toContain('Manufacturer part numbers'));
        await vi.waitFor(() => expect(tab('Manufacturer part numbers').hasAttribute('data-error')).toBe(true));
        expect(textOf(dialog()).split(detail)).toHaveLength(2);
      });

      it('takes the mark off the tab once the lines are changed', async () => {
        update.mockReturnValueOnce(refusal(400, { code: 'item.manufacturer_unavailable', errors: { manufacturers: ['Some of these manufacturers cannot be chosen.'] } }));
        await open('edit', TWO);
        buttonByName(dialog(), 'Save').click();
        await vi.waitFor(() => expect(tab('Manufacturer part numbers').hasAttribute('data-error')).toBe(true));

        buttonByName(dialog(), 'Remove line 2').click();

        await vi.waitFor(() => expect(tab('Manufacturer part numbers').hasAttribute('data-error')).toBe(false));
      });
    });

    describe('closing the window', () => {
      const closeAll = async () => {
        TestBed.inject(ModalService).closeAll();
        await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).toBeNull());
      };

      it('does not ask whether to throw anything away when only what was loaded is there', async () => {
        const ref = await open('edit', ITEM);
        buttonByName(dialog(), 'Cancel').click();
        await lastValueFrom(ref.closed, { defaultValue: undefined });

        expect(document.querySelector('[role="alertdialog"]')).toBeNull();
      });

      it.each([
        ['a line is added', async () => void (await addLine())],
        ['a line is taken away', async () => buttonByName(dialog(), 'Remove line 1').click()],
        ['a manufacturer is chosen', async () => chooseManufacturer(dialog(), 1, 'bolt', 'Bolt & Co')],
        ['a number is typed', async () => typeNumbers(1, { serialNumber: 'S-1' })],
      ])('asks first when %s, so that it is counted as a change', async (_what, change) => {
        await open('edit', ITEM);
        showTab('Manufacturer part numbers');

        await change();
        buttonByName(dialog(), 'Cancel').click();

        await vi.waitFor(() => expect(document.querySelector('[role="alertdialog"]')).not.toBeNull());
        expect(textOf(document.querySelector('[role="alertdialog"]') as Element)).toContain('Discard changes?');
        await closeAll();
      });
    });

    describe('an item with a hundred and eighty manufacturers', () => {
      it('shows them all with their numbers, as the item has them, and saves them all, in the order the server named them', async () => {
        update.mockReturnValue(of(ITEM));
        const many = makers(180);
        const ref = await open('edit', withMakers(many));

        await vi.waitFor(() => expect(readLines(dialog())).toHaveLength(180));
        expect(readLines(dialog())[179]).toEqual({ number: '180', manufacturer: many[179].name, numbers: cellsOf({ partNumber: 'PN-180', modelNumber: 'MD-180' }) });
        expect(textOf(tab('Manufacturer part numbers'))).toBe('Manufacturer part numbers 180');
        // Nothing is asked of the server to name one of them.
        expect(resolveManufacturer).not.toHaveBeenCalled();
        expect(findManufacturers).not.toHaveBeenCalled();
        typeInto(field('Name'), 'Hex bolt M8 x 40');
        buttonByName(dialog(), 'Save').click();
        await lastValueFrom(ref.closed);

        expect(update.mock.calls[0][1].manufacturers).toEqual(many.map((maker) => ({ manufacturerId: maker.id, ...sentNumbers({ partNumber: maker.partNumber, modelNumber: maker.modelNumber }) })));
        expect(update.mock.calls[0][1]).toMatchObject({ name: 'Hex bolt M8 x 40', version: 41 });
      });

      it('lets a number in the middle be changed, a line in front be taken away and a new one be added, and sends the lines as they are then', async () => {
        update.mockReturnValue(of(ITEM));
        const many = makers(180);
        const ref = await open('edit', withMakers(many));
        await vi.waitFor(() => expect(readLines(dialog())).toHaveLength(180));
        showTab('Manufacturer part numbers');

        typeNumbers(90, { tagNumber: 'CHANGED' });
        buttonByName(dialog(), 'Remove line 1').click();
        await vi.waitFor(() => expect(readLines(dialog())).toHaveLength(179));
        await addLine();
        await chooseManufacturer(dialog(), 180, 'acme', 'Acme Fasteners');
        buttonByName(dialog(), 'Save').click();
        await lastValueFrom(ref.closed);

        const sent = update.mock.calls[0][1].manufacturers;
        expect(sent).toHaveLength(180);
        expect(sent[0]).toEqual({ manufacturerId: many[1].id, ...sentNumbers({ partNumber: 'PN-2', modelNumber: 'MD-2' }) });
        expect(sent[88]).toEqual({ manufacturerId: many[89].id, ...sentNumbers({ partNumber: 'PN-90', modelNumber: 'MD-90', tagNumber: 'CHANGED' }) });
        expect(sent[179]).toEqual({ manufacturerId: 6, ...sentNumbers({}) });
      }, 30_000);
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
      // The manufacturers are words in the cells of a table, with the same columns: no search to type in, no number to change, no Add line, and no button to take a line away.
      expect(readLines(dialog())).toEqual([{ number: '1', manufacturer: '29010420 · Acme Fasteners', numbers: cellsOf({ partNumber: 'AF-100', modelNumber: 'M-7', serialNumber: 'S-9' }) }]);
      const table = dialog().querySelector('erp-manufacturer-numbers') as HTMLElement;
      expect(table.querySelector('input')).toBeNull();
      expect(table.querySelector('button')).toBeNull();
      expect([...table.querySelectorAll('thead th')].map((heading) => textOf(heading))).toEqual(['Sl. no.', 'Manufacturer', ...MANUFACTURER_NUMBERS.map(({ label }) => label)]);
      expect(() => buttonByName(dialog(), 'Add line')).toThrow();
      expect(() => buttonByName(dialog(), 'Remove line 1')).toThrow();
      expect(textOf(dialog().querySelector('erp-item-supplier-rows') as Element)).toContain('SED-S003');
      // Only looked at: no box to name a supplier in, and nothing to do to a row.
      expect(textOf(dialog())).not.toContain('Name a supplier for this item');
      expect(() => buttonByName(dialog(), 'Remove, SED-S003 · Example Supplies LLC')).toThrow();
      expect(() => buttonByName(dialog(), 'Approved for…, SED-S003 · Example Supplies LLC')).toThrow();
      expect(textOf(dialog())).not.toContain('Add customer part number');
      expect(() => buttonByName(dialog(), 'Save')).toThrow();
      for (const call of [productGroups, units, findManufacturers, resolveManufacturer, searchManufacturers, customers, supplierIds, manufacturersOfSupplier, nextCode]) {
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

    it('says that an item has no manufacturers, and offers nothing to add one with', async () => {
      await open('view', { ...ITEM, manufacturers: [] });
      showTab('Manufacturer part numbers');

      const table = dialog().querySelector('erp-manufacturer-numbers') as HTMLElement;
      expect(textOf(table)).toContain('No manufacturers yet');
      expect(table.querySelector('button')).toBeNull();
      expect(textOf(tab('Manufacturer part numbers'))).toBe('Manufacturer part numbers');
    });

    it('asks for an Edit that opens the same item to change, which is where its lines can be added to and taken away', async () => {
      await open('view', ITEM);

      expect(buttonByName(dialog(), 'Edit')).toBeTruthy();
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

  it('has no accessibility violations on the tab of the manufacturers, with a hundred of them, as it is changed and as it is looked at', async () => {
    const many: ItemManufacturer[] = Array.from({ length: 100 }, (_, index) => ({
      id: 500 - index,
      name: `${29010001 + index} · Maker ${String(index + 1).padStart(3, '0')}`,
      ...sentNumbers({ partNumber: `PN-${index + 1}`, tagNumber: `TG-${index + 1}` }),
    }));
    const record = { ...ITEM, manufacturers: many };
    await open('edit', record);
    showTab('Manufacturer part numbers');
    await vi.waitFor(() => expect(readLines(dialog())).toHaveLength(100));

    await expectNoAxeViolations(dialog());
    TestBed.inject(ModalService).closeAll();
    await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).toBeNull());

    await open('view', record);
    showTab('Manufacturer part numbers');
    await vi.waitFor(() => expect(readLines(dialog())).toHaveLength(100));

    await expectNoAxeViolations(dialog());
  });

  it('has no accessibility violations on the tab of the manufacturers while it is empty, and while a line is marked', async () => {
    await open('create');
    showTab('Manufacturer part numbers');
    await expectNoAxeViolations(dialog());

    buttonByName(dialog(), 'Add line').click();
    await vi.waitFor(() => expect(readLines(dialog())).toHaveLength(1));
    typeInto(numberOfLine(dialog(), 'Tag number', 1), 'TG-4');
    buttonByName(dialog(), 'Save').click();
    await vi.waitFor(() => expect(wordsUnder(manufacturerOfLine(dialog(), 1))).toContain('Choose the manufacturer.'));

    await expectNoAxeViolations(dialog());
  });

  it('has no accessibility violations while the list of manufacturers of a line is open', async () => {
    await open('edit', ITEM);
    showTab('Manufacturer part numbers');
    typeInto(manufacturerOfLine(dialog(), 1), 'a');
    await vi.waitFor(() => expect(document.querySelectorAll('.cdk-overlay-container [role="option"]').length).toBe(2), { timeout: 3000 });

    await expectNoAxeViolations(dialog());
    await expectNoAxeViolations(document.querySelector('.cdk-overlay-container') as Element);
  });

  it('has no accessibility violations while the server is being asked what the manufacturer a file named is called', async () => {
    resolveManufacturer.mockReturnValue(new Subject<LookupOption<number> | null>());
    await openStarted(START);
    await vi.waitFor(() => expect(manufacturerOfLine(dialog(), 1).getAttribute('aria-busy')).toBe('true'));
    showTab('Manufacturer part numbers');

    await expectNoAxeViolations(dialog());
  });
});
