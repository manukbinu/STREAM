import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { AuthService } from '@erp/core';
import { ConfirmService, ModalService, PERMISSION_CHECKER, RecordModals, type RecordModalHandle } from '@erp/ui';
import { of, throwError } from 'rxjs';
import { beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { headingText, textOf } from '../../../../testing/dom';
import type { PagedResult } from '../data/paged-result';
import { RolesApi } from '../roles/roles-api';
import { UserList } from './user-list';
import type { UserSummary } from './user-models';
import { UsersApi } from './users-api';

const user = (id: number, overrides: Partial<UserSummary> = {}): UserSummary => ({
  id,
  username: `user${id}`,
  displayName: `Person ${id}`,
  email: `p${id}@example.test`,
  isActive: true,
  isDeleted: false,
  isLockedOut: false,
  mustChangePassword: false,
  lastLoginAt: null,
  roles: [{ id: 1, name: 'Accountant' }],
  version: id,
  ...overrides,
});

const page = (items: UserSummary[]): PagedResult<UserSummary> => ({ items, page: 1, pageSize: 25, totalCount: items.length, totalPages: 1, hasPrevious: false, hasNext: false });

describe('UserList', () => {
  const list = vi.fn<UsersApi['list']>();
  const roles = vi.fn();
  const openModal = vi.fn();

  beforeEach(() => {
    list.mockReset().mockReturnValue(of(page([user(1, { displayName: 'You' }), user(2, { isLockedOut: true, lastLoginAt: '2026-12-08T09:30:00Z' }), user(3, { isActive: false, roles: [] }), user(4, { isDeleted: true })])));
    roles.mockReset().mockReturnValue(of({ items: [{ id: 1, name: 'Accountant' }, { id: 2, name: 'Buyer' }], page: 1, pageSize: 200, totalCount: 2, totalPages: 1, hasPrevious: false, hasNext: false }));
    openModal.mockReset();
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'users', component: UserList }]),
        { provide: UsersApi, useValue: { list, activate: vi.fn(), deactivate: vi.fn(), remove: vi.fn(), restore: vi.fn() } },
        { provide: RolesApi, useValue: { list: roles } },
        { provide: AuthService, useValue: { user: () => ({ id: 1 }) } },
        { provide: PERMISSION_CHECKER, useValue: { can: () => true } },
        { provide: ConfirmService, useValue: { ask: () => Promise.resolve(true) } },
        { provide: ModalService, useValue: { open: openModal } },
        { provide: RecordModals, useValue: { open: (): RecordModalHandle<unknown> => ({ result: new Promise(() => undefined), requestClose: () => Promise.resolve(true), close: () => undefined }) } },
      ],
    });
  });

  async function open(url = '/users') {
    const harness = await RouterTestingHarness.create(url);
    await vi.waitFor(() => expect(list).toHaveBeenCalled());
    harness.detectChanges();
    return harness.routeNativeElement as HTMLElement;
  }

  it('lists the people with their roles, their last sign-in and their state in words', async () => {
    const element = await open();

    expect(headingText(element)).toBe('Users');
    const text = textOf(element);
    expect(text).toContain('Accountant');
    expect(text).toContain('Never');
    expect(text).toContain('Locked');
    expect(text).toContain('Inactive');
    expect(text).toContain('Deleted');
    expect(text).toContain('8 Dec 2026');
  });

  it('offers a filter by role when the roles can be read, and none when they cannot', async () => {
    let element = await open();
    expect(textOf(element)).toContain('Role');
    expect(roles).toHaveBeenCalled();

    TestBed.resetTestingModule();
    roles.mockReturnValue(throwError(() => new Error('no')));
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'users', component: UserList }]),
        { provide: UsersApi, useValue: { list, activate: vi.fn(), deactivate: vi.fn(), remove: vi.fn(), restore: vi.fn() } },
        { provide: RolesApi, useValue: { list: roles } },
        { provide: AuthService, useValue: { user: () => ({ id: 1 }) } },
        { provide: PERMISSION_CHECKER, useValue: { can: () => true } },
        { provide: ConfirmService, useValue: { ask: () => Promise.resolve(true) } },
        { provide: ModalService, useValue: { open: openModal } },
        { provide: RecordModals, useValue: { open: (): RecordModalHandle<unknown> => ({ result: new Promise(() => undefined), requestClose: () => Promise.resolve(true), close: () => undefined }) } },
      ],
    });
    element = await open();
    await vi.waitFor(() => expect(roles).toHaveBeenCalledTimes(2));
    expect([...element.querySelectorAll('label')].some((label) => textOf(label as HTMLElement).startsWith('Role'))).toBe(false);
  });

  it('asks the API for the role in the address', async () => {
    await open('/users?roleId=2&status=active');

    expect(list).toHaveBeenCalledWith({ page: 1, pageSize: 25, sortBy: 'displayName', sortDirection: 'asc', status: 'active', roleId: '2' });
  });

  it('has nothing an accessibility check can fault', async () => {
    await expectNoAxeViolations(await open());
  });
});
