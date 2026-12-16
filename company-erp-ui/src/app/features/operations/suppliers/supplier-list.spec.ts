import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { CountryDirectory, WorkingContextStore } from '@erp/core';
import { ConfirmService, ModalService, PERMISSION_CHECKER, RecordModals, type RecordModalHandle, type RecordModalRequest } from '@erp/ui';
import { of } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, headingText, textOf } from '../../../../testing/dom';
import { chooseFromExportMenu, exporterStub, hasExportMenu, menuEntries, openExportMenu } from '../../../../testing/export';
import { chooseFile } from '../../../../testing/images';
import { pageOf } from '../../../../testing/financial';
import { SupplierList } from './supplier-list';
import type { SupplierDetail, SupplierImportResult, SupplierSummary } from './supplier-models';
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
  const checkImport = vi.fn<SuppliersApi['checkImport']>();
  const doImport = vi.fn<SuppliersApi['import']>();
  const leftOut = vi.fn<SuppliersApi['leftOut']>();
  const exporter = exporterStub();
  /** The permissions the person has been denied. */
  const withheld = new Set<string>();
  const companyId = signal<number | null>(1);
  const branchId = signal<number | null>(5);
  const opened: RecordModalRequest[] = [];

  beforeEach(() => {
    opened.length = 0;
    withheld.clear();
    companyId.set(1);
    branchId.set(5);
    checkImport.mockReset();
    doImport.mockReset();
    leftOut.mockReset().mockReturnValue(of([]));
    exporter.download.mockClear();
    exporter.openInNewTab.mockClear();
    list.mockReset().mockReturnValue(of(pageOf([supplier(1), supplier(2, { isActive: false })])));
    deactivateFor.mockReset().mockReturnValue(of({} as SupplierDetail));
    askReason.mockReset().mockResolvedValue('No longer trading.');
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'suppliers', component: SupplierList }]),
        exporter.provider,
        { provide: SuppliersApi, useValue: { address: () => '/api/v1/operations/suppliers', list, deactivateFor, checkImport, import: doImport, leftOut, activate: vi.fn(), deactivate: vi.fn(), remove: vi.fn(), restore: vi.fn() } },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => !withheld.has(code) } },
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

  afterEach(async () => {
    TestBed.inject(ModalService).closeAll();
    await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).toBeNull());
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

  describe('importing the approved vendor list', () => {
    const result = (overrides: Partial<SupplierImportResult> = {}): SupplierImportResult => ({
      committed: false,
      rowsRead: 12,
      rowsLeftOut: 0,
      rowsRefused: 0,
      suppliers: { added: 3, existing: 0 },
      manufacturers: { added: 2, existing: 0 },
      items: { added: 1, existing: 4 },
      itemSuppliers: { added: 5, existing: 0 },
      supplierManufacturers: { added: 4, existing: 0 },
      approvals: { added: 6, existing: 0 },
      itemManufacturers: { added: 7, existing: 0 },
      supplierGroups: { added: 2, existing: 0 },
      remarks: [],
      remarksTotal: 0,
      ...overrides,
    });
    const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
    const workbook = () => new File(['xlsx'], 'Approved vendor list.xlsx');

    it('has an Import button next to Add, for a person who may add suppliers', async () => {
      const { element } = await loaded();

      // Add says "Add" and is named "Add supplier"; Import is both.
      const buttons = [...element.querySelectorAll('button')].map((button) => textOf(button));
      expect(buttons.indexOf('Import')).toBeGreaterThanOrEqual(0);
      expect(buttons.indexOf('Import')).toBeLessThan(buttons.indexOf('Add'));
    });

    it('has none for a person who may not add suppliers: the server would refuse them', async () => {
      withheld.add('operations.basic.suppliers.supplier.create');
      const { element } = await loaded();

      expect(() => buttonByName(element, 'Import')).toThrow();
    });

    it('waits for a branch, as Add does, because the suppliers it adds belong to the branch that is selected', async () => {
      const { harness, element } = await loaded();
      expect(isOff(buttonByName(element, 'Import'))).toBe(false);

      branchId.set(null);
      harness.detectChanges();

      expect(isOff(buttonByName(element, 'Import'))).toBe(true);
      expect(isOff(buttonByName(element, 'Add supplier'))).toBe(true);
    });

    it('opens the window that reads the Excel list, over the list', async () => {
      const { element } = await loaded();

      buttonByName(element, 'Import').click();

      await vi.waitFor(() => expect(dialog()?.querySelector('form')).toBeTruthy());
      expect(textOf(dialog())).toContain('Import approved vendor list');
      expect(textOf(dialog())).toContain('Vendors to leave out');
      expect(leftOut).toHaveBeenCalledOnce();
    });

    it('reads the list again when the window closes with an import, so that the suppliers that were added are there', async () => {
      checkImport.mockReturnValue(of(result()));
      doImport.mockReturnValue(of(result({ committed: true })));
      const { element } = await loaded();
      expect(list).toHaveBeenCalledTimes(1);

      buttonByName(element, 'Import').click();
      await vi.waitFor(() => expect(dialog()?.querySelector('form')).toBeTruthy());
      chooseFile(dialog(), workbook());
      await vi.waitFor(() => expect(textOf(dialog())).toContain('Ready to import'));
      buttonByName(dialog(), 'Import').click();

      await vi.waitFor(() => expect(doImport).toHaveBeenCalledOnce());
      await vi.waitFor(() => expect(list).toHaveBeenCalledTimes(2));
    });

    it('leaves the list as it is when the window is dismissed', async () => {
      const { element } = await loaded();

      buttonByName(element, 'Import').click();
      await vi.waitFor(() => expect(dialog()?.querySelector('form')).toBeTruthy());
      buttonByName(dialog(), 'Cancel').click();

      await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).toBeNull());
      expect(list).toHaveBeenCalledTimes(1);
      expect(doImport).not.toHaveBeenCalled();
    });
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

  describe('print and export', () => {
    const MENU = 'Print or export suppliers';

    it('offers Print and the two downloads', async () => {
      const { element } = await loaded();

      expect(hasExportMenu(element, MENU)).toBe(true);
      await openExportMenu(element, MENU);
      expect(menuEntries()).toEqual(['Print', 'Download PDF', 'Download Excel']);
    });

    it('downloads what the list shows, with its sort and without its paging', async () => {
      const { element } = await loaded();

      await chooseFromExportMenu(element, MENU, 'Download Excel');
      await vi.waitFor(() => expect(exporter.download).toHaveBeenCalledTimes(1));
      expect(exporter.download).toHaveBeenCalledWith('/api/v1/operations/suppliers/export', 'Suppliers.xlsx', expect.objectContaining({ format: 'xlsx', sortBy: 'createdAt', sortDirection: 'desc' }));
    });

    it('is not there for a person who may neither print nor export', async () => {
      withheld.add('operations.basic.suppliers.supplier.print');
      withheld.add('operations.basic.suppliers.supplier.export');

      const { element } = await loaded();

      expect(hasExportMenu(element, MENU)).toBe(false);
    });
  });
});
