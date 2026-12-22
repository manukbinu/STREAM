import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { ApiError, WorkingContextStore } from '@erp/core';
import { ConfirmService, NotificationService, PERMISSION_CHECKER, RecordModals, type RecordModalHandle, type RecordModalRequest } from '@erp/ui';
import { of, throwError } from 'rxjs';
import { beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, headingText, textOf } from '../../../../testing/dom';
import { chooseFromExportMenu, exporterStub, hasExportMenu } from '../../../../testing/export';
import { chooseOption, pageOf } from '../../../../testing/financial';
import { fieldNamed } from '../../../../testing/item-lines';
import { quotationDetail, quotationSummary } from '../../../../testing/quotation';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { QuotationList } from './quotation-list';
import { QuotationsApi } from './quotations-api';

const MENU = 'Print or export supplier quotations';

describe('QuotationList', () => {
  const exporter = exporterStub();
  const list = vi.fn<QuotationsApi['list']>();
  const remove = vi.fn<QuotationsApi['remove']>();
  const restore = vi.fn<QuotationsApi['restore']>();
  const rfqChoices = vi.fn<QuotationsApi['rfqChoices']>();
  const supplierChoices = vi.fn<QuotationsApi['supplierChoices']>();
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
          quotationSummary(1),
          quotationSummary(2, { status: 'supplier_to_choose', supplierId: null, supplierCode: null, supplierName: null, pricedCount: 0, totals: [] }),
          quotationSummary(3, { status: 'checked', latestRevision: 2, pricedCount: 1, totals: [{ currency: 'USD', amount: 10 }, { currency: 'EUR', amount: 5 }], createdByName: 'Ada Lovelace', receivedAt: null }),
          quotationSummary(4, { isDeleted: true }),
        ]),
      ),
    );
    remove.mockReset().mockReturnValue(of(undefined));
    restore.mockReset().mockReturnValue(of(quotationDetail()));
    rfqChoices.mockReset().mockReturnValue(of([{ id: 7, number: 'RFQ-26-00001', title: 'Pumps', status: 'sent' }]));
    supplierChoices.mockReset().mockReturnValue(of([{ id: 3, code: 'SED-S003', name: 'Example Supplies LLC', wasAsked: false, quotationId: null, quotationNumber: null }]));
    ask.mockReset().mockResolvedValue(true);
    requestSelection.mockReset();
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'quotations', component: QuotationList }]),
        exporter.provider,
        { provide: QuotationsApi, useValue: { address: () => '/api/v1/operations/supplier-quotations', list, remove, restore, activate: vi.fn(), deactivate: vi.fn(), rfqChoices, supplierChoices } },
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

  async function open(url = '/quotations') {
    const harness = await RouterTestingHarness.create(url);
    harness.detectChanges();
    return { harness, element: harness.routeNativeElement as HTMLElement };
  }

  async function loaded(url = '/quotations') {
    const page = await open(url);
    await vi.waitFor(() => expect(textOf(page.element)).toContain('SQ-26-00001'));
    return page;
  }

  const rowOf = (element: HTMLElement, number: string) => [...element.querySelectorAll<HTMLElement>('tbody tr')].find((row) => textOf(row).includes(number)) as HTMLElement;
  const buttonsOf = (element: HTMLElement, number: string) => [...rowOf(element, number).querySelectorAll('button')].map((button) => button.getAttribute('aria-label'));

  it('lists the quotations with what the printed list has: the RFQ, the supplier by ID and name, the version, when it came, the total and where it stands', async () => {
    const { element } = await loaded();

    expect(headingText(element)).toBe('Supplier quotations');
    expect([...element.querySelectorAll('thead th')].map((head) => textOf(head))).toEqual(['Quotation', 'RFQ', 'Supplier', 'Received', 'Total', 'Status', 'Created by', 'Actions']);
    const first = textOf(rowOf(element, 'SQ-26-00001'));
    for (const words of ['RFQ-26-00001', 'SED-S003 · Example Supplies LLC', 'Original', '14 Dec 2026', '1,250.50 USD', 'New', 'From a mail']) {
      expect(first).toContain(words);
    }
    expect(first).not.toContain(' of 2 items');
    // The day with the time under it, and nothing while nothing has come in.
    const cells = (number: string) => [...rowOf(element, number).querySelectorAll('th, td')].map((cell) => textOf(cell));
    expect(cells('SQ-26-00001')).toContainEqual(expect.stringMatching(/^14 Dec 2026 ?\d{2}:\d{2}$/));
    expect(cells('SQ-26-00003').some((words) => words.includes('Dec 2026'))).toBe(false);
  });

  it('says what is still open: a supplier that is to be chosen, prices that are missing, and more than one currency', async () => {
    const { element } = await loaded();

    expect(textOf(rowOf(element, 'SQ-26-00002'))).toContain('To be chosen');
    expect(textOf(rowOf(element, 'SQ-26-00002'))).toContain('No prices yet');
    const third = textOf(rowOf(element, 'SQ-26-00003'));
    for (const words of ['Revision 2', '10.00 USD', '5.00 EUR', '1 of 2 items', 'Ada Lovelace', 'Checked']) {
      expect(third).toContain(words);
    }
  });

  it('opens with the one made last first', async () => {
    await loaded();

    expect(list).toHaveBeenCalledWith(expect.objectContaining({ sortBy: 'createdAt', sortDirection: 'desc', status: 'all' }));
  });

  it('is narrowed by status, by RFQ and by supplier, which are searched and named by the address', async () => {
    const { element, harness } = await loaded('/quotations?rfqId=7&supplierId=3');
    await vi.waitFor(() => expect(fieldNamed(element, 'RFQ').value).toBe('RFQ-26-00001'));
    expect(fieldNamed(element, 'Supplier').value).toBe('SED-S003 · Example Supplies LLC');
    expect(list).toHaveBeenLastCalledWith(expect.objectContaining({ rfqId: '7', supplierId: '3' }));

    await chooseOption(element, 'Status', 'Supplier to choose');
    harness.detectChanges();
    await vi.waitFor(() => expect(list).toHaveBeenLastCalledWith(expect.objectContaining({ status: 'supplier_to_choose', rfqId: '7' })));
  });

  it('offers a row what can be done with it, and a deleted one to be looked at or restored', async () => {
    const { element } = await loaded();

    expect(buttonsOf(element, 'SQ-26-00001')).toContain('View, SQ-26-00001');
    expect(buttonsOf(element, 'SQ-26-00004')).toEqual(['View, SQ-26-00004', 'Restore, SQ-26-00004']);
  });

  it('shows a person who may only look nothing else', async () => {
    allowed = (code) => code === OPERATIONS_PERMISSIONS.supplierQuotation.view;
    const { element } = await loaded();

    expect(buttonsOf(element, 'SQ-26-00001')).toEqual(['View, SQ-26-00001']);
    expect(buttonsOf(element, 'SQ-26-00004')).toEqual(['View, SQ-26-00004']);
    expect([...element.querySelectorAll('button')].some((button) => textOf(button) === 'Add quotation')).toBe(false);
    expect(hasExportMenu(element, MENU)).toBe(false);
  });

  it('opens a quotation over the list: added, looked at or changed', async () => {
    const { element } = await loaded();

    buttonByName(element, 'Add quotation').click();
    await vi.waitFor(() => expect(opened.at(-1)).toMatchObject({ mode: 'create' }));
    buttonByName(rowOf(element, 'SQ-26-00001'), 'View, SQ-26-00001').click();
    await vi.waitFor(() => expect(opened.at(-1)).toMatchObject({ mode: 'view', id: 1 }));
  });

  it('restores a deleted one, and says why it could not be', async () => {
    const { element } = await loaded();

    buttonByName(rowOf(element, 'SQ-26-00004'), 'Restore, SQ-26-00004').click();
    await vi.waitFor(() => expect(restore).toHaveBeenCalled());

    restore.mockReturnValue(throwError(() => new ApiError(409, 'supplier_quotation.already_there', 'SED-S003 has SQ-26-00009 for RFQ-26-00001 already.')));
    buttonByName(rowOf(element, 'SQ-26-00004'), 'Restore, SQ-26-00004').click();
    await vi.waitFor(() => expect(TestBed.inject(NotificationService).toasts().some((toast) => toast.message.includes('SQ-26-00009'))).toBe(true));
  });

  it('is printed and exported as it is on the screen', async () => {
    const { element } = await loaded('/quotations?status=checked&rfqId=7');

    await chooseFromExportMenu(element, MENU, 'Download Excel');

    await vi.waitFor(() => expect(exporter.download).toHaveBeenCalled());
    const [url, name, params] = exporter.download.mock.calls[0];
    expect(url).toContain('/api/v1/operations/supplier-quotations/export');
    expect(name).toContain('Supplier quotations');
    expect(params).toMatchObject({ status: 'checked', rfqId: '7' });
  });

  it('asks for a company first, and needs no branch: a quotation is made in the branch of its RFQ', async () => {
    companyId.set(null);
    const without = await open();
    expect(textOf(without.element)).toContain('Choose a company first');
    buttonByName(without.element, 'Choose a company').click();
    expect(requestSelection).toHaveBeenCalled();
    expect(list).not.toHaveBeenCalled();
    await expectNoAxeViolations(without.element);
  });

  it('is read again when the person works in another branch', async () => {
    branchId.set(null);
    const { harness, element } = await loaded();
    // No branch is chosen: one can be added all the same.
    expect(buttonByName(element, 'Add quotation').disabled).toBe(false);
    list.mockClear();

    branchId.set(6);
    harness.detectChanges();

    await vi.waitFor(() => expect(list).toHaveBeenCalled());
  });

  it('says how the first one comes about when there are none', async () => {
    list.mockReturnValue(of(pageOf([])));
    const { element } = await open();

    await vi.waitFor(() => expect(textOf(element)).toContain('No supplier quotations yet'));
    expect(textOf(element)).toContain('One is made when a supplier answers an RFQ by mail. You can also add one by hand.');
  });

  it('has nothing an accessibility check can fault', async () => {
    const { element } = await loaded();

    await expectNoAxeViolations(element);
  });
});
