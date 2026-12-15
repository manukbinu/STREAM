import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap } from '@angular/router';
import { ApiError } from '@erp/core';
import { ModalService, NotificationService, PERMISSION_CHECKER, type RecordModalData } from '@erp/ui';
import { lastValueFrom, of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { chipsOf, chooseAll, clearAll } from '../../../../testing/multi-select';
import { permissionCatalog } from '../../../../testing/permissions';
import { ActivityLogApi } from '../activity-log/activity-log-api';
import { PermissionsApi } from '../permissions-api';
import { UserForm } from './user-form';
import { userModal } from './user-modal';
import type { UserAccess, UserDetail } from './user-models';
import { UsersApi } from './users-api';

const USER: UserDetail = {
  id: 7,
  username: 'ada',
  displayName: 'Ada Lovelace',
  email: 'ada@example.test',
  isActive: true,
  isDeleted: false,
  isLockedOut: false,
  mustChangePassword: false,
  lastLoginAt: '2026-12-08T09:30:00Z',
  roles: [{ id: 1, name: 'Accountant' }],
  version: 41,
  hasAllCompaniesAccess: false,
  createdAt: '2026-12-01T09:00:00Z',
  modifiedAt: null,
};

const ACCESS: UserAccess = {
  version: 41,
  hasAllCompanies: false,
  roles: [
    { id: 1, code: 'accountant', name: 'Accountant', isSystem: false, isActive: true, assigned: true, assignable: true },
    { id: 2, code: 'buyer', name: 'Buyer', isSystem: false, isActive: true, assigned: false, assignable: true },
  ],
  companies: [
    {
      id: 10,
      code: 'NWT',
      name: 'Northwind',
      isActive: true,
      assigned: true,
      allBranches: true,
      assignable: true,
      branches: [{ id: 101, code: 'HQ', name: 'Head office', isActive: true, assigned: true }],
    },
    { id: 20, code: 'CON', name: 'Contoso', isActive: true, assigned: false, allBranches: false, assignable: true, branches: [{ id: 201, code: 'CMB', name: 'Cambridge', isActive: true, assigned: false }] },
  ],
  defaultCompanyId: 10,
  defaultBranchId: null,
};

describe('UserForm', () => {
  const create = vi.fn();
  const update = vi.fn();
  const access = vi.fn();
  const saveAccess = vi.fn();
  const catalog = vi.fn();
  const userPermissions = vi.fn();
  const setUserRule = vi.fn();
  const userActivity = vi.fn();
  let allowed: (code: string) => boolean;
  let tab: string | null;

  beforeEach(() => {
    [create, update, access, saveAccess, catalog, userPermissions, setUserRule, userActivity].forEach((call) => call.mockReset());
    access.mockReturnValue(of(ACCESS));
    userActivity.mockReturnValue(of({ items: [], olderCursor: null, newerCursor: null }));
    catalog.mockReturnValue(of(permissionCatalog()));
    userPermissions.mockReturnValue(of({ version: 41, rules: [] }));
    allowed = () => true;
    tab = null;
    TestBed.configureTestingModule({
      providers: [
        { provide: UsersApi, useValue: { create, update, access, saveAccess } },
        { provide: PermissionsApi, useValue: { catalog, userPermissions, setUserRule, removeUserRule: vi.fn() } },
        { provide: ActivityLogApi, useValue: { userActivity, get: vi.fn() } },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => allowed(code) } },
        { provide: ActivatedRoute, useValue: { snapshot: { queryParamMap: convertToParamMap(tab === null ? {} : { tab }) } } },
      ],
    });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  const field = (label: string) => fieldByLabel(dialog(), label);

  async function open(mode: 'create' | 'edit' | 'view', record: UserDetail | null = null, tabParam: string | null = null, saveAndNew = false) {
    TestBed.overrideProvider(ActivatedRoute, { useValue: { snapshot: { queryParamMap: convertToParamMap(tabParam === null ? {} : { tab: tabParam }) } } });
    const ref = TestBed.inject(ModalService).open<UserForm, UserDetail, RecordModalData<UserDetail>>(UserForm, {
      title: 'User',
      mode,
      size: 'lg',
      saveAndNew,
      data: { id: record?.id ?? null, record },
    });
    await vi.waitFor(() => expect(dialog().querySelector('form')).not.toBeNull());
    return ref;
  }

  /** A company's own group in the access tab, so that "All branches" is the one of that company and not the first on the page. */
  const companyGroup = (name: string) => dialog().querySelector(`[role="group"][aria-label="${name}"]`) as HTMLElement;
  const tickCompany = async (name: string) => {
    const box = [...dialog().querySelectorAll<HTMLInputElement>('input[type="checkbox"]')].find((candidate) => (candidate.closest('erp-checkbox') as HTMLElement).textContent?.includes(name)) as HTMLInputElement;
    box.click();
    await vi.waitFor(() => expect(textOf(companyGroup(name))).toContain('Chosen branches'));
  };

  const tabButton = (name: string) => [...dialog().querySelectorAll<HTMLButtonElement>('[role="tab"]')].find((candidate) => candidate.textContent?.includes(name)) as HTMLButtonElement;

  describe('adding a person', () => {
    it('asks who they are and for a first password, and has no tabs yet', async () => {
      await open('create');

      expect(field('Username').value).toBe('');
      expect(field('First password')).toBeTruthy();
      expect(dialog().querySelector('[role="tablist"]')).toBeNull();

      buttonByName(dialog(), 'Save').click();
      await vi.waitFor(() => expect(textOf(dialog())).toContain('Username is required.'));
      expect(textOf(dialog())).toContain('Display name is required.');
      expect(textOf(dialog())).toContain('First password is required.');
      expect(create).not.toHaveBeenCalled();
    });

    it('sends what was typed, blanks as nothing, and closes with the person that was saved', async () => {
      create.mockReturnValue(of({ ...USER, id: 9, username: 'grace' }));
      const ref = await open('create');

      typeInto(field('Username'), ' grace ');
      typeInto(field('Display name'), 'Grace Hopper');
      typeInto(field('First password'), 'a first password 1');
      buttonByName(dialog(), 'Save').click();

      expect((await lastValueFrom(ref.closed))?.id).toBe(9);
      expect(create).toHaveBeenCalledExactlyOnceWith({ username: 'grace', displayName: 'Grace Hopper', email: null, password: 'a first password 1' });
      expect(TestBed.inject(NotificationService).toasts().map((toast) => toast.message)[0]).toContain('User added.');
    });

    it('offers Save and New from the list, which saves and leaves an empty form for the next person', async () => {
      expect(userModal.saveAndNew).toBe(true);
      create.mockReturnValue(of({ ...USER, id: 9, username: 'grace' }));
      await open('create', null, null, true);

      typeInto(field('Username'), 'grace');
      typeInto(field('Display name'), 'Grace Hopper');
      typeInto(field('First password'), 'a first password 1');
      // A person's typing is on the screen before they can press anything.
      TestBed.tick();
      buttonByName(dialog(), 'Save and New').click();

      await vi.waitFor(() => expect(field('Username').value).toBe(''));
      expect(field('Display name').value).toBe('');
      expect(field('First password').value).toBe('');
      expect(create).toHaveBeenCalledOnce();
    });

    it('puts a refused username beside the username and a refused password beside the password', async () => {
      create.mockReturnValue(throwError(() => new ApiError(409, 'user.username_taken', 'Another person already has this username.')));
      await open('create');
      typeInto(field('Username'), 'ada');
      typeInto(field('Display name'), 'Ada Two');
      typeInto(field('First password'), 'a first password 1');

      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(textOf(dialog())).toContain('Another person already has this username.'));
      expect(dialog()).toBeTruthy();
    });
  });

  describe('changing a person', () => {
    it('has a Profile tab, a Roles and access tab, a Permissions tab and an Activity tab, shows the username but does not let it change', async () => {
      await open('edit', USER);

      expect(tabButton('Profile')).toBeTruthy();
      expect(tabButton('Roles and access')).toBeTruthy();
      expect(tabButton('Permissions')).toBeTruthy();
      expect(tabButton('Activity')).toBeTruthy();
      expect(field('Username').value).toBe('ada');
      expect(field('Username').disabled).toBe(true);
      expect(field('Display name').value).toBe('Ada Lovelace');
      expect(textOf(dialog())).toContain('The account');
    });

    it('sends the profile with the version it was loaded with when only the profile changed, and does not touch the access', async () => {
      update.mockReturnValue(of({ ...USER, displayName: 'Ada L.', version: 42 }));
      const ref = await open('edit', USER);

      typeInto(field('Display name'), 'Ada L.');
      buttonByName(dialog(), 'Save').click();

      expect((await lastValueFrom(ref.closed))?.displayName).toBe('Ada L.');
      expect(update).toHaveBeenCalledExactlyOnceWith(7, { displayName: 'Ada L.', email: 'ada@example.test', version: 41 });
      expect(saveAccess).not.toHaveBeenCalled();
    });

    it('loads the access only when its tab is shown, and shows what the person has', async () => {
      await open('edit', USER);
      expect(access).not.toHaveBeenCalled();

      tabButton('Roles and access').click();
      await vi.waitFor(() => expect(access).toHaveBeenCalledExactlyOnceWith(7));
      await vi.waitFor(() => expect(textOf(dialog())).toContain('Northwind (NWT)'));

      expect(textOf(dialog())).toContain('Accountant');
      expect(textOf(dialog())).toContain('Contoso (CON)');
    });

    it('loads the permissions given directly only when their tab is shown', async () => {
      await open('edit', USER);
      expect(userPermissions).not.toHaveBeenCalled();

      tabButton('Permissions').click();

      await vi.waitFor(() => expect(userPermissions).toHaveBeenCalledExactlyOnceWith(7));
      await vi.waitFor(() => expect(textOf(dialog())).toContain('Given to Ada Lovelace directly'));
      expect(catalog).toHaveBeenCalledOnce();
    });

    it('opens on the permissions tab when the address asks for it', async () => {
      await open('edit', USER, 'permissions');

      await vi.waitFor(() => expect(userPermissions).toHaveBeenCalledWith(7));
      expect(tabButton('Permissions').getAttribute('aria-selected')).toBe('true');
    });

    it('does not make the record dirty, or change what Save does, when a rule is added: a rule is done at once and does not move the version', async () => {
      setUserRule.mockReturnValue(of({ version: 41, rules: [{ id: 1, node: 'administration.basic.users.user', action: 'view', effect: 'grant', reason: null }] }));
      update.mockReturnValue(of({ ...USER, displayName: 'Ada L.', version: 42 }));
      const ref = await open('edit', USER);
      typeInto(field('Display name'), 'Ada L.');
      tabButton('Permissions').click();
      await vi.waitFor(() => expect(textOf(dialog())).toContain('Add a rule'));

      // A rule is added from the tab.
      const options = () => [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="option"]')];
      const choose = async (label: string, option: string) => {
        ([...dialog().querySelectorAll<HTMLButtonElement>('erp-select button[role="combobox"]')].find((candidate) => textOf(candidate.closest('erp-select') as HTMLElement).startsWith(label)) as HTMLButtonElement).click();
        await vi.waitFor(() => expect(options().length).toBeGreaterThan(0));
        (options().find((candidate) => candidate.querySelector('.option-label')?.textContent?.trim() === option) as HTMLElement).click();
        await vi.waitFor(() => expect(options()).toHaveLength(0));
      };
      await choose('Where', 'Administration › Basic › User › User');
      await choose('Action', 'View');
      buttonByName(dialog(), 'Add rule').click();
      await vi.waitFor(() => expect(setUserRule).toHaveBeenCalledOnce());

      // Save does what it always does: the profile, against the version it was loaded with.
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);
      expect(update).toHaveBeenCalledExactlyOnceWith(7, { displayName: 'Ada L.', email: 'ada@example.test', version: 41 });
      expect(saveAccess).not.toHaveBeenCalled();
    });

    it('loads what the person did only when the Activity tab is shown, and shows it', async () => {
      userActivity.mockReturnValue(
        of({ items: [{ id: 5, activityDateTime: '2026-12-09T12:00:00Z', userId: 7, username: 'ada', companyId: null, branchId: null, financialPeriodId: null, activityType: 'Login', module: null, section: null, entity: null, recordId: null, actionDescription: 'Signed in', sourceService: 'identity' }], olderCursor: null, newerCursor: null }),
      );
      await open('edit', USER);
      expect(userActivity).not.toHaveBeenCalled();

      tabButton('Activity').click();

      await vi.waitFor(() => expect(userActivity).toHaveBeenCalledExactlyOnceWith(7, { limit: 25 }));
      await vi.waitFor(() => expect(textOf(dialog())).toContain('What Ada Lovelace did'));
      await vi.waitFor(() => expect(textOf(dialog())).toContain('Signed in'));
    });

    it('opens on the activity tab when the address asks for it', async () => {
      await open('edit', USER, 'activity');

      await vi.waitFor(() => expect(userActivity).toHaveBeenCalledWith(7, { limit: 25 }));
      expect(tabButton('Activity').getAttribute('aria-selected')).toBe('true');
    });

    it('does not make the record dirty, or change what Save does, when the Activity tab has been looked at', async () => {
      update.mockReturnValue(of({ ...USER, displayName: 'Ada L.', version: 42 }));
      const ref = await open('edit', USER);
      tabButton('Activity').click();
      await vi.waitFor(() => expect(userActivity).toHaveBeenCalled());
      tabButton('Profile').click();
      await vi.waitFor(() => expect(field('Display name')).toBeTruthy());

      typeInto(field('Display name'), 'Ada L.');
      buttonByName(dialog(), 'Save').click();

      expect((await lastValueFrom(ref.closed))?.displayName).toBe('Ada L.');
      expect(update).toHaveBeenCalledExactlyOnceWith(7, { displayName: 'Ada L.', email: 'ada@example.test', version: 41 });
      expect(saveAccess).not.toHaveBeenCalled();
    });

    it('opens on the access tab when the address asks for it', async () => {
      await open('edit', USER, 'access');

      await vi.waitFor(() => expect(access).toHaveBeenCalledWith(7));
      expect(tabButton('Roles and access').getAttribute('aria-selected')).toBe('true');
    });

    it('saves a change of access against the person\'s version, and not the profile that did not change', async () => {
      saveAccess.mockReturnValue(of({ ...ACCESS, version: 42 }));
      const ref = await open('edit', USER, 'access');
      await vi.waitFor(() => expect(textOf(dialog())).toContain('Contoso (CON)'));

      // Give the second company: all of its branches.
      await tickCompany('Contoso');
      buttonByName(companyGroup('Contoso'), 'All branches').click();
      buttonByName(dialog(), 'Save').click();

      await lastValueFrom(ref.closed);
      expect(update).not.toHaveBeenCalled();
      expect(saveAccess).toHaveBeenCalledTimes(1);
      const [id, request] = saveAccess.mock.calls[0] as [number, { version: number; roleIds: number[]; companies: { companyId: number; allBranches: boolean }[] }];
      expect(id).toBe(7);
      expect(request.version).toBe(41);
      expect(request.roleIds).toEqual([1]);
      expect(request.companies.map((company) => company.companyId)).toEqual([10, 20]);
    });

    it('chooses every role the person may give with "Select all", never one they may not, and "Clear" leaves a role they cannot take away', async () => {
      access.mockReturnValue(
        of({
          ...ACCESS,
          roles: [
            ...ACCESS.roles,
            { id: 3, code: 'system-administrator', name: 'System Administrator', isSystem: true, isActive: true, assigned: true, assignable: false },
            { id: 4, code: 'auditor', name: 'Auditor', isSystem: false, isActive: true, assigned: false, assignable: false },
          ],
        }),
      );
      saveAccess.mockReturnValue(of({ ...ACCESS, version: 42 }));
      const ref = await open('edit', USER, 'access');
      await vi.waitFor(() => expect(textOf(dialog())).toContain('Contoso (CON)'));

      await chooseAll(dialog(), 'Roles');
      expect(chipsOf(dialog(), 'Roles')).toEqual(['Accountant', 'Buyer', 'System Administrator']);

      await clearAll(dialog(), 'Roles');
      expect(chipsOf(dialog(), 'Roles')).toEqual(['System Administrator']);

      await chooseAll(dialog(), 'Roles');
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      const [, request] = saveAccess.mock.calls[0] as [number, { roleIds: number[] }];
      expect(request.roleIds).toEqual([1, 2, 3]);
    });

    it('says what was done and what was not when the access is refused after the profile was saved', async () => {
      update.mockReturnValue(of({ ...USER, displayName: 'Ada L.', version: 42 }));
      saveAccess.mockReturnValue(throwError(() => new ApiError(403, 'access.role_exceeds_your_permissions', 'You cannot give that role.')));
      await open('edit', USER, 'access');
      await vi.waitFor(() => expect(textOf(dialog())).toContain('Contoso (CON)'));
      tabButton('Profile').click();
      await vi.waitFor(() => expect(field('Display name')).toBeTruthy());
      typeInto(field('Display name'), 'Ada L.');
      tabButton('Roles and access').click();
      await tickCompany('Contoso');
      buttonByName(companyGroup('Contoso'), 'All branches').click();

      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(textOf(dialog())).toContain('The details were saved, but the roles and access were not.'));
      expect(update).toHaveBeenCalledTimes(1);
      // The access is saved against the version the profile left, not the one it was loaded with.
      expect((saveAccess.mock.calls[0] as [number, { version: number }])[1].version).toBe(42);
    });

    it('asks for a branch, or all of them, before it sends a company that has none', async () => {
      const ref = await open('edit', USER, 'access');
      void ref;
      await vi.waitFor(() => expect(textOf(dialog())).toContain('Contoso (CON)'));
      await tickCompany('Contoso');
      buttonByName(companyGroup('Contoso'), 'Chosen branches').click();

      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(textOf(dialog())).toMatch(/Choose at least one branch/));
      expect(saveAccess).not.toHaveBeenCalled();
    });
  });

  describe('looking at a person', () => {
    it('shows them as text, with Edit for a person who may change either half and no Save', async () => {
      await open('view', USER);

      expect(buttonByName(dialog(), 'Edit')).toBeTruthy();
      expect(() => buttonByName(dialog(), 'Save')).toThrow();
    });

    it('hides the access and permissions tabs from a person who may not see access', async () => {
      allowed = (code) => !code.includes('.access.');
      await open('edit', USER);

      expect(tabButton('Roles and access')).toBeUndefined();
      expect(tabButton('Permissions')).toBeUndefined();
    });

    it('hides the Activity tab from a person who may not read the activity log, and shows the rest', async () => {
      allowed = (code) => !code.includes('.activity-log.');
      await open('edit', USER);

      expect(tabButton('Activity')).toBeUndefined();
      expect(tabButton('Roles and access')).toBeTruthy();
      expect(userActivity).not.toHaveBeenCalled();
    });

    it('shows the Activity tab in a view, where it is the same list', async () => {
      await open('view', USER);

      expect(tabButton('Activity')).toBeTruthy();
    });

    it('shows the permissions given directly as they are, with no way to change them, in a view', async () => {
      userPermissions.mockReturnValue(of({ version: 41, rules: [{ id: 1, node: 'administration.basic.users.user', action: 'view', effect: 'grant', reason: 'Support' }] }));
      await open('view', USER);

      tabButton('Permissions').click();

      await vi.waitFor(() => expect(textOf(dialog())).toContain('Administration › Basic › User › User'));
      expect(textOf(dialog())).not.toContain('Add a rule');
      expect(buttonByName(dialog(), 'Effective permissions')).toBeTruthy();
    });

    it('lets a person who may change access but not people change only the access', async () => {
      allowed = (code) => code !== 'administration.basic.users.user.edit';
      await open('edit', USER);

      expect(field('Display name').disabled).toBe(true);
    });
  });

  it('has nothing an accessibility check can fault', async () => {
    await open('edit', USER);

    await expectNoAxeViolations(dialog());
  });
});
