import { TestBed } from '@angular/core/testing';
import { ApiError, CountryDirectory } from '@erp/core';
import { ModalService, NotificationService, PERMISSION_CHECKER, type RecordModalData } from '@erp/ui';
import { lastValueFrom, of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { CompaniesApi } from './companies-api';
import { CompanyForm } from './company-form';
import type { CompanyDetail } from './company-models';

const COMPANY: CompanyDetail = {
  id: 5,
  code: 'NWT',
  name: 'Northwind Traders',
  legalName: 'Northwind Traders LLC',
  email: 'office@northwind.test',
  phone: '+971 4 000 0000',
  countryCode: 'AE',
  timeZone: 'Asia/Dubai',
  isActive: true,
  isDeleted: false,
  version: 41,
  registrationNumber: 'RN-1',
  taxNumber: 'TX-1',
  website: 'https://northwind.test',
  addressLine1: '1 Main Street',
  addressLine2: null,
  city: 'Dubai',
  state: null,
  postalCode: null,
  branchCount: 2,
  createdAt: '2026-12-01T09:00:00Z',
  modifiedAt: null,
};

describe('CompanyForm', () => {
  const create = vi.fn();
  const update = vi.fn();
  let allowed = true;

  beforeEach(() => {
    create.mockReset();
    update.mockReset();
    allowed = true;
    TestBed.configureTestingModule({
      providers: [
        { provide: CompaniesApi, useValue: { create, update } },
        { provide: CountryDirectory, useValue: { options: () => [{ value: 'AE', label: 'United Arab Emirates' }], nameOf: (code: string | null) => (code === 'AE' ? 'United Arab Emirates' : (code ?? '')), reload: () => undefined } },
        { provide: PERMISSION_CHECKER, useValue: { can: () => allowed } },
      ],
    });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  const body = () => document.body;
  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;

  async function open(mode: 'create' | 'edit' | 'view', record: CompanyDetail | null = null) {
    const ref = TestBed.inject(ModalService).open<CompanyForm, CompanyDetail, RecordModalData<CompanyDetail>>(CompanyForm, {
      title: 'Company',
      mode,
      data: { id: record?.id ?? null, record },
    });
    await vi.waitFor(() => expect(dialog().querySelector('form')).not.toBeNull());
    return ref;
  }

  const field = (label: string) => fieldByLabel(dialog(), label);

  describe('adding a company', () => {
    it('starts empty, with the company active, and asks for a code and a name', async () => {
      await open('create');

      expect(field('Code').value).toBe('');
      expect(field('Name').value).toBe('');
      expect(textOf(dialog())).toContain('Active');

      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(textOf(dialog())).toContain('Code is required.'));
      expect(textOf(dialog())).toContain('Name is required.');
      expect(create).not.toHaveBeenCalled();
    });

    it('sends what was typed, blanks as nothing, and closes with the company that was saved', async () => {
      create.mockReturnValue(of({ ...COMPANY, id: 9, code: 'ABC' }));
      const ref = await open('create');

      typeInto(field('Code'), ' ABC ');
      typeInto(field('Name'), 'Abc Trading');
      typeInto(field('Email'), '  ');
      buttonByName(dialog(), 'Save').click();

      const saved = await lastValueFrom(ref.closed);
      expect(saved?.id).toBe(9);
      expect(create).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({ code: 'ABC', name: 'Abc Trading', email: null, legalName: null, countryCode: null, timeZone: null, isActive: true }));
      expect(TestBed.inject(NotificationService).toasts().map((toast) => toast.message)).toEqual(['Company added.']);
    });

    it('refuses a code with characters the server would refuse, and an address that is not one', async () => {
      await open('create');

      typeInto(field('Code'), 'A B');
      typeInto(field('Name'), 'Abc');
      typeInto(field('Email'), 'not an email');
      typeInto(field('Website'), 'northwind.test');
      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(textOf(dialog())).toContain('Code is not in the expected format.'));
      expect(textOf(dialog())).toContain('Enter a valid email address.');
      expect(textOf(dialog())).toContain('Website is not in the expected format.');
      expect(create).not.toHaveBeenCalled();
    });

    it('puts the server\'s refusal of a code that is taken beside the code field', async () => {
      create.mockReturnValue(throwError(() => new ApiError(409, 'company.code_taken', 'Another company already has this code.')));
      await open('create');

      typeInto(field('Code'), 'NWT');
      typeInto(field('Name'), 'Northwind');
      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(textOf(dialog())).toContain('Another company already has this code.'));
      expect(document.querySelector('[role="dialog"]')).not.toBeNull();
    });
  });

  describe('changing a company', () => {
    it('shows the company, and sends the version it was loaded with', async () => {
      update.mockReturnValue(of({ ...COMPANY, name: 'Northwind Group', version: 42 }));
      const ref = await open('edit', COMPANY);

      expect(field('Name').value).toBe('Northwind Traders');
      expect(field('Registration number').value).toBe('RN-1');
      typeInto(field('Name'), 'Northwind Group');
      buttonByName(dialog(), 'Save').click();

      const saved = await lastValueFrom(ref.closed);
      expect(saved?.name).toBe('Northwind Group');
      expect(update).toHaveBeenCalledExactlyOnceWith(5, expect.objectContaining({ name: 'Northwind Group', version: 41, code: 'NWT', timeZone: 'Asia/Dubai' }));
      expect(TestBed.inject(NotificationService).toasts().map((toast) => toast.message)).toEqual(['Company saved.']);
    });

    it('says so, and keeps the form, when someone else changed the company in the meantime', async () => {
      update.mockReturnValue(throwError(() => new ApiError(409, 'conflict.stale_record', 'The record was changed by someone else. Reload it and try again.')));
      await open('edit', COMPANY);

      typeInto(field('Name'), 'Changed');
      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(textOf(dialog())).toContain('The record was changed by someone else.'));
      expect(field('Name').value).toBe('Changed');
    });
  });

  describe('looking at a company', () => {
    it('shows it read-only, with Close, and Edit for a person who may edit', async () => {
      await open('view', COMPANY);

      // A view shows the record as plain text, not as fields to type in.
      expect(dialog().querySelectorAll('input:not([type="checkbox"]), textarea').length).toBe(0);
      expect(textOf(dialog())).toContain('Northwind Traders');
      expect(textOf(dialog())).toContain('RN-1');
      expect(buttonByName(dialog(), 'Close')).toBeTruthy();
      expect(buttonByName(dialog(), 'Edit')).toBeTruthy();
      expect(() => buttonByName(dialog(), 'Save')).toThrow();
    });

    it('does not offer Edit to a person who may not', async () => {
      allowed = false;
      await open('view', COMPANY);

      expect(() => buttonByName(dialog(), 'Edit')).toThrow();
    });

    it('asks to be opened for editing when Edit is pressed', async () => {
      const ref = await open('view', COMPANY);

      buttonByName(dialog(), 'Edit').click();

      // The form closes its own modal with the request, and whoever opened it opens the same record for editing (RecordModals).
      const result = await lastValueFrom(ref.closed);
      expect(typeof result).toBe('symbol');
    });
  });

  it('has nothing an accessibility check can fault', async () => {
    await open('edit', COMPANY);

    await expectNoAxeViolations(dialog());
    expect(body()).toBeTruthy();
  });
});
