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
import type { ItemDetail, ItemSummary } from './item-models';
import { ItemList } from './item-list';
import { ItemsApi } from './items-api';

const item = (id: number, overrides: Partial<ItemSummary> = {}): ItemSummary => ({
  id,
  code: `SED-I00${id}`,
  productGroupCode: `1220${id}`,
  adnocMaterialNumber: null,
  name: `Item ${id}`,
  productGroupId: 8,
  mainGroup: { id: 4, number: '12', description: 'Fasteners' },
  subGroup: { id: 8, number: '1210', description: 'Bolts' },
  unitId: 2,
  unit: 'PCS',
  manufacturers: ['Acme Fasteners'],
  partNumbers: [`AF-${id}00`],
  isActive: true,
  isDeleted: false,
  version: 1,
  ...overrides,
});

describe('ItemList', () => {
  const exporter = exporterStub();
  /** The rights of printing and exporting that the person has been denied. */
  const withheld = new Set<string>();
  const list = vi.fn<ItemsApi['list']>();
  const deactivate = vi.fn<ItemsApi['deactivate']>();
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
    list
      .mockReset()
      .mockReturnValue(
        of(
          pageOf([
            item(1),
            item(2, {
              isActive: false,
              productGroupId: null,
              mainGroup: null,
              subGroup: null,
              unit: null,
              manufacturers: [],
              partNumbers: [],
            }),
          ]),
        ),
      );
    deactivate.mockReset().mockReturnValue(of({} as ItemDetail));
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'items', component: ItemList }]),
        exporter.provider,
        {
          provide: ItemsApi,
          useValue: {
            address: () => '/api/v1/procurement/items',
            productGroups: () =>
              of([
                { id: 4, level: 'main', number: '12', description: 'Fasteners', mainGroup: null },
                {
                  id: 8,
                  level: 'sub',
                  number: '1210',
                  description: 'Bolts',
                  mainGroup: { id: 4, number: '12', description: 'Fasteners' },
                },
              ]),
            list,
            deactivate,
            activate: vi.fn(),
            remove: vi.fn(),
            restore: vi.fn(),
          },
        },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => !withheld.has(code) } },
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

  async function open(url = '/items') {
    const harness = await RouterTestingHarness.create(url);
    harness.detectChanges();
    return { harness, element: harness.routeNativeElement as HTMLElement };
  }

  async function loaded() {
    const page = await open();
    await vi.waitFor(() => expect(textOf(page.element)).toContain('Item 1'));
    return page;
  }

  it('lists each item with its ID, name, main group, sub group, unit, manufacturers and status', async () => {
    const { element } = await loaded();

    expect(headingText(element)).toBe('Items');
    for (const text of [
      'SED-I001',
      'Item 1',
      '12 — Fasteners',
      '1210 — Bolts',
      'PCS',
      'Acme Fasteners',
      'Active',
      'Inactive',
    ]) {
      expect(textOf(element)).toContain(text);
    }
    expect(
      [...element.querySelectorAll('th')].map((heading) => heading.textContent?.trim()),
    ).toEqual(
      expect.arrayContaining([
        'Item ID',
        'Name',
        'Main group',
        'Sub group',
        'Unit',
        'Manufacturers',
        'Status',
      ]),
    );
  });

  it('has no column of manufacturer part numbers: an item has one for each of its manufacturers, and they are in its window, on the tab of their own', async () => {
    const { element } = await loaded();

    const headings = [...element.querySelectorAll('thead th')].map((heading) => textOf(heading));
    expect(headings.some((heading) => /part no|part number/i.test(heading))).toBe(false);
    // What the row says of them is what the search finds the item by, and it is not drawn.
    expect(textOf(element)).not.toContain('AF-100');
    expect(textOf(element)).not.toContain('AF-200');
  });

  it('asks for the first page, the item made last first, of every item that is not deleted', async () => {
    await loaded();

    expect(list.mock.calls[0][0]).toEqual({ page: 1, pageSize: 25, sortBy: 'createdAt', sortDirection: 'desc', status: 'all' });
  });

  it('asks the server to search and to filter by status, as the address says', async () => {
    const { element } = await open('/items?q=bolt&status=inactive&sort=name:desc&page=2&pageSize=50');
    await vi.waitFor(() => expect(textOf(element)).toContain('Item 1'));

    expect(list.mock.calls[0][0]).toEqual({ page: 2, pageSize: 50, sortBy: 'name', sortDirection: 'desc', search: 'bolt', status: 'inactive' });
  });

  it('does not sort by the manufacturer part number any more: an address that asks for it opens as one that asks for anything else it cannot do, the item made last first', async () => {
    const { element } = await open('/items?sort=manufacturerPartNumber:desc');
    await vi.waitFor(() => expect(textOf(element)).toContain('Item 1'));

    expect(list.mock.calls[0][0]).toMatchObject({ sortBy: 'createdAt', sortDirection: 'desc' });
  });

  it('can be read from the oldest, as an address asks', async () => {
    const { element } = await open('/items?sort=createdAt:asc');
    await vi.waitFor(() => expect(textOf(element)).toContain('Item 1'));

    expect(list.mock.calls[0][0]).toMatchObject({ sortBy: 'createdAt', sortDirection: 'asc' });
  });

  it('can be sorted by ID, name and status', async () => {
    const { element } = await loaded();

    const sortable = [...element.querySelectorAll('th')]
      .filter((heading) => heading.hasAttribute('aria-sort') || heading.querySelector('button'))
      .map((heading) => heading.textContent?.trim());
    expect(sortable).toEqual(expect.arrayContaining(['Item ID', 'Name', 'Status']));
    expect(sortable).not.toContain('Main group');
    expect(sortable).not.toContain('Sub group');
    // An item has many manufacturers, so there is no one to sort by.
    expect(sortable).not.toContain('Manufacturers');
  });

  it('opens the window to add one, with no branch chosen: items belong to the company', async () => {
    branchId.set(null);
    const { element } = await loaded();

    const add = buttonByName(element, 'Add item');
    expect(add.disabled || add.getAttribute('aria-disabled') === 'true').toBe(false);
    add.click();

    await vi.waitFor(() => expect(opened).toEqual([{ mode: 'create' }]));
  });

  it('opens an item over the list from the address, to look at it', async () => {
    await open('/items?view=3');

    await vi.waitFor(() => expect(opened.at(-1)).toEqual({ mode: 'view', id: 3 }));
  });

  it('opens an item over the list from the address, to change it', async () => {
    await open('/items?edit=4');

    await vi.waitFor(() => expect(opened.at(-1)).toEqual({ mode: 'edit', id: 4 }));
  });

  it('switches an item off after asking, with no reason to give', async () => {
    const { element } = await loaded();

    buttonByName(element, 'More actions, Item 1').click();
    const entry = () => [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="menuitem"]')].find((each) => textOf(each).startsWith('Deactivate'));
    await vi.waitFor(() => expect(entry()).toBeTruthy());
    entry()?.click();

    await vi.waitFor(() => expect(deactivate).toHaveBeenCalledWith(1));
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

  describe('the manufacturers of an item', () => {
    /** The labels the server sends for an item that has `count` manufacturers: "ID · name", sorted. */
    const labels = (count: number) => Array.from({ length: count }, (_, index) => `${String(29010001 + index)} · Maker ${String(index + 1).padStart(3, '0')}`);
    /** The cell of the Manufacturers column in the row of item `id`, found by where the column's heading is. */
    const cellOf = (element: HTMLElement, id: number) => {
      const column = [...element.querySelectorAll('thead th')].findIndex((heading) => textOf(heading) === 'Manufacturers');
      const row = [...element.querySelectorAll('tbody tr')].find((candidate) => textOf(candidate).includes(`SED-I00${id}`)) as HTMLElement;
      return row.children[column] as HTMLElement;
    };
    const showing = (rows: ItemSummary[]) => list.mockReturnValue(of(pageOf(rows)));
    const tips = () => [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container erp-tooltip-panel')];

    it('says the one manufacturer an item has, and nothing of "more"', async () => {
      const { element } = await loaded();

      expect(textOf(cellOf(element, 1))).toBe('Acme Fasteners');
      expect(cellOf(element, 1).querySelector('.more')).toBeNull();
    });

    it('says nothing for an item that has none', async () => {
      const { element } = await loaded();

      expect(textOf(cellOf(element, 2))).toBe('');
    });

    it('says the first manufacturer and how many more there are, for the eye "+19" and for a screen reader "and 19 more"', async () => {
      showing([item(1, { manufacturers: labels(20) })]);
      const { element } = await loaded();

      const cell = cellOf(element, 1);
      expect(textOf(cell)).toBe('29010001 · Maker 001 +19 and 19 more');
      expect(textOf(cell.querySelector('.more [aria-hidden="true"]') as Element)).toBe('+19');
      expect(textOf(cell.querySelector('.more .visually-hidden') as Element)).toBe('and 19 more');
    });

    it('never draws every manufacturer of an item that has a hundred and more: the first, "+179", and only the names the tooltip needs', async () => {
      const many = labels(180);
      showing([item(1, { manufacturers: many })]);
      const { element } = await loaded();

      const cell = textOf(cellOf(element, 1));
      expect(cell).toContain(many[0]);
      expect(cell).toContain('+179');
      expect(cell).not.toContain(many[1]);
      expect(cell).not.toContain(many[179]);
      expect(cell.length).toBeLessThan(80);
    });

    it('names the next ten in the tooltip of the count, and says how many it leaves out', async () => {
      const many = labels(180);
      showing([item(1, { manufacturers: many })]);
      const { element } = await loaded();

      const count = cellOf(element, 1).querySelector('.more') as HTMLElement;
      count.dispatchEvent(Object.assign(new Event('pointerenter'), { pointerType: 'mouse' }));

      // A tooltip waits for the pointer to rest on its element, which takes real time, and its words are drawn a moment after its panel.
      await vi.waitFor(() => expect(tips().map((tip) => textOf(tip))).toEqual([`${many.slice(1, 11).join('; ')}; and 169 more`]), { timeout: 3000 });
    });

    it('names them all in the tooltip when there are ten others or fewer, without saying that it leaves any out', async () => {
      const some = labels(4);
      showing([item(1, { manufacturers: some })]);
      const { element } = await loaded();

      const count = cellOf(element, 1).querySelector('.more') as HTMLElement;
      count.dispatchEvent(Object.assign(new Event('pointerenter'), { pointerType: 'mouse' }));

      // A tooltip waits for the pointer to rest on its element, which takes real time, and its words are drawn a moment after its panel.
      await vi.waitFor(() => expect(tips().map((tip) => textOf(tip))).toEqual([some.slice(1).join('; ')]), { timeout: 3000 });
    });

    it('has no accessibility violations with a count of more manufacturers, an item that has one, and an item that has none', async () => {
      showing([item(1, { manufacturers: labels(180) }), item(2, { manufacturers: labels(2) }), item(3, { manufacturers: [] })]);
      const { element } = await loaded();

      await expectNoAxeViolations(element);
    });
  });

  describe('printing and exporting', () => {
    const MENU = 'Print or export items';
    const PRINT = 'procurement.basic.items.item.print';
    const EXPORT = 'procurement.basic.items.item.export';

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
      const { element } = await show('/items?q=bolt&status=inactive&sort=name:desc&page=2&pageSize=50');

      await chooseFromExportMenu(element, MENU, 'Print');

      await vi.waitFor(() => expect(exporter.openInNewTab).toHaveBeenCalledTimes(1));
      expect(exporter.openInNewTab).toHaveBeenCalledWith('/api/v1/procurement/items/print', 'Items.pdf', { sortBy: 'name', sortDirection: 'desc', search: 'bolt', status: 'inactive' });
      expect(exporter.download).not.toHaveBeenCalled();
    });

    it('downloads what the list shows as a PDF or as an Excel file, under the address of the list', async () => {
      const { element } = await show('/items?q=bolt&status=inactive&sort=name:desc&page=2&pageSize=50');

      await chooseFromExportMenu(element, MENU, 'Download PDF');
      await vi.waitFor(() => expect(exporter.download).toHaveBeenCalledTimes(1));
      expect(exporter.download).toHaveBeenLastCalledWith('/api/v1/procurement/items/export', 'Items.pdf', { ...{ sortBy: 'name', sortDirection: 'desc', search: 'bolt', status: 'inactive' }, format: 'pdf' });

      await vi.waitFor(() => expect(document.querySelector('.cdk-overlay-container [role="menu"]')).toBeNull());
      await chooseFromExportMenu(element, MENU, 'Download Excel');
      await vi.waitFor(() => expect(exporter.download).toHaveBeenCalledTimes(2));
      expect(exporter.download).toHaveBeenLastCalledWith('/api/v1/procurement/items/export', 'Items.xlsx', { ...{ sortBy: 'name', sortDirection: 'desc', search: 'bolt', status: 'inactive' }, format: 'xlsx' });
    });

    it('asks for what the list shows when the person chooses, and not for what it showed when the page was drawn', async () => {
      const { harness, element } = await show('/items?q=bolt&status=inactive&sort=name:desc&page=2&pageSize=50');
      await harness.navigateByUrl('/items?q=nut&status=active&sort=code:asc');
      harness.detectChanges();
      await vi.waitFor(() => expect(list.mock.calls.length).toBeGreaterThan(1));

      await chooseFromExportMenu(element, MENU, 'Print');

      await vi.waitFor(() => expect(exporter.openInNewTab).toHaveBeenCalledTimes(1));
      expect(exporter.openInNewTab).toHaveBeenCalledWith('/api/v1/procurement/items/print', 'Items.pdf', { sortBy: 'code', sortDirection: 'asc', search: 'nut', status: 'active' });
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
