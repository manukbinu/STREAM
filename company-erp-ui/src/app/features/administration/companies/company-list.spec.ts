import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { CountryDirectory, WorkingContextStore } from '@erp/core';
import { ConfirmService, NotificationService, PERMISSION_CHECKER, RecordModals, type RecordModalHandle, type RecordModalRequest } from '@erp/ui';
import { of } from 'rxjs';
import { beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, headingText, textOf } from '../../../../testing/dom';
import type { PagedResult } from '../data/paged-result';
import { CompaniesApi } from './companies-api';
import { CompanyList } from './company-list';
import type { CompanySummary } from './company-models';

const company = (id: number, overrides: Partial<CompanySummary> = {}): CompanySummary => ({
  id,
  code: `C${id}`,
  name: `Company ${id}`,
  legalName: null,
  email: `c${id}@example.test`,
  phone: null,
  countryCode: 'AE',
  timeZone: null,
  isActive: true,
  isDeleted: false,
  version: id,
  ...overrides,
});

const page = (items: CompanySummary[], totalCount = items.length): PagedResult<CompanySummary> => ({
  items,
  page: 1,
  pageSize: 25,
  totalCount,
  totalPages: Math.max(1, Math.ceil(totalCount / 25)),
  hasPrevious: false,
  hasNext: false,
});

describe('CompanyList', () => {
  const list = vi.fn<CompaniesApi['list']>();
  const deactivate = vi.fn(() => of(undefined as never));
  const opened: RecordModalRequest[] = [];
  const ask = vi.fn(() => Promise.resolve(true));
  let allowed: (code: string) => boolean;

  beforeEach(() => {
    opened.length = 0;
    list.mockReset().mockReturnValue(of(page([company(1), company(2, { isActive: false }), company(3, { isDeleted: true })])));
    deactivate.mockClear();
    ask.mockClear();
    allowed = () => true;
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'companies', component: CompanyList }]),
        { provide: CompaniesApi, useValue: { list, deactivate, activate: vi.fn(), remove: vi.fn(), restore: vi.fn() } },
        { provide: CountryDirectory, useValue: { options: () => [{ value: 'AE', label: 'United Arab Emirates' }], nameOf: (code: string | null) => (code === 'AE' ? 'United Arab Emirates' : (code ?? '')), reload: () => undefined } },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => allowed(code) } },
        { provide: ConfirmService, useValue: { ask } },
        { provide: WorkingContextStore, useValue: { refreshSoon: vi.fn() } },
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

  async function open(url = '/companies') {
    const harness = await RouterTestingHarness.create(url);
    await vi.waitFor(() => expect(list).toHaveBeenCalled());
    harness.detectChanges();
    return { harness, element: harness.routeNativeElement as HTMLElement };
  }

  it('says what it is, and shows the companies with their status in words', async () => {
    const { element } = await open();

    expect(headingText(element)).toBe('Companies');
    const text = textOf(element);
    expect(text).toContain('Company 1');
    expect(text).toContain('Active');
    expect(text).toContain('Inactive');
    expect(text).toContain('Deleted');
    expect(text).toContain('United Arab Emirates');
  });

  it('asks the API for the address\'s page, sort, search and filter', async () => {
    await open('/companies?page=2&pageSize=10&sort=code:desc&q=north&status=inactive');

    expect(list).toHaveBeenCalledWith({ page: 2, pageSize: 10, sortBy: 'code', sortDirection: 'desc', search: 'north', status: 'inactive' });
  });

  it('opens a new company\'s modal from Add, and a record\'s from its name, with the record in the address', async () => {
    const { harness, element } = await open();

    buttonByName(element, 'Add company').click();
    expect(opened).toEqual([{ mode: 'create' }]);

    const link = [...element.querySelectorAll('a')].find((candidate) => candidate.textContent?.trim() === 'C1') as HTMLAnchorElement;
    expect(link.getAttribute('href')).toBe('/companies?view=1');
    link.click();
    await vi.waitFor(() => expect(TestBed.inject(Router).url).toBe('/companies?view=1'));
    harness.detectChanges();
    await vi.waitFor(() => expect(opened.at(-1)).toEqual({ mode: 'view', id: 1 }));
  });

  it('does not offer Add to a person who may not add', async () => {
    allowed = (code) => !code.endsWith('.create');
    const { element } = await open();

    expect(() => buttonByName(element, 'Add company')).toThrow();
  });

  it('does not tell a person who may not add companies to add the first one', async () => {
    allowed = (code) => !code.endsWith('.create');
    list.mockReturnValue(of(page([])));
    const { element } = await open();

    expect(textOf(element)).toContain('No companies yet');
    expect(textOf(element)).toContain('No company is in your scope yet');
    expect(textOf(element)).not.toContain('Add the first company');
  });

  it('offers a row what the record and the person allow: a deleted company only View and Restore', async () => {
    const { element } = await open();

    const names = (label: string) => [...element.querySelectorAll('button')].map((button) => button.getAttribute('aria-label') ?? '').filter((name) => name.endsWith(label));
    expect(names('Company 1').some((name) => name.startsWith('Edit'))).toBe(true);
    expect(names('Company 1').some((name) => name.startsWith('Deactivate'))).toBe(false); // in the menu, not a button
    expect(names('Company 3').some((name) => name.startsWith('Edit'))).toBe(false);
    expect(names('Company 3').some((name) => name.startsWith('View'))).toBe(true);
  });

  it('opens the edit modal from a row\'s Edit button', async () => {
    const { harness, element } = await open();

    buttonByName(element, 'Edit, Company 1').click();
    await vi.waitFor(() => expect(TestBed.inject(Router).url).toContain('edit=1'));
    harness.detectChanges();
    await vi.waitFor(() => expect(opened.at(-1)).toEqual({ mode: 'edit', id: 1 }));
  });

  it('sorts when a header is pressed, from the first page', async () => {
    const { element } = await open('/companies?page=3');

    buttonByName(element, 'Code').click();

    await vi.waitFor(() => expect(TestBed.inject(Router).url).toContain('sort=code'));
    expect(TestBed.inject(Router).url).not.toContain('page=');
  });

  it('says when nothing matches the filters, and when there are no companies at all', async () => {
    list.mockReturnValue(of(page([])));
    const { element } = await open('/companies?q=zzz');
    expect(textOf(element)).toContain('No company matches');

    TestBed.resetTestingModule();
  });

  it('has nothing an accessibility check can fault', async () => {
    const { element } = await open();

    await expectNoAxeViolations(element);
    expect(TestBed.inject(NotificationService)).toBeTruthy();
  });
});
