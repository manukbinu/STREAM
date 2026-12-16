import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { WorkingContextStore } from '@erp/core';
import { ConfirmService, PERMISSION_CHECKER, RecordModals, type RecordModalHandle, type RecordModalRequest } from '@erp/ui';
import { of } from 'rxjs';
import { beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { chooseFromExportMenu, exporterStub, hasExportMenu, menuEntries, openExportMenu } from '../../../../testing/export';
import { buttonByName, headingText, textOf } from '../../../../testing/dom';
import { pageOf } from '../../../../testing/financial';
import { UnitOfMeasureList } from './unit-of-measure-list';
import type { UnitOfMeasure } from './unit-of-measure-models';
import { UnitsOfMeasureApi } from './units-of-measure-api';

const unit = (id: number, overrides: Partial<UnitOfMeasure> = {}): UnitOfMeasure => ({
  id,
  code: `U${id}`,
  name: `Unit ${id}`,
  aliases: [],
  isActive: true,
  isDeleted: false,
  version: 1,
  ...overrides,
});

describe('UnitOfMeasureList', () => {
  const exporter = exporterStub();
  /** The rights of printing and exporting that the person has been denied. */
  const withheld = new Set<string>();
  const list = vi.fn<UnitsOfMeasureApi['list']>();
  const deactivate = vi.fn<UnitsOfMeasureApi['deactivate']>();
  const companyId = signal<number | null>(1);
  const branchId = signal<number | null>(5);
  const allowed = signal(true);
  const opened: RecordModalRequest[] = [];

  beforeEach(() => {
    exporter.download.mockClear();
    exporter.openInNewTab.mockClear();
    withheld.clear();
    opened.length = 0;
    companyId.set(1);
    branchId.set(5);
    allowed.set(true);
    list.mockReset().mockReturnValue(of(pageOf([unit(1, { code: 'KG', name: 'Kilogram', aliases: ['Kilo', 'Kgs'] }), unit(2, { isActive: false })])));
    deactivate.mockReset().mockReturnValue(of({} as UnitOfMeasure));
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'units-of-measure', component: UnitOfMeasureList }]),
        exporter.provider,
        { provide: UnitsOfMeasureApi, useValue: { address: () => '/api/v1/procurement/units-of-measure', list, deactivate, activate: vi.fn(), remove: vi.fn(), restore: vi.fn() } },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => allowed() && !withheld.has(code) } },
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

  async function open(url = '/units-of-measure') {
    const harness = await RouterTestingHarness.create(url);
    harness.detectChanges();
    return { harness, element: harness.routeNativeElement as HTMLElement };
  }

  async function loaded() {
    const page = await open();
    await vi.waitFor(() => expect(textOf(page.element)).toContain('Kilogram'));
    return page;
  }

  it('lists each unit with its code, name, other names and status', async () => {
    const { element } = await loaded();

    expect(headingText(element)).toBe('Units of measure');
    for (const text of ['KG', 'Kilogram', 'Kilo, Kgs', 'Active', 'Inactive']) {
      expect(textOf(element)).toContain(text);
    }
    expect([...element.querySelectorAll('th')].map((heading) => heading.textContent?.trim())).toEqual(expect.arrayContaining(['Code', 'Name', 'Other names', 'Status']));
  });

  it('asks for the first page, the unit made last first, of every unit that is not deleted', async () => {
    await loaded();

    expect(list.mock.calls[0][0]).toEqual({ page: 1, pageSize: 25, sortBy: 'createdAt', sortDirection: 'desc', status: 'all' });
  });

  it('opens the window to add one, with no branch chosen: units belong to the company', async () => {
    branchId.set(null);
    const { element } = await loaded();

    const add = buttonByName(element, 'Add unit of measure');
    expect(add.disabled || add.getAttribute('aria-disabled') === 'true').toBe(false);
    add.click();

    await vi.waitFor(() => expect(opened).toEqual([{ mode: 'create' }]));
  });

  it('opens a unit over the list from the address', async () => {
    await open('/units-of-measure?view=3');

    await vi.waitFor(() => expect(opened.at(-1)).toEqual({ mode: 'view', id: 3 }));
  });

  it('switches a unit off after asking, with no reason to give', async () => {
    const { element } = await loaded();

    buttonByName(element, 'More actions, Kilogram').click();
    const entry = () => [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="menuitem"]')].find((item) => textOf(item).startsWith('Deactivate'));
    await vi.waitFor(() => expect(entry()).toBeTruthy());
    entry()?.click();

    await vi.waitFor(() => expect(deactivate).toHaveBeenCalledWith(1));
  });

  it('does not offer to add one to somebody who may not', async () => {
    allowed.set(false);
    const { element } = await loaded();

    expect(() => buttonByName(element, 'Add unit of measure')).toThrow();
    expect(() => buttonByName(element, 'More actions, Kilogram')).toThrow();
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
    const MENU = 'Print or export units of measure';
    const PRINT = 'procurement.basic.units-of-measure.unit-of-measure.print';
    const EXPORT = 'procurement.basic.units-of-measure.unit-of-measure.export';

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
      const { element } = await show('/units-of-measure?q=pcs&status=inactive&sort=code:desc&page=4');

      await chooseFromExportMenu(element, MENU, 'Print');

      await vi.waitFor(() => expect(exporter.openInNewTab).toHaveBeenCalledTimes(1));
      expect(exporter.openInNewTab).toHaveBeenCalledWith('/api/v1/procurement/units-of-measure/print', 'Units of measure.pdf', { sortBy: 'code', sortDirection: 'desc', search: 'pcs', status: 'inactive' });
      expect(exporter.download).not.toHaveBeenCalled();
    });

    it('downloads what the list shows as a PDF or as an Excel file, under the address of the list', async () => {
      const { element } = await show('/units-of-measure?q=pcs&status=inactive&sort=code:desc&page=4');

      await chooseFromExportMenu(element, MENU, 'Download PDF');
      await vi.waitFor(() => expect(exporter.download).toHaveBeenCalledTimes(1));
      expect(exporter.download).toHaveBeenLastCalledWith('/api/v1/procurement/units-of-measure/export', 'Units of measure.pdf', { ...{ sortBy: 'code', sortDirection: 'desc', search: 'pcs', status: 'inactive' }, format: 'pdf' });

      await vi.waitFor(() => expect(document.querySelector('.cdk-overlay-container [role="menu"]')).toBeNull());
      await chooseFromExportMenu(element, MENU, 'Download Excel');
      await vi.waitFor(() => expect(exporter.download).toHaveBeenCalledTimes(2));
      expect(exporter.download).toHaveBeenLastCalledWith('/api/v1/procurement/units-of-measure/export', 'Units of measure.xlsx', { ...{ sortBy: 'code', sortDirection: 'desc', search: 'pcs', status: 'inactive' }, format: 'xlsx' });
    });

    it('asks for what the list shows when the person chooses, and not for what it showed when the page was drawn', async () => {
      const { harness, element } = await show('/units-of-measure?q=pcs&status=inactive&sort=code:desc&page=4');
      await harness.navigateByUrl('/units-of-measure?q=kg&status=active&sort=name:asc');
      harness.detectChanges();
      await vi.waitFor(() => expect(list.mock.calls.length).toBeGreaterThan(1));

      await chooseFromExportMenu(element, MENU, 'Print');

      await vi.waitFor(() => expect(exporter.openInNewTab).toHaveBeenCalledTimes(1));
      expect(exporter.openInNewTab).toHaveBeenCalledWith('/api/v1/procurement/units-of-measure/print', 'Units of measure.pdf', { sortBy: 'name', sortDirection: 'asc', search: 'kg', status: 'active' });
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
