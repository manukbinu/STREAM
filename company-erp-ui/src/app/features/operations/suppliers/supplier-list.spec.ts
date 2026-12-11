import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { CountryDirectory, WorkingContextStore } from '@erp/core';
import { ConfirmService, PERMISSION_CHECKER, RecordModals, type RecordModalHandle, type RecordModalRequest } from '@erp/ui';
import { of } from 'rxjs';
import { beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, headingText, textOf } from '../../../../testing/dom';
import { pageOf } from '../../../../testing/financial';
import { SupplierList } from './supplier-list';
import type { SupplierDetail, SupplierSummary } from './supplier-models';
import { SuppliersApi } from './suppliers-api';

const supplier = (id: number, overrides: Partial<SupplierSummary> = {}): SupplierSummary => ({
  id,
  code: `SED-S00${id}`,
  name: `Supplier ${id}`,
  countryCode: 'AE',
  mobile: '050 111 2222',
  taxNumber: '100000000000003',
  paymentScheduleId: 3,
  paymentSchedule: '30 Days',
  branchId: 5,
  branchName: 'Stream Energy',
  isActive: true,
  isDeleted: false,
  version: 1,
  ...overrides,
});

describe('SupplierList', () => {
  const list = vi.fn<SuppliersApi['list']>();
  const deactivateFor = vi.fn<SuppliersApi['deactivateFor']>();
  const askReason = vi.fn<ConfirmService['askReason']>();
  const companyId = signal<number | null>(1);
  const branchId = signal<number | null>(5);
  const opened: RecordModalRequest[] = [];

  beforeEach(() => {
    opened.length = 0;
    companyId.set(1);
    branchId.set(5);
    list.mockReset().mockReturnValue(of(pageOf([supplier(1), supplier(2, { isActive: false })])));
    deactivateFor.mockReset().mockReturnValue(of({} as SupplierDetail));
    askReason.mockReset().mockResolvedValue('No longer trading.');
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'suppliers', component: SupplierList }]),
        { provide: SuppliersApi, useValue: { list, deactivateFor, activate: vi.fn(), deactivate: vi.fn(), remove: vi.fn(), restore: vi.fn() } },
        { provide: PERMISSION_CHECKER, useValue: { can: () => true } },
        { provide: ConfirmService, useValue: { ask: () => Promise.resolve(true), askReason } },
        { provide: CountryDirectory, useValue: { options: () => [{ value: 'AE', label: 'United Arab Emirates' }], nameOf: (code: string | null) => (code === 'AE' ? 'United Arab Emirates' : ''), reload: () => undefined } },
        {
          provide: WorkingContextStore,
          useValue: {
            selection: () => ({ companyId: companyId(), branchId: branchId(), yearId: null, periodId: null }),
            key: () => `${companyId() ?? ''}/${branchId() ?? ''}`,
            requestSelection: vi.fn(),
          },
        },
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

  async function open() {
    const harness = await RouterTestingHarness.create('/suppliers');
    harness.detectChanges();
    const element = harness.routeNativeElement as HTMLElement;
    return { harness, element };
  }

  async function loaded() {
    const page = await open();
    await vi.waitFor(() => expect(textOf(page.element)).toContain('Supplier 1'));
    return page;
  }

  const isOff = (button: HTMLButtonElement) => button.disabled || button.getAttribute('aria-disabled') === 'true';

  it('lists each supplier with its ID, country, mobile, TRN, payment schedule, branch and status', async () => {
    const { element } = await loaded();

    expect(headingText(element)).toBe('Suppliers');
    for (const text of ['SED-S001', 'United Arab Emirates', '050 111 2222', '100000000000003', '30 Days', 'Stream Energy', 'Active', 'Inactive']) {
      expect(textOf(element)).toContain(text);
    }
  });

  it('opens the window to add one, and cannot while no branch is selected', async () => {
    const { harness, element } = await loaded();

    buttonByName(element, 'Add supplier').click();
    await vi.waitFor(() => expect(opened.length).toBe(1));

    branchId.set(null);
    harness.detectChanges();
    expect(isOff(buttonByName(element, 'Add supplier'))).toBe(true);
  });

  it('asks why before switching a supplier off, and sends the answer', async () => {
    const { element } = await loaded();

    buttonByName(element, 'More actions, Supplier 1').click();
    const entry = () => [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="menuitem"]')].find((item) => textOf(item).startsWith('Deactivate'));
    await vi.waitFor(() => expect(entry()).toBeTruthy());
    entry()?.click();

    await vi.waitFor(() => expect(deactivateFor).toHaveBeenCalledWith(1, 'No longer trading.'));
    expect(askReason).toHaveBeenCalledOnce();
  });

  it('changes nothing when the question is dismissed', async () => {
    askReason.mockResolvedValue(null);
    const { element } = await loaded();

    buttonByName(element, 'More actions, Supplier 1').click();
    const entry = () => [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="menuitem"]')].find((item) => textOf(item).startsWith('Deactivate'));
    await vi.waitFor(() => expect(entry()).toBeTruthy());
    entry()?.click();

    await vi.waitFor(() => expect(askReason).toHaveBeenCalledOnce());
    expect(deactivateFor).not.toHaveBeenCalled();
  });

  it('asks nothing and offers to choose a company when there is none', async () => {
    companyId.set(null);
    const { element } = await open();

    expect(textOf(element)).toContain('Choose a company first');
    expect(list).not.toHaveBeenCalled();
  });

  it('has no accessibility violations', async () => {
    const { element } = await loaded();

    await expectNoAxeViolations(element);
  });
});
