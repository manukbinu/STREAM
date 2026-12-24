import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { ApiError, WorkingContextStore } from '@erp/core';
import { ConfirmService, NotificationService, PERMISSION_CHECKER, RecordModals, type RecordModalHandle, type RecordModalRequest } from '@erp/ui';
import { of, throwError } from 'rxjs';
import { beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, headingText, textOf } from '../../../../testing/dom';
import { pageOf } from '../../../../testing/financial';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { ChargeTypeList } from './charge-type-list';
import type { ChargeType } from './charge-type-models';
import { ChargeTypesApi } from './charge-types-api';

const type = (id: number, code: string, name: string, overrides: Partial<ChargeType> = {}): ChargeType => ({ id, code, name, description: null, isActive: true, isDeleted: false, version: 1, ...overrides });

describe('ChargeTypeList', () => {
  const list = vi.fn<ChargeTypesApi['list']>();
  const remove = vi.fn<ChargeTypesApi['remove']>();
  const requestSelection = vi.fn();
  const companyId = signal<number | null>(1);
  const opened: RecordModalRequest[] = [];
  let allowed: (code: string) => boolean = () => true;

  beforeEach(() => {
    opened.length = 0;
    companyId.set(1);
    allowed = () => true;
    requestSelection.mockReset();
    remove.mockReset().mockReturnValue(of(undefined));
    list.mockReset().mockReturnValue(of(pageOf([type(1, 'SHIP', 'Shipping', { description: 'Freight by sea, air or road.' }), type(2, 'DEMUR', 'Demurrage', { isActive: false }), type(3, 'OLD', 'Old one', { isDeleted: true })])));
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'charge-types', component: ChargeTypeList }]),
        { provide: ChargeTypesApi, useValue: { list, activate: vi.fn(), deactivate: vi.fn(), remove, restore: vi.fn() } },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => allowed(code) } },
        { provide: ConfirmService, useValue: { ask: () => Promise.resolve(true) } },
        { provide: WorkingContextStore, useValue: { selection: () => ({ companyId: companyId(), branchId: 5, yearId: null, periodId: null }), key: () => `${companyId() ?? ''}/5`, requestSelection } },
        {
          provide: RecordModals,
          useValue: {
            open: (_definition: unknown, request: RecordModalRequest): RecordModalHandle<unknown> => {
              opened.push(request);
              return { result: new Promise(() => undefined), requestClose: () => Promise.resolve(true), close: () => undefined };
            },
          },
        },
      ],
    });
  });

  async function open(shown = 'Shipping') {
    const harness = await RouterTestingHarness.create('/charge-types');
    harness.detectChanges();
    const element = harness.routeNativeElement as HTMLElement;
    await vi.waitFor(() => expect(textOf(element)).toContain(shown));
    return element;
  }

  const buttonsOf = (element: HTMLElement, name: string) => [...element.querySelectorAll('button')].map((button) => button.getAttribute('aria-label') ?? '').filter((label) => label.endsWith(`, ${name}`));

  it('lists each type with its code, name, description and status, the one made last first', async () => {
    const element = await open();

    expect(headingText(element)).toBe('Charge types');
    expect([...element.querySelectorAll('tbody tr')].map((row) => textOf(row))).toEqual([expect.stringMatching(/^SHIPShippingFreight by sea, air or road\.Active/), expect.stringMatching(/Demurrage.*Inactive/), expect.stringMatching(/Old one.*Deleted/)]);
    expect(list.mock.calls[0][0]).toMatchObject({ sortBy: 'createdAt', sortDirection: 'desc', status: 'all' });
    await expectNoAxeViolations(element);
  });

  it('opens the window to add one, and to look at one', async () => {
    const element = await open();

    buttonByName(element, 'Add charge type').click();
    await vi.waitFor(() => expect(opened.at(-1)).toMatchObject({ mode: 'create' }));
    buttonByName(element, 'View, Shipping').click();
    await vi.waitFor(() => expect(opened.at(-1)).toMatchObject({ mode: 'view', id: 1 }));
  });

  it('offers a person what they may do with one', async () => {
    const element = await open();
    expect(buttonsOf(element, 'Shipping')).toEqual(['View, Shipping', 'Edit, Shipping', 'More actions, Shipping']);
    expect(buttonsOf(element, 'Old one')).toEqual(['View, Old one', 'Restore, Old one']);
  });

  it('offers a person who may only look nothing else', async () => {
    allowed = (code) => code === OPERATIONS_PERMISSIONS.chargeType.view;
    const element = await open();

    expect(buttonsOf(element, 'Shipping')).toEqual(['View, Shipping']);
    expect([...element.querySelectorAll('button')].some((button) => button.getAttribute('aria-label') === 'Add charge type')).toBe(false);
  });

  it('says in the words of the server why one that is used cannot be deleted', async () => {
    remove.mockReturnValue(throwError(() => new ApiError(409, 'charge_type.in_use', 'Cost sheets use this type. Make it inactive instead of deleting it.')));
    const element = await open();

    buttonByName(element, 'More actions, Shipping').click();
    await vi.waitFor(() => expect(document.querySelector('.cdk-overlay-container [role="menu"]')).not.toBeNull());
    ([...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="menuitem"]')].find((entry) => textOf(entry).startsWith('Delete')) as HTMLElement).click();

    await vi.waitFor(() => expect(TestBed.inject(NotificationService).toasts().map((toast) => toast.message)).toContain('Cost sheets use this type. Make it inactive instead of deleting it.'));
  });

  it('asks nothing and offers to choose a company when there is none', async () => {
    companyId.set(null);
    const element = await open('Choose a company first');

    buttonByName(element, 'Choose a company').click();
    expect(requestSelection).toHaveBeenCalledOnce();
    expect(list).not.toHaveBeenCalled();
    await expectNoAxeViolations(element);
  });
});
