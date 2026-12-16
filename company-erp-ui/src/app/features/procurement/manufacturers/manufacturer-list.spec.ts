import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { CountryDirectory, EmirateDirectory, WorkingContextStore } from '@erp/core';
import { ConfirmService, PERMISSION_CHECKER, RecordModals, type RecordModalHandle, type RecordModalRequest } from '@erp/ui';
import { of } from 'rxjs';
import { beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { chooseFromExportMenu, exporterStub, hasExportMenu, menuEntries, openExportMenu } from '../../../../testing/export';
import { buttonByName, headingText, textOf } from '../../../../testing/dom';
import { pageOf } from '../../../../testing/financial';
import { ManufacturerList } from './manufacturer-list';
import type { Manufacturer } from './manufacturer-models';
import { ManufacturersApi } from './manufacturers-api';

const manufacturer = (id: number, overrides: Partial<Manufacturer> = {}): Manufacturer => ({
  id,
  code: null,
  name: `Manufacturer ${id}`,
  countryCode: null,
  emirateCode: null,
  aliases: [],
  isActive: true,
  isDeleted: false,
  version: 1,
  ...overrides,
});

describe('ManufacturerList', () => {
  const exporter = exporterStub();
  /** The rights of printing and exporting that the person has been denied. */
  const withheld = new Set<string>();
  const list = vi.fn<ManufacturersApi['list']>();
  const companyId = signal<number | null>(1);
  const branchId = signal<number | null>(5);
  const opened: RecordModalRequest[] = [];

  beforeEach(() => {
    exporter.download.mockClear();
    exporter.openInNewTab.mockClear();
    withheld.clear();
    opened.length = 0;
    companyId.set(1);
    branchId.set(5);
    list.mockReset().mockReturnValue(of(pageOf([manufacturer(1, { code: '29010420', name: 'Acme Fasteners', countryCode: 'DE', aliases: ['Acme', 'ACME GmbH'] }), manufacturer(2, { isActive: false }), manufacturer(3, { name: 'Gulf Valves', countryCode: 'AE', emirateCode: 'DXB' })])));
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'manufacturers', component: ManufacturerList }]),
        exporter.provider,
        { provide: ManufacturersApi, useValue: { address: () => '/api/v1/procurement/manufacturers', list, activate: vi.fn(), deactivate: vi.fn(), remove: vi.fn(), restore: vi.fn() } },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => !withheld.has(code) } },
        { provide: ConfirmService, useValue: { ask: () => Promise.resolve(true) } },
        { provide: CountryDirectory, useValue: { options: () => [], nameOf: (code: string | null) => (code === 'DE' ? 'Germany' : (code ?? '')), reload: () => undefined } },
        { provide: EmirateDirectory, useValue: { options: () => [], nameOf: (code: string | null) => (code === 'DXB' ? 'Dubai' : (code ?? '')) } },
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

  async function open(url = '/manufacturers') {
    const harness = await RouterTestingHarness.create(url);
    harness.detectChanges();
    return { harness, element: harness.routeNativeElement as HTMLElement };
  }

  async function loaded() {
    const page = await open();
    await vi.waitFor(() => expect(textOf(page.element)).toContain('Acme Fasteners'));
    return page;
  }

  it('lists each manufacturer with its ID, name, the name of its country, its emirate, other names and status', async () => {
    const { element } = await loaded();

    expect(headingText(element)).toBe('Manufacturers');
    for (const text of ['29010420', 'Acme Fasteners', 'Germany', 'Gulf Valves', 'Dubai', 'Acme, ACME GmbH', 'Active', 'Inactive']) {
      expect(textOf(element)).toContain(text);
    }
    expect([...element.querySelectorAll('th')].map((heading) => heading.textContent?.trim())).toEqual(expect.arrayContaining(['Manufacturer ID', 'Name', 'Country', 'Emirate', 'Other names', 'Status']));
  });

  it('puts the ID first, before the name, and leaves it empty for a manufacturer that has none', async () => {
    const { element } = await loaded();

    expect([...element.querySelectorAll('thead th')].slice(0, 2).map((heading) => textOf(heading))).toEqual(['Manufacturer ID', 'Name']);
    const rows = [...element.querySelectorAll('tbody tr')].map((row) => [...row.querySelectorAll('th, td')].slice(0, 2).map((cell) => textOf(cell)));
    expect(rows).toEqual([['29010420', 'Acme Fasteners'], ['', 'Manufacturer 2'], ['', 'Gulf Valves']]);
  });

  it('searches by ID, name or other name', async () => {
    const { element } = await loaded();

    expect(element.querySelector<HTMLInputElement>('input[type="search"]')?.placeholder).toBe('ID, name or other name');
  });

  it('sorts by ID when it is asked to, asking the server for the key `code`', async () => {
    await open('/manufacturers?sort=code:desc');

    await vi.waitFor(() => expect(list).toHaveBeenCalled());
    expect(list.mock.calls[0][0]).toMatchObject({ sortBy: 'code', sortDirection: 'desc' });
  });

  it('names a row to a screen reader by its ID and name, so that two that go by one name are told apart', async () => {
    const { element } = await loaded();

    expect(element.querySelector('button[aria-label="Edit, 29010420 · Acme Fasteners"]')).not.toBeNull();
    expect(element.querySelector('button[aria-label="Edit, Gulf Valves"]')).not.toBeNull();
  });

  it('asks for the first page, the manufacturer made last first, of every manufacturer that is not deleted', async () => {
    await loaded();

    expect(list.mock.calls[0][0]).toEqual({ page: 1, pageSize: 25, sortBy: 'createdAt', sortDirection: 'desc', status: 'all' });
  });

  it('opens the window to add one, with no branch chosen: manufacturers belong to the company', async () => {
    branchId.set(null);
    const { element } = await loaded();

    buttonByName(element, 'Add manufacturer').click();

    await vi.waitFor(() => expect(opened).toEqual([{ mode: 'create' }]));
  });

  it('opens a manufacturer over the list from the address', async () => {
    await open('/manufacturers?view=4');

    await vi.waitFor(() => expect(opened.at(-1)).toEqual({ mode: 'view', id: 4 }));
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

  describe('printing and exporting', () => {
    const MENU = 'Print or export manufacturers';
    const PRINT = 'procurement.basic.manufacturers.manufacturer.print';
    const EXPORT = 'procurement.basic.manufacturers.manufacturer.export';

    /** Opens the list at an address, and waits until it has drawn its menu (or, for a person who may not print or export, its rows). */
    const show = async (url?: string) => {
      const page = await open(url);
      await vi.waitFor(() => expect(list).toHaveBeenCalled());
      await vi.waitFor(() => expect(page.element.querySelector('erp-data-table')).not.toBeNull());
      return page;
    };

    it('offers Print and the two downloads to a person who may do all three', async () => {
      const { element } = await show();

      expect(hasExportMenu(element, MENU)).toBe(true);
      await openExportMenu(element, MENU);
      expect(menuEntries()).toEqual(['Print', 'Download PDF', 'Download Excel']);
    });

    it('prints what the list shows, with its search, filters and sort and without its paging, in a tab of its own', async () => {
      const { element } = await show('/manufacturers?q=acme&status=active&sort=countryCode:asc&page=2');

      await chooseFromExportMenu(element, MENU, 'Print');

      await vi.waitFor(() => expect(exporter.openInNewTab).toHaveBeenCalledTimes(1));
      expect(exporter.openInNewTab).toHaveBeenCalledWith('/api/v1/procurement/manufacturers/print', 'Manufacturers.pdf', { sortBy: 'countryCode', sortDirection: 'asc', search: 'acme', status: 'active' });
      expect(exporter.download).not.toHaveBeenCalled();
    });

    it('downloads what the list shows as a PDF or as an Excel file, under the address of the list', async () => {
      const { element } = await show('/manufacturers?q=acme&status=active&sort=countryCode:asc&page=2');

      await chooseFromExportMenu(element, MENU, 'Download PDF');
      await vi.waitFor(() => expect(exporter.download).toHaveBeenCalledTimes(1));
      expect(exporter.download).toHaveBeenLastCalledWith('/api/v1/procurement/manufacturers/export', 'Manufacturers.pdf', { ...{ sortBy: 'countryCode', sortDirection: 'asc', search: 'acme', status: 'active' }, format: 'pdf' });

      await vi.waitFor(() => expect(document.querySelector('.cdk-overlay-container [role="menu"]')).toBeNull());
      await chooseFromExportMenu(element, MENU, 'Download Excel');
      await vi.waitFor(() => expect(exporter.download).toHaveBeenCalledTimes(2));
      expect(exporter.download).toHaveBeenLastCalledWith('/api/v1/procurement/manufacturers/export', 'Manufacturers.xlsx', { ...{ sortBy: 'countryCode', sortDirection: 'asc', search: 'acme', status: 'active' }, format: 'xlsx' });
    });

    it('asks for what the list shows when the person chooses, and not for what it showed when the page was drawn', async () => {
      const { harness, element } = await show('/manufacturers?q=acme&status=active&sort=countryCode:asc&page=2');
      await harness.navigateByUrl('/manufacturers?q=bosch&status=inactive&sort=name:desc');
      harness.detectChanges();
      await vi.waitFor(() => expect(list.mock.calls.length).toBeGreaterThan(1));

      await chooseFromExportMenu(element, MENU, 'Print');

      await vi.waitFor(() => expect(exporter.openInNewTab).toHaveBeenCalledTimes(1));
      expect(exporter.openInNewTab).toHaveBeenCalledWith('/api/v1/procurement/manufacturers/print', 'Manufacturers.pdf', { sortBy: 'name', sortDirection: 'desc', search: 'bosch', status: 'inactive' });
    });

    it('offers only Print to a person who may print and not export', async () => {
      withheld.add(EXPORT);
      const { element } = await show();

      await openExportMenu(element, MENU);

      expect(menuEntries()).toEqual(['Print']);
    });

    it('offers only the downloads to a person who may export and not print', async () => {
      withheld.add(PRINT);
      const { element } = await show();

      await openExportMenu(element, MENU);

      expect(menuEntries()).toEqual(['Download PDF', 'Download Excel']);
    });

    it('is not there for a person who may neither print nor export', async () => {
      withheld.add(PRINT);
      withheld.add(EXPORT);

      const { element } = await show();

      expect(hasExportMenu(element, MENU)).toBe(false);
    });
  });

});
