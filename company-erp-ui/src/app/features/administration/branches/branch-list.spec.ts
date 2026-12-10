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
import type { PagedResult } from '../data/paged-result';
import { BranchesApi } from './branches-api';
import { BranchList } from './branch-list';
import type { BranchSummary } from './branch-models';

const branch = (id: number, overrides: Partial<BranchSummary> = {}): BranchSummary => ({
  id,
  companyId: 1,
  code: `B${id}`,
  name: `Branch ${id}`,
  email: null,
  phone: null,
  city: 'Dubai',
  countryCode: 'AE',
  isActive: true,
  isDeleted: false,
  version: id,
  ...overrides,
});

const page = (items: BranchSummary[]): PagedResult<BranchSummary> => ({ items, page: 1, pageSize: 25, totalCount: items.length, totalPages: 1, hasPrevious: false, hasNext: false });

describe('BranchList', () => {
  const list = vi.fn<BranchesApi['list']>();
  const companyId = signal<number | null>(1);
  const requestSelection = vi.fn();
  const opened: RecordModalRequest[] = [];

  beforeEach(() => {
    opened.length = 0;
    companyId.set(1);
    requestSelection.mockClear();
    list.mockReset().mockReturnValue(of(page([branch(11), branch(12, { isActive: false })])));
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'branches', component: BranchList }]),
        { provide: BranchesApi, useValue: { list, activate: vi.fn(), deactivate: vi.fn(), remove: vi.fn(), restore: vi.fn() } },
        { provide: CountryDirectory, useValue: { options: () => [{ value: 'AE', label: 'United Arab Emirates' }], nameOf: (code: string | null) => (code === 'AE' ? 'United Arab Emirates' : (code ?? '')), reload: () => undefined } },
        { provide: PERMISSION_CHECKER, useValue: { can: () => true } },
        { provide: ConfirmService, useValue: { ask: () => Promise.resolve(true) } },
        {
          provide: WorkingContextStore,
          useValue: {
            selection: () => ({ companyId: companyId(), branchId: null, yearId: null, periodId: null }),
            key: () => `${companyId() ?? ''}//`,
            company: () => (companyId() === null ? null : { id: companyId(), code: 'NWT', name: companyId() === 1 ? 'Northwind Traders' : 'Contoso Ltd' }),
            requestSelection,
            refreshSoon: vi.fn(),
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
    const harness = await RouterTestingHarness.create('/branches');
    harness.detectChanges();
    return { harness, element: harness.routeNativeElement as HTMLElement };
  }

  it('lists the branches of the company the person is working in, and says which company', async () => {
    const { element } = await open();
    await vi.waitFor(() => expect(list).toHaveBeenCalled());
    await Promise.resolve();
    TestBed.tick();

    expect(headingText(element)).toBe('Branches');
    expect(textOf(element)).toContain('The branches of Northwind Traders.');
    await vi.waitFor(() => expect(textOf(element)).toContain('Branch 11'));
    expect(textOf(element)).toContain('Inactive');
  });

  it('asks nothing and offers to choose a company when there is none', async () => {
    companyId.set(null);
    const { element } = await open();

    expect(headingText(element)).toBe('Branches');
    expect(textOf(element)).toContain('Choose a company first');
    expect(list).not.toHaveBeenCalled();

    buttonByName(element, 'Choose a company').click();
    expect(requestSelection).toHaveBeenCalledTimes(1);
    await expectNoAxeViolations(element);
  });

  it('loads again, and shows nothing of the old company meanwhile, when the person works in another', async () => {
    const { harness, element } = await open();
    await vi.waitFor(() => expect(textOf(element)).toContain('Branch 11'));
    list.mockReturnValue(of(page([branch(21, { companyId: 2, name: 'Cambridge' })])));

    companyId.set(2);
    TestBed.tick();
    harness.detectChanges();

    await vi.waitFor(() => expect(textOf(element)).toContain('Cambridge'));
    expect(textOf(element)).not.toContain('Branch 11');
    expect(list).toHaveBeenCalledTimes(2);
  });

  it('opens the new branch\'s modal from Add', async () => {
    const { element } = await open();
    await vi.waitFor(() => expect(textOf(element)).toContain('Branch 11'));

    buttonByName(element, 'Add branch').click();

    expect(opened).toEqual([{ mode: 'create' }]);
  });
});
