import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { WorkingContextStore } from '@erp/core';
import type { PagedResult } from '@erp/core/records';
import { ConfirmService, PERMISSION_CHECKER, RecordModals, type RecordModalHandle, type RecordModalRequest } from '@erp/ui';
import { of } from 'rxjs';
import { beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, headingText, textOf } from '../../../../testing/dom';
import { PaymentScheduleList } from './payment-schedule-list';
import type { PaymentSchedule } from './payment-schedule-models';
import { PaymentSchedulesApi } from './payment-schedules-api';

const schedule = (id: number, overrides: Partial<PaymentSchedule> = {}): PaymentSchedule => ({
  id,
  name: `${id} Days`,
  shortName: `${id}D`,
  days: id,
  isActive: true,
  isDeleted: false,
  branchId: 5,
  branchName: 'Stream Energy',
  version: 1,
  ...overrides,
});

const page = (items: PaymentSchedule[]): PagedResult<PaymentSchedule> => ({ items, page: 1, pageSize: 25, totalCount: items.length, totalPages: 1, hasPrevious: false, hasNext: false });

describe('PaymentScheduleList', () => {
  const list = vi.fn<PaymentSchedulesApi['list']>();
  const companyId = signal<number | null>(1);
  const branchId = signal<number | null>(5);
  const opened: RecordModalRequest[] = [];

  beforeEach(() => {
    opened.length = 0;
    companyId.set(1);
    branchId.set(5);
    list.mockReset().mockReturnValue(of(page([schedule(30), schedule(60, { isActive: false })])));
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'payment-schedules', component: PaymentScheduleList }]),
        { provide: PaymentSchedulesApi, useValue: { list, activate: vi.fn(), deactivate: vi.fn(), remove: vi.fn(), restore: vi.fn() } },
        { provide: PERMISSION_CHECKER, useValue: { can: () => true } },
        { provide: ConfirmService, useValue: { ask: () => Promise.resolve(true) } },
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
    const harness = await RouterTestingHarness.create('/payment-schedules');
    harness.detectChanges();
    return { harness, element: harness.routeNativeElement as HTMLElement };
  }

  it('lists each schedule with its short name, days, branch and status', async () => {
    const { element } = await open();

    expect(headingText(element)).toBe('Payment schedules');
    await vi.waitFor(() => expect(textOf(element)).toContain('30 Days'));
    for (const text of ['30D', 'Stream Energy', 'Active', 'Inactive']) {
      expect(textOf(element)).toContain(text);
    }
  });

  it('opens the window to add one, and cannot while no branch is selected', async () => {
    const { harness, element } = await open();
    await vi.waitFor(() => expect(textOf(element)).toContain('30 Days'));

    buttonByName(element, 'Add payment schedule')?.click();
    await vi.waitFor(() => expect(opened.length).toBe(1));

    branchId.set(null);
    harness.detectChanges();
    expect((buttonByName(element, 'Add payment schedule') as HTMLButtonElement).getAttribute('aria-disabled') ?? String((buttonByName(element, 'Add payment schedule') as HTMLButtonElement).disabled)).toBe('true');
  });

  it('asks nothing and offers to choose a company when there is none', async () => {
    companyId.set(null);
    const { element } = await open();

    expect(textOf(element)).toContain('Choose a company first');
    expect(list).not.toHaveBeenCalled();
  });

  it('has no accessibility violations', async () => {
    const { element } = await open();
    await vi.waitFor(() => expect(textOf(element)).toContain('30 Days'));

    await expectNoAxeViolations(element);
  });
});
