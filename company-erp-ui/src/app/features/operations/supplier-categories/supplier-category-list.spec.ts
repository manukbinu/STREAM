import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { WorkingContextStore } from '@erp/core';
import { ConfirmService, PERMISSION_CHECKER, RecordModals, type RecordModalHandle, type RecordModalRequest } from '@erp/ui';
import { of } from 'rxjs';
import { beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { pageOf } from '../../../../testing/financial';
import { buttonByName, headingText, textOf } from '../../../../testing/dom';
import { SupplierCategoryList } from './supplier-category-list';
import type { SupplierCategory } from './supplier-category-models';
import { SupplierCategoriesApi } from './supplier-categories-api';

const category = (id: number, code: string, name: string, overrides: Partial<SupplierCategory> = {}): SupplierCategory => ({
  id,
  code,
  name,
  remarks: null,
  isActive: true,
  isDeleted: false,
  version: 1,
  ...overrides,
});

const STOCKIST = category(5, 'STOCKIST', 'Stockist', { remarks: 'Sells from stock.' });
const MANUFACTURER = category(9, 'MANUFACTURER', 'Manufacturer');

describe('SupplierCategoryList', () => {
  const list = vi.fn<SupplierCategoriesApi['list']>();
  const companyId = signal<number | null>(1);
  const opened: RecordModalRequest[] = [];

  beforeEach(() => {
    opened.length = 0;
    companyId.set(1);
    list.mockReset().mockReturnValue(of(pageOf([STOCKIST, MANUFACTURER])));
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'supplier-categories', component: SupplierCategoryList }]),
        { provide: SupplierCategoriesApi, useValue: { list, activate: vi.fn(), deactivate: vi.fn(), remove: vi.fn(), restore: vi.fn() } },
        { provide: PERMISSION_CHECKER, useValue: { can: () => true } },
        { provide: ConfirmService, useValue: { ask: () => Promise.resolve(true) } },
        {
          provide: WorkingContextStore,
          useValue: {
            selection: () => ({ companyId: companyId(), branchId: 5, yearId: null, periodId: null }),
            key: () => `${companyId() ?? ''}/5`,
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

  /** Opens the list and waits until it shows `shown`. */
  async function open(shown = 'Stockist') {
    const harness = await RouterTestingHarness.create('/supplier-categories');
    harness.detectChanges();
    const element = harness.routeNativeElement as HTMLElement;
    await vi.waitFor(() => expect(textOf(element)).toContain(shown));
    return { harness, element };
  }

  /** The names of the buttons of the row of the category called `name`, inline and in its menu. */
  const buttonsOf = (element: HTMLElement, name: string) =>
    [...element.querySelectorAll('button')].map((button) => button.getAttribute('aria-label') ?? '').filter((label) => label.endsWith(`, ${name}`));

  it('lists each category with its code, name, remarks and status', async () => {
    const { element } = await open();

    expect(headingText(element)).toBe('Supplier categories');
    for (const text of ['STOCKIST', 'Stockist', 'Sells from stock.', 'MANUFACTURER', 'Manufacturer', 'Active']) {
      expect(textOf(element)).toContain(text);
    }
  });

  it('asks for the category made last first', async () => {
    await open();

    expect(list.mock.calls[0][0]).toMatchObject({ sortBy: 'createdAt', sortDirection: 'desc' });
  });

  it('offers an ordinary category View and Edit, and Deactivate and Delete in its menu', async () => {
    const { element } = await open();

    expect(buttonsOf(element, 'Stockist')).toEqual(['View, Stockist', 'Edit, Stockist', 'More actions, Stockist']);
    buttonByName(element, 'More actions, Stockist').click();
    await vi.waitFor(() => expect(document.querySelector('.cdk-overlay-container [role="menu"]')).not.toBeNull());
    expect([...document.querySelectorAll('.cdk-overlay-container [role="menuitem"]')].map((entry) => textOf(entry))).toEqual([expect.stringMatching(/^Deactivate/), expect.stringMatching(/^Delete/)]);
  });

  it('offers the Manufacturer category View and Edit and nothing else: a manufacturer is a supplier of it, so it can be neither deleted nor deactivated', async () => {
    const { element } = await open();

    expect(buttonsOf(element, 'Manufacturer')).toEqual(['View, Manufacturer', 'Edit, Manufacturer']);
  });

  it('knows the Manufacturer category by its code, whatever the case and the spaces', async () => {
    list.mockReturnValue(of(pageOf([category(9, ' manufacturer ', 'Makers')])));
    const { element } = await open('Makers');

    expect(buttonsOf(element, 'Makers')).toEqual(['View, Makers', 'Edit, Makers']);
  });

  it('opens the window to add one', async () => {
    const { element } = await open();

    buttonByName(element, 'Add supplier category').click();

    await vi.waitFor(() => expect(opened.length).toBe(1));
  });

  it('asks nothing and offers to choose a company when there is none', async () => {
    companyId.set(null);
    const harness = await RouterTestingHarness.create('/supplier-categories');
    harness.detectChanges();

    expect(textOf(harness.routeNativeElement as HTMLElement)).toContain('Choose a company first');
    expect(list).not.toHaveBeenCalled();
  });

  it('has no accessibility violations', async () => {
    const { element } = await open();

    await expectNoAxeViolations(element);
  });
});
