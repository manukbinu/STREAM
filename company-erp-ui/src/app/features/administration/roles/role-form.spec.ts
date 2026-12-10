import { TestBed } from '@angular/core/testing';
import { ApiError } from '@erp/core';
import { ModalService, NotificationService, PERMISSION_CHECKER, RecordModals, type RecordModalData } from '@erp/ui';
import { lastValueFrom, of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { PermissionsApi } from '../permissions-api';
import { UsersApi } from '../users/users-api';
import type { RoleDetail } from './role-models';
import { RoleForm } from './role-form';
import { rolePermissionsModal } from './role-permissions-modal';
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
  const get = vi.fn();
  const roleUsers = vi.fn();
  const openRecord = vi.fn();
  let allowed: (code: string) => boolean;

  beforeEach(() => {
    [create, update, get, roleUsers, openRecord].forEach((call) => call.mockReset());
    roleUsers.mockReturnValue(of({ items: [], page: 1, pageSize: 10, totalCount: 0, totalPages: 0, hasPrevious: false, hasNext: false }));
    openRecord.mockReturnValue({ result: Promise.resolve(undefined), requestClose: () => Promise.resolve(true), close: () => undefined });
    allowed = () => true;
    TestBed.configureTestingModule({
      providers: [
        { provide: RolesApi, useValue: { create, update, get } },
        { provide: PermissionsApi, useValue: { roleUsers, addRoleUser: vi.fn(), removeRoleUser: vi.fn() } },
        { provide: UsersApi, useValue: { list: vi.fn() } },
        { provide: RecordModals, useValue: { open: openRecord } },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => allowed(code) } },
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

  describe('a role the platform relies on', () => {
    const SYSTEM: RoleDetail = { ...ROLE, isSystem: true };

    it('offers no Edit to a person who may change roles and not who holds them: nothing of the role is theirs to change', async () => {
      allowed = (code) => code !== 'administration.basic.users.access.edit';
      await open('view', SYSTEM);

      expect(buttonByName(dialog(), 'Close')).toBeTruthy();
      expect(() => buttonByName(dialog(), 'Edit')).toThrow();
    });

    it('offers Edit to a person who may change who holds it, and shows its details as they are, flat, without anything to save', async () => {
      const ref = await open('edit', SYSTEM);

      expect(field('Name').disabled).toBe(true);
      expect(field('Description').disabled).toBe(true);
      buttonByName(dialog(), 'Save').click();

      expect((await lastValueFrom(ref.closed))?.id).toBe(7);
      expect(update).not.toHaveBeenCalled();
    });

    it('offers that Edit in the view', async () => {
      allowed = (code) => code !== 'administration.basic.roles.role.edit';
      await open('view', ROLE);

      expect(buttonByName(dialog(), 'Edit')).toBeTruthy();
    });
  });

  describe('an existing role', () => {
    const tabButton = (name: string) => [...dialog().querySelectorAll<HTMLButtonElement>('[role="tab"]')].find((candidate) => candidate.textContent?.includes(name)) as HTMLButtonElement;

    it('has a Details tab and a People tab, and a new role has neither', async () => {
      await open('edit', ROLE);
      expect(tabButton('Details')).toBeTruthy();
      expect(tabButton('People')).toBeTruthy();
      expect(field('Name').value).toBe('Accountant');
      TestBed.inject(ModalService).closeAll();
      await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).toBeNull());

      await open('create');
      expect(dialog().querySelector('[role="tablist"]')).toBeNull();
    });

    it('asks nothing of the server about the people until the tab is shown', async () => {
      await open('edit', ROLE);
      expect(roleUsers).not.toHaveBeenCalled();

      tabButton('People').click();

      await vi.waitFor(() => expect(roleUsers).toHaveBeenCalledWith(7, { page: 1, pageSize: 10, search: '' }));
      expect(textOf(dialog())).toContain('People who hold this role');
    });

    it('lets the people be changed from an edit, and only read in a view', async () => {
      await open('edit', ROLE);
      tabButton('People').click();
      await vi.waitFor(() => expect(textOf(dialog())).toContain('Add a person'));
      TestBed.inject(ModalService).closeAll();
      await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).toBeNull());

      await open('view', ROLE);
      tabButton('People').click();
      await vi.waitFor(() => expect(textOf(dialog())).toContain('People who hold this role'));
      expect(textOf(dialog())).not.toContain('Add a person');
    });

    it('does not save the role when Enter is pressed in the search box of its people: that is for the search', async () => {
      await open('edit', ROLE);
      typeInto(field('Name'), 'Senior accountant');
      tabButton('People').click();
      await vi.waitFor(() => expect(dialog().querySelector('input[type="search"]')).not.toBeNull());

      (dialog().querySelector('input[type="search"]') as HTMLInputElement).dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true }));
      await vi.waitFor(() => expect(roleUsers).toHaveBeenCalled());

      expect(update).not.toHaveBeenCalled();
      expect(dialog()).not.toBeNull();
    });

    it('does not send the role when nothing about it changed: the person came for its people', async () => {
      const ref = await open('edit', ROLE);
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);
      expect(update).not.toHaveBeenCalled();
    });
  });

  describe('the permissions of the role', () => {
    it('are a button in the footer of a view and of an edit, and not of a new role', async () => {
      await open('view', ROLE);
      expect(buttonByName(dialog(), 'Permissions')).toBeTruthy();
      TestBed.inject(ModalService).closeAll();
      await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).toBeNull());

      await open('edit', ROLE);
      expect(buttonByName(dialog(), 'Permissions')).toBeTruthy();
      TestBed.inject(ModalService).closeAll();
      await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).toBeNull());

      await open('create');
      expect(() => buttonByName(dialog(), 'Permissions')).toThrow();
    });

    it('are not offered to a person who may not look at them', async () => {
      allowed = (code) => !code.includes('.roles.permissions.');
      await open('view', ROLE);

      expect(() => buttonByName(dialog(), 'Permissions')).toThrow();
    });

    it('open for editing for a person who may change them, and for reading for one who may not, and for reading for a role the platform relies on', async () => {
      await open('view', ROLE);
      buttonByName(dialog(), 'Permissions').click();
      expect(openRecord).toHaveBeenLastCalledWith(rolePermissionsModal, { mode: 'edit', id: 7 });
      TestBed.inject(ModalService).closeAll();
      await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).toBeNull());

      allowed = (code) => code !== 'administration.basic.roles.permissions.edit';
      await open('view', ROLE);
      buttonByName(dialog(), 'Permissions').click();
      expect(openRecord).toHaveBeenLastCalledWith(rolePermissionsModal, { mode: 'view', id: 7 });
      TestBed.inject(ModalService).closeAll();
      await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).toBeNull());

      allowed = () => true;
      await open('view', { ...ROLE, isSystem: true });
      buttonByName(dialog(), 'Permissions').click();
      expect(openRecord).toHaveBeenLastCalledWith(rolePermissionsModal, { mode: 'view', id: 7 });
    });

    it('make the next save of the role carry the version the permissions left it at', async () => {
      openRecord.mockReturnValue({ result: Promise.resolve({ roleId: 7, grants: [] }), requestClose: () => Promise.resolve(true), close: () => undefined });
      get.mockReturnValue(of({ ...ROLE, version: 14 }));
      update.mockReturnValue(of({ ...ROLE, name: 'Senior accountant', version: 15 }));
      const ref = await open('edit', ROLE);

      buttonByName(dialog(), 'Permissions').click();
      await vi.waitFor(() => expect(get).toHaveBeenCalledExactlyOnceWith(7));
      typeInto(field('Name'), 'Senior accountant');
      buttonByName(dialog(), 'Save').click();

      await lastValueFrom(ref.closed);
      expect(update).toHaveBeenCalledExactlyOnceWith(7, { name: 'Senior accountant', description: 'Keeps the books.', version: 14 });
    });

    it('leave the version alone when they were not saved', async () => {
      update.mockReturnValue(of({ ...ROLE, name: 'Senior accountant' }));
      const ref = await open('edit', ROLE);

      buttonByName(dialog(), 'Permissions').click();
      typeInto(field('Name'), 'Senior accountant');
      buttonByName(dialog(), 'Save').click();

      await lastValueFrom(ref.closed);
      expect(get).not.toHaveBeenCalled();
      expect(update).toHaveBeenCalledExactlyOnceWith(7, { name: 'Senior accountant', description: 'Keeps the books.', version: 12 });
    });
  });

  it('has nothing an accessibility check can fault', async () => {
    await open('edit', ROLE);

    await expectNoAxeViolations(dialog());
  });
});
