import { HttpErrorResponse } from '@angular/common/http';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { CountryDirectory, WorkingContextStore } from '@erp/core';
import { ConfirmService, ModalService, NotificationService, PERMISSION_CHECKER, RecordModals, type RecordModalHandle, type RecordModalRequest } from '@erp/ui';
import { of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, headingText, textOf } from '../../../../testing/dom';
import { chooseFromExportMenu, exporterStub, hasExportMenu, menuEntries, openExportMenu } from '../../../../testing/export';
import { chooseFile } from '../../../../testing/images';
import { chooseOption, pageOf } from '../../../../testing/financial';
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
  supplierCategoryId: 4,
  supplierCategory: 'Stockist',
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
  const remove = vi.fn<SuppliersApi['remove']>();
  const supplierCategories = vi.fn<SuppliersApi['supplierCategories']>();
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
    remove.mockReset().mockReturnValue(of(undefined));
    supplierCategories.mockReset().mockReturnValue(
      of([
        { id: 4, code: 'STOCKIST', name: 'Stockist', isManufacturer: false },
        { id: 9, code: 'MANUFACTURER', name: 'Manufacturer', isManufacturer: true },
      ]),
    );
    exporter.download.mockClear();
    exporter.openInNewTab.mockClear();
    list.mockReset().mockReturnValue(of(pageOf([supplier(1), supplier(2, { isActive: false })])));
    deactivateFor.mockReset().mockReturnValue(of({} as SupplierDetail));
    askReason.mockReset().mockResolvedValue('No longer trading.');
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'suppliers', component: SupplierList }]),
        exporter.provider,
        {
          provide: SuppliersApi,
          useValue: { address: () => '/api/v1/operations/suppliers', list, deactivateFor, checkImport, import: doImport, leftOut, supplierCategories, activate: vi.fn(), deactivate: vi.fn(), remove, restore: vi.fn() },
        },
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

  async function open(url = '/suppliers') {
    const harness = await RouterTestingHarness.create(url);
    harness.detectChanges();
    const element = harness.routeNativeElement as HTMLElement;
    return { harness, element };
  }

  async function loaded(url = '/suppliers') {
    const page = await open(url);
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

  describe('the category', () => {
    const headings = (element: HTMLElement) => [...element.querySelectorAll('thead th')].map((heading) => textOf(heading));
    const cellsOf = (element: HTMLElement, row: number) => [...element.querySelectorAll('tbody tr')[row].querySelectorAll('th, td')].map((cell) => textOf(cell));

    it('is a column of the list, after the name, and says the name of the category alone', async () => {
      list.mockReturnValue(of(pageOf([supplier(1), supplier(2, { supplierCategoryId: 9, supplierCategory: 'Manufacturer' }), supplier(3, { supplierCategoryId: null, supplierCategory: null })])));
      const { element } = await loaded();

      expect(headings(element).slice(0, 3)).toEqual(['Supplier ID', 'Name', 'Category']);
      expect(cellsOf(element, 0).slice(0, 3)).toEqual(['SED-S001', 'Supplier 1', 'Stockist']);
      expect(cellsOf(element, 1).slice(0, 3)).toEqual(['SED-S002', 'Supplier 2', 'Manufacturer']);
      // A supplier of no category says nothing in that column.
      expect(cellsOf(element, 2).slice(0, 3)).toEqual(['SED-S003', 'Supplier 3', '']);
    });

    it('cannot be sorted by: the server does not sort by it', async () => {
      const { element } = await loaded();

      const sortable = [...element.querySelectorAll('th')].filter((heading) => heading.hasAttribute('aria-sort') || heading.querySelector('button')).map((heading) => textOf(heading));
      expect(sortable).not.toContain('Category');
    });

    it('is a filter, which offers every category and then the active ones of the company by name', async () => {
      const { element } = await loaded();

      expect(supplierCategories).toHaveBeenCalledOnce();
      const trigger = [...element.querySelectorAll<HTMLButtonElement>('button[role="combobox"]')].find((candidate) => textOf(candidate.closest('erp-select') as HTMLElement).startsWith('Category'));
      expect(trigger).toBeDefined();
      expect(textOf(trigger as HTMLElement)).toContain('All categories');
      (trigger as HTMLElement).click();
      await vi.waitFor(() => expect(document.querySelectorAll('.cdk-overlay-container [role="option"]').length).toBe(3));
      expect([...document.querySelectorAll('.cdk-overlay-container [role="option"]')].map((option) => textOf(option))).toEqual(['All categories', 'Stockist', 'Manufacturer']);
    });

    it('asks the server for the suppliers of the category that is chosen, and keeps the choice in the address', async () => {
      const { harness, element } = await loaded();
      expect(list.mock.calls[0][0]).not.toHaveProperty('supplierCategoryId');

      await chooseOption(element, 'Category', 'Manufacturer');

      await vi.waitFor(() => expect(list.mock.calls.at(-1)?.[0]).toMatchObject({ supplierCategoryId: '9', page: 1 }));
      expect(TestBed.inject(Router).url).toContain('supplierCategoryId=9');
      harness.detectChanges();
      expect(textOf([...element.querySelectorAll('erp-select')].find((select) => textOf(select).startsWith('Category')) as HTMLElement)).toContain('Manufacturer');
    });

    it('is asked of the server as the address says, so that a shared link shows the manufacturers', async () => {
      const { element } = await loaded('/suppliers?supplierCategoryId=9');

      expect(list.mock.calls[0][0]).toMatchObject({ supplierCategoryId: '9' });
      await vi.waitFor(() => expect(textOf([...element.querySelectorAll('erp-select')].find((select) => textOf(select).startsWith('Category')) as HTMLElement)).toContain('Manufacturer'));
    });

    it('counts as a filter that narrows the list, and Clear puts it back to every category', async () => {
      const { harness, element } = await loaded('/suppliers?supplierCategoryId=9&status=active');

      expect(textOf(element)).toContain('2 filters active');
      buttonByName(element, 'Clear filters').click();

      await vi.waitFor(() => expect(list.mock.calls.at(-1)?.[0]).not.toHaveProperty('supplierCategoryId'));
      expect(TestBed.inject(Router).url).not.toContain('supplierCategoryId');
      harness.detectChanges();
    });

    it('ignores an address that names a category that is not a number', async () => {
      await loaded('/suppliers?supplierCategoryId=banana');

      expect(list.mock.calls[0][0]).not.toHaveProperty('supplierCategoryId');
    });

    it('asks the server which categories there are only once a company is chosen', async () => {
      companyId.set(null);
      await open();

      expect(supplierCategories).not.toHaveBeenCalled();
    });

    it('offers nothing but "All categories" when the server cannot say which categories there are, and the list is still there', async () => {
      supplierCategories.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 500, error: { code: 'server.error', detail: 'Failed.' } })));
      const { element } = await loaded();

      const trigger = [...element.querySelectorAll<HTMLButtonElement>('button[role="combobox"]')].find((candidate) => textOf(candidate.closest('erp-select') as HTMLElement).startsWith('Category')) as HTMLElement;
      trigger.click();
      await vi.waitFor(() => expect(document.querySelectorAll('.cdk-overlay-container [role="option"]').length).toBe(1));
      expect(textOf(document.querySelector('.cdk-overlay-container [role="option"]') as Element)).toBe('All categories');
    });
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

  it('says in the server\'s own words why a supplier that is named as a manufacturer cannot be deleted, and leaves the list as it is', async () => {
    const refusal = 'This supplier is named as a manufacturer, so it cannot be deleted. Make it inactive instead.';
    remove.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 409, error: { code: 'supplier.used_as_manufacturer', detail: refusal } })));
    const { element } = await loaded();

    buttonByName(element, 'More actions, Supplier 1').click();
    const entry = () => [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="menuitem"]')].find((item) => textOf(item).startsWith('Delete'));
    await vi.waitFor(() => expect(entry()).toBeTruthy());
    entry()?.click();

    await vi.waitFor(() => expect(remove).toHaveBeenCalledWith(1));
    await vi.waitFor(() => expect(TestBed.inject(NotificationService).toasts().map((toast) => toast.message)).toEqual([refusal]));
    expect(list).toHaveBeenCalledTimes(1);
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

    it('prints and downloads what the list shows, the category it is narrowed to with it, and without its paging', async () => {
      const { element } = await loaded('/suppliers?supplierCategoryId=9&status=active&q=valve&page=2&pageSize=50');

      await chooseFromExportMenu(element, MENU, 'Print');
      await vi.waitFor(() => expect(exporter.openInNewTab).toHaveBeenCalledTimes(1));
      expect(exporter.openInNewTab).toHaveBeenCalledWith('/api/v1/operations/suppliers/print', 'Suppliers.pdf', expect.objectContaining({ supplierCategoryId: '9', status: 'active', search: 'valve' }));
      expect(exporter.openInNewTab.mock.calls[0][2]).not.toHaveProperty('page');

      await vi.waitFor(() => expect(document.querySelector('.cdk-overlay-container [role="menu"]')).toBeNull());
      await chooseFromExportMenu(element, MENU, 'Download Excel');
      await vi.waitFor(() => expect(exporter.download).toHaveBeenCalledTimes(1));
      expect(exporter.download).toHaveBeenCalledWith('/api/v1/operations/suppliers/export', 'Suppliers.xlsx', expect.objectContaining({ format: 'xlsx', supplierCategoryId: '9', status: 'active', search: 'valve' }));
    });

    it('is not there for a person who may neither print nor export', async () => {
      withheld.add('operations.basic.suppliers.supplier.print');
      withheld.add('operations.basic.suppliers.supplier.export');

      const { element } = await loaded();

      expect(hasExportMenu(element, MENU)).toBe(false);
    });
  });
});
