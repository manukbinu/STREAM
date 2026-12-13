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
import { ItemCategoriesApi } from './item-categories-api';
import { ItemCategoryList } from './item-category-list';
import type { ItemCategory } from './item-category-models';

const category = (id: number, overrides: Partial<ItemCategory> = {}): ItemCategory => ({ id, name: `Category ${id}`, isActive: true, isDeleted: false, version: 1, ...overrides });

describe('ItemCategoryList', () => {
  const exporter = exporterStub();
  /** The rights of printing and exporting that the person has been denied. */
  const withheld = new Set<string>();
  const list = vi.fn<ItemCategoriesApi['list']>();
  const remove = vi.fn<ItemCategoriesApi['remove']>();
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
    list.mockReset().mockReturnValue(of(pageOf([category(1, { name: 'Fasteners' }), category(2, { name: 'Pipes', isActive: false }), category(3, { name: 'Gone', isDeleted: true })])));
    remove.mockReset().mockReturnValue(of(undefined));
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'item-categories', component: ItemCategoryList }]),
        exporter.provider,
        { provide: ItemCategoriesApi, useValue: { address: () => '/api/v1/procurement/item-categories', list, remove, activate: vi.fn(), deactivate: vi.fn(), restore: vi.fn() } },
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

  async function open(url = '/item-categories') {
    const harness = await RouterTestingHarness.create(url);
    harness.detectChanges();
    return { harness, element: harness.routeNativeElement as HTMLElement };
  }

  async function loaded() {
    const page = await open();
    await vi.waitFor(() => expect(textOf(page.element)).toContain('Fasteners'));
    return page;
  }

  it('lists each category with its name and status, a deleted one as deleted', async () => {
    const { element } = await loaded();

    expect(headingText(element)).toBe('Item categories');
    for (const text of ['Fasteners', 'Pipes', 'Active', 'Inactive', 'Deleted']) {
      expect(textOf(element)).toContain(text);
    }
    expect([...element.querySelectorAll('th')].map((heading) => heading.textContent?.trim())).toEqual(expect.arrayContaining(['Name', 'Status']));
  });

  it('asks for the first page by name, of every category that is not deleted', async () => {
    await loaded();

    expect(list.mock.calls[0][0]).toEqual({ page: 1, pageSize: 25, sortBy: 'name', sortDirection: 'asc', status: 'all' });
  });

  it('opens the window to add one, with no branch chosen: categories belong to the company', async () => {
    branchId.set(null);
    const { element } = await loaded();

    buttonByName(element, 'Add item category').click();

    await vi.waitFor(() => expect(opened).toEqual([{ mode: 'create' }]));
  });

  it('opens a category over the list from the address, and for editing', async () => {
    await open('/item-categories?edit=2');

    await vi.waitFor(() => expect(opened.at(-1)).toEqual({ mode: 'edit', id: 2 }));
  });

  it('offers a deleted category to be looked at and brought back, and nothing else', async () => {
    const { element } = await loaded();

    expect(() => buttonByName(element, 'Restore, Gone')).not.toThrow();
    expect(() => buttonByName(element, 'Edit, Gone')).toThrow();
    expect(() => buttonByName(element, 'More actions, Gone')).toThrow();
  });

  it('deletes a category after asking', async () => {
    const { element } = await loaded();

    buttonByName(element, 'More actions, Fasteners').click();
    const entry = () => [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="menuitem"]')].find((item) => textOf(item).startsWith('Delete'));
    await vi.waitFor(() => expect(entry()).toBeTruthy());
    entry()?.click();

    await vi.waitFor(() => expect(remove).toHaveBeenCalledWith(1));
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
    const MENU = 'Print or export item categories';
    const PRINT = 'procurement.basic.item-categories.item-category.print';
    const EXPORT = 'procurement.basic.item-categories.item-category.export';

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
      const { element } = await show('/item-categories?q=pipe&status=active&sort=name:desc&page=3');

      await chooseFromExportMenu(element, MENU, 'Print');

      await vi.waitFor(() => expect(exporter.openInNewTab).toHaveBeenCalledTimes(1));
      expect(exporter.openInNewTab).toHaveBeenCalledWith('/api/v1/procurement/item-categories/print', 'Item categories.pdf', { sortBy: 'name', sortDirection: 'desc', search: 'pipe', status: 'active' });
      expect(exporter.download).not.toHaveBeenCalled();
    });

    it('downloads what the list shows as a PDF or as an Excel file, under the address of the list', async () => {
      const { element } = await show('/item-categories?q=pipe&status=active&sort=name:desc&page=3');

      await chooseFromExportMenu(element, MENU, 'Download PDF');
      await vi.waitFor(() => expect(exporter.download).toHaveBeenCalledTimes(1));
      expect(exporter.download).toHaveBeenLastCalledWith('/api/v1/procurement/item-categories/export', 'Item categories.pdf', { ...{ sortBy: 'name', sortDirection: 'desc', search: 'pipe', status: 'active' }, format: 'pdf' });

      await vi.waitFor(() => expect(document.querySelector('.cdk-overlay-container [role="menu"]')).toBeNull());
      await chooseFromExportMenu(element, MENU, 'Download Excel');
      await vi.waitFor(() => expect(exporter.download).toHaveBeenCalledTimes(2));
      expect(exporter.download).toHaveBeenLastCalledWith('/api/v1/procurement/item-categories/export', 'Item categories.xlsx', { ...{ sortBy: 'name', sortDirection: 'desc', search: 'pipe', status: 'active' }, format: 'xlsx' });
    });

    it('asks for what the list shows when the person chooses, and not for what it showed when the page was drawn', async () => {
      const { harness, element } = await show('/item-categories?q=pipe&status=active&sort=name:desc&page=3');
      await harness.navigateByUrl('/item-categories?q=valve&status=inactive&sort=name:asc');
      harness.detectChanges();
      await vi.waitFor(() => expect(list.mock.calls.length).toBeGreaterThan(1));

      await chooseFromExportMenu(element, MENU, 'Print');

      await vi.waitFor(() => expect(exporter.openInNewTab).toHaveBeenCalledTimes(1));
      expect(exporter.openInNewTab).toHaveBeenCalledWith('/api/v1/procurement/item-categories/print', 'Item categories.pdf', { sortBy: 'name', sortDirection: 'asc', search: 'valve', status: 'inactive' });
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
