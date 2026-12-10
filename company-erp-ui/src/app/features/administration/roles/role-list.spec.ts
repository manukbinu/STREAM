import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { ConfirmService, PERMISSION_CHECKER, RecordModals, type RecordModalHandle } from '@erp/ui';
import { of } from 'rxjs';
import { beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { headingText, textOf } from '../../../../testing/dom';
import type { PagedResult } from '../data/paged-result';
import { RoleList } from './role-list';
import type { RoleSummary } from './role-models';
import { rolePermissionsModal } from './role-permissions-modal';
import { RolesApi } from './roles-api';

const role = (id: number, overrides: Partial<RoleSummary> = {}): RoleSummary => ({
  id,
  code: `role-${id}`,
  name: `Role ${id}`,
  description: null,
  isActive: true,
  isSystem: false,
  isDeleted: false,
  userCount: 0,
  version: id,
  ...overrides,
});

const page = (items: RoleSummary[]): PagedResult<RoleSummary> => ({ items, page: 1, pageSize: 25, totalCount: items.length, totalPages: 1, hasPrevious: false, hasNext: false });

describe('RoleList', () => {
  const list = vi.fn<RolesApi['list']>();
  const openRecord = vi.fn<(...args: unknown[]) => RecordModalHandle<unknown>>();
  let allowed: (code: string) => boolean;

  beforeEach(() => {
    allowed = () => true;
    openRecord.mockReset().mockReturnValue({ result: new Promise(() => undefined), requestClose: () => Promise.resolve(true), close: () => undefined });
    list.mockReset().mockReturnValue(
      of(page([role(1, { name: 'System Administrator', isSystem: true, userCount: 2 }), role(2, { name: 'Accountant', userCount: 3, description: 'Keeps the books.' }), role(3, { name: 'Buyer', isActive: false })])),
    );
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'roles', component: RoleList }]),
        { provide: RolesApi, useValue: { list, activate: vi.fn(), deactivate: vi.fn(), remove: vi.fn(), restore: vi.fn() } },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => allowed(code) } },
        { provide: ConfirmService, useValue: { ask: () => Promise.resolve(true) } },
        { provide: RecordModals, useValue: { open: openRecord } },
      ],
    });
  });

  async function open() {
    const harness = await RouterTestingHarness.create('/roles');
    await vi.waitFor(() => expect(list).toHaveBeenCalled());
    harness.detectChanges();
    return harness.routeNativeElement as HTMLElement;
  }

  it('lists the roles with the people who hold them, and says which one the platform relies on', async () => {
    const element = await open();

    expect(headingText(element)).toBe('Roles');
    const text = textOf(element);
    expect(text).toContain('System Administrator');
    expect(text).toContain('System role');
    expect(text).toContain('Keeps the books.');
    expect(text).toContain('Inactive');
    expect([...element.querySelectorAll('tbody tr')].map((row) => textOf(row as HTMLElement)).some((row) => row.includes('Accountant') && row.includes('3'))).toBe(true);
  });

  it('reads the list again when a role\'s modal closes, however it closed: its people are changed in it at once, apart from Save, and the list counts them', async () => {
    openRecord.mockReturnValue({ result: Promise.resolve(undefined), requestClose: () => Promise.resolve(true), close: () => undefined });
    const element = await open();
    expect(list).toHaveBeenCalledTimes(1);

    (element.querySelector('a[href*="view=2"]') as HTMLElement).click();

    await vi.waitFor(() => expect(list).toHaveBeenCalledTimes(2));
  });

  const rowButtons = (element: HTMLElement, name: string) =>
    [...element.querySelectorAll('button')].map((button) => button.getAttribute('aria-label') ?? '').filter((label) => label.endsWith(name));

  it('offers a role the platform relies on View and what it grants, and nothing that changes it', async () => {
    const element = await open();

    expect(rowButtons(element, 'System Administrator')).toEqual(['View, System Administrator', 'Permissions, System Administrator']);
    expect(rowButtons(element, 'Accountant').some((label) => label.startsWith('Edit'))).toBe(true);
  });

  describe('the permissions of a role', () => {
    const permissionsButton = (element: HTMLElement, role: string) => element.querySelector(`button[aria-label="Permissions, ${role}"]`) as HTMLButtonElement | null;

    it('open from a role the platform relies on for reading: its grants cannot be changed', async () => {
      const element = await open();

      permissionsButton(element, 'System Administrator')?.click();

      expect(openRecord).toHaveBeenCalledExactlyOnceWith(rolePermissionsModal, { mode: 'view', id: 1 });
    });

    it('open for editing from the menu of a role a person may change', async () => {
      const element = await open();
      const more = element.querySelector('button[aria-label="More actions, Accountant"]') as HTMLButtonElement;
      more.click();
      for (let round = 0; round < 8; round++) {
        TestBed.tick();
        await Promise.resolve();
      }
      const item = () => [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="menuitem"]')].find((candidate) => candidate.textContent?.trim().startsWith('Permissions')) as HTMLElement;
      expect(item()).toBeTruthy();

      item().click();

      expect(openRecord).toHaveBeenCalledExactlyOnceWith(rolePermissionsModal, { mode: 'edit', id: 2 });
    });

    it('open for reading for a person who may look and not change', async () => {
      allowed = (code) => code !== 'administration.basic.roles.permissions.edit';
      const element = await open();

      permissionsButton(element, 'System Administrator')?.click();
      const more = element.querySelector('button[aria-label="More actions, Accountant"]') as HTMLButtonElement;
      more.click();
      for (let round = 0; round < 8; round++) {
        TestBed.tick();
        await Promise.resolve();
      }
      ([...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="menuitem"]')].find((candidate) => candidate.textContent?.trim().startsWith('Permissions')) as HTMLElement).click();

      expect(openRecord.mock.calls.map((call) => (call[1] as { mode: string }).mode)).toEqual(['view', 'view']);
    });

    it('are not offered to a person who may not look at them', async () => {
      allowed = (code) => !code.includes('.roles.permissions.');
      const element = await open();

      expect(rowButtons(element, 'System Administrator')).toEqual(['View, System Administrator']);
      expect(permissionsButton(element, 'Accountant')).toBeNull();
    });

    it('are not offered for a role that has been deleted', async () => {
      list.mockReturnValue(of(page([role(5, { name: 'Old role', isDeleted: true }), role(6, { name: 'Old system', isSystem: true, isDeleted: true })])));
      const element = await open();

      expect(rowButtons(element, 'Old role')).toEqual(['View, Old role', 'Restore, Old role']);
      expect(rowButtons(element, 'Old system').some((label) => label.startsWith('Permissions'))).toBe(false);
    });
  });

  it('has nothing an accessibility check can fault', async () => {
    await expectNoAxeViolations(await open());
  });
});
