import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { WorkingContextStore } from '@erp/core';
import { ConfirmService, ModalService, PERMISSION_CHECKER, RecordModals, type RecordModalHandle, type RecordModalRequest } from '@erp/ui';
import { Subject, of } from 'rxjs';
import { beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { chooseFromExportMenu, exporterStub, hasExportMenu, menuEntries, openExportMenu } from '../../../../testing/export';
import { buttonByName, headingText, textOf } from '../../../../testing/dom';
import { chooseOption, pageOf } from '../../../../testing/financial';
import { ProductGroupImportDialog } from './product-group-import-dialog';
import { ProductGroupList } from './product-group-list';
import type { GroupReference, ProductGroup, ProductGroupImportResult, ProductGroupOption } from './product-group-models';
import { ProductGroupsApi } from './product-groups-api';

const WORKSHOP: GroupReference = { id: 10, number: '10', description: 'Workshop supplies' };
const CUTTING: GroupReference = { id: 11, number: '1010', description: 'Cutting tools' };

const MAIN_GROUPS: readonly ProductGroupOption[] = [
  { id: 10, level: 'main', number: '10', description: 'Workshop supplies', mainGroup: null },
  { id: 20, level: 'main', number: '20', description: 'Site equipment', mainGroup: null },
];

const group = (id: number, overrides: Partial<ProductGroup> = {}): ProductGroup => ({
  id,
  level: 'product',
  number: String(id),
  description: `Group ${id}`,
  isActive: true,
  isDeleted: false,
  version: 1,
  parentId: 11,
  mainGroup: WORKSHOP,
  subGroup: CUTTING,
  ...overrides,
});

const IMPORTED: ProductGroupImportResult = {
  committed: true,
  rowsRead: 3,
  main: 1,
  sub: 1,
  product: 1,
  added: 3,
  changed: 0,
  unchanged: 0,
  refused: 0,
  notInFile: 0,
  remarks: [],
  remarksTotal: 0,
};

describe('ProductGroupList', () => {
  const exporter = exporterStub();
  /** The rights the person has been denied. */
  const withheld = new Set<string>();
  const list = vi.fn<ProductGroupsApi['list']>();
  const remove = vi.fn<ProductGroupsApi['remove']>();
  const options = vi.fn<ProductGroupsApi['options']>();
  const companyId = signal<number | null>(1);
  const branchId = signal<number | null>(5);
  const opened: RecordModalRequest[] = [];
  const windows: { readonly component: unknown; readonly config: unknown }[] = [];
  let closed: Subject<ProductGroupImportResult>;

  beforeEach(() => {
    exporter.download.mockClear();
    exporter.openInNewTab.mockClear();
    withheld.clear();
    opened.length = 0;
    windows.length = 0;
    closed = new Subject<ProductGroupImportResult>();
    companyId.set(1);
    branchId.set(5);
    list.mockReset().mockReturnValue(
      of(
        pageOf([
          group(10, { level: 'main', number: '10', description: 'Workshop supplies', parentId: null, mainGroup: null, subGroup: null }),
          group(11, { level: 'sub', number: '1010', description: 'Cutting tools', parentId: 10, subGroup: null }),
          group(31, { number: '101010', description: 'Hand saws' }),
          group(32, { number: '101020', description: 'Hand drills', isActive: false }),
          group(33, { number: '101030', description: 'Gone', isDeleted: true }),
        ]),
      ),
    );
    remove.mockReset().mockReturnValue(of(undefined));
    options.mockReset().mockReturnValue(of(MAIN_GROUPS));
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'product-groups', component: ProductGroupList }]),
        exporter.provider,
        { provide: ProductGroupsApi, useValue: { address: () => '/api/v1/procurement/product-groups', list, remove, options, activate: vi.fn(), deactivate: vi.fn(), restore: vi.fn() } },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => !withheld.has(code) } },
        { provide: ConfirmService, useValue: { ask: () => Promise.resolve(true) } },
        {
          provide: ModalService,
          useValue: {
            open: (component: unknown, config: unknown) => {
              windows.push({ component, config });
              return { closed };
            },
          },
        },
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

  async function open(url = '/product-groups') {
    const harness = await RouterTestingHarness.create(url);
    harness.detectChanges();
    return { harness, element: harness.routeNativeElement as HTMLElement };
  }

  async function loaded(url?: string) {
    const page = await open(url);
    await vi.waitFor(() => expect(textOf(page.element)).toContain('Hand saws'));
    return page;
  }

  /** The last time the list asked for rows: what the list shows is what was asked then. */
  const lastAsk = () => list.mock.calls.at(-1)?.[0];

  describe('the rows', () => {
    it('lists each group with its number, description and type, the groups above it, and its status, a deleted one as deleted', async () => {
      const { element } = await loaded();

      expect(headingText(element)).toBe('Product groups');
      for (const text of ['Workshop supplies', 'Cutting tools', 'Hand saws', 'Main group', 'Sub group', 'Product group', 'Active', 'Inactive', 'Deleted']) {
        expect(textOf(element)).toContain(text);
      }
      expect([...element.querySelectorAll('th')].map((heading) => heading.textContent?.trim())).toEqual(expect.arrayContaining(['Number', 'Description', 'Type', 'Main group', 'Sub group', 'Status']));
    });

    it('says the main group and the sub group of a product group by their numbers, and nothing for a main group', async () => {
      const { element } = await loaded();

      // The number is the row's heading cell; the table also holds a hidden skeleton of rows that shows while it loads.
      const rows = [...element.querySelectorAll('tbody:not([aria-hidden="true"]) tr')].map((row) => [...row.querySelectorAll('th, td')].map((cell) => textOf(cell)));
      const saws = rows.find((cells) => cells[0] === '101010') as string[];

      expect(saws).toContain('10');
      expect(saws).toContain('1010');
      // A main group sits under nothing: the only number in its row is its own.
      const main = rows.find((cells) => cells[0] === '10') as string[];
      expect(main.filter((cell) => /^\d+$/.test(cell))).toEqual(['10']);
    });

    it('asks for the first page by number, of every group that is not deleted, of every type', async () => {
      await loaded();

      expect(list.mock.calls[0][0]).toEqual({ page: 1, pageSize: 25, sortBy: 'number', sortDirection: 'asc', status: 'all', level: 'all' });
    });
  });

  describe('narrowing it', () => {
    it('shows the groups of one type, which is asked of the server and kept in the address', async () => {
      const { element } = await loaded();

      await chooseOption(element, 'Type', 'Sub groups');

      await vi.waitFor(() => expect(lastAsk()).toMatchObject({ level: 'sub', page: 1 }));
    });

    it('opens at a type from the address', async () => {
      await open('/product-groups?level=product');

      await vi.waitFor(() => expect(lastAsk()).toMatchObject({ level: 'product' }));
    });

    it('offers the main groups to narrow it to, by number, and asks for the group and everything under it', async () => {
      const { element } = await loaded();

      expect(options).toHaveBeenCalledWith('main');
      await chooseOption(element, 'Main group', '20 — Site equipment');

      await vi.waitFor(() => expect(lastAsk()).toMatchObject({ mainGroupId: '20' }));
    });

    it('does not ask for a main group until one is chosen', async () => {
      await loaded();

      expect(lastAsk()).not.toHaveProperty('mainGroupId');
    });

    it('counts the type and the main group among what narrows it, and clears them both', async () => {
      const { element } = await loaded('/product-groups?level=sub&mainGroupId=10');

      await vi.waitFor(() => expect(lastAsk()).toMatchObject({ level: 'sub', mainGroupId: '10' }));
      expect(textOf(element)).toContain('2 filters active');

      buttonByName(element, 'Clear filters').click();

      await vi.waitFor(() => expect(lastAsk()).toMatchObject({ level: 'all' }));
      expect(lastAsk()).not.toHaveProperty('mainGroupId');
    });
  });

  describe('adding, looking, changing and deleting', () => {
    it('opens the window to add one, with no branch chosen: product groups belong to the company', async () => {
      branchId.set(null);
      const { element } = await loaded();

      buttonByName(element, 'Add product group').click();

      await vi.waitFor(() => expect(opened).toEqual([{ mode: 'create' }]));
    });

    it('opens a group over the list from the address, and for editing', async () => {
      await open('/product-groups?edit=31');

      await vi.waitFor(() => expect(opened.at(-1)).toEqual({ mode: 'edit', id: 31 }));
    });

    it('offers a deleted group to be looked at and brought back, and nothing else', async () => {
      const { element } = await loaded();

      expect(() => buttonByName(element, 'Restore, 101030')).not.toThrow();
      expect(() => buttonByName(element, 'Edit, 101030')).toThrow();
      expect(() => buttonByName(element, 'More actions, 101030')).toThrow();
    });

    it('deletes a group after asking', async () => {
      const { element } = await loaded();

      buttonByName(element, 'More actions, 101010').click();
      const entry = () => [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="menuitem"]')].find((item) => textOf(item).startsWith('Delete'));
      await vi.waitFor(() => expect(entry()).toBeTruthy());
      entry()?.click();

      await vi.waitFor(() => expect(remove).toHaveBeenCalledWith(31));
    });

    it('offers neither Add nor Import to a person who may not create a group', async () => {
      withheld.add('procurement.basic.product-groups.product-group.create');
      const { element } = await loaded();

      expect(() => buttonByName(element, 'Add product group')).toThrow();
      expect(() => buttonByName(element, 'Import')).toThrow();
    });
  });

  describe('importing a list', () => {
    it('opens the window that reads an Excel list, from the Import button', async () => {
      const { element } = await loaded();

      buttonByName(element, 'Import').click();

      await vi.waitFor(() => expect(windows).toHaveLength(1));
      expect(windows[0].component).toBe(ProductGroupImportDialog);
      expect(windows[0].config).toEqual({ title: 'Import product groups', mode: 'create', size: 'auto' });
    });

    it('reads the list and the main groups again when something was imported', async () => {
      const { element } = await loaded();
      const asked = list.mock.calls.length;
      const offered = options.mock.calls.length;
      buttonByName(element, 'Import').click();
      await vi.waitFor(() => expect(windows).toHaveLength(1));

      closed.next(IMPORTED);
      closed.complete();

      await vi.waitFor(() => expect(list.mock.calls.length).toBeGreaterThan(asked));
      await vi.waitFor(() => expect(options.mock.calls.length).toBeGreaterThan(offered));
    });

    it('leaves the list as it is when the window was closed without importing', async () => {
      const { element } = await loaded();
      const asked = list.mock.calls.length;
      buttonByName(element, 'Import').click();
      await vi.waitFor(() => expect(windows).toHaveLength(1));

      closed.complete();
      await new Promise<void>((resolve) => setTimeout(resolve, 20));

      expect(list.mock.calls.length).toBe(asked);
    });
  });

  describe('without a company', () => {
    it('asks nothing and offers to choose a company when there is none', async () => {
      companyId.set(null);
      const { element } = await open();

      expect(textOf(element)).toContain('Choose a company first');
      expect(list).not.toHaveBeenCalled();
      expect(options).not.toHaveBeenCalled();
    });
  });

  it('has no accessibility violations', async () => {
    const { element } = await loaded();

    await expectNoAxeViolations(element);
  });

  describe('printing and exporting', () => {
    const MENU = 'Print or export product groups';
    const PRINT = 'procurement.basic.product-groups.product-group.print';
    const EXPORT = 'procurement.basic.product-groups.product-group.export';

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

    it('prints what the list shows, with its type, main group, search, status and sort and without its paging', async () => {
      const { element } = await show('/product-groups?level=product&mainGroupId=10&q=saw&status=active&sort=number:desc&page=3');

      await chooseFromExportMenu(element, MENU, 'Print');

      await vi.waitFor(() => expect(exporter.openInNewTab).toHaveBeenCalledTimes(1));
      expect(exporter.openInNewTab).toHaveBeenCalledWith('/api/v1/procurement/product-groups/print', 'Product groups.pdf', {
        sortBy: 'number',
        sortDirection: 'desc',
        search: 'saw',
        status: 'active',
        level: 'product',
        mainGroupId: '10',
      });
      expect(exporter.download).not.toHaveBeenCalled();
    });

    it('downloads what the list shows as a PDF or as an Excel file, under the address of the list', async () => {
      const { element } = await show('/product-groups?level=sub&q=cut');
      const asked = { sortBy: 'number', sortDirection: 'asc', search: 'cut', status: 'all', level: 'sub' };

      await chooseFromExportMenu(element, MENU, 'Download PDF');
      await vi.waitFor(() => expect(exporter.download).toHaveBeenCalledTimes(1));
      expect(exporter.download).toHaveBeenLastCalledWith('/api/v1/procurement/product-groups/export', 'Product groups.pdf', { ...asked, format: 'pdf' });

      await vi.waitFor(() => expect(document.querySelector('.cdk-overlay-container [role="menu"]')).toBeNull());
      await chooseFromExportMenu(element, MENU, 'Download Excel');
      await vi.waitFor(() => expect(exporter.download).toHaveBeenCalledTimes(2));
      expect(exporter.download).toHaveBeenLastCalledWith('/api/v1/procurement/product-groups/export', 'Product groups.xlsx', { ...asked, format: 'xlsx' });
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
