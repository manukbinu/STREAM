import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { WorkingContextStore } from '@erp/core';
import { ConfirmService, PERMISSION_CHECKER, RecordModals, type RecordModalHandle, type RecordModalRequest } from '@erp/ui';
import { of } from 'rxjs';
import { beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { exporterStub, hasExportMenu } from '../../../../testing/export';
import { buttonByName, headingText, textOf } from '../../../../testing/dom';
import { pageOf } from '../../../../testing/financial';
import { ProductCertificateList } from './product-certificate-list';
import type { ProductCertificate } from './product-certificate-models';
import { ProductCertificatesApi } from './product-certificates-api';

const certificate = (id: number, overrides: Partial<ProductCertificate> = {}): ProductCertificate => ({
  id,
  code: `C${id}`,
  name: `Certificate ${id}`,
  description: null,
  remarks: null,
  mainGroups: [],
  subGroups: [],
  isActive: true,
  isDeleted: false,
  version: 1,
  ...overrides,
});

describe('ProductCertificateList', () => {
  const exporter = exporterStub();
  const list = vi.fn<ProductCertificatesApi['list']>();
  const companyId = signal<number | null>(1);
  const allowed = signal(true);
  const opened: RecordModalRequest[] = [];

  beforeEach(() => {
    opened.length = 0;
    companyId.set(1);
    allowed.set(true);
    list.mockReset().mockReturnValue(
      of(
        pageOf([
          certificate(1, { code: 'CE', name: 'CE marking' }),
          certificate(2, {
            code: 'ISO',
            name: 'ISO 9001',
            mainGroups: [{ id: 12, number: '12', description: 'Transformers' }],
            subGroups: [{ id: 3010, number: '3010', description: 'Relief valves' }],
            isActive: false,
          }),
        ]),
      ),
    );
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'product-certificates', component: ProductCertificateList }]),
        exporter.provider,
        { provide: ProductCertificatesApi, useValue: { address: () => '/api/v1/procurement/product-certificates', list, deactivate: vi.fn(), activate: vi.fn(), remove: vi.fn(), restore: vi.fn() } },
        { provide: PERMISSION_CHECKER, useValue: { can: () => allowed() } },
        { provide: ConfirmService, useValue: { ask: () => Promise.resolve(true) } },
        {
          provide: WorkingContextStore,
          useValue: { selection: () => ({ companyId: companyId(), branchId: 5, yearId: null, periodId: null }), key: () => `${companyId() ?? ''}/5`, requestSelection: vi.fn() },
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

  async function open(url = '/product-certificates') {
    const harness = await RouterTestingHarness.create(url);
    harness.detectChanges();
    return harness.routeNativeElement as HTMLElement;
  }

  async function loaded() {
    const element = await open();
    await vi.waitFor(() => expect(textOf(element)).toContain('CE marking'));
    return element;
  }

  it('lists each certificate with its code, name, groups and status, and says which is for every product', async () => {
    const element = await loaded();

    expect(headingText(element)).toBe('Product certificates');
    for (const text of ['CE', 'CE marking', 'Every product', 'ISO 9001', '12 — Transformers', '3010 — Relief valves', 'Active', 'Inactive']) {
      expect(textOf(element)).toContain(text);
    }
  });

  it('names only the first two groups of a certificate that is for many, and counts the rest, so that a row stays short', async () => {
    const many = Array.from({ length: 157 }, (_, index) => ({ id: index, number: String(4000 + index), description: `Group ${index}` }));
    list.mockReturnValue(of(pageOf([certificate(3, { code: 'ALL', name: 'Conformity', mainGroups: many.slice(0, 3), subGroups: many })])));
    const element = await open();
    await vi.waitFor(() => expect(textOf(element)).toContain('Conformity'));

    const cells = [...element.querySelectorAll('tbody tr ul.groups')].map((cell) => [...cell.querySelectorAll('li')].map((line) => textOf(line)));
    expect(cells).toEqual([
      // Three are all named: "+1 more" would only hide the one name.
      ['4000 — Group 0', '4001 — Group 1', '4002 — Group 2'],
      ['4000 — Group 0', '4001 — Group 1', '+155 more'],
    ]);
  });

  it('asks for the first page, the certificate made last first', async () => {
    await loaded();

    expect(list.mock.calls[0][0]).toEqual({ page: 1, pageSize: 25, sortBy: 'createdAt', sortDirection: 'desc', status: 'all' });
  });

  it('opens the window to add one, and offers to print or export', async () => {
    const element = await loaded();

    expect(hasExportMenu(element, 'Print or export product certificates')).toBe(true);
    buttonByName(element, 'Add product certificate').click();

    await vi.waitFor(() => expect(opened).toEqual([{ mode: 'create' }]));
  });

  it('opens a certificate over the list from the address', async () => {
    await open('/product-certificates?view=3');

    await vi.waitFor(() => expect(opened.at(-1)).toEqual({ mode: 'view', id: 3 }));
  });

  it('does not offer to add one to somebody who may not', async () => {
    allowed.set(false);
    const element = await loaded();

    expect(() => buttonByName(element, 'Add product certificate')).toThrow();
    expect(() => buttonByName(element, 'More actions, CE marking')).toThrow();
  });

  it('asks nothing and offers to choose a company when there is none', async () => {
    companyId.set(null);
    const element = await open();

    expect(textOf(element)).toContain('Choose a company first');
    expect(list).not.toHaveBeenCalled();
  });

  it('has no accessibility violations', async () => {
    await expectNoAxeViolations(await loaded());
  });
});
