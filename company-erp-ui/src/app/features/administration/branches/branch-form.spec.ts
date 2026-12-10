import { TestBed } from '@angular/core/testing';
import { ApiError, CountryDirectory, WorkingContextStore } from '@erp/core';
import { ModalService, NotificationService, PERMISSION_CHECKER, type RecordModalData } from '@erp/ui';
import { lastValueFrom, of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { BranchesApi } from './branches-api';
import { BranchForm } from './branch-form';
import type { BranchDetail } from './branch-models';

const BRANCH: BranchDetail = {
  id: 11,
  companyId: 1,
  code: 'HQ',
  name: 'Head office',
  email: 'hq@northwind.test',
  phone: null,
  city: 'Dubai',
  countryCode: 'AE',
  isActive: true,
  isDeleted: false,
  version: 8,
  addressLine1: '1 Main Street',
  addressLine2: null,
  state: null,
  postalCode: null,
  createdAt: '2026-12-01T09:00:00Z',
  modifiedAt: null,
};

describe('BranchForm', () => {
  const create = vi.fn();
  const update = vi.fn();

  beforeEach(() => {
    create.mockReset();
    update.mockReset();
    TestBed.configureTestingModule({
      providers: [
        { provide: BranchesApi, useValue: { create, update } },
        { provide: CountryDirectory, useValue: { options: () => [{ value: 'AE', label: 'United Arab Emirates' }], nameOf: (code: string | null) => (code === 'AE' ? 'United Arab Emirates' : (code ?? '')), reload: () => undefined } },
        { provide: PERMISSION_CHECKER, useValue: { can: () => true } },
        { provide: WorkingContextStore, useValue: { company: () => ({ id: 1, code: 'NWT', name: 'Northwind Traders' }) } },
      ],
    });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  const field = (label: string) => fieldByLabel(dialog(), label);

  async function open(mode: 'create' | 'edit' | 'view', record: BranchDetail | null = null) {
    const ref = TestBed.inject(ModalService).open<BranchForm, BranchDetail, RecordModalData<BranchDetail>>(BranchForm, {
      title: 'Branch',
      mode,
      data: { id: record?.id ?? null, record },
    });
    await vi.waitFor(() => expect(dialog().querySelector('form')).not.toBeNull());
    return ref;
  }

  it('says which company the branch is added to, and has no field for it', async () => {
    await open('create');

    expect(textOf(dialog())).toContain('A branch of Northwind Traders.');
    expect(() => field('Company')).toThrow();
  });

  it('asks for a code and a name, and sends them with nothing the server decides', async () => {
    create.mockReturnValue(of({ ...BRANCH, id: 12, code: 'LOS' }));
    const ref = await open('create');
    buttonByName(dialog(), 'Save').click();
    await vi.waitFor(() => expect(textOf(dialog())).toContain('Code is required.'));
    expect(create).not.toHaveBeenCalled();

    typeInto(field('Code'), 'LOS');
    typeInto(field('Name'), 'Lagos');
    buttonByName(dialog(), 'Save').click();

    expect((await lastValueFrom(ref.closed))?.id).toBe(12);
    const sent = create.mock.calls[0][0] as Record<string, unknown>;
    expect(sent).toMatchObject({ code: 'LOS', name: 'Lagos', email: null, isActive: true });
    expect(sent).not.toHaveProperty('companyId');
    expect(TestBed.inject(NotificationService).toasts().map((toast) => toast.message)).toEqual(['Branch added.']);
  });

  it('puts the refusal of a code that the company already uses beside the code', async () => {
    create.mockReturnValue(throwError(() => new ApiError(409, 'branch.code_taken', 'Another branch of this company already has this code.')));
    await open('create');
    typeInto(field('Code'), 'HQ');
    typeInto(field('Name'), 'Head office');

    buttonByName(dialog(), 'Save').click();

    await vi.waitFor(() => expect(textOf(dialog())).toContain('Another branch of this company already has this code.'));
  });

  it('changes a branch with the version it was loaded with', async () => {
    update.mockReturnValue(of({ ...BRANCH, city: 'Abu Dhabi' }));
    const ref = await open('edit', BRANCH);
    expect(field('Name').value).toBe('Head office');

    typeInto(field('City'), 'Abu Dhabi');
    buttonByName(dialog(), 'Save').click();

    await lastValueFrom(ref.closed);
    expect(update).toHaveBeenCalledExactlyOnceWith(11, expect.objectContaining({ city: 'Abu Dhabi', version: 8, code: 'HQ' }));
  });

  it('shows a branch as text, with Edit for a person who may', async () => {
    await open('view', BRANCH);

    expect(dialog().querySelectorAll('input:not([type="checkbox"]), textarea').length).toBe(0);
    expect(textOf(dialog())).toContain('Head office');
    expect(buttonByName(dialog(), 'Edit')).toBeTruthy();
  });

  it('has nothing an accessibility check can fault', async () => {
    await open('edit', BRANCH);

    await expectNoAxeViolations(dialog());
  });
});
