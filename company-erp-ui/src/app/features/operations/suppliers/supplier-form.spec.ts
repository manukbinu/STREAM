import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { CountryDirectory, CurrencyRates, EmirateDirectory, FileDownloads, ManufacturerSearch } from '@erp/core';
import { ModalService, NotificationService, PERMISSION_CHECKER, localDate, type RecordModalData, type SelectOption } from '@erp/ui';
import { NEVER, lastValueFrom, of, throwError, type Observable } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { chooseOption } from '../../../../testing/financial';
import { chipsOf, chooseAll, chooseMany, clearAll, multiSelectByLabel, optionsOf } from '../../../../testing/multi-select';
import { chooseFile, pngFile } from '../../../../testing/images';
import { SupplierForm } from './supplier-form';
import { NAME_ITEMS_PERMISSION } from './supplier-items';
import type { SupplierDetail } from './supplier-models';
import { SuppliersApi } from './suppliers-api';

const SUPPLIER: SupplierDetail = {
  id: 70,
  code: 'SED-S001',
  name: 'Example Supplies LLC',
  isActive: true,
  inactiveReason: null,
  activeFrom: '2026-01-15',
  taxNumber: '100000000000003',
  tradeLicenceNumber: 'CN-100200',
  countryCode: 'AE',
  emirateCode: 'AUH',
  paymentScheduleId: 3,
  paymentSchedule: '30 Days',
  location: 'Mussafah',
  poBox: '1234',
  mobile: null,
  phone: '02 555 0100',
  email: 'sales@example-supplies.test',
  website: null,
  fax: null,
  address: 'Street 4',
  isManufacturer: false,
  aliases: [],
  picture: null,
  bankAccounts: [
    {
      id: 21,
      accountName: 'Main account',
      accountNumber: null,
      iban: 'AE070331234567890123456',
      bankName: 'Example Bank',
      bankBranch: null,
      swiftCode: 'EXAMAEAA',
      currencyCode: 'AED',
      countryCode: 'AE',
      emirateCode: 'AUH',
      bankAddress: null,
      isDefault: true,
    },
  ],
  terms: [{ id: 8, title: 'Supply terms', body: 'Deliver to our yard.' }],
  contacts: [{ id: 11, name: 'Aisha', number: '050 1', designation: 'Sales', email: null }],
  documents: [],
  manufacturerIds: [6],
  productGroupIds: [4],
  manufacturers: [{ id: 6, name: '29010420 · Acme Fasteners' }],
  productGroups: [{ id: 4, name: '12 — Fasteners' }],
  madeItems: [],
  itemIds: [31],
  items: [{ id: 31, code: 'ITM-00031', name: 'Hex bolt M8', isActive: true, approvals: [{ manufacturerId: 6, manufacturer: '29010420 · Acme Fasteners', remarks: 'Migrated' }] }],
  branchId: 2,
  branchName: 'Stream Energy',
  isDeleted: false,
  createdAt: '2026-12-01T09:00:00Z',
  modifiedAt: null,
  version: 41,
};

/** The category of the company that makes a supplier a manufacturer, and an ordinary one. */
const MANUFACTURER_CATEGORY = 9;
const STOCKIST_CATEGORY = 5;

/**
 * A manufacturer is a supplier of the Manufacturer category: this one is "29010420 · Acme Fasteners", which is one of the manufacturers the server finds (id 6), and it also deals in
 * Bolt & Co (id 7). Three items list it.
 */
const MANUFACTURER: SupplierDetail = {
  ...SUPPLIER,
  id: 6,
  code: '29010420',
  name: 'Acme Fasteners',
  supplierCategoryId: MANUFACTURER_CATEGORY,
  supplierCategory: 'MANUFACTURER · Manufacturer',
  isManufacturer: true,
  aliases: ['Acme', 'ACME GmbH'],
  manufacturerIds: [7],
  manufacturers: [{ id: 7, name: '29010421 · Bolt & Co' }],
  madeItems: [
    { id: 31, code: 'ITM-00031', name: 'Hex bolt M8', isActive: true, partNumber: 'AF-100' },
    { id: 32, code: 'ITM-00032', name: 'Old gasket', isActive: false, partNumber: null },
    { id: 33, code: 'ITM-00033', name: 'Hex bolt M10', isActive: true, partNumber: 'AF-200' },
  ],
  itemIds: [],
  items: [],
};

const refusal = (status: number, error: unknown) => throwError(() => new HttpErrorResponse({ status, error }));

