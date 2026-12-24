import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { WorkingContextStore } from '@erp/core';
import { PERMISSION_CHECKER, RecordModals, type RecordModalHandle, type RecordModalRequest } from '@erp/ui';
import { of } from 'rxjs';
import { beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { headingText, textOf } from '../../../../testing/dom';
import { DeletedRecordList } from './deleted-record-list';
import { DeletedRecordsApi } from './deleted-records-api';
import { DELETED_TYPES } from './deleted-types';

const rows = {
  companies: [{ id: 1, isDeleted: true, code: 'OLD', name: 'Old Trading' }],
  users: [{ id: 1, isDeleted: true, username: 'jdoe', displayName: 'Jane Doe' }],
  themes: [{ id: 3, isDeleted: true, name: 'Ocean', scope: 'organization' }],
} as unknown as Record<string, { id: number; isDeleted: boolean }[]>;

const page = (key: string) => {
  const items = rows[key] ?? [];
  return of({ items, page: 1, pageSize: 25, totalCount: items.length, totalPages: 1, hasPrevious: false, hasNext: false });
};

describe('DeletedRecordList', () => {
  const list = vi.fn<DeletedRecordsApi['list']>();
  const restore = vi.fn<DeletedRecordsApi['restore']>();
  const opened: RecordModalRequest[] = [];
  let allowed: (code: string) => boolean;
  let companyId: number | null;

  beforeEach(() => {
    opened.length = 0;
    list.mockReset().mockImplementation((type) => page(type.key));
    restore.mockReset().mockReturnValue(of({}));
    allowed = () => true;
    companyId = 7;
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'deleted-records', component: DeletedRecordList }]),
        { provide: DeletedRecordsApi, useValue: { list, restore, get: vi.fn() } },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => allowed(code) } },
        { provide: WorkingContextStore, useValue: { selection: () => ({ companyId }), key: () => String(companyId), refreshSoon: vi.fn(), requestSelection: vi.fn() } },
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

  async function open(url = '/deleted-records') {
    const harness = await RouterTestingHarness.create(url);
    harness.detectChanges();
    await harness.fixture.whenStable();
    harness.detectChanges();
    return { harness, element: harness.routeNativeElement as HTMLElement };
  }

  it('shows the deleted records of the first kind, and how many of it there are', async () => {
    const { element } = await open();

    expect(headingText(element)).toBe('Deleted records');
    expect(textOf(element)).toContain('Old Trading');
    expect(textOf(element)).toContain('Companies (1)');
  });

  it('shows the kind the address names', async () => {
    const { element } = await open('/deleted-records?type=users');

    expect(textOf(element)).toContain('Jane Doe');
    expect(textOf(element)).not.toContain('Old Trading');
  });

  it('asks for the record that was deleted last first, whatever the kind', async () => {
    await open('/deleted-records?type=users');
    await vi.waitFor(() => expect(list.mock.calls.some(([type, params]) => type.key === 'users' && params['page'] === 1 && params['pageSize'] === 25)).toBe(true));

    const asked = list.mock.calls.filter(([, params]) => params['pageSize'] === 25);
    expect(asked.length).toBeGreaterThan(0);
    expect(asked.every(([, params]) => params['sortBy'] === 'deletedAt' && params['sortDirection'] === 'desc')).toBe(true);
  });

  it('opens a record over the list from its code', async () => {
    const { element } = await open('/deleted-records?type=users&view=1');

    expect(element).toBeTruthy();
    await vi.waitFor(() => expect(opened.at(-1)).toEqual({ mode: 'view', id: 1 }));
  });

  it('offers only the kinds the person may view, and their themes, which take no permission', async () => {
    allowed = (code) => code.startsWith('administration.basic.users.user.');

    const { element } = await open();

    expect(textOf(element)).toContain('Jane Doe');
    expect([...new Set(list.mock.calls.map(([type]) => type.key))].sort()).toEqual(['themes', 'users']);
  });

  it('shows deleted themes by name, and whom each is for', async () => {
    const { element } = await open('/deleted-records?type=themes');

    expect(textOf(element)).toContain('Ocean');
    expect(textOf(element)).toContain('Everybody');
    expect([...element.querySelectorAll('th')].map((heading) => heading.textContent?.trim())).toEqual(expect.arrayContaining(['Name', 'For']));
  });

  it('asks for a company before listing what belongs to one', async () => {
    companyId = null;

    const { element } = await open('/deleted-records?type=branches');

    expect(textOf(element)).toContain('Choose a company first');
    expect(list.mock.calls.some(([type]) => type.needsCompany)).toBe(false);
  });

  it('has every kind of record that can be restored', () => {
    expect(DELETED_TYPES.map((type) => type.key)).toEqual(['companies', 'branches', 'users', 'roles', 'countries', 'financial-years', 'financial-periods', 'customers', 'suppliers', 'payment-schedules', 'terms-and-conditions', 'document-types', 'rfqs', 'supplier-quotations', 'price-comparisons', 'cost-sheets', 'proposals', 'items', 'product-groups', 'units-of-measure', 'product-certificates', 'themes']);
  });

  it('has no accessibility violations', async () => {
    const { element } = await open();

    await expectNoAxeViolations(element);
  });
});
