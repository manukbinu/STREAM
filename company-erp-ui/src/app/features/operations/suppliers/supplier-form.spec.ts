import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { CountryDirectory, CurrencyRates, EmirateDirectory, FileDownloads, ManufacturerSearch } from '@erp/core';
import { ModalService, PERMISSION_CHECKER, localDate, type RecordModalData, type SelectOption } from '@erp/ui';
import { lastValueFrom, of, throwError, type Observable } from 'rxjs';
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
  id: 7,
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
  itemIds: [31],
  items: [{ id: 31, code: 'ITM-00031', name: 'Hex bolt M8', isActive: true, approvals: [{ manufacturerId: 6, manufacturer: '29010420 · Acme Fasteners', remarks: 'Migrated' }] }],
  branchId: 2,
  branchName: 'Stream Energy',
  isDeleted: false,
  createdAt: '2026-12-01T09:00:00Z',
  modifiedAt: null,
  version: 41,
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

    expect(update).toHaveBeenCalledWith(7, {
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
    expect(duplicates).toHaveBeenCalledWith('100000000000003', 'CN-100200', 7);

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
        'An enquiry for an item goes to the suppliers named on the item; if none, to the ones that deal in its manufacturer; if none, to the ones that deal in its sub group; if none, to the ones that deal in its main group.',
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
      const lookup = () => items().querySelector('erp-lookup input') as HTMLInputElement | null;
      const options = () => [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="option"]')];

      it('says what the list is, and shows the items the supplier is named for by their ID and name', async () => {
        await open('edit', SUPPLIER);

        expect(textOf(dialog())).toContain("The same list as the suppliers named in each item's window. An item that names suppliers is asked of those suppliers only.");
        expect(textOf(items())).toContain('ITM-00031');
        expect(textOf(items())).toContain('Hex bolt M8');
        expect(lookup()).not.toBeNull();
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

        typeInto(lookup() as HTMLInputElement, 'bolt');
        await vi.waitFor(() => expect(options().length).toBeGreaterThan(0));
        expect(findItems).toHaveBeenCalledWith('bolt');
        options()
          .find((option) => textOf(option).includes('ITM-00033'))
          ?.click();
        await vi.waitFor(() => expect(textOf(items())).toContain('Hex bolt M10'));
        expect(textOf(tab('Supplies'))).toBe('Supplies 4');

        buttonByName(dialog(), 'Save').click();
        await lastValueFrom(ref.closed);

        expect(update.mock.calls[0][1]).toMatchObject({ itemIds: [31, 33] });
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
        expect(textOf(dialog())).toContain('You may not change it: that takes the right to change items.');

        buttonByName(dialog(), 'Save').click();
        await lastValueFrom(ref.closed);

        expect(update.mock.calls[0][1]).not.toHaveProperty('itemIds');
      });

      it('is only looked at in a view', async () => {
        await open('view', SUPPLIER);

        expect(textOf(items())).toContain('ITM-00031');
        expect(lookup()).toBeNull();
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

  it('has no accessibility violations', async () => {
    await open('edit', SUPPLIER);

    await expectNoAxeViolations(dialog());
  });
});
