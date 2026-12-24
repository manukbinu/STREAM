import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { ApiError, WorkingContextStore } from '@erp/core';
import { ConfirmService, ModalService, NotificationService, PERMISSION_CHECKER, RecordModals, type RecordModalHandle, type RecordModalRequest } from '@erp/ui';
import { of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, headingText, textOf, wordsOf } from '../../../../testing/dom';
import { chooseFromExportMenu, exporterStub, hasExportMenu } from '../../../../testing/export';
import { chooseOption, pageOf } from '../../../../testing/financial';
import { fieldNamed } from '../../../../testing/item-lines';
import { chooseFromLookup } from '../../../../testing/lookup';
import { proposalDetail, proposalSummary } from '../../../../testing/proposal';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { RfqsApi } from '../rfqs/rfqs-api';
import { ProposalList } from './proposal-list';
import { ProposalsApi } from './proposals-api';

const MENU = 'Print or export proposals';

describe('ProposalList', () => {
  const exporter = exporterStub();
  const list = vi.fn<ProposalsApi['list']>();
  const create = vi.fn<ProposalsApi['create']>();
  const remove = vi.fn<ProposalsApi['remove']>();
  const restore = vi.fn<ProposalsApi['restore']>();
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
          proposalSummary(1),
          proposalSummary(2, { status: 'draft', sending: 'sending', total: null, rfqTitle: null, customerRfqNumber: null }),
          proposalSummary(3, { status: 'sent', sending: 'undelivered', revision: 1, currency: 'JPY', decimals: 0, total: 53790, sentAt: '2026-12-23T08:15:00+00:00', repliedAt: '2026-12-24T07:30:00+00:00' }),
          proposalSummary(4, { status: 'finalised', sending: 'sent', sentAt: '2026-12-23T08:15:00+00:00' }),
          proposalSummary(5, { isDeleted: true }),
          proposalSummary(6, { revision: 1, sentAt: '2026-12-23T08:15:00+00:00' }),
        ]),
      ),
    );
    create.mockReset().mockReturnValue(of(proposalDetail({ id: 12, number: 'PRP-26-00012' })));
    remove.mockReset().mockReturnValue(of(undefined));
    restore.mockReset().mockReturnValue(of(proposalDetail()));
    customers.mockReset().mockReturnValue(of([{ id: 2, code: 'SED-C001', name: 'Example Gas Operations' }]));
    ask.mockReset().mockResolvedValue(true);
    requestSelection.mockReset();
    const rfq = { value: 7, label: 'RFQ-26-00001', description: 'Gaskets' };
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'proposals', component: ProposalList }]),
        exporter.provider,
        {
          provide: ProposalsApi,
          useValue: {
            address: () => '/api/v1/operations/proposals',
            list,
            create,
            remove,
            restore,
            activate: vi.fn(),
            deactivate: vi.fn(),
            findRfqs: () => of([rfq]),
            findProposedRfqs: () => of([rfq]),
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

  async function open(url = '/proposals') {
    const harness = await RouterTestingHarness.create(url);
    harness.detectChanges();
    return { harness, element: harness.routeNativeElement as HTMLElement };
  }

  async function loaded(url = '/proposals') {
    const page = await open(url);
    await vi.waitFor(() => expect(textOf(page.element)).toContain('PRP-26-00001'));
    return page;
  }

  const rowOf = (element: HTMLElement, number: string) => [...element.querySelectorAll<HTMLElement>('tbody tr')].find((row) => textOf(row).includes(number)) as HTMLElement;
  const buttonsOf = (element: HTMLElement, number: string) => [...rowOf(element, number).querySelectorAll('button')].map((button) => button.getAttribute('aria-label'));

  it('lists the proposals with what the printed list has: the RFQ, the customer and their own number, the total, when it went, when they replied and where it stands', async () => {
    const { element } = await loaded();

    expect(headingText(element)).toBe('Proposals');
    expect([...element.querySelectorAll('thead th')].map((head) => textOf(head))).toEqual(['Proposal', 'RFQ', 'Customer', "Customer's RFQ", 'Total', 'Sent', 'Customer replied', 'Status', 'Created by', 'Actions']);
    const cells = (number: string) => [...rowOf(element, number).querySelectorAll('th, td')].slice(0, 8).map((cell) => wordsOf(cell));
    const customer = 'SED-C001 — Example Gas Operations';
    expect(cells('PRP-26-00001')).toEqual(['PRP-26-00001 Original', 'RFQ-26-00001 Gaskets, valves and bolts', customer, '6000158172', 'USD 2,940.30', '', '', 'Draft']);
    expect(cells('PRP-26-00002')).toEqual(['PRP-26-00002 Original', 'RFQ-26-00001', customer, '', 'Not known yet', '', '', 'Draft On its way']);
    expect(cells('PRP-26-00003')).toEqual(['PRP-26-00003 Revision 1', 'RFQ-26-00001 Gaskets, valves and bolts', customer, '6000158172', 'JPY 53,790', '23 Dec 2026', '24 Dec 2026', 'Sent Could not be delivered']);
    expect(cells('PRP-26-00004')[7]).toBe('Finalised');
    expect(cells('PRP-26-00005')[7]).toBe('Deleted');
  });

  it('opens with the one made last first', async () => {
    await loaded();

    expect(list).toHaveBeenCalledWith(expect.objectContaining({ sortBy: 'createdAt', sortDirection: 'desc', status: 'all' }));
  });

  it('is narrowed by status, by RFQ and by customer, as the address says', async () => {
    const { element, harness } = await loaded('/proposals?rfqId=7&customerId=2');
    await vi.waitFor(() => expect(fieldNamed(element, 'RFQ').value).toBe('RFQ-26-00001'));
    expect(list).toHaveBeenLastCalledWith(expect.objectContaining({ rfqId: '7', customerId: '2' }));

    await chooseOption(element, 'Status', 'Not accepted');
    harness.detectChanges();
    await vi.waitFor(() => expect(list).toHaveBeenLastCalledWith(expect.objectContaining({ status: 'not_accepted', rfqId: '7', customerId: '2' })));
  });

  it('offers a draft to be changed or deleted, one whose mail came back to be put right, and every other to be looked at', async () => {
    const { element } = await loaded();

    expect(buttonsOf(element, 'PRP-26-00001')).toEqual(['View, PRP-26-00001', 'Edit, PRP-26-00001', 'More actions, PRP-26-00001']);
    expect(buttonsOf(element, 'PRP-26-00002')).toEqual(['View, PRP-26-00002']);
    expect(buttonsOf(element, 'PRP-26-00003')).toEqual(['View, PRP-26-00003', 'Edit, PRP-26-00003']);
    expect(buttonsOf(element, 'PRP-26-00004')).toEqual(['View, PRP-26-00004']);
    expect(buttonsOf(element, 'PRP-26-00005')).toEqual(['View, PRP-26-00005', 'Restore, PRP-26-00005']);
    // An earlier version of it went to the customer.
    expect(buttonsOf(element, 'PRP-26-00006')).toEqual(['View, PRP-26-00006', 'Edit, PRP-26-00006']);
  });

  it('shows a person who may only look nothing else', async () => {
    allowed = (code) => code === OPERATIONS_PERMISSIONS.proposal.view;
    const { element } = await loaded();

    expect(buttonsOf(element, 'PRP-26-00001')).toEqual(['View, PRP-26-00001']);
    expect(buttonsOf(element, 'PRP-26-00005')).toEqual(['View, PRP-26-00005']);
    expect([...element.querySelectorAll('button')].some((button) => button.getAttribute('aria-label') === 'Add proposal')).toBe(false);
    expect(hasExportMenu(element, MENU)).toBe(false);
  });

  it('asks which RFQ it is for, and opens the proposal that is made', async () => {
    const { element } = await loaded();
    const before = list.mock.calls.length;

    buttonByName(element, 'Add proposal').click();
    const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
    await vi.waitFor(() => expect(dialog()?.querySelector('form')).toBeInstanceOf(HTMLFormElement));
    await chooseFromLookup(dialog(), 'RFQ', 'gaskets', 'RFQ-26-00001');
    buttonByName(dialog(), 'Prepare proposal').click();

    await vi.waitFor(() => expect(opened.at(-1)).toMatchObject({ mode: 'edit', id: 12 }));
    expect(create).toHaveBeenCalledExactlyOnceWith({ rfqId: 7 });
    await vi.waitFor(() => expect(list.mock.calls.length).toBeGreaterThan(before));
  });

  it('opens nothing when nobody chose an RFQ', async () => {
    const { element } = await loaded();
    buttonByName(element, 'Add proposal').click();
    await vi.waitFor(() => expect(document.querySelector('[role="dialog"] form')).toBeInstanceOf(HTMLFormElement));

    TestBed.inject(ModalService).closeAll();
    await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).toBeNull());

    expect(opened).toEqual([]);
    expect(create).not.toHaveBeenCalled();
  });

  it('opens one over the list, to be looked at or changed', async () => {
    const { element } = await loaded();

    buttonByName(rowOf(element, 'PRP-26-00003'), 'View, PRP-26-00003').click();
    await vi.waitFor(() => expect(opened.at(-1)).toMatchObject({ mode: 'view', id: 3 }));
  });

  it('opens the one a notification leads to', async () => {
    await loaded('/proposals?view=3');

    await vi.waitFor(() => expect(opened.at(-1)).toMatchObject({ mode: 'view', id: 3 }));
  });

  it('deletes one after a yes, and says why one could not be restored', async () => {
    const { element } = await loaded();
    buttonByName(rowOf(element, 'PRP-26-00001'), 'More actions, PRP-26-00001').click();
    await vi.waitFor(() => expect(document.querySelector('.cdk-overlay-container [role="menuitem"]')).not.toBeNull());
    (document.querySelector('.cdk-overlay-container [role="menuitem"]') as HTMLElement).click();
    await vi.waitFor(() => expect(remove).toHaveBeenCalledOnce());
    expect(ask).toHaveBeenCalledOnce();

    restore.mockReturnValue(throwError(() => new ApiError(409, 'proposal.already_there', 'RFQ-26-00001 has PRP-26-00009 already.')));
    buttonByName(rowOf(element, 'PRP-26-00005'), 'Restore, PRP-26-00005').click();
    await vi.waitFor(() => expect(TestBed.inject(NotificationService).toasts().some((toast) => toast.message.includes('PRP-26-00009'))).toBe(true));
  });

  it('is printed and exported as it is on the screen', async () => {
    const { element } = await loaded('/proposals?status=sent&rfqId=7');

    await chooseFromExportMenu(element, MENU, 'Download Excel');

    await vi.waitFor(() => expect(exporter.download).toHaveBeenCalled());
    const [url, name, params] = exporter.download.mock.calls[0];
    expect(url).toContain('/api/v1/operations/proposals/export');
    expect(name).toContain('Proposals');
    expect(params).toMatchObject({ status: 'sent', rfqId: '7' });
  });

  it('asks for a company first, and needs no branch: a proposal is made in the branch of its RFQ', async () => {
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

    expect(rowOf(element, 'PRP-26-00001')).toBeInstanceOf(HTMLElement);
  });

  it('says how to start when there are none', async () => {
    list.mockReturnValue(of(pageOf([])));
    const { element } = await open();

    await vi.waitFor(() => expect(textOf(element)).toContain('No proposals yet'));
    expect(textOf(element)).toContain('as soon as its cost sheet is approved');
  });

  it('has no accessibility violations', async () => {
    const { element } = await loaded();

    await expectNoAxeViolations(element);
  });
});
