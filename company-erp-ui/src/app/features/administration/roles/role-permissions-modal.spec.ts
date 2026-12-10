import { TestBed } from '@angular/core/testing';
import { firstValueFrom, of } from 'rxjs';
import { beforeEach, vi } from 'vitest';
import { permissionCatalog } from '../../../../testing/permissions';
import { PermissionsApi } from '../permissions-api';
import type { RoleDetail } from './role-models';
import { rolePermissionsModal, type RolePermissionsRecord } from './role-permissions-modal';
import { RolesApi } from './roles-api';

const ROLE: RoleDetail = {
  id: 7,
  code: 'accountant',
  name: 'Accountant',
  description: null,
  isActive: true,
  isSystem: false,
  isDeleted: false,
  userCount: 3,
  version: 12,
  createdAt: '2026-12-01T09:00:00Z',
  modifiedAt: null,
};

const record = (overrides: { role?: Partial<RoleDetail>; system?: boolean; exceedsYours?: boolean } = {}): RolePermissionsRecord => ({
  role: { ...ROLE, ...overrides.role },
  permissions: { version: 12, system: overrides.system ?? false, exceedsYours: overrides.exceedsYours ?? false, grants: [] },
  catalog: permissionCatalog(),
});

describe('how the permissions of a role open', () => {
  const get = vi.fn();
  const rolePermissions = vi.fn();
  const catalog = vi.fn();

  beforeEach(() => {
    [get, rolePermissions, catalog].forEach((call) => call.mockReset());
    TestBed.configureTestingModule({
      providers: [
        { provide: RolesApi, useValue: { get } },
        { provide: PermissionsApi, useValue: { rolePermissions, catalog } },
      ],
    });
  });

  it('reads the role, what it grants and the catalog together, before the modal appears', async () => {
    const loaded = record();
    get.mockReturnValue(of(loaded.role));
    rolePermissions.mockReturnValue(of(loaded.permissions));
    catalog.mockReturnValue(of(loaded.catalog));

    const result = await firstValueFrom(TestBed.runInInjectionContext(() => rolePermissionsModal.load(7)));

    expect(get).toHaveBeenCalledExactlyOnceWith(7);
    expect(rolePermissions).toHaveBeenCalledExactlyOnceWith(7);
    expect(catalog).toHaveBeenCalledOnce();
    expect(result).toEqual(loaded);
  });

  it('is a full-screen modal', () => {
    expect(rolePermissionsModal.size).toBe('fullscreen');
  });

  it('is called Edit role permissions for an edit, and carries the name of the role', () => {
    const header = rolePermissionsModal.header('edit', record());

    expect(header.title).toBe('Edit role permissions');
    expect(header.recordLabel).toBe('Accountant');
    expect(header.status).toBeUndefined();
  });

  it('is called Role permissions for a view, and for an edit of a role that cannot be changed by the person: they are only looking', () => {
    expect(rolePermissionsModal.header('view', record()).title).toBe('Role permissions');
    expect(rolePermissionsModal.header('edit', record({ exceedsYours: true })).title).toBe('Role permissions');
    expect(rolePermissionsModal.header('edit', record({ system: true })).title).toBe('Role permissions');
  });

  it('says a role the platform relies on is one, beside its name', () => {
    expect(rolePermissionsModal.header('view', record({ system: true })).status).toEqual({ label: 'System role', tone: 'info' });
    expect(rolePermissionsModal.header('view', record({ role: { isSystem: true } })).status).toEqual({ label: 'System role', tone: 'info' });
  });
});