describe('SupplierForm', () => {
  const create = vi.fn();
  const update = vi.fn();
  const upload = vi.fn();
  const nextCode = vi.fn();
  const duplicates = vi.fn();
  /** What the server finds for what was typed in "Manufacturers it deals in", as `ManufacturerSearch` turns it into the options of a list. */
  const findManufacturers = vi.fn<(term: string) => Observable<readonly SelectOption<number>[]>>();
  const productGroups = vi.fn();
  const findItems = vi.fn();
  const supplierCategories = vi.fn();

  beforeEach(() => {
    create.mockReset();
    update.mockReset();
    upload.mockReset().mockReturnValue(of({ id: 77, fileName: 'logo.png', contentType: 'image/png', size: 10 }));
    nextCode.mockReset().mockReturnValue(of('SED-S002'));
    duplicates.mockReset().mockReturnValue(of([]));
    findManufacturers.mockReset().mockReturnValue(
      of([
        { value: 6, label: '29010420 · Acme Fasteners', description: 'DE' },
        { value: 7, label: '29010421 · Bolt & Co' },
      ]),
    );
    productGroups.mockReset().mockReturnValue(
      of([
        { id: 4, name: '12 — Fasteners' },
        { id: 5, name: '14 — Pipes' },
      ]),
    );
    findItems.mockReset().mockReturnValue(
      of([
        { id: 31, code: 'ITM-00031', name: 'Hex bolt M8' },
        { id: 33, code: 'ITM-00033', name: 'Hex bolt M10' },
      ]),
    );
    supplierCategories.mockReset().mockReturnValue(
      of([
        { id: STOCKIST_CATEGORY, code: 'STOCKIST', name: 'Stockist', isManufacturer: false },
        { id: MANUFACTURER_CATEGORY, code: 'MANUFACTURER', name: 'Manufacturer', isManufacturer: true },
      ]),
    );
    TestBed.configureTestingModule({
      providers: [
        {
          provide: SuppliersApi,
          useValue: {
            create,
            update,
            upload,
            nextCode,
            duplicates,
            documentTypes: () => of([{ id: 4, name: 'Trade licence' }]),
            pictureUrl: () => '/picture',
            documentFileUrl: () => '/file',
            paymentSchedules: () => of([{ id: 3, name: '30 Days' }]),
            supplierCategories,
            terms: () => of([{ id: 8, title: 'Supply terms', body: 'Deliver to our yard.' }]),
            productGroups,
            findItems,
          },
        },
        { provide: ManufacturerSearch, useValue: { selectSearch: findManufacturers } },
        {
          provide: CountryDirectory,
          useValue: {
            options: () => [
              { value: 'AE', label: 'United Arab Emirates' },
              { value: 'GB', label: 'United Kingdom' },
            ],
            nameOf: (code: string | null) => code ?? '',
            currencyOf: (code: string | null) => (code === 'AE' ? 'AED' : code === 'GB' ? 'GBP' : ''),
            currencies: () => [{ value: 'AED', label: 'AED' }],
            reload: () => undefined,
          },
        },
        { provide: CurrencyRates, useValue: { inAed: (code: string) => (code === 'AED' ? '1.0000 AED' : code === 'GBP' ? '4.6000 AED' : ''), reload: () => undefined } },
        { provide: EmirateDirectory, useValue: { options: () => [{ value: 'AUH', label: 'Abu Dhabi' }], nameOf: () => 'Abu Dhabi' } },
        { provide: PERMISSION_CHECKER, useValue: { can: () => true } },
        { provide: FileDownloads, useValue: { read: () => Promise.resolve(new Blob()), save: vi.fn() } },
      ],
    });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  const field = (label: string) => fieldByLabel(dialog(), label);
  const toggle = () => dialog().querySelector<HTMLInputElement>('input[role="switch"]') as HTMLInputElement;
  const hasSelect = (label: string) => [...dialog().querySelectorAll('erp-select')].some((select) => textOf(select).startsWith(label));
  /** What a field that can only be read says: it is text, not an input. */
  const readOnly = (label: string) => textOf([...dialog().querySelectorAll('erp-text-input')].find((input) => textOf(input).startsWith(label)) as Element);

  async function open(mode: 'create' | 'edit' | 'view', record: SupplierDetail | null = null, saveAndNew = false) {
    const ref = TestBed.inject(ModalService).open<SupplierForm, SupplierDetail, RecordModalData<SupplierDetail>>(SupplierForm, {
      title: 'Supplier',
      mode,
      size: 'xl',
      saveAndNew,
      data: { id: record?.id ?? null, record },
    });
    await vi.waitFor(() => expect(dialog().querySelector('form')).not.toBeNull());
    return ref;
  }

  it('starts active, in the United Arab Emirates, with the next ID filled in and the currency and rate shown', async () => {
    await open('create');

    expect(toggle().checked).toBe(true);
    await vi.waitFor(() => expect(field('Supplier ID').value).toBe('SED-S002'));
    expect(textOf(dialog())).toContain('The next free number. You can change it.');
    await vi.waitFor(() => expect(readOnly('Current rate')).toContain('1.0000 AED'));
    expect(readOnly('Currency')).toContain('AED');
    expect(hasSelect('Emirate')).toBe(true);
    for (const tab of ['Supplier Details', 'Contact', 'Bank', 'Terms and Conditions', 'Point of Contact', 'Documents', 'Supplies']) {
      expect(textOf(dialog())).toContain(tab);
    }
  });

  it('leaves the ID to be typed when there is none to follow yet', async () => {
    nextCode.mockReturnValue(of(null));
    await open('create');

    expect(field('Supplier ID').value).toBe('');
    expect(textOf(dialog())).toContain('Such as SED-S001.');
  });

  it('sends a new supplier as active from today', async () => {
    create.mockReturnValue(of(SUPPLIER));
    const ref = await open('create');
    await vi.waitFor(() => expect(field('Supplier ID').value).toBe('SED-S002'));

    typeInto(field('Supplier name'), '  New Supplier  ');
    buttonByName(dialog(), 'Save').click();
    await lastValueFrom(ref.closed);

    expect(create.mock.calls[0][0]).toMatchObject({
      code: 'SED-S002',
      name: 'New Supplier',
      isActive: true,
      activeFrom: localDate(new Date()),
      countryCode: 'AE',
      bankAccounts: [],
      termIds: [],
      contacts: [],
      documents: [],
      // Both lists are sent even when the supplier deals in nothing, so that the server never has to guess.
      manufacturerIds: [],
      productGroupIds: [],
      // A supplier that is not a manufacturer has no other names to say: none is sent, which leaves them as they are.
      aliases: null,
      itemIds: [],
    });
  });

  it('fills in the next ID again after Save and New', async () => {
    create.mockReturnValue(of(SUPPLIER));
    nextCode.mockReturnValueOnce(of('SED-S002')).mockReturnValue(of('SED-S003'));
    await open('create', null, true);
    await vi.waitFor(() => expect(field('Supplier ID').value).toBe('SED-S002'));

    typeInto(field('Supplier name'), 'New Supplier');
    // A person's typing is on the screen before they can press anything.
    TestBed.tick();
    buttonByName(dialog(), 'Save and New').click();

    await vi.waitFor(() => expect(field('Supplier ID').value).toBe('SED-S003'));
    expect(field('Supplier name').value).toBe('');
  });

  it('asks for an ID and a name', async () => {
    nextCode.mockReturnValue(of(null));
    await open('create');

    buttonByName(dialog(), 'Save').click();

    await vi.waitFor(() => expect(textOf(dialog())).toContain('Supplier ID is required.'));
    expect(textOf(dialog())).toContain('Supplier name is required.');
    expect(create).not.toHaveBeenCalled();
  });

  it('asks why when the status is switched off, and will not save without an answer', async () => {
    await open('edit', SUPPLIER);
    expect(textOf(dialog())).not.toContain('Why this supplier is not active.');

    toggle().click();
    await vi.waitFor(() => expect(textOf(dialog())).toContain('Why this supplier is not active.'));
    buttonByName(dialog(), 'Save').click();

    await vi.waitFor(() => expect(textOf(dialog())).toContain('Reason is required.'));
    expect(update).not.toHaveBeenCalled();
  });

  it('sends the whole supplier with its version', async () => {
    update.mockReturnValue(of(SUPPLIER));
    const ref = await open('edit', SUPPLIER);

    typeInto(field('Supplier name'), 'Example Supplies');
    buttonByName(dialog(), 'Save').click();
    await lastValueFrom(ref.closed);

    expect(update).toHaveBeenCalledWith(70, {
      code: 'SED-S001',
      name: 'Example Supplies',
      isActive: true,
      inactiveReason: null,
      activeFrom: '2026-01-15',
      taxNumber: '100000000000003',
      tradeLicenceNumber: 'CN-100200',
      countryCode: 'AE',
      emirateCode: 'AUH',
      paymentScheduleId: 3,
      supplierCategoryId: null,
      location: 'Mussafah',
      poBox: '1234',
      mobile: null,
      phone: '02 555 0100',
      email: 'sales@example-supplies.test',
      website: null,
      fax: null,
      address: 'Street 4',
      pictureFileId: null,
      bankAccounts: SUPPLIER.bankAccounts,
      termIds: [8],
      contacts: SUPPLIER.contacts,
      documents: [],
      manufacturerIds: [6],
      productGroupIds: [4],
      aliases: null,
      itemIds: [31],
      version: 41,
    });
    expect(nextCode).not.toHaveBeenCalled();
  });

  it('asks for an emirate only in the United Arab Emirates, and sends none elsewhere', async () => {
    update.mockReturnValue(of(SUPPLIER));
    const ref = await open('edit', SUPPLIER);
    expect(hasSelect('Emirate')).toBe(true);

    await chooseOption(dialog(), 'Country', 'United Kingdom');
    await vi.waitFor(() => expect(readOnly('Currency')).toContain('GBP'));
    expect(readOnly('Current rate')).toContain('4.6000 AED');
    expect(hasSelect('Emirate')).toBe(false);

    buttonByName(dialog(), 'Save').click();
    await lastValueFrom(ref.closed);
    expect(update.mock.calls[0][1]).toMatchObject({ countryCode: 'GB', emirateCode: null });
  });

  it('warns when another supplier has the same TRN, and still saves', async () => {
    duplicates.mockReturnValue(of([{ id: 3, code: 'SED-S009', name: 'Other Trading', sameTaxNumber: true, sameTradeLicenceNumber: false }]));
    update.mockReturnValue(of(SUPPLIER));
    const ref = await open('edit', SUPPLIER);

    await vi.waitFor(() => expect(textOf(dialog())).toContain('SED-S009 Other Trading has the same TRN number.'), { timeout: 2000 });
    expect(duplicates).toHaveBeenCalledWith('100000000000003', 'CN-100200', 70);

    buttonByName(dialog(), 'Save').click();
    await lastValueFrom(ref.closed);
    expect(update).toHaveBeenCalled();
  });

  it('puts a taken ID beside its box', async () => {
    update.mockReturnValue(refusal(409, { code: 'supplier.code_taken', detail: 'Another supplier already has this ID.' }));
    await open('edit', SUPPLIER);

    typeInto(field('Supplier ID'), 'SED-S009');
    buttonByName(dialog(), 'Save').click();

    await vi.waitFor(() => expect(textOf(dialog())).toContain('Another supplier already has this ID.'));
    expect(field('Supplier ID').getAttribute('aria-invalid')).toBe('true');
  });

  it('says above the form what the server says about one of the tables', async () => {
    update.mockReturnValue(refusal(400, { code: 'supplier.iban_invalid', errors: { bankAccounts: ["The IBAN of the account 'Main account' is not right."] } }));
    await open('edit', SUPPLIER);

    typeInto(field('Supplier name'), 'Example Supplies');
    buttonByName(dialog(), 'Save').click();

    await vi.waitFor(() => expect(textOf(dialog().querySelector('[role="alert"]') as Element)).toContain("The IBAN of the account 'Main account' is not right."));
  });

  it('shows its bank account, terms and contact, and a view of them offers nothing to change', async () => {
    await open('view', SUPPLIER);

    for (const text of ['Main account', 'Example Bank', 'AE07 0331 2345 6789 0123 456', 'Default', 'Supply terms', 'Deliver to our yard.', 'Aisha']) {
      expect(textOf(dialog())).toContain(text);
    }
    expect(textOf(dialog())).not.toContain('Add bank account');
    expect(textOf(dialog())).not.toContain('Add contact');
    expect(textOf(dialog())).not.toContain('Add document');
    expect(duplicates).not.toHaveBeenCalled();
  });

  it('sends the chosen picture when the supplier is saved', async () => {
    update.mockReturnValue(of(SUPPLIER));
    const ref = await open('edit', SUPPLIER);

    chooseFile(dialog(), pngFile(64, 64));
    await vi.waitFor(() => expect(textOf(dialog())).toContain('Replace'));
    buttonByName(dialog(), 'Save').click();
    await lastValueFrom(ref.closed);

    expect(upload).toHaveBeenCalledWith('picture', expect.any(File));
    expect(update.mock.calls[0][1].pictureFileId).toBe(77);
  });

  describe('the Supplies tab', () => {
    const tab = (name: string) => [...dialog().querySelectorAll<HTMLButtonElement>('[role="tab"]')].find((each) => textOf(each).startsWith(name)) as HTMLButtonElement;
    const selectedTab = () => textOf(dialog().querySelector('[role="tab"][aria-selected="true"]') as Element);

    it('says how an enquiry finds its suppliers, and shows the manufacturers and product groups the supplier deals in by name', async () => {
      await open('edit', SUPPLIER);

      expect(textOf(dialog())).toContain(
        "An enquiry for an item goes to the suppliers named on the item, to its manufacturers that have an email address and to the suppliers that deal in them. When the customer's document names a manufacturer you have, it goes to that one and its dealers instead of the item's manufacturers. The groups say what the supplier deals in; they never decide who is asked.",
      );
      expect(chipsOf(dialog(), 'Manufacturers it deals in')).toEqual(['29010420 · Acme Fasteners']);
      expect(chipsOf(dialog(), 'Main groups and sub groups it deals in')).toEqual([
        '12 — Fasteners',
      ]);
      expect(textOf(tab('Supplies'))).toBe('Supplies 3');
    });

    it('names the manufacturers it deals in at once, as the server wrote them (ID and name), and asks the server nothing until the list is opened', async () => {
      await open('edit', SUPPLIER);

      expect(chipsOf(dialog(), 'Manufacturers it deals in')).toEqual(['29010420 · Acme Fasteners']);
      expect(findManufacturers).not.toHaveBeenCalled();
    });

    it('offers what the server finds for what is typed, by ID and name, and the groups that are active', async () => {
      await open('edit', SUPPLIER);

      expect(await optionsOf(dialog(), 'Manufacturers it deals in')).toEqual([
        '29010420 · Acme FastenersDE',
        '29010421 · Bolt & Co',
      ]);
      expect(findManufacturers).toHaveBeenCalledWith('');
      expect(await optionsOf(dialog(), 'Main groups and sub groups it deals in')).toEqual([
        '12 — Fasteners',
        '14 — Pipes',
      ]);
    });

    it('searches the server as the person types, and shows what it answers as it answers it', async () => {
      await open('edit', SUPPLIER);
      findManufacturers.mockReturnValue(of([{ value: 9, label: '29010999 · Zeta Valves' }]));
      const field = multiSelectByLabel(dialog(), 'Manufacturers it deals in');

      field.querySelector<HTMLButtonElement>('button[role="combobox"]')?.click();
      await vi.waitFor(() => expect(document.querySelector('input.search-input')).not.toBeNull());
      typeInto(document.querySelector('input.search-input') as HTMLInputElement, 'zeta');

      await vi.waitFor(() => expect(findManufacturers).toHaveBeenCalledWith('zeta'));
      await vi.waitFor(() => expect([...document.querySelectorAll('.cdk-overlay-container [role="option"]')].map((option) => textOf(option))).toEqual(['29010999 · Zeta Valves']));
    });

    it('sends the ones that were chosen, in the order they were chosen, and the ones that were taken away, both lists whole', async () => {
      update.mockReturnValue(of(SUPPLIER));
      const ref = await open('edit', SUPPLIER);

      await chooseMany(dialog(), 'Manufacturers it deals in', 'Bolt & Co');
      await chooseMany(dialog(), 'Main groups and sub groups it deals in', 'Fasteners');
      expect(chipsOf(dialog(), 'Manufacturers it deals in')).toEqual(['29010420 · Acme Fasteners', '29010421 · Bolt & Co']);
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(update.mock.calls[0][1]).toMatchObject({
        manufacturerIds: [6, 7],
        productGroupIds: [],
      });
    });

    it('has "Select all" for the groups and "Select all shown" for the manufacturers, which chooses what the list shows after what is held', async () => {
      update.mockReturnValue(of(SUPPLIER));
      const ref = await open('edit', SUPPLIER);

      await chooseAll(dialog(), 'Main groups and sub groups it deals in');
      await chooseAll(dialog(), 'Manufacturers it deals in');

      expect(chipsOf(dialog(), 'Main groups and sub groups it deals in')).toEqual(['12 — Fasteners', '14 — Pipes']);
      expect(chipsOf(dialog(), 'Manufacturers it deals in')).toEqual(['29010420 · Acme Fasteners', '29010421 · Bolt & Co']);
      // The tab counts what it holds, whatever way it was chosen: two manufacturers, two groups and the one item.
      expect(textOf(tab('Supplies'))).toBe('Supplies 5');
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(update.mock.calls[0][1]).toMatchObject({ manufacturerIds: [6, 7], productGroupIds: [4, 5] });
    });

    it('takes everything off with "Clear", the manufacturers the list is not showing too', async () => {
      update.mockReturnValue(of(SUPPLIER));
      const ref = await open('edit', SUPPLIER);
      findManufacturers.mockReturnValue(of([{ value: 9, label: '29010999 · Zeta Valves' }]));

      await clearAll(dialog(), 'Manufacturers it deals in');
      await clearAll(dialog(), 'Main groups and sub groups it deals in');

      expect(chipsOf(dialog(), 'Manufacturers it deals in')).toEqual([]);
      expect(chipsOf(dialog(), 'Main groups and sub groups it deals in')).toEqual([]);
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(update.mock.calls[0][1]).toMatchObject({ manufacturerIds: [], productGroupIds: [] });
    });

    it('sends a manufacturer taken away, and the one that is chosen after it goes last', async () => {
      update.mockReturnValue(of(SUPPLIER));
      const ref = await open('edit', SUPPLIER);

      dialog().querySelector<HTMLButtonElement>('button[aria-label="Remove 29010420 · Acme Fasteners"]')?.click();
      await chooseMany(dialog(), 'Manufacturers it deals in', 'Bolt & Co');
      await chooseMany(dialog(), 'Manufacturers it deals in', 'Acme Fasteners');
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(update.mock.calls[0][1].manufacturerIds).toEqual([7, 6]);
    });

    it('shows a manufacturer it deals in that is switched off, by the name the server wrote, so that it can be seen and taken away', async () => {
      update.mockReturnValue(of(SUPPLIER));
      const ref = await open('edit', {
        ...SUPPLIER,
        manufacturerIds: [6, 99],
        manufacturers: [
          { id: 6, name: '29010420 · Acme Fasteners' },
          { id: 99, name: 'Old Maker' },
        ],
      });
      expect(chipsOf(dialog(), 'Manufacturers it deals in')).toEqual(['29010420 · Acme Fasteners', 'Old Maker']);

      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(update.mock.calls[0][1].manufacturerIds).toEqual([6, 99]);
    });

    it('does not stop a save because the server cannot be asked: what it deals in is kept', async () => {
      findManufacturers.mockReturnValue(refusal(500, { code: 'server.error', detail: 'Failed.' }));
      update.mockReturnValue(of(SUPPLIER));
      const ref = await open('edit', SUPPLIER);

      multiSelectByLabel(dialog(), 'Manufacturers it deals in').querySelector<HTMLButtonElement>('button[role="combobox"]')?.click();
      await vi.waitFor(() => expect(textOf(document.querySelector('.cdk-overlay-container') as HTMLElement)).toContain('The search failed.'));
      document.body.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));

      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(update.mock.calls[0][1].manufacturerIds).toEqual([6]);
    });

    it('puts what the server says about them beside them, and shows their tab', async () => {
      update.mockReturnValue(refusal(400, { code: 'supplier.manufacturer_unavailable', errors: { manufacturerIds: ['Some of these manufacturers cannot be chosen.'] } }));
      await open('edit', SUPPLIER);
      expect(selectedTab()).toContain('Supplier Details');

      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(selectedTab()).toContain('Supplies'));
      expect(textOf(dialog())).toContain('Some of these manufacturers cannot be chosen.');
      expect(tab('Supplies').hasAttribute('data-error')).toBe(true);
    });

    it('is only looked at in a view', async () => {
      await open('view', SUPPLIER);

      expect(chipsOf(dialog(), 'Manufacturers it deals in')).toEqual(['29010420 · Acme Fasteners']);
      expect(chipsOf(dialog(), 'Main groups and sub groups it deals in')).toEqual([
        '12 — Fasteners',
      ]);
      expect(findManufacturers).not.toHaveBeenCalled();
    });

    describe('the items it is named for', () => {
      const items = () => dialog().querySelector('erp-supplier-items') as HTMLElement;
      const lookup = () => items().querySelector('erp-multi-select');

      const toasts = () => TestBed.inject(NotificationService).toasts().map((toast) => toast.message);

      it('says what saving does with the list, and shows the items the supplier is named for by their ID and name', async () => {
        await open('edit', SUPPLIER);

        expect(textOf(dialog())).toContain(
          "Saving puts this supplier on the Suppliers tab of each item listed here: it is the same list as the suppliers named in the item's window. An item is asked of the suppliers it names, beside its manufacturers and the suppliers that deal in them.",
        );
        expect(textOf(items())).toContain('ITM-00031');
        expect(textOf(items())).toContain('Hex bolt M8');
        expect(lookup()).not.toBeNull();
      });

      it('sends the items picked while the supplier is being added, and says that they name it from now on', async () => {
        create.mockReturnValue(of(SUPPLIER));
        const ref = await open('create');
        await vi.waitFor(() => expect(field('Supplier ID').value).toBe('SED-S002'));
        typeInto(field('Supplier name'), 'New Supplier');

        await chooseMany(items(), 'Name this supplier for items', 'ITM-00031');
        await chooseMany(items(), 'Name this supplier for items', 'ITM-00033');
        await vi.waitFor(() => expect(textOf(items())).toContain('Hex bolt M10'));
        buttonByName(dialog(), 'Save').click();
        await lastValueFrom(ref.closed);

        expect(create.mock.calls[0][0]).toMatchObject({ itemIds: [31, 33] });
        expect(toasts()).toEqual(['Supplier added. It is now on the Suppliers tab of 2 items.']);
      });

      it('says how many items name each supplier that is added, one after another with Save and New', async () => {
        create.mockReturnValue(of(SUPPLIER));
        nextCode.mockReturnValueOnce(of('SED-S002')).mockReturnValueOnce(of('SED-S003')).mockReturnValue(of('SED-S004'));
        await open('create', null, true);
        await vi.waitFor(() => expect(field('Supplier ID').value).toBe('SED-S002'));

        typeInto(field('Supplier name'), 'One item');
        await chooseMany(items(), 'Name this supplier for items', 'ITM-00031');
        await vi.waitFor(() => expect(textOf(items())).toContain('Hex bolt M8'));
        buttonByName(dialog(), 'Save and New').click();
        await vi.waitFor(() => expect(field('Supplier ID').value).toBe('SED-S003'));

        // The next one starts with no items, and says nothing of them.
        typeInto(field('Supplier name'), 'No items');
        TestBed.tick();
        buttonByName(dialog(), 'Save and New').click();
        await vi.waitFor(() => expect(field('Supplier ID').value).toBe('SED-S004'));

        expect(create.mock.calls.map(([input]) => input.itemIds)).toEqual([[31], []]);
        expect([...toasts()].sort()).toEqual(['Supplier added.', 'Supplier added. It is now on the Suppliers tab of 1 item.']);
      });

      it('shows what the supplier is approved for on each item, and says that it is changed in the item\'s window', async () => {
        await open('edit', SUPPLIER);

        expect(textOf(items())).toContain('Approved for');
        expect(textOf(items())).toContain('29010420 · Acme Fasteners');
        expect(textOf(items())).toContain('Migrated');
        expect(textOf(dialog())).toContain("What this supplier is approved for on each item is shown here and changed in the item's window.");
      });

      it('does not send what the supplier is approved for: only the ids of the items, as it always did', async () => {
        update.mockReturnValue(of(SUPPLIER));
        const ref = await open('edit', SUPPLIER);

        buttonByName(dialog(), 'Save').click();
        await lastValueFrom(ref.closed);

        expect(update.mock.calls[0][1].itemIds).toEqual([31]);
        expect(JSON.stringify(update.mock.calls[0][1])).not.toContain('approvals');
      });

      it('names the supplier for another item found by searching, and sends the ids of all of them', async () => {
        update.mockReturnValue(of(SUPPLIER));
        const ref = await open('edit', SUPPLIER);

        await chooseMany(items(), 'Name this supplier for items', 'ITM-00033');
        expect(findItems).toHaveBeenCalledWith('');
        await vi.waitFor(() => expect(textOf(items())).toContain('Hex bolt M10'));
        expect(textOf(tab('Supplies'))).toBe('Supplies 4');

        buttonByName(dialog(), 'Save').click();
        await lastValueFrom(ref.closed);

        expect(update.mock.calls[0][1]).toMatchObject({ itemIds: [31, 33] });
        expect(toasts()).toEqual(['Supplier saved.']);
      });

      it('takes an item away, and sends the list without it', async () => {
        update.mockReturnValue(of(SUPPLIER));
        const ref = await open('edit', SUPPLIER);

        buttonByName(items(), 'Remove, ITM-00031').click();
        await vi.waitFor(() => expect(textOf(items())).toContain('No items named'));
        buttonByName(dialog(), 'Save').click();
        await lastValueFrom(ref.closed);

        expect(update.mock.calls[0][1]).toMatchObject({ itemIds: [] });
      });

      it('keeps an item that has been switched off, by its name, and says so', async () => {
        update.mockReturnValue(of(SUPPLIER));
        const ref = await open('edit', { ...SUPPLIER, items: [{ id: 31, code: 'ITM-00031', name: 'Hex bolt M8', isActive: false, approvals: [] }] });

        expect(textOf(items())).toContain('Switched off');
        buttonByName(dialog(), 'Save').click();
        await lastValueFrom(ref.closed);

        expect(update.mock.calls[0][1]).toMatchObject({ itemIds: [31] });
      });

      it('is left alone, and left out of what is sent, by a person who may not change items', async () => {
        TestBed.overrideProvider(PERMISSION_CHECKER, { useValue: { can: (code: string) => code !== NAME_ITEMS_PERMISSION } });
        update.mockReturnValue(of(SUPPLIER));
        const ref = await open('edit', SUPPLIER);

        expect(textOf(items())).toContain('ITM-00031');
        expect(lookup()).toBeNull();
        expect(() => buttonByName(items(), 'Remove, ITM-00031')).toThrow();
        expect(textOf(dialog())).toContain("The same list as the suppliers named in each item's window.");
        expect(textOf(dialog())).toContain('You may not change it: that takes the right to change items.');
        expect(textOf(dialog())).not.toContain('Saving puts this supplier');

        buttonByName(dialog(), 'Save').click();
        await lastValueFrom(ref.closed);

        expect(update.mock.calls[0][1]).not.toHaveProperty('itemIds');
      });

      it('is only looked at in a view', async () => {
        await open('view', SUPPLIER);

        expect(textOf(items())).toContain('ITM-00031');
        expect(lookup()).toBeNull();
        expect(textOf(dialog())).toContain("The same list as the suppliers named in each item's window.");
        expect(textOf(dialog())).not.toContain('Saving puts this supplier');
        expect(textOf(dialog())).not.toContain('You may not change it');
      });

      it('puts what the server says about it above the form, and shows the tab', async () => {
        update.mockReturnValue(refusal(400, { code: 'supplier.item_unavailable', errors: { itemIds: ['Some of these items cannot be chosen.'] } }));
        await open('edit', SUPPLIER);

        buttonByName(dialog(), 'Save').click();

        await vi.waitFor(() => expect(textOf(dialog().querySelector('[role="alert"]') as Element)).toContain('Some of these items cannot be chosen.'));
      });
    });
  });

  describe('a manufacturer: a supplier whose category is Manufacturer', () => {
    const tab = (name: string) => [...dialog().querySelectorAll<HTMLButtonElement>('[role="tab"]')].find((each) => textOf(each).startsWith(name)) as HTMLButtonElement;
    const selectedTab = () => textOf(dialog().querySelector('[role="tab"][aria-selected="true"]') as Element);
    const madeItems = () => dialog().querySelector('erp-supplier-made-items') as HTMLElement | null;
    const hasOtherNames = () => [...dialog().querySelectorAll('label')].some((label) => textOf(label).startsWith('Other names'));
    const MAKES = 'Other manufacturers it also deals in';
    const DEALS = 'Manufacturers it deals in';
    const hasMultiSelect = (label: string) => [...dialog().querySelectorAll('erp-multi-select')].some((each) => textOf(each).startsWith(label));

    describe('what its dropdown of manufacturers is', () => {
      it('"Other manufacturers it also deals in" for a manufacturer, with the makes it also sells and the words that its own make needs no entry', async () => {
        await open('edit', MANUFACTURER);

        expect(hasMultiSelect(MAKES)).toBe(true);
        expect(hasMultiSelect(DEALS)).toBe(false);
        expect(chipsOf(dialog(), MAKES)).toEqual(['29010421 · Bolt & Co']);
        expect(textOf(multiSelectByLabel(dialog(), MAKES))).toContain('Optional: its own make needs no entry.');
      });

      it('"Manufacturers it deals in" for any other supplier, as it always was', async () => {
        await open('edit', SUPPLIER);

        expect(hasMultiSelect(DEALS)).toBe(true);
        expect(hasMultiSelect(MAKES)).toBe(false);
        expect(textOf(multiSelectByLabel(dialog(), DEALS))).not.toContain('its own make needs no entry');
      });

      it('follows the category as the person chooses it, while a supplier is added', async () => {
        await open('create');
        expect(hasMultiSelect(DEALS)).toBe(true);

        await chooseOption(dialog(), 'Supplier category', 'Manufacturer');
        await vi.waitFor(() => expect(hasMultiSelect(MAKES)).toBe(true));
        expect(hasMultiSelect(DEALS)).toBe(false);

        await chooseOption(dialog(), 'Supplier category', 'Stockist');
        await vi.waitFor(() => expect(hasMultiSelect(DEALS)).toBe(true));
        expect(hasMultiSelect(MAKES)).toBe(false);
      });

      it('is known as a manufacturer from its own record while the categories have not come, or when its category is not on offer any more', async () => {
        supplierCategories.mockReturnValue(NEVER);

        await open('edit', MANUFACTURER);

        expect(hasMultiSelect(MAKES)).toBe(true);
        expect(hasOtherNames()).toBe(true);
      });

      it('is not taken for a manufacturer for want of an answer: a supplier whose record does not say so is an ordinary one', async () => {
        supplierCategories.mockReturnValue(NEVER);

        await open('edit', SUPPLIER);

        expect(hasMultiSelect(DEALS)).toBe(true);
        expect(hasOtherNames()).toBe(false);
      });
    });

    describe('the supplier itself is never one of the manufacturers it deals in', () => {
      it('is not offered when the list is opened, though the server finds it among the manufacturers', async () => {
        await open('edit', MANUFACTURER);

        expect(await optionsOf(dialog(), MAKES)).toEqual(['29010421 · Bolt & Co']);
        expect(findManufacturers).toHaveBeenCalledWith('');
      });

      it('is not offered as the person types either, however the server answers', async () => {
        await open('edit', MANUFACTURER);
        findManufacturers.mockReturnValue(
          of([
            { value: 6, label: '29010420 · Acme Fasteners' },
            { value: 9, label: '29010999 · Zeta Valves' },
          ]),
        );

        multiSelectByLabel(dialog(), MAKES).querySelector<HTMLButtonElement>('button[role="combobox"]')?.click();
        await vi.waitFor(() => expect(document.querySelector('input.search-input')).not.toBeNull());
        typeInto(document.querySelector('input.search-input') as HTMLInputElement, 'a');

        await vi.waitFor(() => expect(findManufacturers).toHaveBeenCalledWith('a'));
        await vi.waitFor(() => expect([...document.querySelectorAll('.cdk-overlay-container [role="option"]')].map((option) => textOf(option))).toEqual(['29010999 · Zeta Valves']));
      });

      it('is not shown nor sent among the makes it deals in, even when a record says so', async () => {
        update.mockReturnValue(of(MANUFACTURER));
        const ref = await open('edit', {
          ...MANUFACTURER,
          manufacturerIds: [6, 7],
          manufacturers: [
            { id: 6, name: '29010420 · Acme Fasteners' },
            { id: 7, name: '29010421 · Bolt & Co' },
          ],
        });
        expect(chipsOf(dialog(), MAKES)).toEqual(['29010421 · Bolt & Co']);

        buttonByName(dialog(), 'Save').click();
        await lastValueFrom(ref.closed);

        expect(update.mock.calls[0][1].manufacturerIds).toEqual([7]);
      });

      it('sends the other makes it deals in, whole, as it does for every supplier, and none when there are none', async () => {
        update.mockReturnValue(of(MANUFACTURER));
        const ref = await open('edit', { ...MANUFACTURER, manufacturerIds: [], manufacturers: [] });
        expect(chipsOf(dialog(), MAKES)).toEqual([]);

        buttonByName(dialog(), 'Save').click();
        await lastValueFrom(ref.closed);

        expect(update.mock.calls[0][1]).toMatchObject({ manufacturerIds: [] });
      });

      it('still offers every manufacturer to a supplier that is not one', async () => {
        await open('edit', SUPPLIER);

        expect(await optionsOf(dialog(), DEALS)).toEqual(['29010420 · Acme FastenersDE', '29010421 · Bolt & Co']);
      });
    });

    describe('the items it makes', () => {
      it('are shown, read-only, on the Supplies tab: each with its ID, name, part number and whether it is in use', async () => {
        await open('edit', MANUFACTURER);

        expect(textOf(dialog())).toContain('Items it makes');
        const table = madeItems() as HTMLElement;
        expect(table).not.toBeNull();
        expect([...table.querySelectorAll('thead th')].map((heading) => textOf(heading))).toEqual(['Item ID', 'Name', 'Part number', 'Status']);
        expect([...table.querySelectorAll('tbody tr')].map((row) => [...row.querySelectorAll('th, td')].map((cell) => textOf(cell)))).toEqual([
          ['ITM-00031', 'Hex bolt M8', 'AF-100', 'Active'],
          ['ITM-00032', 'Old gasket', '', 'Inactive'],
          ['ITM-00033', 'Hex bolt M10', 'AF-200', 'Active'],
        ]);
        // Nothing in it can be changed here: the lines are made in the item's window.
        expect(table.querySelectorAll('button, input, textarea').length).toBe(0);
        expect(textOf(dialog())).toContain("They are added and changed in the item's window, on its Manufacturer part numbers tab.");
      });

      it('are not counted in the badge of the Supplies tab, which counts what the supplier itself deals in and is named for', async () => {
        await open('edit', MANUFACTURER);

        // The one other make, the one group, and no item named: three items made are not part of it.
        expect(textOf(tab('Supplies'))).toBe('Supplies 2');
      });

      it('say what to do when no item lists the manufacturer yet', async () => {
        await open('edit', { ...MANUFACTURER, madeItems: [] });

        expect(textOf(madeItems() as HTMLElement)).toContain("No item lists this manufacturer yet. Add it on the item's Manufacturer part numbers tab.");
        expect((madeItems() as HTMLElement).querySelectorAll('tbody tr').length).toBe(0);
      });

      it('are shown in a view too', async () => {
        await open('view', MANUFACTURER);

        expect(textOf(madeItems() as HTMLElement)).toContain('ITM-00033');
        expect(textOf(madeItems() as HTMLElement)).toContain('AF-200');
      });

      it('are not shown for a supplier that is not a manufacturer', async () => {
        await open('edit', SUPPLIER);

        expect(madeItems()).toBeNull();
        expect(textOf(dialog())).not.toContain('Items it makes');
      });

      it('are not shown while a manufacturer is being added, even once its category is chosen: nothing lists it yet', async () => {
        await open('create');
        await chooseOption(dialog(), 'Supplier category', 'Manufacturer');
        await vi.waitFor(() => expect(hasMultiSelect(MAKES)).toBe(true));

        expect(madeItems()).toBeNull();
        expect(textOf(dialog())).not.toContain('Items it makes');
      });

      it('go when a manufacturer is given another category, and come back when it is given the category again', async () => {
        await open('edit', MANUFACTURER);
        expect(madeItems()).not.toBeNull();

        await chooseOption(dialog(), 'Supplier category', 'Stockist');
        await vi.waitFor(() => expect(madeItems()).toBeNull());

        await chooseOption(dialog(), 'Supplier category', 'Manufacturer');
        await vi.waitFor(() => expect(madeItems()).not.toBeNull());
      });

      it('are never sent: the supplier\'s Save carries nothing of them', async () => {
        update.mockReturnValue(of(MANUFACTURER));
        const ref = await open('edit', MANUFACTURER);

        buttonByName(dialog(), 'Save').click();
        await lastValueFrom(ref.closed);

        expect(JSON.stringify(update.mock.calls[0][1])).not.toContain('madeItems');
        expect(JSON.stringify(update.mock.calls[0][1])).not.toContain('AF-100');
      });
    });

    describe('its other names', () => {
      it('are a box on the Supplier Details tab, holding the names it has, one on each line', async () => {
        await open('edit', MANUFACTURER);

        expect(field('Other names').value).toBe('Acme\nACME GmbH');
        expect(textOf(dialog())).toContain("The other names this manufacturer goes by, one on each line: a customer's RFQ finds it by them.");
      });

      it('are not asked of a supplier that is not a manufacturer', async () => {
        await open('edit', SUPPLIER);

        expect(hasOtherNames()).toBe(false);
      });

      it('come with the category while a supplier is added, and go with it', async () => {
        await open('create');
        expect(hasOtherNames()).toBe(false);

        await chooseOption(dialog(), 'Supplier category', 'Manufacturer');
        await vi.waitFor(() => expect(hasOtherNames()).toBe(true));
        expect(field('Other names').value).toBe('');

        await chooseOption(dialog(), 'Supplier category', 'Stockist');
        await vi.waitFor(() => expect(hasOtherNames()).toBe(false));
      });

      it('are only read in a view', async () => {
        await open('view', MANUFACTURER);

        expect(textOf(dialog())).toContain('Other names');
        expect(textOf(dialog())).toContain('Acme');
        expect(textOf(dialog())).toContain('ACME GmbH');
        expect(dialog().querySelector('textarea')).toBeNull();
      });

      it('are sent one to a line, trimmed, the blank lines left out: the whole list', async () => {
        update.mockReturnValue(of(MANUFACTURER));
        const ref = await open('edit', MANUFACTURER);

        typeInto(field('Other names'), 'Acme\n\n ACME Ltd \n');
        buttonByName(dialog(), 'Save').click();
        await lastValueFrom(ref.closed);

        expect(update.mock.calls[0][1]).toMatchObject({ supplierCategoryId: MANUFACTURER_CATEGORY, aliases: ['Acme', 'ACME Ltd'] });
      });

      it('are sent as they were loaded when nothing is changed, and an empty list takes them all away', async () => {
        update.mockReturnValue(of(MANUFACTURER));
        const first = await open('edit', MANUFACTURER);
        buttonByName(dialog(), 'Save').click();
        await lastValueFrom(first.closed);
        expect(update.mock.calls[0][1].aliases).toEqual(['Acme', 'ACME GmbH']);

        const second = await open('edit', MANUFACTURER);
        typeInto(field('Other names'), '');
        buttonByName(dialog(), 'Save').click();
        await lastValueFrom(second.closed);
        expect(update.mock.calls[1][1].aliases).toEqual([]);
      });

      it('are sent with a manufacturer that is being added', async () => {
        create.mockReturnValue(of(MANUFACTURER));
        const ref = await open('create');
        await vi.waitFor(() => expect(field('Supplier ID').value).toBe('SED-S002'));

        typeInto(field('Supplier name'), 'Acme Fasteners');
        await chooseOption(dialog(), 'Supplier category', 'Manufacturer');
        await vi.waitFor(() => expect(hasOtherNames()).toBe(true));
        typeInto(field('Other names'), 'Acme');
        buttonByName(dialog(), 'Save').click();
        await lastValueFrom(ref.closed);

        expect(create.mock.calls[0][0]).toMatchObject({ supplierCategoryId: MANUFACTURER_CATEGORY, aliases: ['Acme'] });
      });

      it('are none (left as they are) for a supplier whose category is not Manufacturer', async () => {
        update.mockReturnValue(of(SUPPLIER));
        const ref = await open('edit', SUPPLIER);

        buttonByName(dialog(), 'Save').click();
        await lastValueFrom(ref.closed);

        expect(update.mock.calls[0][1]).toHaveProperty('aliases', null);
      });

      it('are none too when the category is changed from Manufacturer to another, whatever was typed before', async () => {
        update.mockReturnValue(of(MANUFACTURER));
        const ref = await open('edit', MANUFACTURER);

        typeInto(field('Other names'), 'Something else');
        await chooseOption(dialog(), 'Supplier category', 'Stockist');
        await vi.waitFor(() => expect(hasOtherNames()).toBe(false));
        buttonByName(dialog(), 'Save').click();
        await lastValueFrom(ref.closed);

        expect(update.mock.calls[0][1]).toMatchObject({ supplierCategoryId: STOCKIST_CATEGORY, aliases: null });
      });

      it('say that there are too many, or that one is too long, and nothing is saved', async () => {
        await open('edit', MANUFACTURER);

        typeInto(field('Other names'), Array.from({ length: 21 }, (_, index) => `Name ${index}`).join('\n'));
        buttonByName(dialog(), 'Save').click();

        await vi.waitFor(() => expect(textOf(dialog())).toContain('There can be at most 20 other names, one on each line.'));
        expect(tab('Supplier Details').hasAttribute('data-error')).toBe(true);
        typeInto(field('Other names'), 'y'.repeat(101));
        await vi.waitFor(() => expect(textOf(dialog())).toContain('Each name can have at most 100 characters.'));
        expect(update).not.toHaveBeenCalled();
      });

      it('stop marking the Supplier Details tab as wrong once the category is not Manufacturer and the box is gone', async () => {
        await open('edit', MANUFACTURER);
        typeInto(field('Other names'), Array.from({ length: 21 }, (_, index) => `Name ${index}`).join('\n'));
        buttonByName(dialog(), 'Save').click();
        await vi.waitFor(() => expect(tab('Supplier Details').hasAttribute('data-error')).toBe(true));

        await chooseOption(dialog(), 'Supplier category', 'Stockist');

        await vi.waitFor(() => expect(hasOtherNames()).toBe(false));
        await vi.waitFor(() => expect(tab('Supplier Details').hasAttribute('data-error')).toBe(false));
      });

      it('do not hold up a save once the category is not Manufacturer: a box that is not there counts for nothing', async () => {
        update.mockReturnValue(of(MANUFACTURER));
        const ref = await open('edit', MANUFACTURER);

        typeInto(field('Other names'), Array.from({ length: 21 }, (_, index) => `Name ${index}`).join('\n'));
        await chooseOption(dialog(), 'Supplier category', 'Stockist');
        await vi.waitFor(() => expect(hasOtherNames()).toBe(false));
        buttonByName(dialog(), 'Save').click();
        await lastValueFrom(ref.closed);

        expect(update).toHaveBeenCalledOnce();
      });
    });

    describe('what the server says about it', () => {
      it('"a manufacturer sells its own make" goes beside the manufacturers, and shows the Supplies tab', async () => {
        update.mockReturnValue(
          refusal(400, { code: 'supplier.manufacturer_itself', detail: 'A manufacturer sells its own make; do not list it.', errors: { manufacturerIds: ['A manufacturer sells its own make; do not list it.'] } }),
        );
        await open('edit', MANUFACTURER);
        expect(selectedTab()).toContain('Supplier Details');

        buttonByName(dialog(), 'Save').click();

        await vi.waitFor(() => expect(selectedTab()).toContain('Supplies'));
        expect(textOf(dialog())).toContain('A manufacturer sells its own make; do not list it.');
        expect(tab('Supplies').hasAttribute('data-error')).toBe(true);
      });

      it.each([
        ['supplier.manufacturer_itself', 'A manufacturer sells its own make; do not list it.'],
        ['supplier.manufacturer_unavailable', 'Some of these manufacturers cannot be chosen.'],
      ])('%s, when the server gives only its code, goes beside the manufacturers all the same', async (code, detail) => {
        update.mockReturnValue(refusal(409, { code, detail }));
        await open('edit', MANUFACTURER);

        buttonByName(dialog(), 'Save').click();

        await vi.waitFor(() => expect(selectedTab()).toContain('Supplies'));
        expect(textOf(multiSelectByLabel(dialog(), MAKES))).toContain(detail);
        expect(tab('Supplies').hasAttribute('data-error')).toBe(true);
      });

      it.each([
        ['supplier.alias_taken', 'Another manufacturer already goes by one of these names.'],
        ['supplier.aliases_need_manufacturer', 'Other names are for a supplier whose category is Manufacturer.'],
      ])('%s goes beside the other names, and shows the Supplier Details tab', async (code, detail) => {
        update.mockReturnValue(refusal(409, { code, detail }));
        await open('edit', MANUFACTURER);
        tab('Supplies').click();
        await vi.waitFor(() => expect(selectedTab()).toContain('Supplies'));

        buttonByName(dialog(), 'Save').click();

        await vi.waitFor(() => expect(selectedTab()).toContain('Supplier Details'));
        expect(field('Other names').getAttribute('aria-invalid')).toBe('true');
        expect(textOf(dialog())).toContain(detail);
        expect(tab('Supplier Details').hasAttribute('data-error')).toBe(true);
      });

      it('"a supplier named as a manufacturer cannot change its category" is said above the form in the server\'s words, and the window stays open', async () => {
        const words = 'This supplier is named as a manufacturer, so it cannot be moved to another category. Make it inactive instead.';
        update.mockReturnValue(refusal(409, { code: 'supplier.used_as_manufacturer', detail: words }));
        await open('edit', MANUFACTURER);
        await chooseOption(dialog(), 'Supplier category', 'Stockist');
        await vi.waitFor(() => expect(hasOtherNames()).toBe(false));

        buttonByName(dialog(), 'Save').click();

        await vi.waitFor(() => expect(textOf(dialog().querySelector('[role="alert"]') as Element)).toContain(words));
        expect(dialog().querySelector('[aria-invalid="true"]')).toBeNull();
        expect(update).toHaveBeenCalledOnce();
      });
    });

    it('has no accessibility violations, in an edit or in a view', async () => {
      await open('edit', MANUFACTURER);
      tab('Supplies').click();
      await vi.waitFor(() => expect(selectedTab()).toContain('Supplies'));

      await expectNoAxeViolations(dialog());
    });

    it('has none in a view either', async () => {
      await open('view', MANUFACTURER);

      await expectNoAxeViolations(dialog());
    });
  });

  it('has no accessibility violations', async () => {
    await open('edit', SUPPLIER);

    await expectNoAxeViolations(dialog());
  });
});
