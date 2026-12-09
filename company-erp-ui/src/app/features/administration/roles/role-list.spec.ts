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

  beforeEach(() => {
    list.mockReset().mockReturnValue(
      of(page([role(1, { name: 'System Administrator', isSystem: true, userCount: 2 }), role(2, { name: 'Accountant', userCount: 3, description: 'Keeps the books.' }), role(3, { name: 'Buyer', isActive: false })])),
    );
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'roles', component: RoleList }]),
        { provide: RolesApi, useValue: { list, activate: vi.fn(), deactivate: vi.fn(), remove: vi.fn(), restore: vi.fn() } },
        { provide: PERMISSION_CHECKER, useValue: { can: () => true } },
        { provide: ConfirmService, useValue: { ask: () => Promise.resolve(true) } },
        { provide: RecordModals, useValue: { open: (): RecordModalHandle<unknown> => ({ result: new Promise(() => undefined), requestClose: () => Promise.resolve(true), close: () => undefined }) } },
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

  it('offers a role the platform relies on nothing but View', async () => {
    const element = await open();

    const rowButtons = (name: string) =>
      [...element.querySelectorAll('button')].map((button) => button.getAttribute('aria-label') ?? '').filter((label) => label.endsWith(name));
    expect(rowButtons('System Administrator')).toEqual(['View, System Administrator']);
    expect(rowButtons('Accountant').some((label) => label.startsWith('Edit'))).toBe(true);
  });

  it('has nothing an accessibility check can fault', async () => {
    await expectNoAxeViolations(await open());
  });
});
