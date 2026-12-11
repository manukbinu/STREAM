import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { CountryDirectory, CurrencyRates, EmirateDirectory, FileDownloads } from '@erp/core';
import { ModalService, PERMISSION_CHECKER, type RecordModalData } from '@erp/ui';
import { lastValueFrom, of } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { chooseFile, pngFile } from '../../../../testing/images';
import { CustomerForm } from './customer-form';
import { customerModal } from './customer-modal';
import type { CustomerDetail } from './customer-models';
import { CustomersApi } from './customers-api';

const CUSTOMER: CustomerDetail = {
  id: 5,
  code: 'SED-C001',
  name: 'Example Energy LLC',
  isActive: true,
  inactiveReason: null,
  taxNumber: '100000000000003',
  countryCode: 'AE',
  emirateCode: 'AUH',
  paymentScheduleId: 3,
  paymentSchedule: '30 Days',
  terms: [{ id: 8, title: 'Standard terms', body: 'Within 30 days.' }],
  accountNumber: 'ACC-1',
  phone: '02 555 0100',
  mobile: null,
  fax: null,
  email: 'accounts@example-energy.test',
  website: null,
  poBox: '1234',
  address: 'Mussafah',
  picture: null,
  contacts: [{ id: 11, name: 'Aisha', number: '050 1', designation: 'Buyer', email: 'aisha@example-energy.test' }],
  documents: [],
  branchId: 2,
  branchName: 'Stream Energy',
  isDeleted: false,
  createdAt: '2026-12-01T09:00:00Z',
  modifiedAt: null,
  version: 41,
};

