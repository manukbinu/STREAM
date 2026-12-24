import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { ApiError, WorkingContextStore } from '@erp/core';
import { ConfirmService, ModalService, NotificationService, PERMISSION_CHECKER, RecordModals, type RecordModalHandle, type RecordModalRequest } from '@erp/ui';
import { of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { comparisonDetail, comparisonSummary } from '../../../../testing/comparison';
import { buttonByName, headingText, textOf, wordsOf } from '../../../../testing/dom';
import { chooseFromExportMenu, exporterStub, hasExportMenu } from '../../../../testing/export';
import { chooseOption, pageOf } from '../../../../testing/financial';
import { fieldNamed } from '../../../../testing/item-lines';
import { chooseFromLookup } from '../../../../testing/lookup';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { RfqsApi } from '../rfqs/rfqs-api';
import { ComparisonList } from './comparison-list';
import { ComparisonsApi } from './comparisons-api';

const MENU = 'Print or export price comparisons';

describe('ComparisonList', () => {
  const exporter = exporterStub();
  const list = vi.fn<ComparisonsApi['list']>();
  const create = vi.fn<ComparisonsApi['create']>();
  const remove = vi.fn<ComparisonsApi['remove']>();
  const restore = vi.fn<ComparisonsApi['restore']>();
  const customers = vi.fn<RfqsApi['customers']>();
  const ask = vi.fn<ConfirmService['ask']>();
  const requestSelection = vi.fn();
  const companyId = signal<number | null>(1);
  const branchId = signal<number | null>(5);
  const opened: RecordModalRequest[] = [];
  let allowed: (code: string) => boolean = () => true;

  beforeEach(() => {
    exporter.download.mockClear();
    opened.length = 0;
    allowed = () => true;
    companyId.set(1);
    branchId.set(5);
    list.mockReset().mockReturnValue(
      of(
        pageOf([
          comparisonSummary(1, { itemCount: 9, offeredCount: 8 }),
          comparisonSummary(2, { currency: null, selectedTotal: null, offeredCount: 0, rfqTitle: null }),
          comparisonSummary(3, { status: 'completed', revision: 1, currency: 'JPY', decimals: 0, selectedTotal: 48900 }),
          comparisonSummary(4, { isDeleted: true }),
        ]),
      ),
    );
    create.mockReset().mockReturnValue(of(comparisonDetail({ id: 12, number: 'PC-26-00012' })));
    remove.mockReset().mockReturnValue(of(undefined));
    restore.mockReset().mockReturnValue(of(comparisonDetail()));
    customers.mockReset().mockReturnValue(of([{ id: 2, code: 'SED-C001', name: 'Example Gas Operations' }]));
    ask.mockReset().mockResolvedValue(true);
    requestSelection.mockReset();
    const rfq = { value: 7, label: 'RFQ-26-00001', description: 'Gaskets' };
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'comparisons', component: ComparisonList }]),
        exporter.provider,
        {
          provide: ComparisonsApi,
          useValue: {
            address: () => '/api/v1/operations/price-comparisons',
            list,
            create,
            remove,
            restore,
            activate: vi.fn(),
            deactivate: vi.fn(),
            findRfqs: () => of([rfq]),
            findComparedRfqs: () => of([rfq]),
            rfqById: () => of(rfq),
          },
        },
        { provide: RfqsApi, useValue: { customers } },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => allowed(code) } },
        { provide: ConfirmService, useValue: { ask } },
        {
          provide: WorkingContextStore,
          useValue: { selection: () => ({ companyId: companyId(), branchId: branchId(), yearId: null, periodId: null }), key: () => `${companyId() ?? ''}/${branchId() ?? ''}`, requestSelection },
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

  afterEach(() => TestBed.inject(ModalService).closeAll());

  async function open(url = '/comparisons') {
    const harness = await RouterTestingHarness.create(url);
    harness.detectChanges();
    return { harness, element: harness.routeNativeElement as HTMLElement };
  }

  async function loaded(url = '/comparisons') {
    const page = await open(url);
    await vi.waitFor(() => expect(textOf(page.element)).toContain('PC-26-00001'));
    return page;
  }

  const rowOf = (element: HTMLElement, number: string) => [...element.querySelectorAll<HTMLElement>('tbody tr')].find((row) => textOf(row).includes(number)) as HTMLElement;
  const buttonsOf = (element: HTMLElement, number: string) => [...rowOf(element, number).querySelectorAll('button')].map((button) => button.getAttribute('aria-label'));

  it('lists the comparisons with what the printed list has: the RFQ, the customer, how many items have a price, the selected total and where it stands', async () => {
    const { element } = await loaded();

    expect(headingText(element)).toBe('Price comparisons');
    expect([...element.querySelectorAll('thead th')].map((head) => textOf(head))).toEqual(['Comparison', 'RFQ', 'Customer', 'Items priced', 'Selected total', 'Status', 'Created by', 'Actions']);
    const cells = (number: string) => [...rowOf(element, number).querySelectorAll('th, td')].slice(0, 6).map((cell) => wordsOf(cell));
    expect(cells('PC-26-00001')).toEqual(['PC-26-00001 Original', 'RFQ-26-00001 Gaskets, valves and bolts', 'SED-C001 — Example Gas Operations', '8 of 9', 'USD 2,430.00', 'Draft']);
    expect(cells('PC-26-00002')).toEqual(['PC-26-00002 Original', 'RFQ-26-00001', 'SED-C001 — Example Gas Operations', '0 of 3', 'Currency to be chosen', 'Draft']);
    expect(cells('PC-26-00003')).toEqual(['PC-26-00003 Revision 1', 'RFQ-26-00001 Gaskets, valves and bolts', 'SED-C001 — Example Gas Operations', '3 of 3', 'JPY 48,900', 'Completed']);
    expect(cells('PC-26-00004')[5]).toBe('Deleted');
  });

  it('opens with the one made last first', async () => {
    await loaded();

    expect(list).toHaveBeenCalledWith(expect.objectContaining({ sortBy: 'createdAt', sortDirection: 'desc', status: 'all' }));
  });

  it('is narrowed by status, by RFQ and by customer, as the address says', async () => {
    const { element, harness } = await loaded('/comparisons?rfqId=7&customerId=2');
    await vi.waitFor(() => expect(fieldNamed(element, 'RFQ').value).toBe('RFQ-26-00001'));
    expect(list).toHaveBeenLastCalledWith(expect.objectContaining({ rfqId: '7', customerId: '2' }));

    await chooseOption(element, 'Status', 'Completed');
    harness.detectChanges();
    await vi.waitFor(() => expect(list).toHaveBeenLastCalledWith(expect.objectContaining({ status: 'completed', rfqId: '7', customerId: '2' })));
  });

  it('offers a draft to be changed, a completed one to be looked at, and a deleted one to be restored', async () => {
    const { element } = await loaded();

    expect(buttonsOf(element, 'PC-26-00001')).toEqual(['View, PC-26-00001', 'Edit, PC-26-00001', 'More actions, PC-26-00001']);
    expect(buttonsOf(element, 'PC-26-00003')).toEqual(['View, PC-26-00003', 'Delete, PC-26-00003']);
    expect(buttonsOf(element, 'PC-26-00004')).toEqual(['View, PC-26-00004', 'Restore, PC-26-00004']);
  });

  it('shows a person who may only look nothing else', async () => {
    allowed = (code) => code === OPERATIONS_PERMISSIONS.priceComparison.view;
    const { element } = await loaded();

    expect(buttonsOf(element, 'PC-26-00001')).toEqual(['View, PC-26-00001']);
    expect(buttonsOf(element, 'PC-26-00004')).toEqual(['View, PC-26-00004']);
    expect([...element.querySelectorAll('button')].some((button) => button.getAttribute('aria-label') === 'Add price comparison')).toBe(false);
    expect(hasExportMenu(element, MENU)).toBe(false);
  });

  it('asks which RFQ is to be compared, and opens the comparison that is made for it', async () => {
    const { element } = await loaded();
    const before = list.mock.calls.length;

    buttonByName(element, 'Add price comparison').click();
    const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
    await vi.waitFor(() => expect(dialog()?.querySelector('form')).toBeInstanceOf(HTMLFormElement));
    await chooseFromLookup(dialog(), 'RFQ', 'gaskets', 'RFQ-26-00001');
    buttonByName(dialog(), 'Compare prices').click();

    await vi.waitFor(() => expect(opened.at(-1)).toMatchObject({ mode: 'edit', id: 12 }));
    expect(create).toHaveBeenCalledExactlyOnceWith({ rfqId: 7 });
    await vi.waitFor(() => expect(list.mock.calls.length).toBeGreaterThan(before));
  });

  it('opens nothing when nobody chose an RFQ', async () => {
    const { element } = await loaded();
    buttonByName(element, 'Add price comparison').click();
    await vi.waitFor(() => expect(document.querySelector('[role="dialog"] form')).toBeInstanceOf(HTMLFormElement));

    TestBed.inject(ModalService).closeAll();
    await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).toBeNull());

    expect(opened).toEqual([]);
    expect(create).not.toHaveBeenCalled();
  });

  it('opens one over the list, to be looked at or changed', async () => {
    const { element } = await loaded();

    buttonByName(rowOf(element, 'PC-26-00003'), 'View, PC-26-00003').click();
    await vi.waitFor(() => expect(opened.at(-1)).toMatchObject({ mode: 'view', id: 3 }));
  });

  it('deletes one after a yes, and says why one could not be restored', async () => {
    const { element } = await loaded();
    buttonByName(rowOf(element, 'PC-26-00003'), 'Delete, PC-26-00003').click();
    await vi.waitFor(() => expect(remove).toHaveBeenCalledOnce());
    expect(ask).toHaveBeenCalledOnce();

    restore.mockReturnValue(throwError(() => new ApiError(409, 'price_comparison.already_there', 'RFQ-26-00001 has PC-26-00009 already.')));
    buttonByName(rowOf(element, 'PC-26-00004'), 'Restore, PC-26-00004').click();
    await vi.waitFor(() => expect(TestBed.inject(NotificationService).toasts().some((toast) => toast.message.includes('PC-26-00009'))).toBe(true));
  });

  it('is printed and exported as it is on the screen', async () => {
    const { element } = await loaded('/comparisons?status=completed&rfqId=7');

    await chooseFromExportMenu(element, MENU, 'Download Excel');

    await vi.waitFor(() => expect(exporter.download).toHaveBeenCalled());
    const [url, name, params] = exporter.download.mock.calls[0];
    expect(url).toContain('/api/v1/operations/price-comparisons/export');
    expect(name).toContain('Price comparisons');
    expect(params).toMatchObject({ status: 'completed', rfqId: '7' });
  });

  it('asks for a company first, and needs no branch: a comparison is made in the branch of its RFQ', async () => {
    companyId.set(null);
    const { element } = await open();

    expect(textOf(element)).toContain('Choose a company first');
    buttonByName(element, 'Choose a company').click();
    expect(requestSelection).toHaveBeenCalled();
    expect(list).not.toHaveBeenCalled();
    await expectNoAxeViolations(element);
  });

  it('is read again when the person works in another branch', async () => {
    branchId.set(null);
    const { harness } = await loaded();
    const before = list.mock.calls.length;

    branchId.set(6);
    harness.detectChanges();

    await vi.waitFor(() => expect(list.mock.calls.length).toBeGreaterThan(before));
  });

  it('still lists them when the customers to narrow by could not be read', async () => {
    customers.mockReturnValue(throwError(() => new ApiError(403, 'permission.denied', 'You may not see customers.')));
    const { element } = await loaded();

    expect(rowOf(element, 'PC-26-00001')).toBeInstanceOf(HTMLElement);
  });

  it('says how to start when there are none', async () => {
    list.mockReturnValue(of(pageOf([])));
    const { element } = await open();

    await vi.waitFor(() => expect(textOf(element)).toContain('No price comparisons yet'));
    expect(textOf(element)).toContain('as soon as a supplier has given a price for it');
  });

  it('has no accessibility violations', async () => {
    const { element } = await loaded();

    await expectNoAxeViolations(element);
  });
});
