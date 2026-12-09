import { TestBed } from '@angular/core/testing';
import { ApiError } from '@erp/core';
import { ModalService, NotificationService, PERMISSION_CHECKER, type RecordModalData } from '@erp/ui';
import { lastValueFrom, of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import type { RoleDetail } from './role-models';
import { RoleForm } from './role-form';
import { RolesApi } from './roles-api';

const ROLE: RoleDetail = {
  id: 7,
  code: 'accountant',
  name: 'Accountant',
  description: 'Keeps the books.',
  isActive: true,
  isSystem: false,
  isDeleted: false,
  userCount: 3,
  version: 12,
  createdAt: '2026-12-01T09:00:00Z',
  modifiedAt: null,
};

describe('RoleForm', () => {
  const create = vi.fn();
  const update = vi.fn();

  beforeEach(() => {
    create.mockReset();
    update.mockReset();
    TestBed.configureTestingModule({
      providers: [
        { provide: RolesApi, useValue: { create, update } },
        { provide: PERMISSION_CHECKER, useValue: { can: () => true } },
      ],
    });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  const field = (label: string) => fieldByLabel(dialog(), label);

  async function open(mode: 'create' | 'edit' | 'view', record: RoleDetail | null = null) {
    const ref = TestBed.inject(ModalService).open<RoleForm, RoleDetail, RecordModalData<RoleDetail>>(RoleForm, {
      title: 'Role',
      mode,
      data: { id: record?.id ?? null, record },
    });
    await vi.waitFor(() => expect(dialog().querySelector('form')).not.toBeNull());
    return ref;
  }

  it('adds a role with a code that is lower case, and a name', async () => {
    create.mockReturnValue(of({ ...ROLE, id: 9, code: 'buyer' }));
    const ref = await open('create');

    typeInto(field('Code'), 'Buyer');
    typeInto(field('Name'), 'Buyer');
    buttonByName(dialog(), 'Save').click();
    await vi.waitFor(() => expect(textOf(dialog())).toContain('Code is not in the expected format.'));
    expect(create).not.toHaveBeenCalled();

    typeInto(field('Code'), ' buyer ');
    typeInto(field('Description'), '  ');
    buttonByName(dialog(), 'Save').click();

    expect((await lastValueFrom(ref.closed))?.id).toBe(9);
    expect(create).toHaveBeenCalledExactlyOnceWith({ code: 'buyer', name: 'Buyer', description: null });
    expect(TestBed.inject(NotificationService).toasts().map((toast) => toast.message)).toEqual(['Role added.']);
  });

  it('puts the refusal of a code that is taken beside the code', async () => {
    create.mockReturnValue(throwError(() => new ApiError(409, 'role.code_taken', 'Another role already has this code.')));
    await open('create');
    typeInto(field('Code'), 'accountant');
    typeInto(field('Name'), 'Accountant');

    buttonByName(dialog(), 'Save').click();

    await vi.waitFor(() => expect(textOf(dialog())).toContain('Another role already has this code.'));
  });

  it('shows the code of an existing role but does not let it change, and sends what may change with the version', async () => {
    update.mockReturnValue(of({ ...ROLE, name: 'Senior accountant' }));
    const ref = await open('edit', ROLE);

    expect(field('Code').value).toBe('accountant');
    expect(field('Code').disabled).toBe(true);
    typeInto(field('Name'), 'Senior accountant');
    buttonByName(dialog(), 'Save').click();

    await lastValueFrom(ref.closed);
    expect(update).toHaveBeenCalledExactlyOnceWith(7, { name: 'Senior accountant', description: 'Keeps the books.', version: 12 });
  });

  it('offers no Edit for a role the platform relies on, even to a person who may edit roles', async () => {
    await open('view', { ...ROLE, isSystem: true });

    expect(buttonByName(dialog(), 'Close')).toBeTruthy();
    expect(() => buttonByName(dialog(), 'Edit')).toThrow();
  });

  it('has nothing an accessibility check can fault', async () => {
    await open('edit', ROLE);

    await expectNoAxeViolations(dialog());
  });
});