describe('CustomerForm', () => {
  const create = vi.fn();
  const update = vi.fn();
  const upload = vi.fn();
  const lastCode = vi.fn();
  const rates = signal<Readonly<Record<string, string>>>({ AED: '1.0000 AED', GBP: '4.6000 AED' });

  beforeEach(() => {
    create.mockReset();
    update.mockReset();
    lastCode.mockReset().mockReturnValue(of('SED-C084'));
    upload.mockReset().mockReturnValue(of({ id: 77, fileName: 'logo.png', contentType: 'image/png', size: 10 }));
    TestBed.configureTestingModule({
      providers: [
        {
          provide: CustomersApi,
          useValue: {
            create,
            update,
            upload,
            lastCode,
            documentTypes: () => of([{ id: 4, name: 'Trade licence' }]),
            pictureUrl: () => '/picture',
            documentFileUrl: () => '/file',
            paymentSchedules: () => of([{ id: 3, name: '30 Days' }]),
            terms: () =>
              of([
                { id: 8, title: 'Standard terms', body: 'Within 30 days.' },
                { id: 9, title: 'Delivery', body: 'To our yard.' },
              ]),
          },
        },
        {
          provide: CountryDirectory,
          useValue: {
            options: () => [
              { value: 'AE', label: 'United Arab Emirates' },
              { value: 'GB', label: 'United Kingdom' },
            ],
            nameOf: (code: string | null) => code ?? '',
            currencyOf: (code: string | null) => (code === 'AE' ? 'AED' : code === 'GB' ? 'GBP' : ''),
            reload: () => undefined,
          },
        },
        { provide: CurrencyRates, useValue: { inAed: (code: string) => rates()[code] ?? '', reload: () => undefined } },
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

  async function open(mode: 'create' | 'edit' | 'view', record: CustomerDetail | null = null, saveAndNew = false) {
    const ref = TestBed.inject(ModalService).open<CustomerForm, CustomerDetail, RecordModalData<CustomerDetail>>(CustomerForm, {
      title: 'Customer',
      mode,
      size: 'xl',
      saveAndNew,
      data: { id: record?.id ?? null, record },
    });
    await vi.waitFor(() => expect(dialog().querySelector('form')).not.toBeNull());
    return ref;
  }

  it('starts active, in the United Arab Emirates, with its currency and rate, and says the last ID used', async () => {
    await open('create');

    expect(toggle().checked).toBe(true);
    // The currency and rate are shown, not typed.
    await vi.waitFor(() => expect(textOf(dialog())).toContain('1.0000 AED'));
    expect(textOf(dialog())).toContain('Currency');
    expect(textOf(dialog())).toContain('Emirate');
    expect(textOf(dialog())).toContain('The last one used is SED-C084.');
    expect(textOf(dialog())).toContain('Customer Details');
    expect(textOf(dialog())).toContain('Point of Contact');
  });

  it('offers Save and New when it is added from the list', () => {
    expect(customerModal.saveAndNew).toBe(true);
  });

  it('starts over after Save and New, and says the ID that was just used', async () => {
    create.mockReturnValue(of(CUSTOMER));
    lastCode.mockReturnValueOnce(of('SED-C084')).mockReturnValue(of('SED-C085'));
    await open('create', null, true);

    typeInto(field('Customer ID'), 'SED-C085');
    typeInto(field('Customer name'), 'New Customer');
    // A person's typing is on the screen before they can press anything.
    TestBed.tick();
    buttonByName(dialog(), 'Save and New').click();

    await vi.waitFor(() => expect(textOf(dialog())).toContain('The last one used is SED-C085.'));
    expect(create).toHaveBeenCalledOnce();
    expect(field('Customer ID').value).toBe('');
    expect(field('Customer name').value).toBe('');
  });

  it('asks for an ID and a name', async () => {
    await open('create');

    buttonByName(dialog(), 'Save').click();

    await vi.waitFor(() => expect(textOf(dialog())).toContain('Customer ID is required.'));
    expect(textOf(dialog())).toContain('Customer name is required.');
    expect(create).not.toHaveBeenCalled();
  });

  it('asks why when the status is switched off, and will not save without an answer', async () => {
    await open('edit', CUSTOMER);
    expect(textOf(dialog())).not.toContain('Why this customer is not active.');

    toggle().click();
    await vi.waitFor(() => expect(textOf(dialog())).toContain('Why this customer is not active.'));
    buttonByName(dialog(), 'Save').click();

    await vi.waitFor(() => expect(textOf(dialog())).toContain('Reason is required.'));
    expect(update).not.toHaveBeenCalled();
  });

  it('sends the whole customer with its version', async () => {
    update.mockReturnValue(of(CUSTOMER));
    const ref = await open('edit', CUSTOMER);

    typeInto(field('Customer name'), 'Example Energy');
    buttonByName(dialog(), 'Save').click();
    await lastValueFrom(ref.closed);

    expect(update).toHaveBeenCalledWith(5, {
      code: 'SED-C001',
      name: 'Example Energy',
      isActive: true,
      inactiveReason: null,
      taxNumber: '100000000000003',
      countryCode: 'AE',
      emirateCode: 'AUH',
      paymentScheduleId: 3,
      termIds: [8],
      accountNumber: 'ACC-1',
      phone: '02 555 0100',
      mobile: null,
      fax: null,
      email: 'accounts@example-energy.test',
      website: null,
      poBox: '1234',
      address: 'Mussafah',
      pictureFileId: null,
      contacts: [{ id: 11, name: 'Aisha', number: '050 1', designation: 'Buyer', email: 'aisha@example-energy.test' }],
      documents: [],
      version: 41,
    });
  });

  it('has a tab of terms to tick, and saves all that are ticked', async () => {
    update.mockReturnValue(of(CUSTOMER));
    const ref = await open('edit', CUSTOMER);
    const box = (title: string) => dialog().querySelector<HTMLInputElement>(`input[type="checkbox"][aria-label="${title}"]`) as HTMLInputElement;

    expect(textOf(dialog())).toContain('Terms and Conditions');
    await vi.waitFor(() => expect(box('Delivery')).not.toBeNull());
    expect(box('Standard terms').checked).toBe(true);

    box('Delivery').click();
    buttonByName(dialog(), 'Save').click();
    await lastValueFrom(ref.closed);

    expect(update.mock.calls[0][1].termIds).toEqual([8, 9]);
  });

  it('shows the contacts in their table, and a view of them changes nothing', async () => {
    await open('view', CUSTOMER);

    expect(textOf(dialog())).toContain('Aisha');
    expect(textOf(dialog())).not.toContain('Add contact');
  });

  it('has a box for the picture, which is sent when the customer is saved', async () => {
    update.mockReturnValue(of(CUSTOMER));
    const ref = await open('edit', CUSTOMER);

    chooseFile(dialog(), pngFile(64, 64));
    await vi.waitFor(() => expect(textOf(dialog())).toContain('Replace'));
    buttonByName(dialog(), 'Save').click();
    await lastValueFrom(ref.closed);

    expect(upload).toHaveBeenCalledWith('picture', expect.any(File));
    expect(update.mock.calls[0][1].pictureFileId).toBe(77);
  });

  it('lists the documents with their type, file and expiry', async () => {
    await open('view', {
      ...CUSTOMER,
      documents: [{ id: 9, documentTypeId: 4, documentType: 'Trade licence', expiryDate: '2020-01-31', file: { id: 5, fileName: 'licence.pdf', contentType: 'application/pdf', size: 100 }, remarks: 'Renew' }],
    });

    for (const text of ['Documents', 'Trade licence', 'licence.pdf', 'Expired', 'Renew']) {
      expect(textOf(dialog())).toContain(text);
    }
  });

  it('offers to download a saved document', async () => {
    await open('view', {
      ...CUSTOMER,
      documents: [{ id: 9, documentTypeId: 4, documentType: 'Trade licence', expiryDate: null, file: { id: 5, fileName: 'licence.pdf', contentType: 'application/pdf', size: 100 }, remarks: null }],
    });

    await vi.waitFor(() => expect(buttonByName(dialog(), 'Download, licence.pdf')).toBeTruthy());
  });

  it('has no accessibility violations', async () => {
    await open('edit', CUSTOMER);

    await expectNoAxeViolations(dialog());
  });
});
