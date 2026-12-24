import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { ApiError, WorkingContextStore } from '@erp/core';
import { ConfirmService, ModalService, NotificationService, PERMISSION_CHECKER, RecordModals, type RecordModalHandle, type RecordModalRequest } from '@erp/ui';
import { of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { costSheetDetail, costSheetSummary } from '../../../../testing/cost-sheet';
import { buttonByName, headingText, textOf, wordsOf } from '../../../../testing/dom';
import { chooseFromExportMenu, exporterStub, hasExportMenu } from '../../../../testing/export';
import { chooseOption, pageOf } from '../../../../testing/financial';
import { fieldNamed } from '../../../../testing/item-lines';
import { chooseFromLookup } from '../../../../testing/lookup';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { RfqsApi } from '../rfqs/rfqs-api';
import { CostSheetList } from './cost-sheet-list';
import { CostSheetsApi } from './cost-sheets-api';

const MENU = 'Print or export cost sheets';

describe('CostSheetList', () => {
  const exporter = exporterStub();
  const list = vi.fn<CostSheetsApi['list']>();
  const create = vi.fn<CostSheetsApi['create']>();
  const remove = vi.fn<CostSheetsApi['remove']>();
  const restore = vi.fn<CostSheetsApi['restore']>();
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
          costSheetSummary(1),
          costSheetSummary(2, { status: 'returned', profit: null, total: null, charges: null, rfqTitle: null }),
          costSheetSummary(3, { status: 'submitted', revision: 1, currency: 'JPY', decimals: 0, cost: 48900, charges: 0, profit: 4890, total: 53790 }),
          costSheetSummary(4, { status: 'approved' }),
          costSheetSummary(5, { isDeleted: true }),
        ]),
      ),
    );
    create.mockReset().mockReturnValue(of(costSheetDetail({ id: 12, number: 'CS-26-00012' })));
    remove.mockReset().mockReturnValue(of(undefined));
    restore.mockReset().mockReturnValue(of(costSheetDetail()));
    customers.mockReset().mockReturnValue(of([{ id: 2, code: 'SED-C001', name: 'Example Gas Operations' }]));
    ask.mockReset().mockResolvedValue(true);
    requestSelection.mockReset();
    const rfq = { value: 7, label: 'RFQ-26-00001', description: 'Gaskets' };
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'cost-sheets', component: CostSheetList }]),
        exporter.provider,
        {
          provide: CostSheetsApi,
          useValue: {
            address: () => '/api/v1/operations/cost-sheets',
            list,
            create,
            remove,
            restore,
            activate: vi.fn(),
            deactivate: vi.fn(),
            findRfqs: () => of([rfq]),
            findCostedRfqs: () => of([rfq]),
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

  async function open(url = '/cost-sheets') {
    const harness = await RouterTestingHarness.create(url);
    harness.detectChanges();
    return { harness, element: harness.routeNativeElement as HTMLElement };
  }

  async function loaded(url = '/cost-sheets') {
    const page = await open(url);
    await vi.waitFor(() => expect(textOf(page.element)).toContain('CS-26-00001'));
    return page;
  }

  const rowOf = (element: HTMLElement, number: string) => [...element.querySelectorAll<HTMLElement>('tbody tr')].find((row) => textOf(row).includes(number)) as HTMLElement;
  const buttonsOf = (element: HTMLElement, number: string) => [...rowOf(element, number).querySelectorAll('button')].map((button) => button.getAttribute('aria-label'));

  it('lists the cost sheets with what the printed list has: the RFQ, the customer, what it costs, what comes on top, the total and where it stands', async () => {
    const { element } = await loaded();

    expect(headingText(element)).toBe('Cost sheets');
    expect([...element.querySelectorAll('thead th')].map((head) => textOf(head))).toEqual(['Cost sheet', 'RFQ', 'Customer', 'Cost', 'Charges', 'Profit', 'Total', 'Status', 'Created by', 'Actions']);
    const cells = (number: string) => [...rowOf(element, number).querySelectorAll('th, td')].slice(0, 8).map((cell) => wordsOf(cell));
    const customer = 'SED-C001 — Example Gas Operations';
    expect(cells('CS-26-00001')).toEqual(['CS-26-00001 Original', 'RFQ-26-00001 Gaskets, valves and bolts', customer, '2,430.00', '243.00', '267.30', 'USD 2,940.30', 'Draft']);
    expect(cells('CS-26-00002')).toEqual(['CS-26-00002 Original', 'RFQ-26-00001', customer, '2,430.00', '', '', 'Not known yet', 'Returned']);
    expect(cells('CS-26-00003')).toEqual(['CS-26-00003 Revision 1', 'RFQ-26-00001 Gaskets, valves and bolts', customer, '48,900', '0', '4,890', 'JPY 53,790', 'Waiting for approval']);
    expect(cells('CS-26-00004')[7]).toBe('Approved');
    expect(cells('CS-26-00005')[7]).toBe('Deleted');
  });

  it('opens with the one made last first', async () => {
    await loaded();

    expect(list).toHaveBeenCalledWith(expect.objectContaining({ sortBy: 'createdAt', sortDirection: 'desc', status: 'all' }));
  });

  it('is narrowed by status, by RFQ and by customer, as the address says', async () => {
    const { element, harness } = await loaded('/cost-sheets?rfqId=7&customerId=2');
    await vi.waitFor(() => expect(fieldNamed(element, 'RFQ').value).toBe('RFQ-26-00001'));
    expect(list).toHaveBeenLastCalledWith(expect.objectContaining({ rfqId: '7', customerId: '2' }));

    await chooseOption(element, 'Status', 'Waiting for approval');
    harness.detectChanges();
    await vi.waitFor(() => expect(list).toHaveBeenLastCalledWith(expect.objectContaining({ status: 'submitted', rfqId: '7', customerId: '2' })));
  });

  it('offers a draft and a returned one to be changed or deleted, one that waits or is approved to be looked at, and a deleted one to be restored', async () => {
    const { element } = await loaded();

    expect(buttonsOf(element, 'CS-26-00001')).toEqual(['View, CS-26-00001', 'Edit, CS-26-00001', 'More actions, CS-26-00001']);
    expect(buttonsOf(element, 'CS-26-00002')).toEqual(['View, CS-26-00002', 'Edit, CS-26-00002', 'More actions, CS-26-00002']);
    expect(buttonsOf(element, 'CS-26-00003')).toEqual(['View, CS-26-00003']);
    expect(buttonsOf(element, 'CS-26-00004')).toEqual(['View, CS-26-00004']);
    expect(buttonsOf(element, 'CS-26-00005')).toEqual(['View, CS-26-00005', 'Restore, CS-26-00005']);
  });

  it('shows a person who may only look nothing else', async () => {
    allowed = (code) => code === OPERATIONS_PERMISSIONS.costSheet.view;
    const { element } = await loaded();

    expect(buttonsOf(element, 'CS-26-00001')).toEqual(['View, CS-26-00001']);
    expect(buttonsOf(element, 'CS-26-00005')).toEqual(['View, CS-26-00005']);
    expect([...element.querySelectorAll('button')].some((button) => button.getAttribute('aria-label') === 'Add cost sheet')).toBe(false);
    expect(hasExportMenu(element, MENU)).toBe(false);
  });

  it('asks which RFQ it is for, and opens the cost sheet that is made', async () => {
    const { element } = await loaded();
    const before = list.mock.calls.length;

    buttonByName(element, 'Add cost sheet').click();
    const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
    await vi.waitFor(() => expect(dialog()?.querySelector('form')).toBeInstanceOf(HTMLFormElement));
    await chooseFromLookup(dialog(), 'RFQ', 'gaskets', 'RFQ-26-00001');
    buttonByName(dialog(), 'Prepare cost sheet').click();

    await vi.waitFor(() => expect(opened.at(-1)).toMatchObject({ mode: 'edit', id: 12 }));
    expect(create).toHaveBeenCalledExactlyOnceWith({ rfqId: 7 });
    await vi.waitFor(() => expect(list.mock.calls.length).toBeGreaterThan(before));
  });

  it('opens nothing when nobody chose an RFQ', async () => {
    const { element } = await loaded();
    buttonByName(element, 'Add cost sheet').click();
    await vi.waitFor(() => expect(document.querySelector('[role="dialog"] form')).toBeInstanceOf(HTMLFormElement));

    TestBed.inject(ModalService).closeAll();
    await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).toBeNull());

    expect(opened).toEqual([]);
    expect(create).not.toHaveBeenCalled();
  });

  it('opens one over the list, to be looked at or changed', async () => {
    const { element } = await loaded();

    buttonByName(rowOf(element, 'CS-26-00003'), 'View, CS-26-00003').click();
    await vi.waitFor(() => expect(opened.at(-1)).toMatchObject({ mode: 'view', id: 3 }));
  });

  it('opens the one a notification leads to', async () => {
    await loaded('/cost-sheets?view=3');

    await vi.waitFor(() => expect(opened.at(-1)).toMatchObject({ mode: 'view', id: 3 }));
  });

  it('deletes one after a yes, and says why one could not be restored', async () => {
    const { element } = await loaded();
    buttonByName(rowOf(element, 'CS-26-00001'), 'More actions, CS-26-00001').click();
    await vi.waitFor(() => expect(document.querySelector('.cdk-overlay-container [role="menuitem"]')).not.toBeNull());
    (document.querySelector('.cdk-overlay-container [role="menuitem"]') as HTMLElement).click();
    await vi.waitFor(() => expect(remove).toHaveBeenCalledOnce());
    expect(ask).toHaveBeenCalledOnce();

    restore.mockReturnValue(throwError(() => new ApiError(409, 'cost_sheet.already_there', 'RFQ-26-00001 has CS-26-00009 already.')));
    buttonByName(rowOf(element, 'CS-26-00005'), 'Restore, CS-26-00005').click();
    await vi.waitFor(() => expect(TestBed.inject(NotificationService).toasts().some((toast) => toast.message.includes('CS-26-00009'))).toBe(true));
  });

  it('is printed and exported as it is on the screen', async () => {
    const { element } = await loaded('/cost-sheets?status=approved&rfqId=7');

    await chooseFromExportMenu(element, MENU, 'Download Excel');

    await vi.waitFor(() => expect(exporter.download).toHaveBeenCalled());
    const [url, name, params] = exporter.download.mock.calls[0];
    expect(url).toContain('/api/v1/operations/cost-sheets/export');
    expect(name).toContain('Cost sheets');
    expect(params).toMatchObject({ status: 'approved', rfqId: '7' });
  });

  it('asks for a company first, and needs no branch: a cost sheet is made in the branch of its RFQ', async () => {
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

    expect(rowOf(element, 'CS-26-00001')).toBeInstanceOf(HTMLElement);
  });

  it('says how to start when there are none', async () => {
    list.mockReturnValue(of(pageOf([])));
    const { element } = await open();

    await vi.waitFor(() => expect(textOf(element)).toContain('No cost sheets yet'));
    expect(textOf(element)).toContain('as soon as its price comparison is completed');
  });

  it('has no accessibility violations', async () => {
    const { element } = await loaded();

    await expectNoAxeViolations(element);
  });
});
