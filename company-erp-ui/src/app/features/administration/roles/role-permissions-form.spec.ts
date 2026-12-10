import { TestBed } from '@angular/core/testing';
import { ApiError } from '@erp/core';
import { ModalService, NotificationService, PERMISSION_CHECKER, type RecordModalData } from '@erp/ui';
import { lastValueFrom, of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, textOf } from '../../../../testing/dom';
import { COMPANY, ROLE, permissionCatalog } from '../../../../testing/permissions';
import type { RolePermissions } from '../permission-models';
import { PermissionsApi } from '../permissions-api';
import type { RoleDetail } from './role-models';
import { RolePermissionsForm } from './role-permissions-form';
import type { RolePermissionsRecord, RolePermissionsSaved } from './role-permissions-modal';

const ROLE_DETAIL: RoleDetail = {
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

const GRANTS: RolePermissions = {
  version: 12,
  system: false,
  exceedsYours: false,
  grants: [
    { node: 'administration.basic.companies', action: 'view' },
    { node: ROLE, action: 'edit' },
  ],
};

describe('RolePermissionsForm', () => {
  const saveRolePermissions = vi.fn();
  const rolePermissions = vi.fn();
  let allowed: (code: string) => boolean;

  beforeEach(() => {
    [saveRolePermissions, rolePermissions].forEach((call) => call.mockReset());
    allowed = () => true;
    TestBed.configureTestingModule({
      providers: [
        { provide: PermissionsApi, useValue: { saveRolePermissions, rolePermissions } },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => allowed(code) } },
      ],
    });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  const box = (label: string) => dialog().querySelector(`input[type="checkbox"][aria-label="${label}"]`) as HTMLInputElement;
  const toasts = () => TestBed.inject(NotificationService).toasts().map((toast) => toast.message);

  async function settle() {
    for (let round = 0; round < 8; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
  }

  async function open(
    mode: 'edit' | 'view' = 'edit',
    overrides: { role?: Partial<RoleDetail>; permissions?: Partial<RolePermissions> } = {},
  ) {
    const record: RolePermissionsRecord = {
      role: { ...ROLE_DETAIL, ...overrides.role },
      permissions: { ...GRANTS, ...overrides.permissions },
      catalog: permissionCatalog(),
    };
    const ref = TestBed.inject(ModalService).open<RolePermissionsForm, RolePermissionsSaved, RecordModalData<RolePermissionsRecord>>(RolePermissionsForm, {
      title: 'Role permissions',
      mode,
      size: 'fullscreen',
      data: { id: record.role.id, record },
    });
    await vi.waitFor(() => expect(dialog().querySelector('[role="treegrid"]')).not.toBeNull());
    await settle();
    return ref;
  }

  /** The matrix opens the menus that hold a grant, and shows the others closed: open everything to reach a page. */
  async function expandAll() {
    buttonByName(dialog(), 'Expand all').click();
    await settle();
  }

  const press = async (target: HTMLElement) => {
    target.click();
    await settle();
  };

  it('shows the matrix of the role with what it grants, the role\'s name in its own, and Cancel and Save', async () => {
    await open();

    expect(dialog().querySelector('[role="treegrid"]')?.getAttribute('aria-label')).toBe('Permissions of Accountant');
    await expandAll();
    expect(box('View on Company and everything under it').checked).toBe(true);
    expect(box('Edit on Role').checked).toBe(true);
    expect(box('Edit on Company').checked).toBe(false);
    expect(buttonByName(dialog(), 'Save')).toBeTruthy();
    expect(buttonByName(dialog(), 'Cancel')).toBeTruthy();
    expect(dialog().querySelector('.notices erp-alert')).toBeNull();
  });

  describe('saving', () => {
    it('sends the minimal list of grants with the version the role was read at, says so, and closes with what was saved', async () => {
      saveRolePermissions.mockReturnValue(of({ version: 13, system: false, exceedsYours: false, grants: [] }));
      const ref = await open();
      await expandAll();

      await press(box('Create on Company'));
      await press(box('View on Basic and everything under it'));
      buttonByName(dialog(), 'Save').click();

      const saved = await lastValueFrom(ref.closed);
      expect(saveRolePermissions).toHaveBeenCalledExactlyOnceWith(7, {
        version: 12,
        grants: [
          { node: 'administration.basic', action: 'view' },
          { node: COMPANY, action: 'create' },
          { node: ROLE, action: 'edit' },
        ],
      });
      expect(saved?.roleId).toBe(7);
      expect(toasts()).toEqual(['Permissions saved.']);
    });

    it('sends nothing when nothing was changed, and says that', async () => {
      const ref = await open();

      buttonByName(dialog(), 'Save').click();

      await lastValueFrom(ref.closed);
      expect(saveRolePermissions).not.toHaveBeenCalled();
      expect(toasts()).toEqual(['Nothing was changed.']);
    });

    it('is told about a change, so that closing asks first, and not once the change has been undone', async () => {
      await open();
      await expandAll();

      await press(box('Create on Company'));
      buttonByName(dialog(), 'Cancel').click();
      await vi.waitFor(() => expect(document.querySelector('[role="alertdialog"]')).not.toBeNull());
      expect(textOf(document.querySelector('[role="alertdialog"]') as HTMLElement)).toContain('Discard changes?');
      buttonByName(document.querySelector('[role="alertdialog"]') as HTMLElement, 'Keep editing').click();
      await settle();

      // Ticked and unticked again: the same as it was read.
      await press(box('Create on Company'));
      buttonByName(dialog(), 'Cancel').click();
      await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).toBeNull());
      expect(document.querySelector('[role="alertdialog"]')).toBeNull();
    });
  });

  it('does not save when Enter is pressed in the search box of the matrix: that is for the search', async () => {
    await open();
    await expandAll();
    await press(box('Create on Company'));
    const field = dialog().querySelector('input[type="search"]') as HTMLInputElement;

    field.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true }));
    await settle();

    expect(saveRolePermissions).not.toHaveBeenCalled();
    expect(dialog()).not.toBeNull();
    expect(toasts()).toEqual([]);
  });

  describe('when the server refuses', () => {
    it('says what it said above the matrix, and stays open with the changes', async () => {
      saveRolePermissions.mockReturnValue(throwError(() => new ApiError(403, 'permissions.exceeds_yours', 'You cannot give what you do not hold: administration.basic.roles.role.delete, administration.basic.roles.role.restore.')));
      await open();
      await expandAll();
      await press(box('Delete on Role'));

      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(textOf(dialog())).toContain('You cannot give what you do not hold: administration.basic.roles.role.delete, administration.basic.roles.role.restore.'));
      expect(box('Delete on Role').checked).toBe(true);
      expect(dialog()).toBeTruthy();
    });

    it('names a grant it refused by what it is, not by its place in the list', async () => {
      saveRolePermissions.mockReturnValue(
        throwError(() => new ApiError(422, 'permissions.unknown_node', 'The permissions could not be saved.', { 'grants[1]': ['This page is not in the catalog.'] })),
      );
      await open();
      await expandAll();
      await press(box('Create on Company'));

      buttonByName(dialog(), 'Save').click();

      // Sent in the order of the matrix: the companies' view, the company's create, the role's edit; the second is the company's create.
      await vi.waitFor(() => expect(textOf(dialog())).toContain('Create on Company: This page is not in the catalog.'));
    });

    it('shows the words of a refusal that is about the role as a whole, and a person who may not give what is asked', async () => {
      saveRolePermissions.mockReturnValue(throwError(() => new ApiError(403, 'role.exceeds_your_permissions', 'This role grants more than you hold, so you cannot change it.')));
      await open();
      await expandAll();
      await press(box('Create on Company'));

      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(textOf(dialog())).toContain('This role grants more than you hold, so you cannot change it.'));
    });

    it('offers to load what the role grants now when somebody else saved it, and then saves against the new version', async () => {
      saveRolePermissions.mockReturnValueOnce(throwError(() => new ApiError(409, 'conflict.stale_record', 'Someone else changed this at the same time. Reload and try again.')));
      rolePermissions.mockReturnValue(of({ version: 15, system: false, exceedsYours: false, grants: [{ node: COMPANY, action: 'print' }] }));
      saveRolePermissions.mockReturnValueOnce(of({ version: 16, system: false, exceedsYours: false, grants: [] }));
      const ref = await open();
      await expandAll();
      await press(box('Create on Company'));

      buttonByName(dialog(), 'Save').click();
      await vi.waitFor(() => expect(textOf(dialog())).toContain('The permissions of this role have changed'));
      expect(textOf(dialog())).toContain('Nothing was saved: somebody else saved this role while you had it open.');

      await press(buttonByName(dialog(), 'Load the current permissions'));
      await vi.waitFor(() => expect(textOf(dialog())).not.toContain('The permissions of this role have changed'));
      await expandAll();
      expect(rolePermissions).toHaveBeenCalledExactlyOnceWith(7);
      expect(box('Print on Company').checked).toBe(true);
      // What was ticked is gone, and what is there now is not a change.
      expect(box('Create on Company').checked).toBe(false);

      await press(box('Edit on Company'));
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);
      expect(saveRolePermissions).toHaveBeenLastCalledWith(7, { version: 15, grants: [{ node: COMPANY, action: 'edit' }, { node: COMPANY, action: 'print' }] });
    });

    it('says why it could not load the current permissions, and keeps the offer', async () => {
      saveRolePermissions.mockReturnValue(throwError(() => new ApiError(409, 'conflict.stale_record', 'Someone else changed this at the same time. Reload and try again.')));
      rolePermissions.mockReturnValue(throwError(() => new ApiError(0, 'network_error', 'The server cannot be reached. Check your connection and try again.')));
      await open();
      await expandAll();
      await press(box('Create on Company'));
      buttonByName(dialog(), 'Save').click();
      await vi.waitFor(() => expect(textOf(dialog())).toContain('Load the current permissions'));

      await press(buttonByName(dialog(), 'Load the current permissions'));

      await vi.waitFor(() => expect(textOf(dialog())).toContain('The server cannot be reached.'));
      expect(textOf(dialog())).toContain('Load the current permissions');
    });
  });

  describe('a grant that the catalog does not have', () => {
    it('is neither shown nor sent: the server does not list those, and a save does not touch them', async () => {
      saveRolePermissions.mockReturnValue(of({ version: 13, system: false, exceedsYours: false, grants: [] }));
      const ref = await open('edit', { permissions: { grants: [...GRANTS.grants, { node: 'administration.basic.old-page', action: 'view' }, { node: COMPANY, action: 'reopen-locked' }] } });
      await expandAll();
      expect(textOf(dialog())).not.toContain('old-page');

      await press(box('Create on Company'));
      buttonByName(dialog(), 'Save').click();

      await lastValueFrom(ref.closed);
      expect(saveRolePermissions).toHaveBeenCalledExactlyOnceWith(7, {
        version: 12,
        grants: [
          { node: 'administration.basic.companies', action: 'view' },
          { node: COMPANY, action: 'create' },
          { node: ROLE, action: 'edit' },
        ],
      });
    });
  });

  describe('reading only', () => {
    it('shows a role the platform relies on flat, says why, and has nothing to save', async () => {
      await open('view', { role: { isSystem: true }, permissions: { system: true } });

      expect(textOf(dialog())).toContain('A role the platform relies on');
      expect(dialog().querySelector('[role="treegrid"]')?.getAttribute('aria-readonly')).toBe('true');
      expect(() => buttonByName(dialog(), 'Save')).toThrow();
      expect(buttonByName(dialog(), 'Close')).toBeTruthy();
    });

    it('does the same for a person who may look at the permissions but not change them', async () => {
      allowed = (code) => code !== 'administration.basic.roles.permissions.edit';
      await open('view');

      expect(textOf(dialog())).toContain('You may not change it');
      expect(dialog().querySelector('[role="treegrid"]')?.getAttribute('aria-readonly')).toBe('true');
      expect(() => buttonByName(dialog(), 'Save')).toThrow();
      expect(() => buttonByName(dialog(), 'Edit')).toThrow();
    });

    it('shows a role that grants more than the person holds flat, and says why, and refuses a save in words', async () => {
      await open('edit', { permissions: { exceedsYours: true } });

      expect(textOf(dialog())).toContain('This role grants more than you hold');
      expect(textOf(dialog())).toContain('An administrator can give only what they hold');
      expect(dialog().querySelector('[role="treegrid"]')?.getAttribute('aria-readonly')).toBe('true');

      // Opened for editing by a person who may change permissions, before anybody knew: Save says there is nothing it can do.
      buttonByName(dialog(), 'Save').click();
      await vi.waitFor(() => expect(textOf(dialog())).toContain('This role grants more than you hold, so you cannot change it.'));
      expect(saveRolePermissions).not.toHaveBeenCalled();
    });

    it('offers no Edit for such a role in a view', async () => {
      await open('view', { permissions: { exceedsYours: true } });

      expect(() => buttonByName(dialog(), 'Edit')).toThrow();
      expect(buttonByName(dialog(), 'Close')).toBeTruthy();
    });

    it('is read again with what the server says now: a role that no longer grants more than the person holds can be changed', async () => {
      saveRolePermissions.mockReturnValue(throwError(() => new ApiError(409, 'conflict.stale_record', 'Someone else changed this at the same time. Reload and try again.')));
      rolePermissions.mockReturnValue(of({ version: 15, system: false, exceedsYours: true, grants: [] }));
      await open();
      await expandAll();
      await press(box('Create on Company'));
      buttonByName(dialog(), 'Save').click();
      await vi.waitFor(() => expect(textOf(dialog())).toContain('Load the current permissions'));

      await press(buttonByName(dialog(), 'Load the current permissions'));

      await vi.waitFor(() => expect(textOf(dialog())).toContain('This role grants more than you hold'));
      expect(dialog().querySelector('[role="treegrid"]')?.getAttribute('aria-readonly')).toBe('true');
    });

    it('opens in a view for a person who may change it, with Edit, and the boxes cannot be pressed', async () => {
      await open('view');
      await expandAll();

      expect(buttonByName(dialog(), 'Edit')).toBeTruthy();
      expect(() => buttonByName(dialog(), 'Save')).toThrow();
      await press(box('Create on Company'));
      expect(box('Create on Company').checked).toBe(false);
    });
  });

  it('has nothing an accessibility check can fault, editing and reading', async () => {
    await open('edit', { permissions: { grants: [{ node: 'administration.basic.companies', action: 'view' }] } });
    await expandAll();
    await expectNoAxeViolations(dialog());
  });

  it('has nothing an accessibility check can fault when it is flat', async () => {
    await open('view', { role: { isSystem: true }, permissions: { system: true } });

    await expectNoAxeViolations(dialog());
  });
});
